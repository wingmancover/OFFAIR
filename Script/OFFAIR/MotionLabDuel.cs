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
    private enum Duel { None, Watch, Circle, Feint, Close, Brace, Catch, Reply, Break, Attack, Recover }
    private enum Footwork { Ready, Left, Right, In, Out, Feint, Brace, Catch }
    private readonly Dictionary<Footwork,TStrongObjectPtr<UAnimSequence>> labSteps = new();
    private Duel duel;
    private Footwork? guardPose;
    private double duelAge, duelDuration, guardTravel, gunTime, openingTime;
    private int circleSide, exchange, chainLimit;
    private const int PlainBeforeBlue=3;
    private int plainBeats, lastReply;
    private double recentHit;
    private bool coveredReply, answerOnRise;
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
            coveredReply=next==Duel.Reply && (duel==Duel.Catch || duel==Duel.Brace && answerOnRise);
        answerOnRise=false;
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

    // The guard has to see the first blow land. During a riposte, flank,
    // recovery or missed heavy there is deliberately no automatic protection.
    private bool FrontOfGuard(FVector incoming) =>
        LabGuardAggressive && FVector.Dot(incoming,MathLibrary.GetRightVector(labSentry!.ActorRotation))<-.7;

    // Cover only the first returning blow. Deflecting another strike must
    // neither restart its animation nor push its contact frame back.
    private bool ReturningBehindGuard => coveredReply && (duel==Duel.Reply ||
        duel==Duel.Attack && labBeat==0 && labPunchSide!=0 &&
        labPunch==LabPunch.Plain && labPunchTime<PunchContact);
    internal bool LabSentryGuarding => AdaptiveGuard && labFlinch<=0 &&
        labStun<=0 && LabGuardAggressive && (ReturningBehindGuard ||
        labPunchSide==0 && (duel==Duel.Brace && duelAge>=.085 || duel==Duel.Catch));

    private bool GuardCatches(FVector forward,FVector toBody)
    {
        if (!LabSentryGuarding || !FrontOfGuard(-FVector.Normalize(toBody))) return false;
        if (duel==Duel.Brace)
        {
            Tactic(Duel.Catch,lastReply==2 ? .34 : .22);
            ShowStep(Footwork.Catch,0);
        }
        // During the return the free forearm handles the interception.
        bool left=duel==Duel.Attack ? labPunchSide>0 : labStrikeSide>0;
        var wrist=labManny!.GetSocketLocation(left ? "hand_l" : "hand_r");
        var elbow=labManny.GetSocketLocation(left ? "lowerarm_l" : "lowerarm_r");
        var point=wrist+(elbow-wrist)*.14-forward*4;
        StartLabSparks(point,forward);
        if (LabBladeEquipped && labClashCue?.Value is { } ring) UGameplayStatics.SpawnSound2D(ring,.72f,1.08f);
        bodyMotion?.Impulse(.47);
        LabMessage("Guarded",.34f);
        return true;
    }

    private void GuardWasHit(bool melee,FVector incoming)
    {
        if (!AdaptiveGuard) return;
        guardPose=null;
        bool defend=melee && FrontOfGuard(incoming);
        // A delayed second hit still earns full damage. If it catches the
        // next wind-up, answer out of a shorter brace after the recoil.
        bool repeat=defend && recentHit>0;
        Tactic(defend ? Duel.Brace : Duel.Recover,repeat ? .24 : defend ? .54 : .33);
        answerOnRise=repeat;
        recentHit=defend ? 1.1 : 0;
        if (defend) labFlinch=labFlinchDuration=.145;
        pressureFinish=answering=jabProbe=false;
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
            if (coveredReply && labBeat==0 || jabProbe) return LabPunch.Plain;
            bool opening=answering && !coveredReply || CurrentBeat.Move is GuardMove.FrontKick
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
                    if (answerOnRise) Tactic(Duel.Reply);
                    else if (gap<125) Tactic(Duel.Close);
                    else Tactic(Duel.Break,.29);
                }
                break;
            case Duel.Catch:
                ShowStep(Footwork.Catch,phase);
                if (due) Tactic(Duel.Reply);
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
        if (coveredReply)
        {
            // A check jab, then a delayed return from a different line.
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
