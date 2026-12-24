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
    private enum Duel { None, Watch, Circle, Slip, Close, Brace, Guard, Catch, Reply, Break, Attack, Recover, Support }
    private enum Footwork { Ready, Left, Right, In, Out, Feint, Brace, Catch }
    private readonly Dictionary<Footwork,TStrongObjectPtr<UAnimSequence>> labSteps = new();
    // Keep the contact streak independent of the visible opening for a charged slap.
    private const double GuardQuietTime=.56;
    private const double GuardHold=1.35, GuardWindLimit=1.65, BraceReady=.085;
    private const double HammerChance=.08;
    private const double DuelRange = 285, StandOff = 208;
    private double PostRadius => LabArena ? double.PositiveInfinity : 1150;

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
        opponent.HammerPlanned=next==Duel.Close && opponent.LastChain!=HammerChain && Random.Shared.NextDouble()<HammerChance;
        opponent.Tactic = next;
        opponent.DuelAge = opponent.GuardTravel = 0;
        opponent.DuelDuration = duration;
        opponent.TacticText = next.ToString();
    }

    private void ClearDuel()
    {
        opponent.PalmTravel=default;
        Tactic(Duel.None);
        opponent.GuardPose=null;
        opponent.CircleSide=opponent.Exchange=opponent.ContactRun=0;
        opponent.EvadeNext=false;
        opponent.LastChain=0;
        opponent.RecentHit=0;
        opponent.GunTime=opponent.OpeningTime=0;
        opponent.QuickReply=false;
        opponent.StepDistance=opponent.StepTaken=0;
    }

    private void ShowStep(Footwork pose,double phase)
    {
        if (opponent.GuardPose!=pose)
        {
            opponent.GuardPose=pose;
            labManny!.PlayAnimation(labSteps[pose].Value!,false);
            labManny.Stop();
            opponent.GuardTravel=0;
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
        double phase=((opponent.GuardPose==pose ? opponent.GuardTravel : 0)+travel)/44;
        ShowStep(pose,phase%1);
        opponent.GuardTravel=phase*44;
        return true;
    }

    private void PickFlank(FVector flank)
    {
        // Cut across the approach to the post, especially when the player
        // circles towards its unprotected side. Swap feet near a wall.
        var toPost=labSentryPost-labSentry!.ActorLocation;
        double along=FVector.Dot(flank,toPost);
        double bearing=opponent==leadGuard && wingGuard is not null ? GuardBearing(opponent) : 0;
        opponent.CircleSide=Math.Abs(bearing) is >12 and <80 ? Math.Sign(bearing)
            : Math.Abs(along)>62 ? Math.Sign(along)
            : opponent.CircleSide!=0 ? -opponent.CircleSide : Random.Shared.Next(2)==0 ? -1 : 1;
        if (labStepCue?.Value is { } step) PlayLabMovement(step,.19f,.72f);
        Tactic(Duel.Circle,.48+.23*Random.Shared.NextDouble());
    }

    // Visible actions accumulate in world time. Never look at the player's keys
    // or trigger a defence on the frame an unseen strike starts.
    private void ObserveOpponent(double dt)
    {
        opponent.RecentHit=Math.Max(0,opponent.RecentHit-dt);
        if (opponent.RecentHit<=0) { opponent.ContactRun=0; opponent.EvadeNext=false; }
        opponent.GunTime=LabTool==3 && HasGun && LabReloading ? opponent.GunTime+dt : 0;
        opponent.OpeningTime=Math.Max(0,opponent.OpeningTime-dt);
    }

    private void NoteMissedSwing()
    {
        if (!AdaptiveGuard || !LabGuardAggressive || opponent.PunchSide!=0 || opponent.Flinch>0) return;
        // A miss still prompts a reply. The player's own recovery is the only lockout.
        opponent.OpeningTime=.58;
    }

    private bool InGuardArc(FVector toBody) =>
        FVector.Dot(toBody,MathLibrary.GetRightVector(labSentry!.ActorRotation))>.7*toBody.Length();

    // A defensive hold and its impact animation share one uninterrupted guard.
    private bool HoldingGuard => opponent.Tactic is Duel.Guard or Duel.Catch;
    internal bool LabSentryGuarding => !LabWeak && AdaptiveGuard && opponent.Flinch<=0 && opponent.PunchSide==0 &&
        LabGuardAggressive && (HoldingGuard || opponent.Tactic==Duel.Brace && opponent.DuelAge>=BraceReady);

    private bool GuardCatches(FVector forward,FVector toBody)
    {
        if (!LabSentryGuarding || !InGuardArc(toBody)) return false;
        opponent.RecentHit=GuardQuietTime;
        opponent.ContactRun++;
        opponent.EvadeNext=!BasicGuard && (opponent.ContactRun>=3 || Random.Shared.NextDouble()<.52);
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
        opponent.GuardPose=null;
        var toBody=player!.ActorLocation-labSentry!.ActorLocation;
        toBody.Z=0;
        bool frontal=melee && opponent.HasSight && InGuardArc(toBody);
        if (frontal)
        {
            // Choose only a future response. Finish recoil before defending.
            opponent.ContactRun=opponent.RecentHit>0 ? opponent.ContactRun+1 : 1;
            opponent.Flinch=opponent.FlinchDuration=.153;
            double defend=opponent.ContactRun switch { 1=>0, 2=>.20, 3=>.50, _=>1 };
            bool brace=Random.Shared.NextDouble()<defend;
            opponent.EvadeNext=!BasicGuard && brace && Random.Shared.NextDouble()<.32;
            if (brace) Tactic(Duel.Guard);
            else Tactic(Duel.Watch,.25);
            opponent.OpeningTime=0;
        }
        else Tactic(Duel.Recover,.33);
        opponent.RecentHit=frontal ? GuardQuietTime : 0;
    }

    // React to the wind-up of a visible follow-up only after the preceding recoil.
    private bool TryGuardSlip(FVector forward,FVector flank,double gap)
    {
        if (!Focused || BasicGuard || !opponent.EvadeNext || !HoldingGuard || !LabSentryGuarding || gap>InterceptReach-2 ||
            labCounterStrike || windingFist || powerFist ||
            labStrikeSide==0 || labStrikeAge<=0 || labStrikeAge>=LabStrikeContact ||
            !InGuardArc(forward) || !LookingAtLabAttack(forward)) return false;
        // The last fist can be queued with its entire 260 ms wind-up left.
        // Wait for the drive so its contact falls inside the 225 ms slip.
        if (PowerCross && LabStrikeContact-labStrikeAge>.18) return false;
        var start=labSentry!.ActorLocation;
        var side=flank*labStrikeSide;
        opponent.SlipStep=side*.87-forward*.49;
        if (!CanStepLabGuard(start,start+opponent.SlipStep*28)) opponent.SlipStep=-side*.87-forward*.49;
        if (!CanStepLabGuard(start,start+opponent.SlipStep*28)) return false;
        opponent.EvadeNext=false;
        Tactic(Duel.Slip,.225);
        if (labStepCue?.Value is { } sound) PlayLabMovement(sound,.48f,.92f);
        return true;
    }

    private void EndExchange()
    {
        opponent.GuardPose=null;
        opponent.Exchange++;
        opponent.OpeningTime=0;
        bool whiff=opponent.Contact==GuardContact.Miss;
        Tactic(Duel.Recover,whiff && CurrentBeat.Heavy ? .52 : .27);
        opponent.PunchTime=-opponent.DuelDuration;
    }

    private void GuardDecision(double gap,FVector flank)
    {
        if (gap>146 || LabTool==3 && HasGun)
            PickFlank(flank);
        else if (opponent.Exchange%5==2)
            Tactic(Duel.Brace,BraceReady+GuardHold);
        else
            Tactic(Duel.Close);
    }

    // Let a visible wind-up finish, but do not let holding LMB pin the guard.
    private bool WaitingForHeavy => Focused && labStrikeSide!=0 && labStrikeAge<LabStrikeContact &&
        (!windingFist || opponent.DuelAge<GuardWindLimit);

    private bool CanCommit => !AdaptiveGuard || opponent.Tactic is Duel.Close or Duel.Reply;
    private void TickDuel(double dt,FVector offset,double gap)
    {
        var forward=FVector.Normalize(offset);
        var flank=FVector.Cross(new FVector(0,0,1),forward);
        opponent.Closing=false;
        if (opponent.Tactic is Duel.None or Duel.Support)
        {
            if (LabArena && opponent==leadGuard) Tactic(Duel.Close);
            else Tactic(Duel.Watch,gap<135 ? .32 : .44+.18*Random.Shared.NextDouble());
        }
        opponent.DuelAge+=dt;
        bool due=opponent.DuelAge>=opponent.DuelDuration;
        double phase=opponent.DuelDuration>0 ? opponent.DuelAge/opponent.DuelDuration : 0;
        // A zero-duration guard was already due. Do not spend that flag on the new slip.
        if (TryGuardSlip(forward,flank,gap)) return;
        if (opponent.Tactic is Duel.Watch or Duel.Circle or Duel.Brace
            && (opponent.GunTime>.22 || opponent.OpeningTime is >0 and <.40))
        {
            opponent.OpeningTime=0;
            Tactic(Duel.Reply);
            return;
        }
        switch (opponent.Tactic)
        {
            case Duel.Watch:
                ShowStep(Footwork.Ready,opponent.DuelAge);
                if (due) GuardDecision(gap,flank);
                break;
            case Duel.Circle:
                if (due || gap<135)
                {
                    Tactic(Duel.Close);
                    break;
                }
                var side=FVector.Normalize(flank*opponent.CircleSide+forward*Math.Clamp((gap-StandOff)/80,-.46,.64));
                if (!StepOnDeck(side,dt*93,opponent.CircleSide>0 ? Footwork.Right : Footwork.Left))
                {
                    opponent.CircleSide=-opponent.CircleSide;
                    if (opponent.DuelAge>.17) Tactic(Duel.Close);
                }
                break;
            case Duel.Slip:
                if (due) { Tactic(Duel.Reply); break; }
                double travel=28*(RampLab(phase,0,1)-RampLab(phase-dt/opponent.DuelDuration,0,1));
                if (!StepOnDeck(opponent.SlipStep,travel,Footwork.Feint)) Tactic(Duel.Guard);
                else ShowStep(Footwork.Feint,phase);
                break;
            case Duel.Brace:
                ShowStep(Footwork.Brace,opponent.DuelAge/.26);
                // If pinned against a wall, contest the space instead of
                // repeatedly trying to retreat into the same obstruction.
                if (due && !WaitingForHeavy)
                {
                    if (gap<125) Tactic(Duel.Close);
                    else Tactic(Duel.Break,.29);
                }
                break;
            case Duel.Guard:
            case Duel.Catch:
                ShowStep(opponent.Tactic==Duel.Guard ? Footwork.Brace : Footwork.Catch,opponent.DuelAge/.26);
                if (opponent.DuelAge<GuardHold || WaitingForHeavy) break;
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
                if (gap<=StepReach || gap<=HeavyStepReach && opponent.HammerPlanned)
                {
                    ShowStep(Footwork.Ready,0);
                    if (opponent.DuelAge>1.65) Tactic(Duel.Watch,.35);
                    break;
                }
                var approach=forward;
                if (opponent==leadGuard && wingGuard is not null && gap>185 && Math.Abs(GuardBearing(opponent))<80)
                    approach=FVector.Normalize(forward+flank*Math.Clamp(GuardBearing(opponent)/34,-.65,.65));
                if (!StepOnDeck(approach,Math.Min(gap-StepReach+1,dt*(opponent.Tactic==Duel.Reply ? 224 : 167)),Footwork.In))
                {
                    if (opponent.DuelAge>.18) PickFlank(flank);
                }
                break;
        }
    }

    private const int PlainJab=2, PlainCombination=3, HammerChain=6;
    private int PickDuelChain()
    {
        if (opponent.HammerPlanned) return HammerChain;
        if (opponent.Tactic==Duel.Reply) return Random.Shared.Next(2)==0 ? 14 : 1;
        // Close range favours short punches. At the edge favour step-ins and kicks.
        var pool=(player!.ActorLocation-labSentry!.ActorLocation).Length()>165
            ? ClosingChains : BoxingChains;
        int index=Random.Shared.Next(pool.Length);
        return pool[index]==opponent.LastChain ? pool[(index+1)%pool.Length] : pool[index];
    }

    private static readonly int[] BoxingChains={PlainJab,14,PlainCombination,0,10,1,PlainJab};
    private static readonly int[] ClosingChains={17,PlainCombination,5,PlainJab,12};
}
