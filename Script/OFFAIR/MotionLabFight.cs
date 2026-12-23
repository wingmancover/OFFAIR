using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private bool LabUpper => labCounterStrike && labStrikeSide>0;
    private const double JabContact = .115, JabLength = .285, UpperContact = .29, UpperLength = .78;
    private const int AirDamage=36, PowerDamage=32;
    // Horizontal punch ranges in cm. Grabs and executions still require close contact.
    private const double FistReach=186, InterceptReach=202, JumpReach=185;
    private const double FistChargeTime=.42, PowerContact=.145, PowerLength=.455;
    private bool windingFist, powerFist;
    private double fistHold;
    private bool FistLoaded => fistHold>=FistChargeTime;
    // The same winding pose feeds both outcomes. Only release commits the attack.
    // Share the arm solver while timing each contact and recovery separately.
    // Retain the five-hundredths charging pose shared by light/heavy input.
    private double FistPoseTime
    {
        get
        {
            if (powerFist) return labStrikeAge<PowerContact
                ? .05+(JabContact-.05)*labStrikeAge/PowerContact
                : JabContact+(JabLength-JabContact)*(labStrikeAge-PowerContact)/(PowerLength-PowerContact);
            if (!FormStrike || labStrikeAge<=.05) return labStrikeAge;
            return labStrikeAge<LabStrikeContact
                ? .05+(JabContact-.05)*(labStrikeAge-.05)/(LabStrikeContact-.05)
                : JabContact+(JabLength-JabContact)*(labStrikeAge-LabStrikeContact)/(LabStrikeLength-LabStrikeContact);
        }
    }
    private double FistCoil => RampLab(fistHold,.085,FistChargeTime)*
        (windingFist ? 1 : 1-RampLab(FistPoseTime,.05,JabContact));

    private void ClearFistWind()
    {
        windingFist=powerFist=false;
        fistHold=0;
    }

    private const double AirRecovery=.29;
    private bool labAirSpent;
    private double labAirContact;
    private bool LabAirStrike => labAirContact>0 && labStrikeSide>0 && !labCounterStrike;
    private double labJabFlow;
    private bool labCounterStrike, labRebounded, labWaitForAimUp;
    private double LabStrikeContact => LabAirStrike ? labAirContact : LabUpper ? UpperContact : powerFist ? PowerContact
        : !FormStrike ? JabContact : fistBeat switch { 1=>.145, 2=>.175, 3=>.260, _=>.100 };
    private double LabStrikeLength => LabAirStrike ? labAirContact+AirRecovery : LabUpper ? UpperLength : powerFist ? PowerLength
        : !FormStrike ? JabLength : fistBeat switch { 1=>.278, 2=>.312, 3=>.465, _=>.245 };

    // UE can report both mouse buttons up for a single sample as one is released.
    // Require two up samples before the other held button can produce another edge.
    private struct FightButton
    {
        private int remaining;
        private bool consumed;
        public bool Held => remaining>0 && !consumed;
        public void ConsumeHold() => consumed = remaining>0;

        public bool Sample(bool down,bool pressed,bool rapid=false)
        {
            bool fresh = remaining==0 && pressed;
            if (down || fresh) remaining = rapid ? 1 : 2;
            else if (remaining>0 && --remaining==0) consumed = false;
            return fresh;
        }
    }
    private FightButton labDodgeButton, labJabButton, labAimButton;
    private bool labGuardHeld;
    private double labGuard, labReadyTime;
    internal bool LabTargetLocked { get; private set; }
    internal FVector LabLockPoint => labManny!.GetSocketLocation("spine_04");
    private int labStrikeSide;
    private double labStrikeAge, labUpperLane;
    private string? LabFightStance => LabDazed ? "STAGGER" : labHammerCombo ? "THROW"
        : LabClashActive ? ClashStance : labStrikeSide!=0
        ? windingFist && fistHold>.1 ? FistLoaded ? "CHARGED" : "CHARGING" : powerFist ? "HEAVY"
        : LabAirStrike ? "JUMP STRIKE" : labCounterStrike ? "COUNTER" : fistBeat switch
            { 1=>"L HOOK", 2=>"R UPPERCUT", 3=>"L PALM", _=>"R JAB" }
        : slowLeft>0 ? "PERFECT" : labDodgeReturning ? "STEP IN" : slipAge<SlipLength ? "DODGE" : labGuard>.5 ? "READY" : null;

    public override void EndPlay(EEndPlayReason endPlayReason)
    {
        if (MotionLab)
        {
            StopSquadWarnings();
            ClearLabInjury();
            SetLabGuardStun(0);
            ClearLabCarry();
            ResetLabPuck();
            ReleaseLabWorldBody();
            CloseLabSettings(false);
            RestoreLabLook();
            if (labTakeTarget is not null) EndLabTakedown(resetting:true);
            ClearLabFight();
        }
        base.EndPlay(endPlayReason);
    }

    private void ClearLabFight(bool keepHurt = false,bool keepLock = false)
    {
        EndHammerCounter(interrupted:true);
        CancelLabClash();
        ClearLabSlip();
        if (!keepHurt || labImpact is not (LabImpact.Hurt or LabImpact.Break)) ClearLabImpact();
        if (!keepLock) SetLabLock(false);
        labGuard=labReadyTime=labJabFlow=labStrikeAge=labAirContact=0;
        labStrikeSide=0;
        labCounterStrike=labRebounded=false;
        ResetFistString();
    }

    // A stepping heavy can start outside the range of melee aim assist.
    private bool LookingAtLabAttack(FVector toBody) =>
        FVector.Dot(MathLibrary.GetForwardVector(controller!.ControlRotation),-toBody)>toBody.Length()*.78;

    // Unreal stacks IgnoreLookInput. Own exactly one layer, even when menus
    // or takedowns also suppress look input. Never suppress character movement.
    private void SetLabLock(bool locked)
    {
        if (locked==LabTargetLocked) return;
        if (Alive(controller)) controller!.IgnoreLookInput=locked;
        LabTargetLocked=locked;
        ResetLockGesture();
        lockTurnLeft=lockLost=lockHandLag=0;
        previousLock=null;
        if (locked) lockHeading=controller!.ControlRotation.Yaw;
    }

    private bool labLockHeld;
    private double lockTurnLeft, lockTurnDuration, lockHandLag;
    private LabOpponent? previousLock;
    internal float LockPointBlend => lockTurnLeft<=0 ? 1 :
        (float)RampLab(1-lockTurnLeft/lockTurnDuration,0,.68);
    internal FVector? PreviousLockPoint => previousLock is { Down:false, Health:>0 } old &&
        old.Mesh is not null && SystemLibrary.IsValid(old.Mesh) && Alive(old.Actor) && !old.Actor!.ActorHiddenInGame
            ? old.Mesh!.GetSocketLocation("spine_04") : null;

    private void BeginLockTurn(FRotator aim)
    {
        var view=controller!.ControlRotation;
        double yaw=Math.IEEERemainder(aim.Yaw-view.Yaw,360);
        double pitch=Math.IEEERemainder(aim.Pitch-view.Pitch,360);
        double arc=Math.Sqrt(yaw*yaw+pitch*pitch);
        // Interpolate through the timing marks to avoid jumps on either side of a threshold.
        lockTurnLeft=lockTurnDuration=arc switch
        {
            <=15 => .12,
            <=45 => .12+.06*(arc-15)/30,
            <=90 => .18+.07*(arc-45)/45,
            <=120 => .25+.07*(arc-90)/30,
            _ => Math.Min(.40,.32+.08*(arc-120)/60)
        };
    }

    // Consume the remaining smoothstep arc from the current view to the live
    // chest. Reversals start where the previous turn actually got to.
    private FRotator FollowLockTurn(double dt,FRotator aim)
    {
        if (lockTurnLeft<=0) return aim;
        double remaining=SmoothLab(lockTurnLeft/lockTurnDuration);
        lockTurnLeft=Math.Max(0,lockTurnLeft-dt);
        if (lockTurnLeft<=0) previousLock=null;
        double weight=1-SmoothLab(lockTurnLeft/lockTurnDuration)/remaining;
        var view=controller!.ControlRotation;
        double yaw=Math.IEEERemainder(aim.Yaw-view.Yaw,360)*weight;
        // Only turn velocity contributes. Do not displace the shot or the hit volume.
        double lag=Math.Clamp(-yaw*.005/Math.Max(.001,dt),-1.65,1.65);
        lockHandLag+=lag*(1-Math.Exp(-dt/.042));
        return new FRotator(
            view.Pitch+Math.IEEERemainder(aim.Pitch-view.Pitch,360)*weight,
            view.Yaw+yaw,0);
    }

    private void TickLabLock(double dt,bool toggle,bool melee,bool present,double distance,FVector chest)
    {
        if (LabTargetLocked && toggle) { SetLabLock(false); return; }
        if (!LabTargetLocked && !toggle) return;
        // SelectLabTarget transfers the lock after the lethal reaction.
        if (LabTargetLocked && labSentryDown) return;
        // Guard break temporarily blocks actions, but the target is still valid.
        bool stunnedInLock=LabTargetLocked && LabDazed && LabMeleeEquipped && !RemoteActive;
        if ((!melee && !stunnedInLock) || !present || labSentryDown ||
            (!LabTargetLocked && !LabGuardAggressive) || distance<1 ||
            (!LabTargetLocked && distance>DuelRange))
        {
            SetLabLock(false);
            return;
        }
        var eye=bodyEye!.GetSocketLocation(default);
        if (distance>LockReach || !ClearLabSight(eye,chest))
        {
            // Let a crossing teammate pass without dropping a valid lock.
            lockLost+=dt;
            if (lockLost>=.22) SetLabLock(false);
            return;
        }
        lockLost=0;
        // Centre on a stable torso height. Only the marker follows individual
        // bone movement, keeping a winding punch from jerking the camera.
        var aim=MathLibrary.FindLookAtRotation(eye,chest);
        if (!LabTargetLocked)
        {
            var view=controller!.ControlRotation;
            if (Math.Abs(Math.IEEERemainder(aim.Yaw-view.Yaw,360))>60 ||
                Math.Abs(Math.IEEERemainder(aim.Pitch-view.Pitch,360))>52) return;
            SetLabLock(true);
        }
        controller!.ControlRotation=FollowLockTurn(dt,aim);
    }

    private void TickLabFight(double delta,bool slipPressed,bool usePressed,bool finishPressed,bool selecting)
    {
        lockHandLag*=Math.Exp(-delta/.042);
        // Consume a held lock button only once, including while an execution owns the view.
        bool toggleLock=FreshPress("MiddleMouseButton",ref labLockHeld);
        // One up frame suffices during a flurry. Keep the two-frame filter
        // for a held button carried across reset, menus and equipment changes.
        usePressed=labJabButton.Sample(labUseHeld,usePressed,rapid:labStrikeSide!=0 || usePressed);
        bool melee=!LabDazed && LabMeleeEquipped && !LabSwitching && !LabControls && !selecting
            && (labAction<=0 || labInspect>0) && !RemoteActive && !labClimbing
            && !LabSliding && labTakeTarget is null && bodyEye is not null;
        if (ExecutingSentry) return;
        if (!melee && !LabDazed) ClearLabFight(keepHurt: !RemoteActive && !selecting && !LabSwitching
            && labTakeTarget is null && !labClimbing && !LabSliding);
        if (LabSettingsOpen) return;
        TickLabSlip(delta);
        bool airborne=player!.CharacterMovement.IsFalling();
        if (!airborne) labAirSpent=false;
        if (labImpact!=LabImpact.None)
        {
            labImpactAge+=delta;
            if (labImpactAge>=labImpactLength) ClearLabImpact();
        }
        bool present=Alive(labSentry) && !labSentry!.ActorHiddenInGame && !labSentryDown;
        // The throw still owns the camera during the follow-through after its lethal hit.
        if (labHammerCombo && Alive(labSentry) && !labSentry!.ActorHiddenInGame)
        {
            AdvanceHammerCounter(strikeDelta);
            return;
        }
        if (clashFinish && present)
        {
            AdvanceClashFinish(strikeDelta);
            return;
        }
        if (!present && (labHammerCombo || LabClashActive || counterLeft>0 || labDodgeReturning)) ClearLabFight();
        bool reachable=false, front=false, inPunchRange=false;
        FVector chest=default,toBody=default;
        double distance=0;
        if (present && !RemoteActive && labTakeTarget is null && !labClimbing && !LabSliding)
        {
            AdvanceLabStep(delta);
            var guard=labSentry!;
            // Follow the sustained drop into a fault without chasing the initial recoil.
            chest=LockChest;
            toBody=player!.ActorLocation-guard.ActorLocation;
            double height=toBody.Z;
            toBody.Z=0;
            distance=toBody.Length();
            bool clear=distance is >1 and <InterceptReach && height is >35 and <145 &&
                ClearLabSight(chest,player.ActorLocation);
            reachable=clear && distance<=FinishReach;
            front=clear && InGuardArc(toBody);
            // A descending fist reaches below the normal height band. This must
            // not extend the sentry's reach or the player's execution range.
            inPunchRange=LabAirStrike
                ? distance is >1 and <JumpReach && height is >35 and <205 && ClearLabSight(chest,player.ActorLocation)
                : clear && (distance<FistReach || UnlitWindup);
        }
        bool exposed=LabGuardAggressive && front && distance<StrikeReach;
        if (!ClosingForFinish) TickLabLock(delta,toggleLock,melee,present,distance,chest);
        bool boxing=melee && present && LabGuardAggressive && distance>1 && distance<=235
            && LookingAtLabAttack(toBody) && !LabSprintHeld;
        bool facing=melee && front && LookingAtLabAttack(toBody);
        // SelectLabTarget pins the actual attacker throughout counterLeft. Looking
        // elsewhere after contact must neither cancel nor redirect a perfect E.
        bool counterTarget=melee && present && distance>1 && (perfectSlip ||
            distance<StrikeReach+DodgeRange+10 &&
            FVector.Dot(MathLibrary.GetForwardVector(controller!.ControlRotation),-toBody)>distance*.43) &&
            ClearLabSight(bodyEye!.GetSocketLocation(default),chest);
        if ((counterLeft>0 || ClosingForFinish) && !counterTarget) ClearLabSlip();
        if (LabClashActive)
        {
            AdvanceLabClash(strikeDelta,facing);
            return;
        }
        if (perfectSlip)
        {
            if (!ClosingForFinish && finishPressed && !airborne && !labCasting) StartFinishEntry();
            if (ClosingForFinish)
            {
                FaceFinishTarget();
                if (labDodgeMoving) return;
                if (!reachable || airborne) ClearLabSlip();
                else if (slipFinish==SlipFinish.Clash) BeginClashFinish();
                else
                {
                    var gap=GuardOffset(opponent);
                    BeginFrontFinish(throwFirst:throwDue && InGuardArc(-gap));
                }
                return;
            }
        }
        else if (labDodgeReturning || melee && usePressed && counterLeft>0)
        {
            if (!counterTarget) ClearLabSlip();
            else if (!labDodgeReturning || !labDodgeMoving)
            {
                // Only an ordinary dodge counter uses the swept return.
                if (reachable && CanReachLabGuard(chest))
                {
                    BeginLabStrike(true);
                    return;
                }
                if (labDodgeReturning || forwardSlip && distance<=FinishReach) ClearLabSlip();
                else StartDodgeReturn();
            }
        }
        else if (melee && slipPressed && !labCounterStrike && dodgeCooldown<=0 && slipAge>=SlipLength
            && !player!.CharacterMovement.IsFalling() && !labCasting)
            BeginLabSlip();
        else if (labStrikeSide!=0)
        {
            // Keep at most one follow-up, even if the next tap precedes contact.
            if (usePressed && melee && !labCounterStrike && !LabAirStrike && !powerFist)
                followUp=true;
            if (!windingFist || !WindLabFist(strikeDelta,airborne,toBody))
                AdvanceLabStrike(strikeDelta,inPunchRange,toBody);
            if (labStrikeSide==0 && followUp)
            {
                followUp=false;
                if (melee && !airborne && !labSentryDown) BeginLabStrike(false);
            }
        }
        else if (melee && usePressed && slipAge>=.26 && (!airborne || !labAirSpent))
            BeginLabStrike(false,airborne);

        bool striking=labStrikeSide!=0 || labDodgeReturning;
        labReadyTime=!melee ? 0 : striking ? .22 : Math.Max(0,labReadyTime-delta);
        labGuard=Math.Clamp(labGuard+(boxing || striking || labReadyTime>0
            ? striking ? 19 : 11 : -8)*delta,0,1);
        if (LabDazed && LabMeleeEquipped) labGuard=Math.Max(labGuard,RampLab(labGuardStun,0,.21));
        if (striking && !LabScanning) PromptText="";
        if (!present || labSentryDown || labHammerCombo) return;
        int attempt=AttemptId;
        double opponentStep=HammerWinding ? delta : contactStop>0 ? 0 : strikeDelta;
        TickLabSentry(opponentStep,exposed,facing && !striking,toBody);
        if (attempt!=AttemptId || labDodgeReturning || (LabScanning && !perfectSlip) || LabDazed || labCasting || labHideAttackText) return;
        if (counterLeft>0) PromptText=perfectSlip ? "[E]  Finish" : "[LMB]  Counter";
        else if (LabGuardFinishable && CanReachLabGuard()) PromptText="[E]  Finish";
        else if (facing && LabSentryGuarding && CanReachLabGuard()) PromptText="[E]  Break guard     [Hold LMB]  Heavy";
        else if (boxing && HammerWinding && InGuardArc(toBody) && PromptText.Length==0) PromptText="[CTRL]  Dodge";
        else if (windingFist && FistLoaded) PromptText="[Release LMB]  Heavy strike";
        else if (melee && airborne && !labAirSpent && !striking && PromptText.Length==0)
            PromptText="[LMB]  Jump strike";
        else if (boxing && !airborne && !striking && PromptText.Length==0) PromptText="[LMB]  Strike    [Hold LMB]  Heavy    [CTRL]  Dodge";
    }

    private void BeginFrontFinish(bool throwFirst)
    {
        ResetFistString();
        if (throwFirst && LabMeleeEquipped && StartHammerCounter())
        {
            ClearLabSlip();
            labStrikeAge=0;
            labGuard=1;
            labStrikeSide=1;
            labCounterStrike=true;
            return;
        }
        BeginLabFinish(false);
    }

    private void BeginLabStrike(bool counter,bool airborne=false)
    {
        labAirContact=0;
        ClearFistWind();
        if (counter || airborne || LabLeftOccupied) ResetFistString();
        windingFist=!counter && !airborne && labJabButton.Held;
        fistBeat=stringLeft>0 ? nextBeat : 0;
        hitBeat=stringLeft>0 ? nextHitBeat : 0;
        nextBeat=nextHitBeat=0;
        stringLeft=0;
        connected=labRebounded=false;
        labCounterStrike=counter;
        if (!labCounterStrike && !windingFist) HearLabNoise(200);
        labJabFlow=labCounterStrike ? 0 : SmoothLab(Math.Clamp(labReadyTime/.22,0,1));
        labStrikeAge=0;
        if (labCounterStrike)
        {
            ClearLabSlip();
            labStrikeSide=1;
            if (slipMotion==SlipMotion.Side && !LabLeftOccupied)
                labStrikeSide=-1;
            if (LabUpper)
            {
                var view=controller!.ControlRotation;
                var jaw=labManny!.GetSocketLocation("head")-bodyEye!.GetSocketLocation(default);
                double depth=Math.Max(28,FVector.Dot(jaw,MathLibrary.GetForwardVector(view)));
                labUpperLane=Math.Clamp(4+FVector.Dot(jaw,MathLibrary.GetRightVector(view))*22/depth,1.2,7);
            }
        }
        else if (airborne)
        {
            labAirSpent=true;
            labStrikeSide=1;
            labAirContact=.14+.22*RampLab(player!.CharacterMovement.Velocity.Z,-290,310);
        }
        else labStrikeSide=fistBeat%2==0 ? 1 : -1;
        if (!airborne && !windingFist && !PalmStrike) PlayLabSwing();
    }

    private void PlayLabSwing()
    {
        if (labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,powerFist || labCounterStrike || PalmStrike ? .73f : .52f,
                powerFist || labCounterStrike ? .79f : PalmStrike ? .74f : RisingFist ? 1.08f : .93f+labStrikeSide*.035f);
    }

    private bool WindLabFist(double dt,bool airborne,FVector toBody)
    {
        if (airborne)
        {
            ResetFistString();
            labStrikeSide=0;
            return true;
        }
        if (labJabButton.Held)
        {
            bool wasLoaded=FistLoaded;
            fistHold=Math.Min(FistChargeTime,fistHold+dt);
            labStrikeAge=Math.Min(.05,fistHold);
            if (!wasLoaded && FistLoaded)
            {
                bodyMotion?.Impulse(.24);
                PlayShell(LabShell.Block,.22f,.76f);
            }
            return true;
        }

        windingFist=false;
        powerFist=FistLoaded;
        // Credit a quick tap's anticipation, but never step past contact on release.
        labStrikeAge=powerFist ? 0 : fistHold>.10 ? .05 : Math.Min(.08,fistHold);
        HearLabNoise(200);
        if (!PalmStrike) PlayLabSwing();
        // At low frame rates this tick can also land the punch. Give the guard
        // its one visible follow-up decision before resolving that contact.
        if (opponent.HasSight && toBody.Length()>1 && !powerFist)
        {
            var axis=FVector.Normalize(toBody);
            TryGuardSlip(axis,FVector.Cross(new FVector(0,0,1),axis),toBody.Length());
        }
        return false;
    }

    private void AdvanceLabStrike(double delta,bool reachable,FVector toBody)
    {
        double previous=labStrikeAge;
        labStrikeAge+=delta;
        // The long palm plants first. Delay the whoosh until the actual drive.
        if (PalmStrike && previous<.154 && labStrikeAge>=.154) PlayLabSwing();
        if (LabAirStrike && previous<labAirContact*.56 && labStrikeAge>=labAirContact*.56
            && labJabAir?.Value is { } sweep)
            UGameplayStatics.SpawnSound2D(sweep,.74f,.82f);
        if (previous<LabStrikeContact && labStrikeAge>=LabStrikeContact)
        {
            var view=controller!.ControlRotation;
            var forward=MathLibrary.GetForwardVector(view);
            var across=MathLibrary.GetRightVector(view)*(-labStrikeSide);
            // Alternate the arms even on a miss. Only a clean hit advances damage.
            if (!labCounterStrike && !LabAirStrike && !powerFist && !LabLeftOccupied)
            {
                nextBeat=(fistBeat+1)%4;
                stringLeft=.56;
            }
            if (!reachable || !CanLandLabMelee(forward) || opponent.Tactic==Duel.Slip && InGuardArc(toBody))
                NoteMissedSwing();
            else if (!labCounterStrike && !powerFist && GuardCatches(forward,toBody))
            {
                labRebounded=true;
                FistContact(forward,blocked:true);
                StartLabImpact(LabImpact.Rebound,labStrikeSide);
            }
            else
            {
                FistContact(forward,blocked:false);
                HitLabSentry(forward,across,melee:true,brokeGuard:powerFist && LabSentryGuarding && InGuardArc(toBody));
                StartLabImpact(LabAirStrike ? LabImpact.Slam : labCounterStrike ? LabImpact.Upper :
                    powerFist ? LabImpact.Drive : PalmStrike ? LabImpact.Palm : RisingFist ? LabImpact.Rise :
                    BodyHook ? LabImpact.Hook : LabImpact.Jab,labStrikeSide);
                bodyMotion?.Impulse(LabAirStrike ? .95 : labCounterStrike || powerFist ? 1.15 :
                    PalmStrike ? 1.24 : RisingFist ? 1 : BodyHook ? .8 : .54);
                LabPulse=labCounterStrike || LabAirStrike || powerFist ? .18f : .095f;
            }
        }
        if (labStrikeAge<LabStrikeLength) return;
        ClearFistWind();
        labAirContact=0;
        labStrikeSide=0;
        labCounterStrike=false;
    }

    private bool CanLandLabMelee(FVector forward)
    {
        var eye = bodyEye!.GetSocketLocation(default);
        var point = labSentry!.ActorLocation+new FVector(0,0,Math.Clamp(eye.Z+forward.Z*95,92,155));
        // Sweep down from shoulder height without pitching the player's actual aim.
        var aim=LabAirStrike ? FVector.Normalize(forward-new FVector(0,0,.34)) : forward;
        if (FVector.Dot(FVector.Normalize(point-eye),aim)<.88) return false;
        return !SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true) || hit.Actor==labSentry;
    }

    private void ApplyLabFightView(ref FVector offset)
    {
        var view = controller!.ControlRotation;
        var forward = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        bodyEye!.FieldOfView -= (float)(2*SmoothLab(labGuard));
        if (labHammerCombo) { HammerView(ref offset); return; }
        if (LabClashActive)
        {
            ApplyLabClashView(ref offset,forward,right);
            return;
        }
        if (labStrikeSide==0) return;
        double t = labStrikeAge;
        if (LabAirStrike)
        {
            AirStrikeView(ref offset,forward,right);
            return;
        }
        if (!LabUpper)
        {
            double shoulder = JabReach(FistPoseTime);
            offset+=(-forward*2.6+right*(labStrikeSide*1.8)-new FVector(0,0,1.4))*FistCoil;
            if (powerFist) offset+=forward*(3.4*shoulder);
            bodyEye.FieldOfView-=(float)(3.2*FistCoil);
            double load=JabLoad;
            offset+=(-forward*1.6+right*(1.3*labStrikeSide))*load;
            if (FormStrike)
            {
                // Shoulder and hips arrive before the fist. A blocked blow stops short.
                double press=FormDrive*(labRebounded ? 1-.6*RampLab(FistPoseTime,JabContact,.16) : 1);
                double reach=fistBeat switch { 1=>9, 2=>12, 3=>17, _=>6 };
                double coil=FormGather;
                offset+=forward*(reach*press-3.2*coil)
                    -right*(labStrikeSide*(10*FormTwist*press-2.2*coil));
                offset.Z+=FormLift*press-FormDip*coil+3.5*RiseFollow;
                bodyEye.FieldOfView-=(float)((PalmStrike ? 2.6 : 1.25)*coil);
            }
            else offset+=(forward*(5.6+1.2*labJabFlow)-right*(labStrikeSide*(2+.6*labJabFlow))
                +new FVector(0,0,BodyHook ? -2.6 : fistBeat==3 ? 1.8 : 0))*shoulder;
            return;
        }

        double dip = RampLab(t,0,.115)-RampLab(t,.135,UpperContact);
        double drive = RampLab(t,.135,UpperContact)-RampLab(t,.33,.58);
        double lift = RampLab(t,UpperContact,.42)-RampLab(t,.48,.64);
        offset += forward*(7*drive-2*dip)+right*(labStrikeSide*(2.5*dip-1.8*drive));
        offset.Z += -9*dip+2*drive+4*lift;
        bodyEye.FieldOfView += (float)(-12*(1-RampLab(t,.08,UpperContact))+3*lift);
    }

    // Keep the fist, shoulder, shadow and camera on the same clock, even on a late jump attack.
    private double AirLoad => RampLab(labStrikeAge,0,labAirContact*.56);
    private double AirDrive => RampLab(labStrikeAge,labAirContact*.56,labAirContact);
    private double AirReset => RampLab(labStrikeAge,labAirContact+.15,labAirContact+AirRecovery);

    private void PoseAirStrike(int side,ref FVector wrist,ref double brace)
    {
        double load=AirLoad, drive=AirDrive, recover=AirReset;
        if (side<0)
        {
            wrist+=new FVector(2,4,1)*(load-drive)+new FVector(-1,0,2.4)*(drive-recover);
            return;
        }

        var raised=new FVector(25,16,3.5);
        var contact=PredictedTouch(new FVector(30,3,-5));
        if (!labRebounded) contact.X+=3;
        var finish=labRebounded ? new FVector(24,12,-6) : new FVector(26,-10,-15);
        double follow=RampLab(labStrikeAge,labAirContact,labAirContact+.15);
        var arc=raised+(contact-raised)*drive+(finish-contact)*follow;
        arc.Z+=10*drive*(1-drive);
        wrist+=(arc-wrist)*(load-recover);
        brace+=.65*(load-recover)+1.44*(drive-recover);
    }

    private void AirStrikeView(ref FVector offset,FVector forward,FVector right)
    {
        double coil=AirLoad-AirDrive, press=AirDrive-AirReset;
        offset+=forward*(4.2*press-1.6*coil)+right*(1.75*coil-2.1*press)
            +new FVector(0,0,1.2*coil-3.5*press);
        bodyEye!.FieldOfView+=(float)(2*press-1.4*coil);
    }

    private double JabLoad => (RampLab(FistPoseTime,0,.045)-RampLab(FistPoseTime,.045,.095))*(1-FistCoil);
    private double JabReach(double t) => RampLab(t,.042,JabContact)
        -RampLab(t,labRebounded ? JabContact : .144,.267);
    private static double JabLine(double t) => RampLab(t,0,.066)-RampLab(t,.185,JabLength);

    // The view mesh is solved afresh each tick. Close the boxing grip in the plane of
    // the knuckles and keep the thumb against the outside of the curled fingers.
    private void FinishLabBoxingPose()
    {
        if ((!StandingChain && !PairedFinish && labGuard<=0) || !posingArms || movingArms is null) return;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        var arms = movingArms;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        double close = StandingChain || PairedFinish ? 1 : SmoothLab(labGuard)*(1-DodgeSwing);
        void Turn(FName bone,FVector axis,double angle)
        {
            var q = new FQuat(arms.GetBoneRotationByName(bone,space));
            var turn = FQuat.CreateFromAxisAngle(axis,angle*close);
            arms.SetBoneRotationByName(bone,new FRotator(turn*q),space);
        }
        void Fist(int side,FName hand,FName thumb)
        {
            if (PairedFinish && OpenFinishHand(side)>.1) return;
            double ready=ReadyPalm(side);
            if (ready>.1)
            {
                // Float the lead palm slightly up. The rear hand cuts across the
                // chest towards the inside of the lead arm, below the sightline.
                var axis=side<0 ? new FVector(1,.13,.62) : new FVector(.49,-.91,.94);
                var thumbEdge=side<0 ? new FVector(0,-.55,1) : new FVector(-.28,0,1);
                OrientLabPalm(arms,side,hand,axis,thumbEdge,ready*close);
                var direction=FVector.Normalize(Joint(side<0 ? "middle_01_l" : "middle_01_r")-Joint(hand));
                var radial=FVector.Normalize(Joint(side<0 ? "index_01_l" : "index_01_r")
                    -Joint(side<0 ? "pinky_01_l" : "pinky_01_r"));
                ShapeOpenHand(arms,side,direction,radial,ready*close,true);
            }
            if (FormOpen(side)>.1 || ready>.1)
            {
                var size=arms.GetBoneScaleByName(hand,space);
                arms.SetBoneScaleByName(hand,size*(1-(.14+.055*ready)*close),space);
                return;
            }
            var digits = side<0 ? leftDigits : rightDigits;
            var palm = FVector.Normalize(Joint(digits[1].Base)-Joint(hand));
            var edge = Joint(digits[0].Base)-Joint(digits[3].Base);
            var hinge = FVector.Normalize(palm*FVector.Dot(palm,edge)-edge)*side;
            // Close the gaps between the curled fingers without pronating the wrist.
            double squeeze = PairedFinish ? .82 : ChainFists ? .74
                : LabAirStrike ? (side>0 ? .85 : .35)
                : HammerHands || LabClashActive ? 0
                : labStrikeSide==side && !LabUpper ? JabLine(FistPoseTime) : 0;
            for (int i=0;i<digits.Count;i++)
            {
                Turn(digits[i].Base,hinge,.215+.07*squeeze);
                if (squeeze>0) Turn(digits[i].Base,palm,side*(1.5-i)*.085*squeeze);
            }
            Turn(thumb,hinge,ChainFists || PairedFinish ? -.24 : -.145);
            if (squeeze>0) Turn(thumb,palm,side*.155*squeeze);
            if (side>0 && RisingFist && squeeze>0)
            {
                // The uppercut exposes the palm. Lay the thumb across the
                // curled index and middle fingers instead of leaving a gap.
                Turn(thumb,palm,.42*squeeze);
                Turn(thumb,hinge,.15*squeeze);
                var inside=FVector.Normalize(FVector.Cross(palm,edge));
                var pivot=Joint("thumb_02_r");
                var from=FVector.Normalize(Joint("thumb_03_r")-pivot);
                var to=FVector.Normalize(Joint("middle_02_r")+inside*1.1-pivot);
                var turn=new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
                if (turn.Length()>.0001)
                {
                    var bend=FQuat.Slerp(FQuat.Identity,FQuat.Normalize(turn),squeeze*close);
                    var basis=new FQuat(arms.GetBoneRotationByName("thumb_02_r",space));
                    arms.SetBoneRotationByName("thumb_02_r",new FRotator(bend*basis),space);
                }
            }
            // The owner-only mesh gets a fresh pose each frame. Preserve its wrist pivot.
            var scale = arms.GetBoneScaleByName(hand,space);
            double extension=labStrikeSide==side && !labCounterStrike
                ? (LabAirStrike ? AirDrive-AirReset : JabLine(FistPoseTime)) : 0;
            arms.SetBoneScaleByName(hand,scale*(1-(ChainFists || PairedFinish ? .17 : .10+.08*extension)*close),space);
        }
        if (HammerHands)
        {
            if (HammerGrab(-1)<.05) Fist(-1,"hand_l","thumb_01_l");
            if (HammerGrab(1)<.05) Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (LabClashActive)
        {
            if (ClashTime<=0 || ClashTime>.84) Fist(-1,"hand_l","thumb_01_l");
            Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (PairedFinish || StandingChain || !LabLeftOccupied || LabNeedsBothHands) Fist(-1,"hand_l","thumb_01_l");
        Fist(1,"hand_r","thumb_01_r");
        if (labStrikeSide==0 || LabAirStrike) return;

        if (FormStrike && FistCoil<1)
            AlignFormHands(arms,close);
        // Translate the solved chain along the jab. The wrist stays neutral.
        var look = controller!.ControlRotation;
        double t = FistPoseTime;
        var forward = MathLibrary.GetForwardVector(look);
        var right = MathLibrary.GetRightVector(look);
        var up = FVector.Cross(forward,right);
        bool left = labStrikeSide<0;
        FName hand = left ? "hand_l" : "hand_r";
        FVector shift;
        if (LabUpper)
        {
            double rise = RampLab(t,.145,.39)-RampLab(t,.49,UpperLength);
            shift = (forward*(8+4.6*RampLab(t,UpperContact,.43))+up)*rise;
            Turn(hand,right,-.14*rise);
            var axis = FVector.Normalize(Joint(left ? "middle_01_l" : "middle_01_r")-Joint(hand));
            double roll = RampLab(t,.03,.225)-RampLab(t,.49,.70);
            Turn(hand,axis,-labStrikeSide*.63*roll);
        }
        else
        {
            var path=FistPath(t);
            var wrist=bodyEye!.GetSocketLocation(default)+forward*path.X
                +right*(labStrikeSide*path.Y)+up*path.Z;
            shift = (wrist-Joint(hand))*JabLine(t);
        }
        FName shoulder = labStrikeSide>0 ? "upperarm_r" : "upperarm_l";
        arms.SetBoneLocationByName(shoulder,Joint(shoulder)+shift,space);
    }

    // Lead with a light left asking hand. The shorter right guard protects
    // the centre. Release both into the existing strike, dodge or prop grip.
    private double ReadyPalm(int side)
    {
        if (labGuard<=0 || !LabMeleeEquipped || LabLeftOccupied || LabDazed || LabFinishing
            || LabCarryBusy || labClimbing || labDodgeReturning || RemoteActive || LabSliding
            || LabAirStrike || labCounterStrike || LabSwitching) return 0;
        // Leave the fists chambered between beats. Only return to the open
        // guard once the player pauses or the palm finishes the exchange.
        double pose=nextBeat!=0 && stringLeft>0 ? 1-RampLab(labReadyTime,.025,.21) : 1;
        if (labStrikeSide!=0)
        {
            if (!FormStrike || powerFist) return 0;
            pose=(fistBeat==0 ? 1 : 1-labJabFlow)*(1-RampLab(FistPoseTime,0,.056))
                +(PalmStrike ? RampLab(FistPoseTime,.19,JabLength) : 0);
            pose*=1-FistCoil;
        }
        return pose*(1-DodgeSwing)*RampLab(labGuard,side<0 ? .20 : 0,side<0 ? 1 : .74);
    }

    private LabHand PoseLabFight(LabHand pose,int side)
    {
        double amount = SmoothLab(labGuard);
        double breath = .22*Math.Sin(labTime*3+side*.35);
        var chin = new FVector(20+(side<0 ? 1.5 : 0),14.2,-11.8+breath);
        var wrist = chin;
        double brace = -1.38;
        if (LabAirStrike)
            PoseAirStrike(side,ref wrist,ref brace);
        else if (labStrikeSide==side)
        {
            double t = FistPoseTime;
            if (LabUpper)
            {
                // Drop below the frame. The palm faces the player as the elbow follows the fist.
                double load = RampLab(t,0,.11);
                double lift = RampLab(t,.115,.454);
                double recover = RampLab(t,.49,UpperLength);
                var low = new FVector(23,11,-26);
                var highPoint = new FVector(14,labUpperLane+1,10.3);
                var path = low+(highPoint-low)*lift;
                path.Y = labUpperLane+(11-labUpperLane)*(1-RampLab(t,.108,UpperContact)) + lift;
                wrist += (path-wrist)*(load-recover);
                brace += (.18-.72*lift)*(load-recover);
            }
            else
            {
                // Change the elbow plane before extension, keeping the wrist stacked.
                double ready = RampLab(t,0,.044)-RampLab(t,.205,JabLength);
                double palm=fistBeat switch { 1=>-.82, 2=>.68, 3=>-1.18, _=>1.02 };
                if (FormStrike)
                {
                    double form=fistBeat switch { 1=>-1.12, 2=>-1.34, 3=>-.74, _=>-.48 };
                    palm+=(form-palm)*(1-FistCoil);
                }
                brace += (palm-brace)*ready;
                var reach=FistPath(t);
                wrist += (reach-wrist)*JabLine(t);
            }
        }
        else if (labStrikeSide!=0)
        {
            // The non-striking hand stays beside the chin, with just enough room for the shoulder.
            double tuck = LabUpper ? RampLab(labStrikeAge,.018,.15)-RampLab(labStrikeAge,.46,UpperLength)
                : JabReach(FistPoseTime)+.65*FistCoil;
            wrist += (chin+new FVector(-1.8,1.7-.75*labJabFlow,1.5+.55*labJabFlow)-wrist)*tuck;
            if (FormStrike)
            {
                // The checking hand leads the strike, then clears its lane.
                double check=FormCheck;
                var cover=fistBeat switch
                {
                    1=>new FVector(22,16,-11),
                    2=>new FVector(23,15,-10),
                    3=>new FVector(26,15,-9),
                    _=>new FVector(27,7,-4)
                };
                wrist+=(cover-wrist)*check;
                wrist+=new FVector(-1.5,3,fistBeat==0 ? -3 : -2)*JabReach(FistPoseTime)*check;
                brace+=(.46-brace)*check;
            }
        }
        wrist+=LabBrokenWrist(side);
        double guardWeight=ReadyPalm(side);
        double open=FormOpen(side);
        double pitch=pose.Pitch;
        if (guardWeight>0)
        {
            var guard=side<0 ? new FVector(36,17.4,-13.1+breath) : new FVector(25.5,7.1,-15.8+breath);
            wrist+=(guard-wrist)*guardWeight;
            brace+=((side<0 ? -1.45 : .30)-brace)*guardWeight;
            open+=(1-open)*guardWeight;
            pitch+=((side<0 ? .68 : .86)-pitch)*guardWeight;
        }
        return pose with {
            Pitch=pitch, Wrist=pose.Wrist+(wrist-pose.Wrist)*amount, Open=pose.Open+(open-pose.Open)*amount,
            Brace=pose.Brace+(brace-pose.Brace)*amount, Fist=pose.Fist+(1-open-pose.Fist)*amount,
            Gesture=LabAirStrike ? pose.Gesture*(1-amount) : pose.Gesture
        };
    }
}
