using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{

    private static readonly MotionProfile LabProfile = new(CruiseSpeed: 420, RunSpeed: 740, Acceleration: 2850,
        RunRamp: .17, RunKick: 1.12, RunFootfall: .54, StrideLength: 356, ExtraFov: 8.5, AllowStrafeSprint: true);
    private const float LabSneakSpeed = 260;
    private const double LabDuckSeconds = .15;
    private bool labLow, labClimbing, labVault, labTerminal, labCrouchHeld, labControl, labOtherControl, labUseHeld, labRestartHeld;
    private double labBlend, labSlideTime, labClimbTime, labClimbLength, labClimbHeight;
    private FVector labSlideAxis, labFrom, labTo;
    private float labToastTime, labAction, labRecharge;
    internal string LabToast { get; private set; } = "";
    internal int LabOffline => LabDrones.Count(item => Alive(item) && item.ActorHiddenInGame);
    internal bool LabControls { get; private set; }
    internal double LabSpeed => Alive(player) ? player!.CharacterMovement.Velocity.Length() : 0;
    internal float LabPulse { get; private set; }
    internal string LabObjective => !LabLinked ? "Collect the earpiece + signal key"
        : !CameraLearned ? "Look at the overhead camera" : !SecurityDisabled ? "Use the camera to trigger the relay"
        : !HasGun ? "Collect the HUSH pistol at the range"
        : LabOffline == LabDrones.Count ? "All drones offline"
        : LabReloading ? "HUSH   /   reloading"
        : Ammo == 0 && LabSupply ? "Select HUSH to reload"
        : Ammo == 0 && LabCells.All(cell => cell.ActorHiddenInGame) ? "No ammo   /   sneak behind drones or restart"
        : Ammo == 0 ? "Collect pistol ammo from the floor"
        : "Practice range   /   disable the drones";

    private void LabMessage(string text, float seconds = 1.4f)
    {
        LabToast = text;
        labToastTime = seconds;
    }

    private void StartLab()
    {
        controller = UGameplayStatics.GetPlayerController(0);
        player = UGameplayStatics.GetPlayerCharacter(0);
        if (!Alive(controller) || !Alive(player)) return;
        LabArena=ActorHasTag("OFFAIR_MELEE_ARENA");
        if (LabArena)
        {
            if (!Alive(StartA) || GuardSpawnPoints.Count!=5 || GuardSpawnPoints.Any(p=>!Alive(p)) ||
                GuardSpawnPoints.Distinct().Count()!=5)
            {
                FailureText="Arena requires a start and five distinct guard posts";
                return;
            }
        }
        else if (!Alive(StartA) || !Alive(TutorialCamera) || !Alive(TutorialCameraTarget) || !Alive(TutorialGate)
            || !Alive(LabRelay) || !Alive(LabReceiver) || !Alive(LabUnlock)
            || LabDrones.Count == 0 || LabCells.Count == 0 || LabObstacles.Count == 0
            || BaselineActors.Count == 0 || BaselineActors.Any(item => !Alive(item)))
        {
            FailureText = "3C stage references missing";
            return;
        }
        foreach (var item in BaselineActors)
            baseline.Add(new(item,item.ActorTransform,item.ActorHiddenInGame,item.ActorEnableCollision));
        if (!LabArena) closedGateLocation = TutorialGate.ActorLocation;
        InitializeRecall();
        InitializePlayerPresentation();
        var lens = player!.GetComponentsByClass<UCameraComponent>().First();
        lens.FieldOfView = 95;
        if (!LabArena)
        {
            // Cache the post once. The training drone can be destroyed during an attempt.
            homePost = LabDrones[0].ActorLocation + new FVector(710,0,0);
            homePost.Z = StartA.ActorLocation.Z - 99;
        }
        BuildLabWorldBody();
        BuildLabProps(lens);
        BuildLabInjury();
        InitializeLabLook();
        Initialized = true;
        ResetLab(false);
    }

    private void ResetLab(bool died)
    {
        SetLabGuardStun(0);
        CloseLabSettings(false);
        ApplyLabLook(0);
        ClearLabFight();
        dodgeCooldown=0;
        ResetLabSprint();
        labSprintKey=ShiftDown;
        ResetJumpPose();
        labGuardHeld = controller!.IsInputKeyDown(new FKey("RightMouseButton"));
        labLockHeld = controller.IsInputKeyDown(new FKey("MiddleMouseButton"));
        labCrouchHeld = controller.IsInputKeyDown(new FKey("C"));
        labControl = controller.IsInputKeyDown(new FKey("LeftControl"));
        labOtherControl = controller.IsInputKeyDown(new FKey("RightControl"));
        labPromptHeld = controller.IsInputKeyDown(new FKey("H"));
        labWaitForAimUp = labGuardHeld;
        labAimButton = labDodgeButton = labJabButton = default;
        labAimButton.Sample(labGuardHeld,false);
        if (RemoteActive) ExitRemote(false);
        ResetLabPuck();
        ClearShotFeedback();
        labHushStreak = null;
        CloseLabWheel();
        labTabHeld = controller!.IsInputKeyDown(new FKey("Tab"));
        LabTool = 1;
        ResetLabEquipment();
        EndLabTakedown(resetting:true);
        ResetFinishRotation();
        if (labClimbing) EndClimb();
        StopBodyMotion();
        if (died) DeathCount++;
        AttemptId++;
        Health = 100;
        ClearLabInjury();
        if (!died) LabLinked = false;
        HasGun = SecurityDisabled = CameraLearned = LabSliding = labLow = LabControls = false;
        labAction = labRecharge = LabPulse = slideTime = 0;
        labBlend = labSlideTime = 0;
        ResetLabSupply();
        LabDiscReady = false; // Legacy map property. The blade is no longer inventory.
        LabStance = "STAND";
        PromptText = FailureText = "";
        var body = player!;
        body.CharacterMovement.StopMovementImmediately();
        body.StopJumping();
        body.SetActorLocationAndRotation(StartA.ActorLocation, StartA.ActorRotation, false, out _, true);
        body.UnCrouch();
        body.CharacterMovement.MaxWalkSpeedCrouched = LabSneakSpeed;
        controller!.ControlRotation = StartA.ActorRotation;
        controller.SetViewTargetWithBlend(body);
        foreach (var saved in baseline)
        {
            if (!Alive(saved.Actor)) continue;
            saved.Actor.SetActorTransform(saved.Transform, false, out _, true);
            saved.Actor.ActorHiddenInGame = saved.Hidden;
            saved.Actor.ActorEnableCollision = saved.Collision;
        }
        if (Alive(LabDisc))
        {
            LabDisc.ActorHiddenInGame = true;
            LabDisc.ActorEnableCollision = false;
        }
        ArenaLive=false;
        if (!LabArena) LabReceiver.ActorHiddenInGame = LabLinked;
        ResetLabSquad();
        ResetLabWorldBody();
        if (LabArena)
        {
            ResetPracticeBag();
            LabMessage("");
        }
        else LabMessage(died ? "REWIND   /   gear reset" : "STAGE  03   /   motion test");
    }

    private bool labPromptHeld;
    private bool LabPress(string name) => controller!.WasInputKeyJustPressed(new FKey(name));
    private bool ShiftDown => controller!.IsInputKeyDown(new FKey("LeftShift"))
        || controller.IsInputKeyDown(new FKey("RightShift"));

    private FVector LabMoveIntent()
    {
        double Key(string name) => controller!.IsInputKeyDown(new FKey(name)) ? 1 : 0;
        var keys = new FVector(Key("W")-Key("S"),Key("D")-Key("A"),0);
        if (keys.Length()>.01) return FVector.Normalize(keys);
        var stick = new FVector(controller!.GetInputAnalogKeyState(new FKey("Gamepad_LeftY")),
            controller.GetInputAnalogKeyState(new FKey("Gamepad_LeftX")),0);
        return stick.Length()>.22 ? FVector.Normalize(stick) : default;
    }

    // The key starts a run. Only locomotion can end it, never a repeat press.
    private bool labSprintKey, labWantsRun, labReachedRun;
    private double runGrace;
    private bool LabSprintHeld
    {
        get
        {
            if (!labWantsRun || labLow || player!.IsCrouched || labDodgeMoving) return false;
            var axis=LabMoveIntent();
            // Start on W, WA or WD. Once up to speed, keep momentum on A/D too.
            // On a key handoff UE can sample a neutral frame. Keep the
            // speed cap until actual braking reaches the walk threshold.
            return axis.X>.1 || labReachedRun && axis.X>=-.1;
        }
    }

    private void ResetLabSprint()
    {
        labReachedRun=labWantsRun=false;
        runGrace=0;
    }

    private void TickLabSprint(double dt,bool blocked,bool duck)
    {
        bool down=ShiftDown;
        bool start=!labSprintKey && (down || LabPress("LeftShift") || LabPress("RightShift"));
        labSprintKey=down;
        var body=player!;
        var move=body.CharacterMovement;
        if (blocked || LabDazed || LabCarryBusy || RemoteActive || labTakeTarget is not null ||
            labClimbing || LabSliding || LabFinishing || labImpact==LabImpact.Hurt || duck)
        {
            ResetLabSprint();
            return;
        }
        if (start && !labWantsRun && !move.IsFalling())
        {
            if (labLow || body.IsCrouched || move.WantsToCrouch)
            {
                body.UnCrouch();
                labLow=false;
            }
            labWantsRun=true;
            runGrace=.26; // allow the initial acceleration and uncrouch
        }
        if (!labWantsRun) return;
        // A dodge deliberately zeroes CharacterMovement velocity. Give it a
        // fresh acceleration window, including time to restore movement input.
        if (labDodgeMoving || slipAge<SlipLength)
        {
            runGrace=.24;
            return;
        }
        if (move.IsFalling()) return;
        var v=move.Velocity;
        double speed=Math.Sqrt(v.X*v.X+v.Y*v.Y);
        runGrace=Math.Max(0,runGrace-dt);
        if (speed>LabProfile.CruiseSpeed+1)
        {
            labReachedRun=true;
            // CharacterMovement can momentarily dip below walking speed
            // during a sharp turn, even with continuous movement input.
            runGrace=.16;
        }
        else if (runGrace<=0 || labReachedRun && (!LabSprintHeld || LabMoveIntent().Length()<.1))
            ResetLabSprint();
    }

    private void StepMotionLab(float delta)
    {
        if (!Initialized) StartLab();
        if (!Initialized || !Alive(controller) || !Alive(player))
        {
            ResetLabSprint();
            StopSquadWarnings();
            ClearLabInjury();
            SetLabGuardStun(0);
            CloseLabSettings(false);
            RestoreLabLook();
            ClearLabFight();
            CloseLabWheel();
            CancelLabReload();
            ResetLabSwitch();
            CancelLabSignal();
            EndLabTakedown();
            StopBodyMotion();
            ClearLabCarry();
            ResetLabPuck();
            ReleaseLabWorldBody();
            return;
        }
        bool duck = FreshPress("C",ref labCrouchHeld);
        bool slipPressed = FreshPress("LeftControl",ref labControl) | FreshPress("RightControl",ref labOtherControl);
        bool interact = FreshPress("E", ref interactHeld);
        bool throwOrReturn = FreshPress("Q", ref labTerminal);
        // Consume the edge even while the tool is unavailable or the camera owns input.
        bool usePressed = FreshPress("LeftMouseButton", ref labUseHeld);
        bool mouseGuardPressed = FreshPress("RightMouseButton", ref labGuardHeld);
        bool alternatePressed = labAimButton.Sample(labGuardHeld,mouseGuardPressed);
        if (!labAimButton.Held) labWaitForAimUp = false;
        bool toggle = FreshPress("I", ref labInfiniteHeld);
        bool reload = FreshPress("R", ref labReloadHeld);
        int slot = ReadLabSlot();
        bool restart = FreshPress("BackSpace", ref labRestartHeld);
        if (restart || player!.ActorLocation.Z < -220)
        {
            if (!restart && LabInvulnerable)
            {
                // Rescue a fallen tester without erasing the current fight, gear or camera puzzle.
                ClearLabFight();
                if (RemoteActive) ExitRemote(false);
                player!.CharacterMovement.StopMovementImmediately();
                player.SetActorLocation(StartA.ActorLocation,false,out _,true);
                return;
            }
            ResetLab(!restart);
            return;
        }
        if (LabDazed)
        {
            if (labGuardStun<=delta) SetLabGuardStun(0);
            else labGuardStun -= delta;
        }
        dodgeCooldown=Math.Max(0,dodgeCooldown-delta);
        bool menu = TickLabSettings(usePressed);
        bool toggleHint = FreshPress("H",ref labPromptHeld);
        if (!menu && !RemoteActive && toggleHint)
        {
            labHideAttackText=!labHideAttackText;
            LabMessage(labHideAttackText ? "Attack prompts off" : "Attack prompts on",.8f);
        }
        bool selecting = menu || LabDazed || (!LabArena && !labHammerCombo && !clashFinish && TickLabWheel(delta,alternatePressed));
        TickLabSprint(delta,selecting,duck);
        TickContactClock(delta);
        TickLabInjury(delta);
        UpdateLabGroup(delta);
        SelectLabTarget(slipPressed,delta,usePressed && !selecting);
        TickShotFeedback(delta);
        TickLabEquipment(delta);
        AdvanceLabPuck(delta,labHammerCombo || clashFinish || selecting || RemoteActive || labClimbing || LabSliding || labTakeTarget is not null || CarryingLabSentry);
        // A near-wall cast can stick before the left hand has finished its follow-through.
        if (interact && labCasting && labCastTime>=PuckRelease && AimAtLabPuck(LabSignalRange)) labCasting = false;
        ApplyLabLook(LabAim);
        labToastTime -= delta;
        labAction = Math.Max(0,labAction - delta);
        labRecharge = Math.Max(0,labRecharge - delta);
        LabPulse = Math.Max(0,LabPulse - delta);
        if (labToastTime <= 0) LabToast = "";
        PromptText = "";
        if (SecurityDisabled && slideTime < 1)
        {
            slideTime = Math.Min(1,slideTime + delta / .85f);
            TutorialGate.SetActorLocation(closedGateLocation + new FVector(0,0,440 * SmoothLab(slideTime)),false,out _,true);
        }
        // The only manual perfect-dodge response is a fresh left click.
        // Do not let E interact with a bystander or a camera during focus.
        bool counterBusy=perfectSlip || ClosingForFinish;
        if (labHammerCombo || clashFinish || selecting || RemoteActive || labTakeTarget is not null || counterBusy) labHoldTime = 0;
        if (CarryingLabSentry)
        {
            if (!selecting && labCarry==CarryPhase.Shoulder) UpdateLabTraversal(delta,duck);
            AdvanceLabCarry(delta,interact && !selecting);
        }
        else if (RemoteActive) LabRemote(interact, LabReturnPressed(delta,throwOrReturn));
        else if (labTakeTarget is not null) AdvanceLabTakedown(ExecutingSentry ? (float)strikeDelta : delta);
        else if (!selecting && !labHammerCombo && !clashFinish)
        {
            UpdateLabTraversal(delta, duck);
            if (labClimbing || LabSliding) { labHoldTime = 0; CancelLabSignal(); }
            else if (counterBusy) CancelLabSignal();
            else if (LabArena)
            {
                if (!TryLabLift(delta,interact) && !(interact && TryLabStunFinish())) TryLabExecution();
            }
            else
            {
                if (throwOrReturn) BeginLabCast();
                bool attack = usePressed && (LabTool != 3 || (!toggle && !reload));
                if (labCasting || TickLabSignal(interact,delta))
                {
                    labHoldTime = 0;
                    // A scan or a throw owns the left hand and E, never the weapon trigger.
                    if (!RemoteActive)
                    {
                        if (toggle) ToggleLabSupply();
                        SelectLabTool(slot);
                        LabUseWeapon(attack);
                    }
                }
                else if (!TryLabLift(delta,interact))
                {
                    if (toggle) ToggleLabSupply();
                    LabInteract(slot, interact, attack);
                }
            }
        }
        UpdateLabPatrols(delta);
        slipPressed = labDodgeButton.Sample(labControl || labOtherControl,slipPressed);
        int attempt = AttemptId;
        TickLabFight(delta,slipPressed && !duck && !labLow && !player.IsCrouched && !player.CharacterMovement.WantsToCrouch,usePressed,selecting || LabCarryBusy);
        if (attempt!=AttemptId) return;
        TickLabPartners(delta);
        if (attempt!=AttemptId) return;
        FrameLabClash();
        TickLabReload(delta,reload,selecting || LabCarryBusy || labCasting);
        if (LabArena) labTime+=delta;
        else PoseLabProps(delta);
        PoseLabCells();
        if (RemoteActive) ResetJumpPose();
        TickBodyMotion(delta);
        ShowLabHandProps();
        if (CarryingLabSentry)
        {
            player.CharacterMovement.MaxWalkSpeed = 295;
            PoseLabCarry();
        }
        if (ExecutingSentry && posingArms) SeatLabFinish();
        FinishLabBoxingPose();
        TickPunchWind(delta);
        if (LabClashActive && posingArms) SeatLabClash();
        if (HammerHands && posingArms) SeatHammerArms();
        SeatLabPuckGrip();
        AlignLabHushLight();
        PoseLabWorldBody();
        if (CarryingLabSentry) PlantLabCarryHand();
        if (labClimbing && !labStepOver) PlantLabPalms();
        LabStance = LabCarryStance ?? LabFightStance ?? (RemoteActive ? "MONITOR" : labTakeTarget is not null ? "TAKEDOWN"
            : labClimbing ? (labVault ? "VAULT" : "CLIMB")
            : LabSliding ? "SLIDE" : labLow ? "SNEAK" : player.CharacterMovement.IsFalling() ? "AIR"
            : bodyMotion?.Run > .35 ? "SPRINT" : LabSpeed > 8 ? "WALK" : "STAND");
    }

    private static double SmoothLab(double value) => value * value * (3 - 2 * value);
    private static double RampLab(double t, double begin, double end) =>
        SmoothLab(Math.Clamp((t - begin) / (end - begin), 0, 1));
    private double LabCrossPhase => labClimbing ? labClimbTime / labClimbLength : 0;

    private void ApplyLabView(ref FVector offset, float delta)
    {
        if (labHandTool==3 && HasGun)
            bodyEye!.FieldOfView += (67-bodyEye.FieldOfView)*LabAim;
        else bodyEye!.FieldOfView -= 13 * labFocus;
        labBlend = Math.Clamp(labBlend + (labLow ? 1 : -1) * delta / LabDuckSeconds,0,1);
        double crouch = SmoothLab(labBlend);
        var motion = bodyMotion!;
        TickJumpPose(delta,motion);
        double run = motion.Run * (1 - crouch) * (1 - labFocus);
        if (run > 0 && !labClimbing && !player!.CharacterMovement.IsFalling())
        {
            // Body-space movement only. Neither aim nor remote cameras inherit a rotation.
            var heading = new FRotator(0,player.ActorRotation.Yaw,0);
            double phase = motion.Phase;
            offset.Z += run * (-.76 * Math.Cos(2 * phase) + .16 * Math.Sin(4 * phase));
            offset += MathLibrary.GetRightVector(heading) * (.58 * run * Math.Sin(phase - .28))
                - MathLibrary.GetForwardVector(heading) * (.46 * run * Math.Sin(2 * phase));
        }
        if (crouch > 0 || player!.IsCrouched)
        {
            var floor = player!.ActorLocation.Z - player.CapsuleComponent.ScaledCapsuleHalfHeight;
            var socket = bodyEye!.AttachParent.GetSocketTransform(bodyEye.AttachSocketName);
            double baseZ = MathLibrary.TransformLocation(socket, originalEye).Z;
            offset = offset * (1 - crouch * .55);
            offset.Z += floor + 167 - crouch * 64 - baseZ;
        }
        if (LabSliding)
        {
            offset.Z -= 7 * Math.Sin(Math.PI * labSlideTime / .58);
            bodyEye!.FieldOfView += (float)(3 * Math.Sin(Math.PI * labSlideTime / .58));
        }
        if (CarryingLabSentry) offset.Z -= LabCarryDip;
        if (labClimbing) ApplyLabRimView(ref offset);
        if (labGuard>0) ApplyLabFightView(ref offset);
        ApplySlipView(ref offset);
        if (labImpact!=LabImpact.None) ApplyLabImpact(ref offset);
        if (ExecutingSentry) { ApplyLabExecutionView(ref offset); return; }
        if (labTakeTarget is not null)
        {
            double t = LabTakePhase;
            double lean = RampLab(t,.04,.4) - RampLab(t,.59,1);
            offset += MathLibrary.GetForwardVector(new FRotator(0,player!.ActorRotation.Yaw,0)) * (lean * 12);
            offset.Z += 5 * lean - 10 * (RampLab(t,.38,.56) - RampLab(t,.56,.92));
        }
        if (labAction > 0) offset.Z -= 1.8 * Math.Sin(Math.PI * labAction / .28);
    }

    private void UpdateLabTraversal(float delta, bool duck)
    {
        var body = player!;
        var movement = body.CharacterMovement;
        if (labClimbing) { AdvanceClimb(delta); return; }
        if (duck && !movement.IsFalling() && !LabSliding)
        {
            if (labLow || body.IsCrouched)
            {
                body.UnCrouch();
                labLow = false;
            }
            else
            {
                LabSliding = !LabCarryBusy && movement.Velocity.Length() > 550 && SprintEnabled;
                if (LabSliding) labSlideAxis = FVector.Normalize(new FVector(movement.Velocity.X,movement.Velocity.Y,0));
                labSlideTime = 0;
                body.Crouch();
                labLow = true;
                if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],LabSliding ? .35f : .15f);
            }
        }
        if (LabSliding)
        {
            labSlideTime = Math.Min(.58,labSlideTime + delta);
            LabSliding = labSlideTime < .58 && !movement.IsFalling() && movement.Velocity.Length() > 35;
            movement.MaxWalkSpeedCrouched = LabSliding ?
                (float)(LabProfile.RunSpeed + (LabSneakSpeed - LabProfile.RunSpeed) * labSlideTime / .58)
                : LabSneakSpeed;
            if (LabSliding) movement.Velocity = labSlideAxis * movement.MaxWalkSpeedCrouched;
        }
        labLow = body.IsCrouched || movement.WantsToCrouch;
        if (!LabCarryBusy && !labLow && (!movement.IsFalling() || (LabPress("SpaceBar") && movement.Velocity.Z > 0)))
        {
            foreach (var obstacle in LabObstacles)
                if (CanClimb(obstacle)) break;
        }
    }

    private bool CanClimb(AActor obstacle)
    {
        if (!Alive(obstacle)) return false;
        obstacle.GetActorBounds(true, out var center, out var half);
        var body = player!;
        var origin = body.ActorLocation;
        double height = center.Z + half.Z - origin.Z + body.CapsuleComponent.ScaledCapsuleHalfHeight;
        var forward = MathLibrary.GetForwardVector(new FRotator(0,body.ActorRotation.Yaw,0));
        double direction = Math.Sign(forward.X);
        double gap = (center.X - origin.X) * direction - half.X;
        if (height < 65 || height > 170 || gap < 0 || gap > 135 || Math.Abs(forward.X) < .75
            || Math.Abs(origin.Y - center.Y) > half.Y - 35) return false;
        bool vault = half.X < 70;
        PromptText = vault ? "[SPACE]  Vault" : "[SPACE]  Climb";
        if (!LabPress("SpaceBar")) return true;
        labClimbing = true;
        labVault = vault;
        // Only low obstacles with a landing on the far side can be hurdled.
        labStepOver = vault && height <= 110;
        labFrom = origin;
        BeginLabRim(center,half,direction);
        labTo = new FVector(center.X + direction * (vault ? half.X + 85 : 0), origin.Y, origin.Z + (vault ? 0 : height));
        labClimbHeight = origin.Z + height + 12;
        labClimbTime = 0;
        labClimbLength = vault ? .72 : .86;
        body.StopJumping();
        body.CharacterMovement.StopMovementImmediately();
        body.CharacterMovement.SetMovementMode(EMovementMode.MOVE_Flying);
        controller!.IgnoreMoveInput = true;
        if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],.35f);
        return true;
    }

    private void AdvanceClimb(float delta)
    {
        double previous = LabCrossPhase;
        labClimbTime = Math.Min(labClimbLength,labClimbTime + delta);
        double t = labClimbTime / labClimbLength;
        if (!labStepOver && previous < .27 && t >= .27 && MovementCues.Count == 6)
            UGameplayStatics.PlaySound2D(MovementCues[4],.23f,1.24f);
        double cross = SmoothLab(Math.Clamp((t - .34) / .42,0,1));
        var next = labFrom + (labTo - labFrom) * cross;
        next.Z = t < .34 ? labFrom.Z + (labClimbHeight - labFrom.Z) * SmoothLab(t / .34)
            : labClimbHeight + (labTo.Z - labClimbHeight) * SmoothLab(Math.Max(0,(t - .76) / .24));
        player!.SetActorLocation(next,true,out var hit,false);
        if (hit.BlockingHit || t >= 1)
        {
            EndClimb();
            if (t >= 1 && MovementCues.Count == 6)
                UGameplayStatics.PlaySound2D(MovementCues[4],labVault ? .39f : .24f);
        }
    }

    private void EndClimb()
    {
        labClimbing = labStepOver = false;
        labRim = labRimForward = default;
        controller!.IgnoreMoveInput = false;
        player!.CharacterMovement.SetMovementMode(EMovementMode.MOVE_Walking);
        bodyMotion?.Impulse(.32);
    }
}
