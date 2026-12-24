using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // One actor, independent perception, health, attack, reactions and respawn per slot.
    // Animation libraries, the input stream and the camera belong to the player.
    private sealed class LabOpponent(int slot, FVector post)
    {
        internal readonly int Slot=slot;
        internal int Health;
        internal float Detection;
        internal string Alert="", TacticText="";
        internal UCapsuleComponent? Capsule;
        internal ASkeletalMeshActor? Actor;
        internal readonly FVector Post=post;
        internal USkeletalMeshComponent? Mesh;
        internal UPointLightComponent? Flash;
        internal readonly List<UStaticMeshComponent> Sparks = new();
        internal bool Down;
        internal double ReturnTime;
        internal double PunchTime, Flinch, FlinchDuration;
        internal FVector PalmTravel;
        internal FVector SparkOrigin, SparkForward, SparkRight;
        internal double SparkAge, SparkSpread;
        internal int PunchSide;
        internal bool Closing, HammerRising;
        internal double DriveContactFrame;
        internal bool BlindStart;
        internal double FaultAge, DamageAge, KneelScore, KneelGrace;
        internal bool RecoveredFromFault;
        internal SlipFinish FaultCounter;
        internal bool InFault => Health is >0 and <=LabFinishThreshold && !RecoveredFromFault;
        // The first half-second of the fault clip lowers the body. Reverse
        // that section on recovery, including the lock and targeting height.
        internal double FaultPose => Math.Clamp(Math.Min(FaultAge,FaultEnd-FaultAge),0,FaultDrop);
        internal int HealthBeforeHit;
        internal UPointLightComponent? PunchLight;
        internal UAudioComponent? ChargeSound;
        internal bool Charging, ChargePaused;
        internal WatchMode Watch;
        internal double Pause, Lost, SearchYaw, SearchAge, Blocked;
        internal bool Outbound, Jogging, HasSight;
        internal FVector LastSeen;
        internal readonly List<FVector> GuardTrail = new();
        internal readonly List<AActor> SightIgnore = new();
        internal Duel Tactic;
        internal Footwork? GuardPose;
        internal double DuelAge, DuelDuration, GuardTravel, GunTime, OpeningTime;
        internal int CircleSide, Exchange, ChainLimit;
        internal double RecentHit;
        internal int ContactRun;
        internal bool EvadeNext, HammerPlanned;
        internal FVector SlipStep;
        internal GuardContact Contact;
        internal int Chain, Beat, LastChain;
        internal bool QuickReply;
        internal double StepDistance, StepTaken;
    }

    private ASkeletalMeshActor? labSentry => opponent.Actor;
    private USkeletalMeshComponent? labManny => opponent.Mesh;
    private bool labSentryDown => opponent.Down;
    private FVector labSentryPost => opponent.Post;

    private readonly List<LabOpponent> squad=new();
    private LabOpponent opponent=new(0,default);
    private LabOpponent? focus;
    private FVector homePost;
    private int attackTurn=-1, lastAttacker=-1;
    private double nextAttackDelay;
    internal int LabGuardCount => squad.Count;
    internal bool LabInvulnerable => MotionLab && !LabDamageEnabled;
    internal int CurrentGuardHealth => opponent.Health;
    internal float CurrentDetection => opponent.Detection;
    private bool Focused => opponent==focus;
    private bool BasicGuard => LabStandardGuard || opponent.Slot!=0;

    // Only the selected target may own a grapple, held body, dodge return or camera.
    // A temporary visit runs AI, an impact or HUD projection on exactly one other actor.
    internal readonly struct GuardVisit : IDisposable
    {
        private readonly ARegionLoopDirector stage;
        private readonly LabOpponent previous;
        internal GuardVisit(ARegionLoopDirector owner,int index)
        {
            stage=owner;
            previous=stage.opponent;
            stage.opponent=stage.squad[index];
        }
        public void Dispose()
        {
            // Damage-enabled drills can replace the squad during a background attack.
            if (previous.Slot<stage.squad.Count && stage.squad[previous.Slot]==previous)
                stage.opponent=previous;
        }
    }

    private void PublishFocus()
    {
        LabSentryHealth=opponent.Health;
        LabAlert=opponent.Alert;
        LabDetection=opponent.Detection;
        LabTactic=opponent.TacticText;
    }

    private void StopSquadWarnings()
    {
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            StopHammerWarning();
        }
    }

    private void ResetLabSquad()
    {
        StopSquadWarnings();
        foreach (var member in squad)
            if (Alive(member.Actor)) member.Actor!.DestroyActor();
        slippedPartner=null;
        squad.Clear();
        ResetFormation();
        attackTurn=lastAttacker=-1;
        nextAttackDelay=0;
        arenaReserves.Clear();
        if (LabArena)
        {
            for (int i=0;i<GuardSpawnPoints.Count;i++)
                squad.Add(new(i,GuardSpawnPoints[i].ActorLocation));
        }
        else squad.Add(new(0,homePost));
        if (!LabArena && !LabSoloDrill)
        {
            // These parallel patrols stay on the open deck between the kit and the range gate.
            squad.Add(new(1,homePost+new FVector(10,380,0)));
            squad.Add(new(2,homePost+new FVector(270,-350,0)));
        }
        opponent=focus=squad[0];
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            ResetLabSentry();
        }
        PublishFocus();
    }

    private void UpdateLabGroup(double dt)
    {
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            opponent.DamageAge=Math.Min(3,opponent.DamageAge+dt);
            if (!LabArena) TickLabRespawn((float)dt);
            UpdateKneelAim(dt);
        }
    }

    private double lockMotion, quietTime, lockHeading, lockLost;
    private const double FlickThreshold=120, FlickDecay=.12, FlickRelease=.105;
    private int swipeDirection, queuedFlick, queuedWheelSteps;
    // Include both waiting positions. Initial acquisition still uses DuelRange.
    private double LockReach => LabArena ? 660 : 520;
    private FVector LockChest => labSentry!.ActorLocation+
        new FVector(0,0,146-39*RampLab(opponent.FaultPose,0,FaultDrop));

    private void ResetLockGesture()
    {
        lockMotion=quietTime=0;
        swipeDirection=queuedFlick=queuedWheelSteps=0;
    }

    // Recent horizontal movement matters. A slow drift must never build up
    // indefinitely, and a small recoil must not re-arm the same swipe.
    private void ReadLockGesture(double dt)
    {
        double dx=controller!.GetInputVectorKeyState(new FKey("MouseX")).X;
        double dy=controller.GetInputVectorKeyState(new FKey("MouseY")).X;
        lockMotion*=Math.Exp(-dt/FlickDecay);
        if (Math.Abs(dx)<=1 || Math.Abs(dx)<1.35*Math.Abs(dy))
        {
            quietTime+=dt;
            if (quietTime>=FlickRelease) { lockMotion=0; swipeDirection=0; }
            return;
        }
        quietTime=0;
        if (dx*lockMotion<0) lockMotion=0;
        if (dx*swipeDirection>0) return;
        lockMotion+=dx;
        if (Math.Abs(lockMotion)<FlickThreshold) return;
        swipeDirection=queuedFlick=Math.Sign(lockMotion);
        lockMotion=0;
    }

    private void ReadLockSwitch(double dt)
    {
        bool up=LabPress("MouseScrollUp"), down=LabPress("MouseScrollDown");
        if (!up && !down)
        {
            if (LabFlickEnabled && queuedWheelSteps==0) ReadLockGesture(dt);
            return;
        }
        // Axis preserves multiple detents in one frame. Never count the key and axis twice.
        float axis=controller!.GetInputAnalogKeyState(new FKey("MouseWheelAxis"));
        int steps=Math.Abs(axis)>=1 ? -(int)Math.Round(axis) : (down ? 1 : 0)-(up ? 1 : 0);
        lockMotion=quietTime=0;
        swipeDirection=queuedFlick=0;
        queuedWheelSteps+=steps;
    }

    // Flicks stay on screen. The wheel can cross the edge of the view.
    // On KO the view can still be inside a finisher, so use the threat score.
    private bool TransferLock(int flick=0,int wheelSteps=0)
    {
        var eye=bodyEye!.GetSocketLocation(default);
        controller!.GetViewportSize(out int width,out int height);
        bool InView(FVector chest) =>
            UGameplayStatics.ProjectWorldToScreen(controller,chest,out var screen,false) &&
            screen.X>=0 && screen.X<width && screen.Y>=0 && screen.Y<height;
        List<(double Angle,int Slot)>? ring=wheelSteps==0 ? null : new(squad.Count);
        int originSlot=opponent.Slot;
        double origin=flick==0 && ring is null ? 0 : GuardBearing(opponent);
        double best=double.PositiveInfinity;
        LabOpponent? next=null;
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            if (Focused || labSentryDown || opponent.Health<=0 || !Alive(labSentry) ||
                labSentry!.ActorHiddenInGame || !(LabGuardAggressive ||
                    opponent.Watch==WatchMode.Investigate && opponent.Lost<.26)) continue;
            double range=GuardOffset(opponent).Length();
            if (range<1 || range>LockReach) continue;
            double angle=Math.IEEERemainder(GuardBearing(opponent)-origin,360);
            if (ring is not null)
            {
                if (!ClearLabSight(eye,LockChest)) continue;
                // Clockwise from the locked guard, even during a camera turn.
                // Equal bearings use slot order in both directions.
                if (angle<0 || (angle==0 && i<originSlot)) angle+=360;
                ring.Add((angle,i));
                continue;
            }
            if (flick!=0 && (angle*flick<2 || !InView(LockChest))) continue;
            double cost=flick!=0 ? Math.Abs(angle) :
                range+1.65*Math.Abs(angle)-(opponent==leadGuard || WindingUp ? 85 : 0);
            if (cost>=best || !ClearLabSight(eye,LockChest)) continue;
            best=cost;
            next=opponent;
        }
        if (ring is not null)
        {
            int count=ring.Count+1; // The current guard occupies step zero.
            int step=(wheelSteps%count+count)%count;
            if (step==0) return true;
            ring.Sort();
            next=squad[ring[step-1].Slot];
        }
        if (next is null) return false;
        previousLock=opponent.Health>0 && !opponent.Down ? opponent : null;
        opponent=focus=next;
        BeginLockTurn(MathLibrary.FindLookAtRotation(eye,LockChest));
        lockLost=0;
        return true;
    }

    private void SelectLabTarget(bool dodging,double dt,bool attacking)
    {
        if (LabCarryBusy || LabFinishing || LabClashActive || labTakeTarget is not null ||
            RemoteActive || labDodgeReturning || perfectSlip || slipAge<SlipLength || pendingFall is not null)
        {
            if (LabTargetLocked) ResetLockGesture();
            return;
        }
        if (LabTargetLocked)
        {
            if (labSentryDown)
            {
                // Wait until the old body has received its deferred impulse.
                ResetLockGesture();
                if (!TransferLock()) SetLabLock(false);
                return;
            }
            if (dodging || LabSettingsOpen || LabControls || LabDazed || LabSwitching ||
                !LabMeleeEquipped || !Alive(labSentry) || labSentry!.ActorHiddenInGame)
            {
                ResetLockGesture();
                return;
            }
            ReadLockSwitch(dt);
            // Resolve all deferred detents once, against the live ring at contact.
            if ((queuedWheelSteps!=0 || queuedFlick!=0) && (labStrikeSide==0 ||
                !labCounterStrike && !LabAirStrike && labStrikeAge>=LabStrikeContact && contactStop<=0))
            {
                TransferLock(queuedFlick,queuedWheelSteps);
                queuedFlick=queuedWheelSteps=0;
            }
            return;
        }
        // Free aim can change during a long hold. Pick the opponent under
        // the current aim on release, then keep that choice through contact.
        bool releaseSlap=windingFist && SlapReady && !labUseHeld;
        if (squad.Count<=1 || (labStrikeSide!=0 && !releaseSlap)) return;
        attacking|=releaseSlap;
        controller!.GetPlayerViewPoint(out var eye,out var look);
        var aim=MathLibrary.GetForwardVector(look);
        LabOpponent? best=null, body=null;
        double high=double.NegativeInfinity;
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            if (!Alive(labSentry) || labSentry!.ActorHiddenInGame) continue;
            if (labSentryDown)
            {
                if (!releaseSlap && LookingAtLabBody()) body??=opponent;
                continue;
            }
            var point=LockChest;
            var ray=point-eye;
            double gap=ray.Length();
            if (gap<1 || !ClearLabSight(eye,point)) continue;
            double dot=FVector.Dot(ray,aim)/gap;
            // Aimed-at targets win across the room. A reachable one beats a distant one in melee.
            bool near=releaseSlap ? GuardOffset(opponent).Length()<=SlapReach && dot>.81 :
                attacking && !dodging ? gap<GuardAssistReach+3 && dot>.85 : gap<InterceptReach+3 && dot>.77;
            double score=dot+(LabMeleeEquipped && near ? .34 : 0)
                + (Focused ? .008 : 0) - .00012*Math.Min(1500,gap);
            if (dodging && WindingUp && dot>.76) score+=2;
            if (!attacking && !dodging && opponent.KneelScore>0) score=2+opponent.KneelScore+dot*.1;
            if (score>high) { high=score; best=opponent; }
        }
        // Do not let a prone body earlier in the list steal an aimed E.
        if (body is not null && (attacking || dodging || best is null || best.KneelScore<=0)) best=body;
        if (best is not null) opponent=focus=best;
    }

    private bool HitLabOpponent(AActor? actor,FHitResult hit,FVector forward)
    {
        if (actor is null) return false;
        for (int i=0;i<squad.Count;i++)
        {
            if (squad[i].Actor!=actor) continue;
            using var visit=new GuardVisit(this,i);
            ShootLabSentry(hit,forward);
            return true;
        }
        return false;
    }

    private void HearLabNoise(double radius)
    {
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            ListenForLabNoise(radius);
        }
    }

    private void UpdateLabPatrols(double dt)
    {
        if (LabArena) UpdateArenaEntry(dt);
        PlanFormation(dt);
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            TickLabDamage(opponent,dt);
            // Don't resume a frozen, half-finished punch as a paired animation lets go.
            if (!Focused && (kneelEntry || labTakeTarget is not null || labHammerCombo || LabClashActive) &&
                opponent.PunchSide!=0 && Alive(labSentry))
            {
                StopHammerWarning();
                opponent.PunchSide=0;
                opponent.StepDistance=opponent.StepTaken=0;
                opponent.PunchTime=-.35;
                opponent.GuardPose=null;
                Tactic(Duel.Recover,.35);
                IdleLabSentry();
            }
            if (!(Focused && ClosingForFinish) && (contactStop<=0 || HammerWinding)) TickLabPatrol(dt);
        }
        if (squad.Count<=1) return;
        // Admit one committed chain at a time, rotating only among opponents actually in range.
        if (attackTurn>=0)
        {
            var active=squad[attackTurn];
            if (active.PunchSide!=0 && Alive(active.Actor) && !active.Actor!.ActorHiddenInGame)
            {
                using var visit=new GuardVisit(this,attackTurn);
                if (!AdaptiveGuard || active==leadGuard || !Withdrawing) return;
            }
            lastAttacker=attackTurn;
            attackTurn=-1;
            blindTell=0;
            nextAttackDelay=AdaptiveGuard ? .38 : active.PunchSide!=0 ? .10 : .22;
        }
        // Reserve the first 400 ms after control returns, regardless of the
        // finisher variant. A new attempt discards this along with attackTurn.
        if (LabFinishing) nextAttackDelay=.4;
        else nextAttackDelay=Math.Max(0,nextAttackDelay-dt);
        if (nextAttackDelay>0 || LabFinishing || LabClashActive || LabSettingsOpen ||
            labDodgeReturning || perfectSlip || labCounterStrike) return;
        for (int n=1;n<=squad.Count;n++)
        {
            int slot=(lastAttacker+n)%squad.Count;
            using var visit=new GuardVisit(this,slot);
            if (AdaptiveGuard && (opponent!=leadGuard || YieldApproach())) continue;
            if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || !LabGuardAggressive || !CanCommit ||
                LabWeak || opponent.Flinch>0 || opponent.PunchTime>0 || opponent.PunchTime < -dt) continue;
            var offset=player!.ActorLocation-labSentry!.ActorLocation;
            offset.Z=0;
            if (offset.Length()<StrikeReach ? !InGuardArc(offset) : !CanStartLabStep(offset)) continue;
            if (WaitForBlindAttack(dt)) return;
            attackTurn=slot;
            return;
        }
        blindTell=0;
    }

    private LabOpponent? slippedPartner;

    private void TickLabPartners(double dt)
    {
        // The focused opponent already ran in TickLabFight, in player-contact order.
        for (int i=0;i<squad.Count;i++)
        {
            using var visit=new GuardVisit(this,i);
            if (!Focused && Alive(labSentry) && !labSentryDown && !labSentry!.ActorHiddenInGame &&
                !LabSettingsOpen && !kneelEntry && !labHammerCombo && !LabClashActive && labTakeTarget is null)
            {
                var step=HammerWinding ? dt : contactStop>0 ? 0 : strikeDelta;
                AdvanceLabStep(step);
                var offset=player!.ActorLocation-labSentry.ActorLocation;
                double height=offset.Z;
                offset.Z=0;
                var chest=labSentry.ActorLocation+new FVector(0,0,146);
                bool exposed=height is >35 and <145 && offset.Length() is >1 and <StrikeReach &&
                    LabGuardAggressive && InGuardArc(offset) && ClearLabSight(chest,player.ActorLocation);
                int attempt=AttemptId;
                TickLabSentry(step,exposed,LookingAtLabAttack(offset),offset);
                if (attempt!=AttemptId) return;
            }
            UpdateHammerWarning();
        }
        if (slippedPartner is { } attacker)
        {
            slippedPartner=null;
            if (perfectSlip && !attacker.Down && Alive(attacker.Actor))
            {
                if (LabTargetLocked) previousLock=focus;
                opponent=focus=attacker;
                ResetLockGesture();
                if (LabTargetLocked)
                    BeginLockTurn(MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),LockChest));
                if (!labHideAttackText) PromptText=PerfectPrompt;
            }
        }
        // Do this once, outside GuardVisit, so a rear attacker owns the step
        // even if a different guard was locked when Ctrl went down.
        if (perfectSlip && !labDodgeReturning && (slipExecution || bufferedCounter))
        {
            PromptText="";
            StartFinishEntry();
        }
        PublishFocus();
    }

    private bool Crowded(FVector next,FVector? from=null)
    {
        foreach (var member in squad)
        {
            if (member==opponent || member.Down || !Alive(member.Actor)) continue;
            var position=member.Actor!.ActorLocation;
            double gap=(next-position).Length();
            if (gap<93 && (from is null || gap<(from.Value-position).Length())) return true;
        }
        return false;
    }
}
