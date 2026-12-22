using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Patrol owns perception. A positive drill still plays the fixed choreography
    // from a marked distance, without the opponent choosing a different move.
    private bool AdaptiveGuard => LabAttackDrill<=0 || LabAttackDrill>=GuardChains.Length;
    private enum Duel { None, Watch, Circle, Slip, Close, Brace, Guard, Catch, Reply, Break, Attack, Recover }
    private enum Footwork { Ready, Left, Right, In, Out, Feint, Brace, Catch }
    private readonly Dictionary<Footwork,TStrongObjectPtr<UAnimSequence>> labSteps = new();
    private Duel duel;
    private Footwork? guardPose;
    private double duelAge, duelDuration, guardTravel, gunTime, openingTime;
    private int circleSide, exchange, chainLimit;
    private const double GuardQuietTime=.56;
    private const double HammerChance=.08;
    private double recentHit;
    private int contactRun;
    private bool evadeNext, hammerPlanned;
    private FVector slipStep;
    private const double DuelRange = 285, StandOff = 208, PostRadius = 1150;

    private void LoadLabSteps()
    {
        foreach (var id in Enum.GetValues<Footwork>())
        {
            string name = "AS_LabDuel"+id;
            labSteps[id] = new(StaticLoadObject<UAnimSequence>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        }
    }

    private void Tactic(Duel next,double duration=0)
    {
        // Roll once when choosing to close. Distance and frame rate must not force a hammer.
        hammerPlanned=next==Duel.Close && labLastChain!=HammerChain && Random.Shared.NextDouble()<HammerChance;
        duel = next;
        duelAge = guardTravel = 0;
        duelDuration = duration;
        LabTactic = next.ToString();
    }

    private void ClearDuel()
    {
        Tactic(Duel.None);
        guardPose=null;
        circleSide=exchange=contactRun=0;
        evadeNext=false;
        labLastChain=0;
        recentHit=0;
        gunTime=openingTime=0;
        quickReply=false;
        labStepDistance=labStepTaken=0;
    }

    private void ShowStep(Footwork pose,double phase)
    {
        if (guardPose!=pose)
        {
            guardPose=pose;
            labManny!.PlayAnimation(labSteps[pose].Value!,false);
            labManny.Stop();
            guardTravel=0;
        }
        labManny!.SetPosition((float)Math.Clamp(phase,0,1),false);
    }

    private bool StepOnDeck(FVector direction,double travel,Footwork pose)
    {
        var start=labSentry!.ActorLocation;
        var next=start+direction*travel;
        var gap=player!.ActorLocation-next;
        gap.Z=0;
        if ((gap.Length()<82 && FVector.Dot(gap,direction)>0) || (next-labSentryPost).Length()>PostRadius
            || !CanStepLabGuard(start,next)) return false;
        RememberLabStep(start);
        labSentry.SetActorLocation(next,false,out _,true);
        double phase=((guardPose==pose ? guardTravel : 0)+travel)/44;
        ShowStep(pose,phase%1);
        guardTravel=phase*44;
        return true;
    }

    private void PickFlank(FVector flank)
    {
        // Cut across the approach to the post, especially when the player
        // circles towards its unprotected side. Swap feet near a wall.
        var toPost=labSentryPost-labSentry!.ActorLocation;
        double along=FVector.Dot(flank,toPost);
        circleSide=Math.Abs(along)>62 ? Math.Sign(along)
            : circleSide!=0 ? -circleSide : Random.Shared.Next(2)==0 ? -1 : 1;
        if (labStepCue?.Value is { } step) UGameplayStatics.SpawnSound2D(step,.19f,.72f);
        Tactic(Duel.Circle,.48+.23*Random.Shared.NextDouble());
    }

    // Visible actions accumulate in world time. Never look at the player's keys
    // or trigger a defence on the frame an unseen strike starts.
    private void ObserveOpponent(double dt)
    {
        recentHit=Math.Max(0,recentHit-dt);
        if (recentHit<=0) { contactRun=0; evadeNext=false; }
        gunTime=LabTool==3 && HasGun && LabReloading ? gunTime+dt : 0;
        openingTime=Math.Max(0,openingTime-dt);
    }

    private void NoteMissedSwing()
    {
        if (!AdaptiveGuard || !LabGuardAggressive || labPunchSide!=0 || labFlinch>0) return;
        // A miss still prompts a reply. The player's own recovery is the only lockout.
        openingTime=.58;
    }

    private bool InGuardArc(FVector toBody) =>
        FVector.Dot(toBody,MathLibrary.GetRightVector(labSentry!.ActorRotation))>.7*toBody.Length();

    // A defensive hold and its impact animation share one uninterrupted guard.
    private bool HoldingGuard => duel is Duel.Guard or Duel.Catch;
    internal bool LabSentryGuarding => !LabWeak && AdaptiveGuard && labFlinch<=0 && labPunchSide==0 &&
        LabGuardAggressive && (HoldingGuard || duel==Duel.Brace && duelAge>=.085);

    private bool GuardCatches(FVector forward,FVector toBody)
    {
        if (!LabSentryGuarding || !InGuardArc(toBody)) return false;
        recentHit=GuardQuietTime;
        contactRun++;
        evadeNext=!LabStandardGuard && (contactRun>=3 || Random.Shared.NextDouble()<.52);
        Tactic(Duel.Catch);
        ShowStep(Footwork.Catch,0);
        bool left=labStrikeSide>0;
        var wrist=labManny!.GetSocketLocation(left ? "hand_l" : "hand_r");
        var elbow=labManny.GetSocketLocation(left ? "lowerarm_l" : "lowerarm_r");
        var point=wrist+(elbow-wrist)*.14-forward*4;
        StartLabSparks(point,forward);
        bodyMotion?.Impulse(.47);
        LabMessage("Guarded",.34f);
        return true;
    }

    private void GuardWasHit(bool melee)
    {
        if (!AdaptiveGuard) return;
        guardPose=null;
        var toBody=player!.ActorLocation-labSentry!.ActorLocation;
        toBody.Z=0;
        bool frontal=melee && labHasSight && InGuardArc(toBody);
        if (frontal)
        {
            // Choose only a future response. Finish recoil before defending.
            contactRun=recentHit>0 ? contactRun+1 : 1;
            labFlinch=labFlinchDuration=.153;
            double defend=contactRun switch { 1=>0, 2=>.20, 3=>.50, _=>1 };
            bool brace=Random.Shared.NextDouble()<defend;
            evadeNext=!LabStandardGuard && brace && Random.Shared.NextDouble()<.32;
            if (brace) Tactic(Duel.Guard);
            else Tactic(Duel.Watch,.25);
            openingTime=0;
        }
        else Tactic(Duel.Recover,.33);
        recentHit=frontal ? GuardQuietTime : 0;
    }

    // React to the wind-up of a visible follow-up only after the preceding recoil.
    private bool TryGuardSlip(FVector forward,FVector flank,double gap)
    {
        if (LabStandardGuard || !evadeNext || !HoldingGuard || !LabSentryGuarding || gap>143 ||
            labCounterStrike || LabAirStrike || windingFist || powerFist ||
            labStrikeSide==0 || labStrikeAge<=0 || labStrikeAge>=LabStrikeContact ||
            !InGuardArc(forward) || !LookingAtLabAttack(forward)) return false;
        var start=labSentry!.ActorLocation;
        var side=flank*labStrikeSide;
        slipStep=side*.87-forward*.49;
        if (!CanStepLabGuard(start,start+slipStep*28)) slipStep=-side*.87-forward*.49;
        if (!CanStepLabGuard(start,start+slipStep*28)) return false;
        evadeNext=false;
        Tactic(Duel.Slip,.225);
        if (labStepCue?.Value is { } sound) UGameplayStatics.SpawnSound2D(sound,.48f,.92f);
        return true;
    }

    private void EndExchange()
    {
        guardPose=null;
        exchange++;
        openingTime=0;
        bool whiff=labContact==GuardContact.Miss;
        Tactic(Duel.Recover,whiff && CurrentBeat.Heavy ? .52 : .27);
        labPunchTime=-duelDuration;
    }

    private void GuardDecision(double gap,FVector flank)
    {
        if (gap>146 || LabTool==3 && HasGun)
            PickFlank(flank);
        else if (exchange%5==2)
            Tactic(Duel.Brace,.46);
        else
            Tactic(Duel.Close);
    }

    private bool CanCommit => !AdaptiveGuard || duel is Duel.Close or Duel.Reply;
    private void TickDuel(double dt,FVector offset,double gap)
    {
        var forward=FVector.Normalize(offset);
        var flank=FVector.Cross(new FVector(0,0,1),forward);
        labClosing=false;
        if (duel==Duel.None)
        {
            Tactic(Duel.Watch,gap<135 ? .32 : .44+.18*Random.Shared.NextDouble());
            if (labServoCue?.Value is { } servo) UGameplayStatics.SpawnSound2D(servo,.37f,.82f);
        }
        duelAge+=dt;
        bool due=duelAge>=duelDuration;
        double phase=duelDuration>0 ? duelAge/duelDuration : 0;
        // A zero-duration guard was already due. Do not spend that flag on the new slip.
        if (TryGuardSlip(forward,flank,gap)) return;
        if (duel is Duel.Watch or Duel.Circle or Duel.Brace
            && (gunTime>.22 || openingTime is >0 and <.40))
        {
            openingTime=0;
            Tactic(Duel.Reply);
            return;
        }
        switch (duel)
        {
            case Duel.Watch:
                ShowStep(Footwork.Ready,duelAge);
                if (due) GuardDecision(gap,flank);
                break;
            case Duel.Circle:
                if (due || gap<135)
                {
                    Tactic(Duel.Close);
                    break;
                }
                var side=FVector.Normalize(flank*circleSide+forward*Math.Clamp((gap-StandOff)/80,-.46,.64));
                if (!StepOnDeck(side,dt*93,circleSide>0 ? Footwork.Right : Footwork.Left))
                {
                    circleSide=-circleSide;
                    if (duelAge>.17) Tactic(Duel.Close);
                }
                break;
            case Duel.Slip:
                if (due) { Tactic(Duel.Reply); break; }
                double travel=28*(RampLab(phase,0,1)-RampLab(phase-dt/duelDuration,0,1));
                if (!StepOnDeck(slipStep,travel,Footwork.Feint)) Tactic(Duel.Guard);
                else ShowStep(Footwork.Feint,phase);
                break;
            case Duel.Brace:
                ShowStep(Footwork.Brace,phase);
                // If pinned against a wall, contest the space instead of
                // repeatedly trying to retreat into the same obstruction.
                if (due)
                {
                    if (gap<125) Tactic(Duel.Close);
                    else Tactic(Duel.Break,.29);
                }
                break;
            case Duel.Guard:
            case Duel.Catch:
                ShowStep(duel==Duel.Guard ? Footwork.Brace : Footwork.Catch,duelAge/.26);
                // Give an incoming wind-up time to arrive, but don't let a held fist pin the guard.
                if (recentHit>0 || labStrikeSide!=0 && labStrikeAge<LabStrikeContact &&
                    (!windingFist || duelAge<.88)) break;
                Tactic(Duel.Reply);
                break;
            case Duel.Recover:
                ShowStep(Footwork.Ready,phase);
                if (due) Tactic(Duel.Break,.36);
                break;
            case Duel.Break:
                if (due || gap>=StandOff || !StepOnDeck(-forward,dt*130,Footwork.Out))
                {
                    if (gap<125) Tactic(Duel.Watch,.22);
                    else PickFlank(flank);
                }
                break;
            case Duel.Close:
            case Duel.Reply:
                // A step punch is only selected for a real opportunity. The
                // actual lunge owns its travel once committed, with no steering.
                if (gap<=StepReach || gap<=HeavyStepReach && hammerPlanned)
                {
                    ShowStep(Footwork.Ready,0);
                    if (duelAge>1.65) Tactic(Duel.Watch,.35);
                    break;
                }
                if (!StepOnDeck(forward,Math.Min(gap-StepReach+1,dt*(duel==Duel.Reply ? 224 : 167)),Footwork.In))
                {
                    if (duelAge>.18) PickFlank(flank);
                }
                break;
        }
    }

    private const int PlainJab=2, PlainCombination=3, HammerChain=6;
    private int PickDuelChain()
    {
        if (hammerPlanned) return HammerChain;
        if (duel==Duel.Reply) return Random.Shared.Next(2)==0 ? 14 : 1;
        // Close range favours short punches. At the edge favour step-ins and kicks.
        var pool=(player!.ActorLocation-labSentry!.ActorLocation).Length()>165
            ? ClosingChains : BoxingChains;
        int index=Random.Shared.Next(pool.Length);
        return pool[index]==labLastChain ? pool[(index+1)%pool.Length] : pool[index];
    }

    private static readonly int[] BoxingChains={PlainJab,14,PlainCombination,0,10,1,PlainJab};
    private static readonly int[] ClosingChains={17,PlainCombination,5,PlainJab,12};
}
