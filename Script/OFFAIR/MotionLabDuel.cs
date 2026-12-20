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
    private enum Duel { None, Watch, Circle, Feint, Close, Brace, Guard, Catch, StepOut, Reply, Break, Attack, Recover }
    private enum Footwork { Ready, Left, Right, In, Out, Feint, Brace, Catch }
    private readonly Dictionary<Footwork,TStrongObjectPtr<UAnimSequence>> labSteps = new();
    private Duel duel;
    private Footwork? guardPose;
    private double duelAge, duelDuration, guardTravel, gunTime, openingTime;
    private int circleSide, exchange, chainLimit;
    private const int PlainBeforeBlue=3;
    private int plainBeats, lastReply;
    private const double GuardQuietTime=.90;
    private double recentHit;
    private bool replyAfterGuard;
    private FVector exitDirection;
    private bool pressureFinish, answering, jabProbe;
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
        if (next!=Duel.Attack)
            replyAfterGuard=next==Duel.Reply && duel==Duel.StepOut;
        duel = next;
        duelAge = guardTravel = 0;
        duelDuration = duration;
        LabTactic = next.ToString();
    }

    private void ClearDuel()
    {
        Tactic(Duel.None);
        guardPose=null;
        circleSide=exchange=plainBeats=lastReply=0;
        recentHit=0;
        exitDirection=default;
        gunTime=openingTime=0;
        pressureFinish=answering=jabProbe=false;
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
        gunTime=LabTool==3 && HasGun && LabReloading ? gunTime+dt : 0;
        openingTime=Math.Max(0,openingTime-dt);
    }

    private void NoteMissedSwing()
    {
        if (!AdaptiveGuard || !LabGuardAggressive || labPunchSide!=0 || labStun>0 || labFlinch>0) return;
        openingTime=.58;
    }

    private bool InGuardArc(FVector toBody) =>
        FVector.Dot(toBody,MathLibrary.GetRightVector(labSentry!.ActorRotation))>.7*toBody.Length();

    // A defensive hold and its impact animation share one uninterrupted guard.
    private bool HoldingGuard => duel is Duel.Guard or Duel.Catch;
    internal bool LabSentryGuarding => AdaptiveGuard && labStun<=0 && labPunchSide==0 &&
        LabGuardAggressive && (HoldingGuard || duel==Duel.Brace && duelAge>=.085);

    private bool GuardCatches(FVector forward,FVector toBody)
    {
        if (!LabSentryGuarding || !InGuardArc(toBody)) return false;
        recentHit=GuardQuietTime;
        labFlinch=0;
        Tactic(Duel.Catch);
        ShowStep(Footwork.Catch,0);
        bool left=labStrikeSide>0;
        var wrist=labManny!.GetSocketLocation(left ? "hand_l" : "hand_r");
        var elbow=labManny.GetSocketLocation(left ? "lowerarm_l" : "lowerarm_r");
        var point=wrist+(elbow-wrist)*.14-forward*4;
        StartLabSparks(point,forward);
        if (LabBladeEquipped && labClashCue?.Value is { } ring) UGameplayStatics.SpawnSound2D(ring,.72f,1.08f);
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
            // Both contacts deal damage. Only the second raises the shield.
            labFlinch=labFlinchDuration=.145;
            if (recentHit>0) Tactic(Duel.Guard);
            else Tactic(Duel.Watch,GuardQuietTime-labFlinchDuration);
            openingTime=0;
        }
        else Tactic(Duel.Recover,.33);
        recentHit=frontal ? GuardQuietTime : 0;
        pressureFinish=answering=jabProbe=false;
    }

    private void LeaveGuard(FVector forward,FVector flank,double gap)
    {
        // Choose once, without tracking the player's next input. A clear step
        // puts the guard outside a stationary jab but within its own step-in.
        double travel=Math.Clamp(158-gap,0,74);
        var start=labSentry!.ActorLocation;
        circleSide=circleSide==0 ? (Random.Shared.Next(2)==0 ? -1 : 1) : -circleSide;
        var side=flank*circleSide;
        exitDirection=-forward*.96+side*.28;
        if (travel>0 && !CanStepLabGuard(start,start+exitDirection*travel))
        {
            // A wall can deny the retreat. Try the open shoulder without
            // crossing a blocker or stepping off the deck.
            exitDirection=CanStepLabGuard(start,start+side*travel) ? side : -side;
        }
        recentHit=openingTime=0;
        Tactic(Duel.StepOut,travel/300);
    }

    private void EndExchange()
    {
        guardPose=null;
        exchange++;
        openingTime=0;
        if (labContact==GuardContact.Block && WantsLabBreaker)
        {
            Tactic(Duel.Feint,.43);
            labPunchTime=0;
            return;
        }
        bool whiff=labContact==GuardContact.Miss;
        Tactic(Duel.Recover,whiff && CurrentBeat.Heavy ? .52 : .27);
        labPunchTime=-duelDuration;
    }

    // Only absorbed impacts build pressure. Holding a guard alone costs nothing.
    private bool WantsLabBreaker => labPressure>=2;

    private void GuardDecision(double gap,FVector flank)
    {
        if (WantsLabBreaker)
            Tactic(Duel.Feint,.43);
        else if (gap>146 || LabTool==3 && HasGun)
            PickFlank(flank);
        else if (exchange%3==1)
            Tactic(Duel.Brace,.46);
        else
            Tactic(Duel.Close);
    }

    private bool CanCommit => !AdaptiveGuard || duel is Duel.Close or Duel.Reply;
    private LabPunch DuelColour()
    {
        // Only completed plain swings earn another blue opening. Interrupting
        // a wind-up never advances the count. Leave authored drills untouched.
        if (AdaptiveGuard)
        {
            if (CurrentBeat.Move is GuardMove.Hammer or GuardMove.PlantedHeel) return LabPunch.Red;
            if (replyAfterGuard && labBeat==0 || jabProbe) return LabPunch.Plain;
            bool opening=answering && !replyAfterGuard || CurrentBeat.Move is GuardMove.FrontKick
                or GuardMove.Wheel or GuardMove.Knee or GuardMove.Thrust or GuardMove.Press or GuardMove.Elbow;
            if (opening && plainBeats>=PlainBeforeBlue)
            {
                plainBeats=0;
                return LabPunch.Blue;
            }
            return LabPunch.Plain;
        }
        // Give a combination a readable rhythm between special attacks.
        if (labBeat>0 && labPunch!=LabPunch.Plain) return LabPunch.Plain;
        if (CurrentBeat.Move is GuardMove.FrontKick or GuardMove.Wheel or GuardMove.Knee
            or GuardMove.Thrust or GuardMove.Press) return LabPunch.Blue;
        if (CurrentBeat.Heavy) return LabPunch.Red;
        if (jabProbe) return LabPunch.Plain;
        if (answering || CurrentBeat.Move is GuardMove.Hook or GuardMove.Elbow
            or GuardMove.Lift or GuardMove.Reel or GuardMove.Whip or GuardMove.Split)
            return LabPunch.Blue;
        return LabPunch.Plain;
    }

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
        double toward=FVector.Dot(player!.CharacterMovement.Velocity,forward);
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
                    if (WantsLabBreaker) Tactic(Duel.Feint,.43);
                    else Tactic(Duel.Close);
                    break;
                }
                var side=FVector.Normalize(flank*circleSide+forward*Math.Clamp((gap-StandOff)/80,-.46,.64));
                if (!StepOnDeck(side,dt*93,circleSide>0 ? Footwork.Right : Footwork.Left))
                {
                    circleSide=-circleSide;
                    if (duelAge>.17) Tactic(Duel.Close);
                }
                break;
            case Duel.Feint:
                ShowStep(Footwork.Feint,phase);
                if (due)
                {
                    pressureFinish=true;
                    Tactic(Duel.Close);
                }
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
                // Finish judging a swing already in motion at the timeout.
                if (recentHit>0 || labStrikeSide!=0 && labStrikeAge<LabStrikeContact) break;
                LeaveGuard(forward,flank,gap);
                goto case Duel.StepOut;
            case Duel.StepOut:
                double travel=Math.Min(dt,Math.Max(0,duelDuration-duelAge))*300;
                if (travel>0 && StepOnDeck(exitDirection,travel,Footwork.Out)) break;
                if (WantsLabBreaker) Tactic(Duel.Feint,.43);
                else Tactic(Duel.Reply);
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
                bool rush=pressureFinish || duel==Duel.Close && toward>105 && labLastChain!=6;
                if (gap<=StepReach || gap<=HeavyStepReach && rush)
                {
                    if (gap>StepReach) pressureFinish=true;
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

    private int PickDuelChain(bool step)
    {
        answering=duel==Duel.Reply;
        jabProbe=false;
        if (step || pressureFinish) return 6;
        var offset=labSentry!.ActorLocation-player!.ActorLocation;
        offset.Z=0;
        double gap=offset.Length();
        if (replyAfterGuard)
        {
            // Vary the next approach after a pause. None of it is guarded.
            // Close range favours the backfist and elbow over a long swing.
            lastReply=lastReply switch
            {
                0 => 2,
                2 => gap<110 ? 10 : 7,
                7 or 10 => 14,
                _ => 2
            };
            return lastReply;
        }
        if (answering) return 3;
        // Start with a single range check. In close quarters prefer the
        // elbow/knee line. Longer strings are earned after the first exchange.
        if (exchange==0)
        {
            jabProbe=true;
            return 2;
        }
        if (gap<101 && labLastChain!=10) return 10;
        if (exchange%3==0 && labLastChain!=3) return 3;
        if (LabTool==3 && HasGun && labLastChain!=16) return 16;
        int choice=Random.Shared.Next(7,GuardChains.Length);
        while (labLastChain>0 && GuardChains[choice][0].Move==GuardChains[labLastChain][0].Move)
            choice=choice+1==GuardChains.Length ? 2 : choice+1;
        return choice;
    }
}
