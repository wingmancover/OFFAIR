using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The red flash and its fresh guard window start on the same frame.
    private double ParryLead => LabHeavyDeflect ? .22 : .16;
    private const int LightCounterDamage = 8;
    private int labCounterBeat;
    private bool labFinishEligible;
    private bool LabCounterJab => labCounterStrike && labStrikeSide<0;
    private bool LabUpper => labCounterStrike && labStrikeSide>0 && !LabBladeEquipped;
    private const double JabContact = .115, JabLength = .285, UpperContact = .29, UpperLength = .78;
    private int labNextJab = 1;
    private double labJabFlow;
    private bool labCounterStrike, labRebounded, labLeftAlt, labRightAlt, labWaitForAimUp;
    private bool LabAltHeld => labLeftAlt || labRightAlt;
    private double LabStrikeContact => LabClashLead ? ClashContact : LabCounterJab ? JabContact : LabBlueKick ? .19 : LabBladeEquipped ? CutContact
        : labCounterStrike ? UpperContact : JabContact;
    private double LabStrikeLength => LabCounterJab ? JabLength : LabBlueKick ? .48 : LabBladeEquipped ? CutLength
        : labCounterStrike ? UpperLength : JabLength;

    // UE can report both mouse buttons up for a single sample as one is released.
    // Require two up samples before the other held button can produce another edge.
    private struct FightButton
    {
        private int remaining;
        private bool consumed;
        public bool Held => remaining>0 && !consumed;
        public void ConsumeHold() => consumed = remaining>0;

        public bool Sample(bool down,bool pressed)
        {
            bool fresh = remaining==0 && pressed;
            if (down || fresh) remaining = 2;
            else if (remaining>0 && --remaining==0) consumed = false;
            return fresh;
        }
    }
    private FightButton labBlockButton, labJabButton, labAimButton;
    private const float CounterRate = .25f;
    private TStrongObjectPtr<USoundBase>? labHeartCue;
    private UAudioComponent? labHeartbeat;
    private bool labGuardHeld, labParryArmed;
    private double labGuard, labHighGuard, labReadyTime, labBlockBeat;
    internal bool LabTargetLocked { get; private set; }
    internal FVector LabLockPoint => labManny!.GetSocketLocation("spine_04");
    // Only the actual third swing of the plain three-hit string gets extra time.
    // A single jab and the first two beats all use the shorter window.
    private double LabGuardWindow => labPunch!=LabPunch.Plain ? ParryLead
        : labBeat==2 && GuardChains[labChain].Length==3 ? .12 : .06;
    private int labPunchSide, labStrikeSide;
    private double labStrikeAge, labCounterEnd, labCounterDuration;
    private float labNormalRate, labSlowRate;
    private double labUpperLane;
    private bool LabPerfect => labSlowRate > 0;
    internal float LabCounterFraction => LabPerfect
        ? (float)Math.Clamp((labCounterEnd-UGameplayStatics.RealTimeSeconds)/labCounterDuration,0,1) : 0;
    private string? LabFightStance => LabDazed ? "STUNNED" : labStabbing ? "RIPOSTE"
        : labHammerCombo ? HammerStance : LabClashLead ? "INTERCEPT" : LabClashCombo ? ClashStance : labStrikeSide!=0
        ? LabCounterJab ? "L JAB" : LabBlueKick ? "LOW KICK" : LabBladeEquipped ? labCounterStrike ? "COUNTER CUT" : labStrikeSide>0 ? "R CUT" : "L CUT"
            : labCounterStrike ? "R UPPER" : (labStrikeSide>0 ? "R JAB" : "L JAB")
        : LabPerfect ? "PERFECT"
        : labBlockBeat>0 && (labImpact==LabImpact.Deflect || labContact==GuardContact.Parried) ? "DEFLECT"
        : labBlockBeat>0 ? "BLOCK"
        : labHighGuard>.5 ? "GUARD" : labGuard>.5 ? "READY" : null;

    private void StopLabCounter()
    {
        if (!LabPerfect) return;
        EndLabFocus();
        // Another time effect may already have taken ownership of the world rate.
        if (Math.Abs(UGameplayStatics.GlobalTimeDilation-labSlowRate)<.0001f)
            UGameplayStatics.SetGlobalTimeDilation(labNormalRate);
        labNormalRate = labSlowRate = 0;
        labCounterEnd = labCounterDuration = 0;
    }

    public override void EndPlay(EEndPlayReason endPlayReason)
    {
        if (MotionLab)
        {
            StopLabWarning();
            ClearLabInjury();
            SetLabGuardStun(0);
            ClearLabCarry();
            ResetLabPuck();
            ReleaseLabWorldBody();
            CloseLabSettings(false);
            RestoreLabLook();
            if (labPinning || labStabbing) EndLabTakedown(resetting:true);
            ClearLabFight();
        }
        base.EndPlay(endPlayReason);
    }

    private void ClearLabFight(bool keepHurt = false)
    {
        EndHammerCounter(interrupted:true);
        CancelLabClash();
        StopLabCounter();
        if (!keepHurt || labImpact!=LabImpact.Hurt) ClearLabImpact();
        labParryArmed = false;
        SetLabLock(false);
        labBlueStrike=false;
        labGuard = labHighGuard = labReadyTime = labJabFlow = labBlockBeat = labStrikeAge = 0;
        labStrikeSide = 0;
        labCounterStrike = labRebounded = labFinishEligible = false;
        labCounterBeat = 0;
    }

    private void BeginLabCounter()
    {
        labNormalRate = UGameplayStatics.GlobalTimeDilation;
        UGameplayStatics.SetGlobalTimeDilation(labNormalRate*CounterRate);
        labSlowRate = UGameplayStatics.GlobalTimeDilation;
        labCounterDuration = labPunch switch
        {
            LabPunch.Plain => .80,
            LabPunch.Blue => 1.20,
            _ => 1.60
        };
        labCounterEnd = UGameplayStatics.RealTimeSeconds+labCounterDuration;
        labGuard = labHighGuard = 1;
        BeginLabFocus();
    }

    // Preserve the player's camera values, including any pre-existing blend and overrides.
    private UCameraComponent? labParryLens;
    private FPostProcessSettings labOriginalGrade;
    private float labOriginalBlend;

    private void BeginLabFocus()
    {
        var lens = bodyEye!;
        labParryLens = lens;
        labOriginalBlend = lens.PostProcessBlendWeight;
        var grade = labOriginalGrade = lens.PostProcessSettings;
        grade.Override_ColorSaturation = grade.Override_ColorContrast = grade.Override_ColorGain = true;
        grade.ColorSaturation = new(1,1,1,.21);
        grade.ColorContrast = new(1,1,1,1.16);
        grade.ColorGain = new(1.29,.91,.57,1);
        grade.Override_VignetteIntensity = grade.Override_FilmGrainIntensity = true;
        grade.VignetteIntensity = .78f;
        grade.FilmGrainIntensity = .36f;
        grade.Override_BloomIntensity = true;
        grade.BloomIntensity = .86f;
        lens.PostProcessSettings = grade;
        lens.PostProcessBlendWeight = 1;
        if (CameraEnterSound is not null) UGameplayStatics.PlaySound2D(CameraEnterSound,.39f,.64f);
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.32f,1.28f);
        if (labHeartCue?.Value is { } heartbeat)
            labHeartbeat = UGameplayStatics.SpawnSound2D(heartbeat,.92f);
    }

    private void EndLabFocus()
    {
        if (labHeartbeat is not null && SystemLibrary.IsValid(labHeartbeat))
            labHeartbeat.FadeOut(.055f,0);
        labHeartbeat = null;
        if (labParryLens is not null && SystemLibrary.IsValid(labParryLens))
        {
            labParryLens.PostProcessSettings = labOriginalGrade;
            labParryLens.PostProcessBlendWeight = labOriginalBlend;
        }
        labParryLens = null;
        labOriginalGrade = default;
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
    }

    private void TickLabLock(bool melee,bool present,double distance,FVector chest)
    {
        bool toggle=LabPress("MiddleMouseButton");
        if (LabTargetLocked && toggle) { SetLabLock(false); return; }
        if (!LabTargetLocked && !toggle) return;
        // Guard break temporarily blocks actions, but the target is still valid.
        bool stunnedInLock=LabTargetLocked && LabDazed && LabMeleeEquipped && !RemoteActive;
        if ((!melee && !stunnedInLock) || !present || labSentryDown || labStun>0 ||
            (!LabTargetLocked && !LabGuardAggressive) || distance<1 ||
            distance>(LabTargetLocked ? DuelRange+65 : DuelRange))
        {
            SetLabLock(false);
            return;
        }
        var eye=bodyEye!.GetSocketLocation(default);
        if (!ClearLabSight(eye,chest)) { SetLabLock(false); return; }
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
        controller!.ControlRotation=aim;
    }

    private void TickLabFight(double delta, bool guardPressed, bool usePressed, bool selecting)
    {
        usePressed = labJabButton.Sample(labUseHeld,usePressed);
        if (LabThrowing && !LabDiscReady && (guardPressed || usePressed)) CancelLabThrow();
        bool melee = !LabDazed && LabMeleeEquipped && !LabWantsFocus && !LabThrowing
            && !LabSwitching && !LabControls && !selecting
            && (labAction<=0 || labInspect>0) && !RemoteActive && !labClimbing
            && !LabSliding && labTakeTarget is null && bodyEye is not null;
        if (!melee && !LabDazed) ClearLabFight(keepHurt: !RemoteActive && !selecting && !LabSwitching
            && labTakeTarget is null && !labClimbing && !LabSliding);
        if (ExecutingSentry || LabSettingsOpen) return;

        // The counter window uses real time. Do not accept a click made before contact,
        // even if the punch crosses the impact frame in this tick.
        double dt = LabPerfect ? delta/labSlowRate : delta;
        if (labImpact!=LabImpact.None)
        {
            // Impact, arm compression and camera recovery follow game time, including the parry slowdown.
            CaptureLabClash();
            labImpactAge += delta;
            if (labImpactAge>=labImpactLength) ClearLabImpact();
        }
        labBlockBeat = Math.Max(0,labBlockBeat-delta);
        bool present = Alive(labSentry) && !labSentry!.ActorHiddenInGame;
        if (!present && (LabPerfect || labStrikeSide!=0 || labBlockBeat>0 || labImpact!=LabImpact.None)) ClearLabFight();
        if (labHammerCombo)
        {
            // The short paired animation owns both hands until recovery.
            if (!present || labSentryDown) { ClearLabFight(); return; }
            labBlockButton.ConsumeHold();
            AdvanceHammerCounter(delta);
            return;
        }
        bool reachable = false;
        bool front = false;
        var chest = default(FVector);
        var toBody = default(FVector);
        double distance = 0;
        if (present && !labSentryDown && !RemoteActive && labTakeTarget is null && !labClimbing && !LabSliding)
        {
            AdvanceLabStep(delta);
            var guard = labSentry!;
            chest = guard.ActorLocation+new FVector(0,0,146);
            toBody = player!.ActorLocation-guard.ActorLocation;
            double height = toBody.Z;
            toBody.Z = 0;
            distance = toBody.Length();
            bool blueReach=labPunch==LabPunch.Blue && (LabPerfect || labStrikeSide!=0 && labCounterStrike);
            reachable = distance>1 && distance<(blueReach ? StepReach+1 : 145) && height>35 && height<145
                && !SystemLibrary.LineTraceByChannel(chest,player.ActorLocation,
                    ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{guard,player},EDrawDebugTrace.None,out _,true);
            front = reachable && FVector.Dot(MathLibrary.GetRightVector(guard.ActorRotation),toBody)>.72*distance;
        }
        bool exposed = LabGuardAggressive && front && distance<StrikeReach;
        TickLabLock(melee,present,distance,chest);
        // A ready stance is cosmetic. It never feeds the block input or auto-parry.
        bool boxing=melee && present && !labSentryDown && labStun<=0 && LabGuardAggressive
            && distance>1 && distance<=235 && LookingAtLabAttack(toBody) && !LabSprintHeld;
        bool facing=melee && front && labStun<=0 && LookingAtLabAttack(toBody);
        if (!facing || !exposed) labParryArmed = false;
        bool lostCounter = LabPerfect && (!facing || LabCounterFraction<=0);
        if (lostCounter)
        {
            if (LabClashWindow && present && !labSentryDown) ReleaseLabClash(facing);
            StopLabCounter();
            if (labImpact==LabImpact.Parry) ClearLabImpact();
        }
        if (labStrikeSide!=0)
        {
            // Once the hit frame passes either basic attack may recover into guard.
            if (!labCounterStrike && guardPressed && labStrikeAge>=LabStrikeContact) { labStrikeSide=0; labBlueStrike=false; }
            else if (LabClashCombo) AdvanceLabClash(delta,facing);
            else AdvanceLabStrike(delta,facing,reachable && distance<125,toBody);
        }
        else if (melee && usePressed && !lostCounter)
        {
            labRebounded=false;
            labCounterStrike = LabPerfect;
            labBlueStrike = !labCounterStrike && CanBreakLabWindup(toBody);
            labCounterBeat=0;
            labFinishEligible=labCounterStrike && LabWeak;
            labStrikeSide = labCounterStrike ? -1
                : LabBladeEquipped ? labNextCut : LabLeftOccupied ? 1 : labNextJab;
            if (LabClashLead) labStrikeSide=1;
            else if (labBlueStrike && !LabBladeEquipped && !LabLeftOccupied)
                labStrikeSide=labJoint==WeakJoint.ShoulderR ? -1 : 1;
            // Capture the cadence once. The next frame refreshes the ready timer.
            labJabFlow = labCounterStrike ? 0 : SmoothLab(Math.Clamp(labReadyTime/.22,0,1));
            if (!labCounterStrike && !LabClashLead)
            {
                if (LabBladeEquipped) labNextCut = -labNextCut;
                else labNextJab = -labNextJab;
            }
            StopLabCounter();
            labParryArmed = false;
            labStrikeAge = 0;
            labBlockBeat = 0;
            if (labCounterStrike || labImpact is LabImpact.Block or LabImpact.Parry or LabImpact.Deflect) ClearLabImpact();
            if (labCounterStrike && HammerAttack)
            {
                if (!StartHammerCounter()) StartCounterBeat();
            }
            else if (LabClashCombo) StartLabClashCombo();
            else if (labCounterStrike) StartCounterBeat();
            else if (LabClashLead && labJabAir?.Value is { } wind)
                UGameplayStatics.SpawnSound2D(wind,.52f,1.18f);
            else if (LabBladeEquipped && labJabAir?.Value is { } swish)
                UGameplayStatics.SpawnSound2D(swish,.59f,1.13f+.08f*labStrikeSide);
            else if (!labCounterStrike && labJabAir?.Value is { } air)
                UGameplayStatics.SpawnSound2D(air,.39f,1f+labStrikeSide*.03f);
            else if (MovementCues.Count==6)
                UGameplayStatics.PlaySound2D(MovementCues[5],.51f,.77f);
        }

        bool striking = labStrikeSide!=0;
        // A jab, cut or counter consumes the combined Alt / RMB guard.
        // A held input cannot defend during the strike or re-arm on recovery.
        if (striking) labBlockButton.ConsumeHold();
        bool high = melee && (labBlockButton.Held || labParryArmed || LabPerfect || labBlockBeat>0);
        // Briefly hold the stance between strikes, even on the edge of the duel.
        labReadyTime = !melee || high ? 0 : striking ? .22 : Math.Max(0,labReadyTime-dt);
        labHighGuard = Math.Clamp(labHighGuard+(high ? 10 : striking ? -18 : -9)*dt,0,1);
        double raiseSpeed = striking && !labCounterStrike ? 19 : 11;
        labGuard = Math.Clamp(labGuard+(high || boxing || striking || labReadyTime>0 ? raiseSpeed : -8)*dt,0,1);
        if (LabDazed && LabMeleeEquipped)
            labGuard=Math.Max(labGuard,RampLab(labGuardStun,0,.21));
        if (striking && !LabScanning) PromptText = "";
        if (!present || labSentryDown || labStun>0) return;
        // Let the sentry play each short recoil without starting another move.
        if (striking && labCounterStrike && labFlinch<=0) return;
        int attempt = AttemptId;
        TickLabSentry(delta,exposed,facing && !striking,guardPressed,toBody);
        if (attempt!=AttemptId || striking || LabScanning || LabDazed) return;
        if (HammerWindow)
            PromptText = "[LMB]   Throw  /  chain punches";
        else if (LabClashWindow)
            PromptText = "[LMB]   Pull  /  knee  /  elbow";
        else if (LabPerfect)
            PromptText = LabBladeEquipped ? "[LMB]   Jab  /  jab  /  slash" : "[LMB]   Jab  /  jab  /  uppercut";
        else if (melee && LabBlueWindow && LabGuardAggressive)
            PromptText=LabPunchHint(LabBladeEquipped ? "[ALT]" : "[RMB / ALT]");
        else if (melee && LabGuardAggressive && labPunchSide!=0 && labPunchTime>0
            && labPunchTime<PunchContact && !exposed
            && LookingAtLabAttack(toBody))
            PromptText = LabPunchHint(LabBladeEquipped ? "[ALT]" : "[RMB / ALT]");
        else if (facing && LabGuardAggressive)
        {
            string block = LabBladeEquipped ? "[ALT]" : "[RMB / ALT]";
            PromptText = !exposed ? $"Step closer   /   {block}  Guard"
                : LabOpening ? "[LMB]   Strike now"
                : labPunchTime>0 && labPunchTime<PunchContact && labPunchSide!=0
                    ? LabPunchHint(block)
                    : LabBladeEquipped ? "[LMB]   Slash       [ALT]   Guard" : "[LMB]   Jab       [RMB / ALT]   Guard";
        }
    }

    // One fresh press commits the three beats. The left hand is free on
    // both loadouts. Only the last hit can launch or expose a weak guard.
    private void StartCounterBeat()
    {
        labStrikeSide=labCounterBeat<2 ? -1 : 1;
        labJabFlow=labCounterBeat==1 ? 1 : 0;
        if (LabUpper)
        {
            var view=controller!.ControlRotation;
            var jaw=labManny!.GetSocketLocation("head")-bodyEye!.GetSocketLocation(default);
            double depth=Math.Max(28,FVector.Dot(jaw,MathLibrary.GetForwardVector(view)));
            labUpperLane=Math.Clamp(4+FVector.Dot(jaw,MathLibrary.GetRightVector(view))*22/depth,1.2,7);
        }
        if (labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,LabCounterJab ? .43f : .67f,
                labCounterBeat==0 ? 1.18f : labCounterBeat==1 ? 1.31f : .78f);
    }

    private void HitCounterJab()
    {
        DamageLabSentry(LightCounterDamage,true);
        labPunchSide=0;
        labPunchTime=-.4;
        labBlueArc=labStepDistance=labStepTaken=0;
        labClosing=false;
        if (AdaptiveGuard) Tactic(Duel.Recover,.27);
        PlayLabRecoil(labCounterBeat==0 ? "MM_Death_Right_01" : "MM_Death_Front_01",.21);
        StartLabImpact(LabImpact.Jab,-1);
        bodyMotion?.Impulse(labCounterBeat==0 ? .4 : .55);
        LabPulse=.085f;
    }

    private void AdvanceLabStrike(double delta,bool facing,bool reachable,FVector toBody)
    {
        // Hold both contact poses together, without changing the world clock.
        if (labBlueStrike && labStrikeAge>=LabStrikeContact && labBlueArc>.15) return;
        double previous = labStrikeAge;
        labStrikeAge += delta;
        double contact = LabStrikeContact;
        if (previous<contact)
        {
            if (labCounterStrike && !facing) { labStrikeSide = 0; return; }
            if (labStrikeAge>=contact)
            {
                var view = controller!.ControlRotation;
                var forward = MathLibrary.GetForwardVector(view);
                var across = MathLibrary.GetRightVector(view)*-labStrikeSide;
                bool landed = labBlueStrike
                    ? LabBlueWindow && LabGuardAggressive && toBody.Length()<=StepReach+1 &&
                        (!LabClashLead || LookingAtLabAttack(toBody) && FrontOfClash(toBody)) &&
                        ClearLabSight(bodyEye!.GetSocketLocation(default),LabJointPoint)
                    : labCounterStrike || (reachable && CanLandLabMelee(forward));
                if (LabCounterJab) { HitCounterJab(); return; }
                if (!landed)
                {
                    // An empty intercept must not become a blade cut on the next tick.
                    if (LabClashLead) labStrikeSide=0;
                    labBlueStrike=false;
                    NoteMissedSwing();
                }
                else if (!labCounterStrike && GuardCatches(forward,toBody))
                {
                    labRebounded=true;
                    // A stopped cut never crosses the body into the other handoff.
                    if (LabBladeEquipped) labNextCut=labStrikeSide;
                    StartLabImpact(LabImpact.Rebound,labStrikeSide);
                }
                else
                {
                    bool blade = LabBladeEquipped;
                    HitLabSentry(forward,across,melee:true,withinTick:contact-previous);
                    if (labCounterStrike && !blade)
                    {
                        // Let character movement handle the ascent, ceiling collision and landing.
                        if (!player!.CharacterMovement.IsFalling() && !player.IsCrouched)
                            player.LaunchCharacter(new FVector(0,0,295),false,true);
                    }
                    if (labBlueStrike)
                    {
                        StartLabImpact(LabClashLead ? LabImpact.Rebound : blade ? LabImpact.Cut : LabImpact.Upper,labStrikeSide);
                        labBlueStrike=false;
                        labStrikeSide=0;
                        BeginLabCounter();
                    }
                    else if (blade)
                    {
                        StartLabSparks(labManny!.GetSocketLocation("spine_04")-forward*14,forward);
                        StartLabImpact(LabImpact.Cut,labStrikeSide);
                        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.37f,1.47f);
                    }
                    else StartLabImpact(labCounterStrike ? LabImpact.Upper : LabImpact.Jab,labStrikeSide);
                    bodyMotion?.Impulse(labCounterStrike || labBlueStrike ? 1.25 : .48);
                    LabPulse = labCounterStrike ? .18f : .095f;
                }
            }
        }
        if (labStrikeAge<LabStrikeLength) return;
        if (LabCounterJab)
        {
            labStrikeAge-=JabLength;
            labCounterBeat++;
            StartCounterBeat();
        }
        else { labStrikeSide=0; labBlueStrike=false; }
    }

    private bool CanLandLabMelee(FVector forward)
    {
        var eye = bodyEye!.GetSocketLocation(default);
        var point = labSentry!.ActorLocation+new FVector(0,0,Math.Clamp(eye.Z+forward.Z*95,92,155));
        if (FVector.Dot(FVector.Normalize(point-eye),forward)<.88) return false;
        return !SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true) || hit.Actor==labSentry;
    }

    private void ApplyLabFightView(ref FVector offset)
    {
        double brace = LabGuardLoad;
        var view = controller!.ControlRotation;
        var forward = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        offset -= forward*(2.5*brace);
        offset.Z -= 1.3*brace;
        bodyEye!.FieldOfView -= (float)(2*SmoothLab(labGuard)+4*brace);
        if (LabPerfect)
        {
            double focus = labImpact==LabImpact.Parry ? RampLab(labImpactAge,0,.14) : 1;
            bodyEye.FieldOfView -= (float)(12*focus);
            offset += forward*(3*focus);
        }
        if (labHammerCombo) { HammerView(ref offset); return; }
        if (LabClashActive)
        {
            ApplyLabClashView(ref offset,forward,right);
            return;
        }
        if (labStrikeSide==0) return;
        if (LabBlueKick) { offset+=forward*(5*LabKickWeight); return; }
        double t = labStrikeAge;
        if (LabBladeEquipped && !LabCounterJab)
        {
            double load = RampLab(t,0,.08)-RampLab(t,.08,LabStrikeContact);
            double cutDrive = RampLab(t,.07,LabStrikeContact)-RampLab(t,LabStrikeContact+.05,LabStrikeLength);
            offset += forward*(cutDrive*3.6-load*1.4)+right*(labStrikeSide*(1.5*load-2.3*cutDrive));
            offset.Z += .7*load-1.2*cutDrive;
            if (labCounterStrike)
            {
                offset += forward*(4*cutDrive)-right*(2*cutDrive);
                bodyEye.FieldOfView -= (float)(6*(1-RampLab(t,0,LabStrikeContact)));
            }
            return;
        }
        if (!LabUpper)
        {
            double shoulder = JabReach(t);
            offset += (forward*(3.1+1.1*labJabFlow)-right*(labStrikeSide*(1.6+.5*labJabFlow)))*shoulder;
            return;
        }

        double dip = RampLab(t,0,.115)-RampLab(t,.135,UpperContact);
        double drive = RampLab(t,.135,UpperContact)-RampLab(t,.33,.58);
        double lift = RampLab(t,UpperContact,.42)-RampLab(t,.48,.64);
        offset += forward*(7*drive-2*dip)+right*(labStrikeSide*(2.5*dip-1.8*drive));
        offset.Z += -9*dip+2*drive+4*lift;
        bodyEye.FieldOfView += (float)(-12*(1-RampLab(t,.08,UpperContact))+3*lift);
    }

    private double JabReach(double t) => RampLab(t,.014,JabContact)
        -RampLab(t,labImpact==LabImpact.Jab ? .15 : JabContact,JabLength);
    private static double JabLine(double t) => RampLab(t,0,.066)-RampLab(t,.185,JabLength);

    // The view mesh is solved afresh each tick. Close the boxing grip in the plane of
    // the knuckles and keep the thumb against the outside of the curled fingers.
    private void FinishLabBoxingPose()
    {
        if (labGuard<=0 || !posingArms || movingArms is null) return;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        var arms = movingArms;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        double close = SmoothLab(labGuard);
        void Turn(FName bone,FVector axis,double angle)
        {
            var q = new FQuat(arms.GetBoneRotationByName(bone,space));
            var turn = FQuat.CreateFromAxisAngle(axis,angle*close);
            arms.SetBoneRotationByName(bone,new FRotator(turn*q),space);
        }
        void Fist(int side,FName hand,FName thumb)
        {
            var digits = side<0 ? leftDigits : rightDigits;
            var palm = FVector.Normalize(Joint(digits[1].Base)-Joint(hand));
            var edge = Joint(digits[0].Base)-Joint(digits[3].Base);
            var hinge = FVector.Normalize(palm*FVector.Dot(palm,edge)-edge)*side;
            // Close the gaps between the curled fingers without pronating the wrist.
            double squeeze = HammerHands ? HammerReach(side) : LabClashActive ? (side>0 ? ClashFist : 0)
                : (!LabBladeEquipped || LabCounterJab) && labStrikeSide==side && !LabUpper ? JabLine(labStrikeAge) : 0;
            for (int i=0;i<digits.Count;i++)
            {
                Turn(digits[i].Base,hinge,.215+.07*squeeze);
                if (squeeze>0) Turn(digits[i].Base,palm,side*(1.5-i)*.085*squeeze);
            }
            Turn(thumb,hinge,-.145);
            if (squeeze>0) Turn(thumb,palm,side*.155*squeeze);
            // The owner-only mesh gets a fresh pose each frame. Preserve its wrist pivot.
            var scale = arms.GetBoneScaleByName(hand,space);
            arms.SetBoneScaleByName(hand,scale*(1-.10*close),space);
        }
        if (HammerHands)
        {
            if (HammerGrab(-1)<.05) Fist(-1,"hand_l","thumb_01_l");
            if (HammerGrab(1)<.05) Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (LabClashActive)
        {
            if (!LabClashCombo || labStrikeAge>.84) Fist(-1,"hand_l","thumb_01_l");
            Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (!LabLeftOccupied || LabNeedsBothHands) Fist(-1,"hand_l","thumb_01_l");
        if (LabBladeEquipped && !LabCounterJab) return;
        if (!LabBladeEquipped) Fist(1,"hand_r","thumb_01_r");
        if (labStrikeSide==0) return;

        // Translate the solved chain along the jab. The wrist stays neutral.
        var look = controller!.ControlRotation;
        double t = LabPunchPoseTime;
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
            double reach = JabReach(t);
            double push = 19.5+(6.45+.65*labJabFlow)*reach;
            if (labRebounded)
                push -= 5.6*RampLab(t,JabContact,JabContact+.068);
            if (labImpact==LabImpact.Jab)
            {
                double hit = t-JabContact;
                push -= 2.65*(RampLab(hit,.019,.058)-RampLab(hit,.058,.15));
            }
            // Vary the return path and shoulder follow-through without moving the aim point.
            double pull = RampLab(t,.15,JabLength);
            double arc = 4*pull*(1-pull);
            double width = 13.5-7*reach+arc*(.8+.75*labJabFlow);
            double drop = 7.8-(5.65+.28*labStrikeSide)*reach+.45*arc;
            var wrist = bodyEye!.GetSocketLocation(default)+forward*push
                +right*(labStrikeSide*width)-up*drop;
            shift = (wrist-Joint(hand))*JabLine(t);
        }
        FName shoulder = labStrikeSide>0 ? "upperarm_r" : "upperarm_l";
        arms.SetBoneLocationByName(shoulder,Joint(shoulder)+shift,space);
    }

    private LabHand PoseLabFight(LabHand pose,int side)
    {
        if (LabBladeEquipped && side>0) return PoseLabCut(pose);
        double amount = SmoothLab(labGuard);
        double high = SmoothLab(labHighGuard);
        double breath = .22*Math.Sin(labTime*3+side*.35);
        var chin = new FVector(20+(side<0 ? 1.5 : 0),14.2,-11.8+breath);
        var temple = new FVector(18,10.6,-4.08+breath);
        var wrist = chin+(temple-chin)*high;
        double brace = -1.38-.30*high;
        if (labImpact==LabImpact.Parry)
        {
            var give = side==-labImpactSide ? new FVector(1.25,-3.55,-4.35) : new FVector(.5,.9,-1.15);
            wrist += give*LabGuardLoad;
        }
        else if (labPunchSide==-side)
            wrist += new FVector(.85,-2.25,-2.35)*LabGuardLoad;
        if (LabBladeEquipped && !LabCounterJab)
        {
            // Keep the free fist up between cuts, clear the blade during either diagonal.
            double clear=labStrikeSide==0 ? 0 : RampLab(labStrikeAge,0,.09)*(1-RampLab(labStrikeAge,CutLength-.14,CutLength));
            wrist += (new FVector(18,22,-23)-wrist)*clear*(1-high);
        }
        else if (LabBlueKick)
            wrist+=new FVector(-1,3,2)*LabKickWeight;
        else if (labStrikeSide==side)
        {
            double t = LabPunchPoseTime;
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
                // Set the palm down as the arm leaves guard. Hold that angle through the strike.
                double ready = RampLab(t,0,.044)-RampLab(t,.205,JabLength);
                brace += (1.02-brace)*ready;
                var reach=labBlueStrike ? labJoint==WeakJoint.Abdomen
                    ? new FVector(34,-2,-6) : new FVector(34,0,-4) : new FVector(33,-.5,-8.7);
                wrist += (reach-wrist)*JabLine(t);
            }
        }
        else if (labStrikeSide!=0)
        {
            // The non-striking hand stays beside the chin, with just enough room for the shoulder.
            double tuck = LabUpper ? RampLab(labStrikeAge,.018,.15)-RampLab(labStrikeAge,.46,UpperLength)
                : JabReach(labStrikeAge);
            wrist += (chin+new FVector(0,.85-.75*labJabFlow,.6+.55*labJabFlow)-wrist)*tuck;
            brace += (-1.38-brace)*tuck;
        }
        wrist+=LabDeflectWrist(side)+LabBrokenWrist(side);
        return pose with {
            Wrist=pose.Wrist+(wrist-pose.Wrist)*amount, Open=pose.Open*(1-amount),
            Brace=pose.Brace+(brace-pose.Brace)*amount, Fist=pose.Fist+(1-pose.Fist)*amount
        };
    }
}
