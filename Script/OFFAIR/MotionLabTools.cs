using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private float labFocus;
    private AActor? labTakeTarget;
    private FTransform labTakePose;
    private const double LabTakeDuration = .84;
    private double labTakeTime;
    private double LabTakeLength => labStabbing ? StabSeconds : GroundExtraction ? GroundSeconds : labPinning ? PinSeconds : ExecutingSentry ? ExecuteSeconds : LabTakeDuration;
    private double LabTakePhase => labTakeTime / LabTakeLength;
    private bool LabWantsFocus => !LabDazed && !labWaitForAimUp && !LabCarryBusy && !LabSettingsOpen && !LabSwitching && !LabReloading && !LabWheelOpen && !RemoteActive && !labClimbing && labTakeTarget is null && !LabSliding
        && (LabTool == 3 || (LabBladeEquipped && !LabAltHeld && !LabPerfect && labStrikeSide==0
            && labBlockBeat<=0 && !LabControls))
        && controller!.IsInputKeyDown(new FKey("RightMouseButton"));
    internal bool LabPanelInSight { get; private set; }

    private void ResetLabEquipment()
    {
        HideLabProps();
        labReturnUp = 0;
        LabPanelInSight = false;
        labFocus = 0;
        ReleaseLabDisc();
    }

    private void LabRemote(bool interact, bool exit)
    {
        bool portable = LabPuckRemote;
        if (exit || !Alive(remoteTarget) || !(portable ? LabPuckLive : LabCameraAvailable))
        {
            LabPanelInSight = false;
            ShowLabHousing(true);
            ExitRemote(false);
            return;
        }
        float dx = (float)controller!.GetInputVectorKeyState(new FKey("MouseX")).X*LabMonitorSpeed;
        float dy = (float)controller.GetInputVectorKeyState(new FKey("MouseY")).X*LabMonitorSpeed;
        if (portable)
        {
            PanLabPuck(dx,dy);
            return;
        }
        PanTutorialCamera(dx,dy);
        var origin = remoteTarget!.ActorLocation;
        var aim = MathLibrary.GetForwardVector(remoteTarget.ActorRotation);
        LabPanelInSight = Alive(LabRelay) && SystemLibrary.LineTraceByChannel(origin,origin+aim*3000,
            ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{remoteTarget},EDrawDebugTrace.None,out var hit,true)
            && hit.Actor == LabRelay;
        if (interact && !SecurityDisabled && LabPanelInSight)
        {
            SecurityDisabled = true;
            if (SaveSound is not null) UGameplayStatics.PlaySound2D(SaveSound,.55f);
        }
        PromptText = SecurityDisabled ? "[Q]  Return to body" : LabPanelInSight ? "[E]  Lift gate" : "Find the amber relay";
    }

    private void SelectLabTool(int slot)
    {
        if (slot == 3 && !HasGun) LabMessage("HUSH pistol at the far end of the stage");
        else if (slot != 0) LabTool = slot;
    }

    private void LabInteract(int slot, bool interact, bool usePressed)
    {
        SelectLabTool(slot);
        // An E tap on an executable robot takes priority over a pickup at its feet.
        if (interact && LabGuardFinishable && CanPinLabSentry()) return;

        if (!LabLinked && LabPickup(LabReceiver,"Take earpiece + signal key",interact))
        {
            LabLinked = true;
            labInspect = 1.25f;
            LabMessage("SIGNAL KEY   /   [Q] Throw cam    [E] Hack");
            return;
        }
        if (!LabDiscReady && !LabInFlight && LabPickup(LabDisc,"Recover training blade",interact))
        {
            RecoverLabBlade();
            LabMessage("Training blade recovered");
            return;
        }
        if (SecurityDisabled && !HasGun && LabPickup(LabUnlock,"Take HUSH   /   suppressed pistol",interact))
        {
            HasGun = true;
            LabTool = 3;
            LabMessage("HUSH   /   suppressed pistol");
            return;
        }
        foreach (var cell in LabCells)
        {
            if (labInfinite || !SecurityDisabled || !LabPickup(cell,"Collect pistol ammo   /   +3",interact)) continue;
            labSpare += LabCellCapacity;
            LabMessage("+3   /   pistol ammo");
            return;
        }

        if (TryLabExecution()) return;
        foreach (var bot in LabDrones)
        {
            if (!Alive(bot) || bot.ActorHiddenInGame || !AimAt(bot,160,.9)) continue;
            // The lens is on local -X. The lit back panel follows local +X, including rotated drones.
            var towardPlayer = player!.ActorLocation - bot.ActorLocation;
            towardPlayer.Z = 0;
            var back = MathLibrary.GetForwardVector(new FRotator(0,bot.ActorRotation.Yaw,0));
            bool behind = towardPlayer.Length() > 1 && FVector.Dot(back,towardPlayer) >= .65 * towardPlayer.Length();
            bool ready = labLow && player.IsCrouched && !player.CharacterMovement.IsFalling();
            PromptText = !behind ? "Move behind the drone" : !ready ? "[CTRL]  Sneak" : "[F]  Silent takedown";
            if (behind && ready && LabPress("F"))
            {
                BeginLabTakedown(bot);
                return;
            }
            break;
        }

        LabUseWeapon(usePressed);
    }

    private void LabUseWeapon(bool usePressed)
    {
        if (LabFistsEquipped || LabSwitching || LabReloading || labRecharge > 0 || !usePressed) return;
        bool disc = LabBladeEquipped;
        if (disc && !LabWantsFocus) return;
        if (!disc && (!HasGun || Ammo == 0)) { LabMessage("Empty   /   collect a floor pickup"); return; }
        if (disc)
        {
            BeginLabThrow();
        }
        else
        {
            controller!.GetPlayerViewPoint(out var eye, out var view);
            var forward = LabHushDirection(view);
            labRecharge = .22f;
            labPistolFeedback = LabPistolBeat;
            var end = eye + forward * 4200;
            bool contact = SystemLibrary.LineTraceByChannel(eye,end,ETraceTypeQuery.TraceTypeQuery1,false,
                labDiscIgnore,EDrawDebugTrace.None,out var hit,true);
            AActor? target = contact ? hit.Actor : null;
            if (contact) end = (FVector)hit.ImpactPoint - forward * 5;
            Ammo--;
            if (labHushCue?.Value is { } cue) UGameplayStatics.PlaySound2D(cue,.43f);
            if (FeedbackShape is not null && PlayerTracerMaterial is not null)
            {
                labHushEnd = end;
                labHushStreak = CreateEffect(end,PlayerTracerMaterial);
                ExpireEffect(labHushStreak,.055f);
            }
            if (target is not null && target==labSentry) ShootLabSentry(hit,forward);
            else LabTag(target);
        }
    }

    private void BeginLabTakedown(AActor target)
    {
        labTakeTarget = target;
        labTakePose = target.ActorTransform;
        labTakeTime = labAction = labInspect = 0;
        player!.CharacterMovement.StopMovementImmediately();
        player.StopJumping();
        controller!.IgnoreMoveInput = true;
        controller.IgnoreLookInput = true;
        PromptText = "";
        if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],.34f);
    }

    private void AdvanceLabTakedown(float delta)
    {
        var target = labTakeTarget!;
        if (!Alive(target) || target.ActorHiddenInGame || (!labPinning && !labStabbing && !player!.IsCrouched)
            || player!.CharacterMovement.IsFalling())
        {
            EndLabTakedown();
            return;
        }
        double previous = ExecutingSentry ? labTakeTime : LabTakePhase;
        labTakeTime = Math.Min(LabTakeLength, labTakeTime + delta);
        double t = LabTakePhase;
        if (labStabbing) { AdvanceLabRiposte(previous,labTakeTime); return; }
        if (RearExtraction) { AdvanceRearExtraction(previous,labTakeTime); return; }
        if (GroundExtraction) { AdvanceGroundExtraction(previous,labTakeTime); return; }
        if (labPinning) { AdvanceLabPin(previous,labTakeTime); return; }
        double press = RampLab(t,.34,.61);
        double settle = RampLab(t,.61,.84);
        var pose = labTakePose;
        var angle = new FRotator(pose.Rotation);
        angle.Pitch -= 17 * press - 5 * settle;
        angle.Roll += 16 * press;
        var center = pose.Location;
        center.Z -= 24 * press - 5 * settle;
        target.SetActorLocationAndRotation(center,angle,false,out _,true);
        if (previous < .4 && t >= .4)
        {
            labBackLights[target].SetVisibility(false);
            bodyMotion?.Impulse(.68);
            if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[4],.3f,1.15f);
        }
        if (t < 1) return;
        LabTag(target);
        EndLabTakedown();
    }

    private void EndLabTakedown(bool resetting = false)
    {
        if (labTakeTarget is null) return;
        if (ExecutingSentry)
        {
            if (Alive(controller)) controller!.ControlRotation = labCutView;
            if (labStabbing) EndLabRiposte(resetting);
            else if (!resetting && Alive(labSentry))
            {
                bool torn = GroundExtraction ? labTakeTime>=GroundTear : labPinning ? labTakeTime>=PinTear : labTakeTime>=TearAt;
                if (torn) FinishLabExtraction();
                else if (labPinning) CancelLabPin();
                else labSentry!.SetActorTransform(labTakePose,false,out _,true);
            }
            labPinning = labStunLift = false;
        }
        else if (Alive(labTakeTarget))
        {
            labTakeTarget.SetActorTransform(labTakePose,false,out _,true);
            labBackLights[labTakeTarget].SetVisibility(true);
        }
        labTakeTarget = null;
        labTakeTime = 0;
        if (!Alive(controller)) return;
        controller!.IgnoreMoveInput = false;
        controller.IgnoreLookInput = false;
    }

    private bool LabPickup(AActor item, string label, bool pressed)
    {
        if (!Alive(item) || item.ActorHiddenInGame || !AimAt(item,295,.95)) return false;
        // Keep the combined tap / hold hint when a blade overlaps the ragdoll.
        if (item!=LabDisc || PromptText.Length==0) PromptText = "[E]  " + label;
        if (!pressed) return false;
        item.ActorHiddenInGame = true;
        item.ActorEnableCollision = false;
        // The left-hand reach belongs to the reader and blade pickups only.
        if (item == LabReceiver || item == LabDisc) labAction = .28f;
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.48f);
        return true;
    }

    private void LabTag(AActor? target)
    {
        if (!Alive(target) || !LabDrones.Contains(target!) || target!.ActorHiddenInGame) return;
        target.ActorHiddenInGame = true;
        target.ActorEnableCollision = false;
        LabPulse = .2f;
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.4f);
        LabMessage("Training drone offline");
    }

    private void TickLabEquipment(float delta)
    {
        bool focus = LabWantsFocus;
        labFocus = Math.Clamp(labFocus + (focus ? 6 : LabSwitching ? -10 : -6)*delta,0,1);
        labPistolFeedback = Math.Max(0,labPistolFeedback-delta);
        TickLabThrow(delta);
    }
}

public partial class ARegionHUD
{
    private void DrawLabLockPoint(ARegionLoopDirector stage)
    {
        var p=Project(stage.LabLockPoint,true);
        float x=(float)p.X/unit, y=(float)p.Y/unit;
        Dot(x,y,9,shadow);
        Dot(x,y,6.5f,white);
    }

    private void DrawLabCounter(ARegionLoopDirector stage,float fraction)
    {
        // An exposure kick decays into a warm, quiet frame. Only the response cue remains.
        float flash = MathF.Pow(fraction,13);
        Box(0,0,viewW,viewH,new FLinearColor(.93f,.39f,.095f,.075f+.24f*flash));
        float x = viewW*.5f, y = viewH*.753f;
        float width = 160*fraction;
        var copper = new FLinearColor(1,.71f,.35f,1);
        if (stage.LabInterruptCounter) DrawLabBreakArc(stage);
        DrawLabClash(stage);
        Center(stage.LabInterruptCounter ? "INTERRUPT" : "PERFECT BLOCK",y-39,22,copper);
        Center(stage.PromptText,y,32,white);
        Box(x-160,y+28,320,5,shadow);
        Box(x-width,y+28,2*width,5,copper);
    }

    private void DrawMotionLab(ARegionLoopDirector stage)
    {
        if (!stage.Initialized)
        {
            if (!string.IsNullOrEmpty(stage.FailureText)) Center(stage.FailureText,viewH/2,32,coral);
            return;
        }
        if (stage.LabSettingsOpen)
        {
            DrawLabSettings(stage);
            return;
        }
        if (stage.LabWheelOpen && stage.LabWheelSheet is { } sheet)
        {
            DrawLabWheel(stage,sheet);
            return;
        }
        bool remote = stage.RemoteActive;
        var tint = remote ? amber : mint;
        bool hush = !stage.CarryingLabSentry && !remote && !stage.LabSwitching && stage.LabTool==3 && stage.HasGun;
        float shade = Math.Max(stage.LabShade,stage.LabScanning ? .34f : hush ? .24f*stage.LabAim : 0);
        if (shade>0 && stage.LabEdge is { } edge)
            DrawTexture(edge,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,1,1,shade));
        float counter = stage.LabCounterFraction;
        if (counter>0)
        {
            DrawLabCounter(stage,counter);
            if (stage.LabTargetLocked) DrawLabLockPoint(stage);
            DrawLabHealth(stage);
            return;
        }
        ShadeEdge(false);
        ShadeEdge(true);
        if (stage.ExecutingSentry)
        {
            float border = viewH*.037f*stage.LabCutWeight;
            var ink = new FLinearColor(.003f,.004f,.006f,1);
            Box(0,0,viewW,border,ink);
            Box(0,viewH-border,viewW,border,ink);
            return;
        }
        if (!remote)
        {
            DrawLabInjury(stage);
            DrawLabPunch(stage);
            DrawLabBreakArc(stage);
            DrawLabClash(stage);
            if (stage.Health<100)
            {
                float width = Math.Clamp(stage.Health,0,100)*2;
                Box(46,134,200,6,shadow);
                Box(46,134,width,6,stage.Health<=30 ? coral : mint);
                Label($"{stage.Health:0} HP",258,143,19,white);
            }
            if (stage.Health is >0 and <=30 && stage.LabStagger<=0)
                Center("LOW HEALTH",viewH*.69f,21,coral);
            if (stage.LabStagger>0)
            {
                // Keep the rear damage pointer clear of the recovery meter.
                float y=viewH*.715f;
                Center("GUARD BROKEN",y,24,coral);
                Box(viewW*.5f-72,y+18,144*stage.LabStagger,4,coral);
            }
        }
        bool showHealth=DrawLabHealth(stage);
        bool inFight=showHealth && stage.LabTool==2 && !stage.LabScanning && !stage.LabSwitching;
        if (!inFight)
        {
            if (!showHealth) DrawLabEye(stage);
            Stroke(46,36,46,110,tint,3);
            Label(remote ? (stage.LabPuckRemote ? "POCKET CAM    /    LIVE" : "CAM  01    /    LIVE") : stage.LabScanning ? "SIGNAL KEY    /    SCAN" : "STAGE  03    /    MOVEMENT",66,50,22,tint);
            Label(remote ? "Mouse to pan    /    Q to disconnect" : stage.LabScanning ? (stage.LabPuckScan ? "Pocket camera" : "Overhead camera") : stage.LabObjective,66,90,29,white);
            string state = remote ? "LINKED" : $"{stage.LabStance}    {stage.LabSpeed / 100:0.0} m/s";
            Label(state,viewW-48-WidthOf(state,25),52,25,tint);
        }
        if (remote)
        {
            Outline(28,24,viewW-56,viewH-48,amber,16);
            Center(stage.LabPuckRemote ? "POCKET CAM   /   OBSERVE" : stage.SecurityDisabled ? "GATE OPEN" : "REMOTE",viewH-60,24,amber);
        }
        else if (stage.CarryingLabSentry)
        {
            if (stage.LabStance=="CARRY") Key("E","Put down sentry",46,viewH-56);
        }
        else if (!inFight)
        {
            string melee = stage.LabDiscReady ? "Blade  1" : stage.LabInFlight ? "Fists  /  Blade in flight" : "Fists  /  Recover blade";
            string rounds = stage.HasGun ? stage.LabAmmoReadout : "LOCKED";
            if (hush || stage.LabInfinite)
            {
                string supply = (hush ? "[R]  Reload      " : "") + (stage.LabInfinite ? "[I]  Infinite ON" : "[I]  Infinite OFF");
                Label(supply,viewW-48-WidthOf(supply,22),95,22,stage.LabInfinite ? amber : mint);
            }
            float x = Key("1/2",melee,46,viewH-56,28,stage.LabTool==2);
            x = Key("3","HUSH  " + rounds,x,viewH-56,28,stage.LabTool==3);
            if (stage.LabLinked) x = Key(stage.LabPuckOut ? "CAM" : "Q",stage.LabPuckAction,x,viewH-56);
            x = Key("TAB","Hold for gear",x,viewH-56);
            Key("O","Settings",x,viewH-56);
            int seconds = stage.LabSentryCountdown;
            if (seconds>=0)
            {
                string timer = seconds==0 ? "SENTRY   /   Clear spawn" : $"SENTRY   /   {seconds}s";
                Label(timer,viewW-48-WidthOf(timer,22),viewH-97,22,amber);
            }
            string tally = $"DRONES   {stage.LabOffline} / {stage.LabDrones.Count}";
            Label(tally,viewW-48-WidthOf(tally,23),viewH-55,23,mint);
        }
        float cx = viewW/2, cy = viewH/2;
        if (stage.LabSignalLocked) DrawLabSignal(stage);
        if (hush && stage.LabReloading)
        {
            Box(66,122,246,6,shadow);
            Box(66,122,246*(float)stage.LabSwapPhase,6,mint);
        }
        else if (hush)
            DrawLabHushReticle(stage,cx,cy);
        else if (stage.LabTargetLocked)
            DrawLabLockPoint(stage);
        else
        {
            Dot(cx,cy,4,shadow);
            Dot(cx,cy,2.5f,white);
            if (stage.LabPulse > 0 || stage.LabPanelInSight)
                Outline(cx-15,cy-15,30,30,tint,8);
        }
        bool warning=inFight && stage.ShowingLabPunch;
        float promptY=warning ? viewH-105 : viewH*(inFight ? .78f : .63f);
        if (!stage.LabSignalLocked && !string.IsNullOrEmpty(stage.PromptText)) Center(stage.PromptText,promptY,27,white);
        float progress = Math.Max(stage.LabPinFraction,stage.LabCarryFraction);
        if (progress>0)
        {
            Box(cx-104,promptY+35,208,4,shadow);
            Box(cx-104,promptY+35,208*progress,4,amber);
        }
        if (stage.LabToast.Length>0 && !stage.LabReloading && (!inFight || stage.LabToast!="STAGE  03   /   motion test"))
            Center(stage.LabToast,viewH-(warning ? 60 : 123),24,mint);
        if (stage.LabControls)
        {
            Box(cx-365,cy-246,730,492,shadow);
            string[] lines = {"HOLD TAB   /   GEAR      RMB   /   ABILITIES","W + HOLD SHIFT   Sprint forward",
                "CTRL    Sneak    /    slide while sprinting","SPACE    Jump    /    vault or climb at a ledge",
                "E    Use / finish    F    Crouched rear takedown","Q    Throw cam / disconnect    E    Hack camera",
                "HOLD E   Recover cam     H   Attack prompts",
                "1 / 2  Melee    3  HUSH    LMB  Slash / jab",
                "ALT  Guard     Parry the last hit to counter",
                "BLUE  Attack or guard    RED  Time your guard",
                "RMB + LMB  Throw    E  Recover blade",
                "HOLD E  Carry    E  Drop    MMB  Target lock",
                "R    Reload    /    I    Toggle infinite reserve","O    Settings       BACKSPACE    Reset stage"};
            for (int row=0;row<lines.Length;row++) Center(lines[row],cy-216+36*row,24,row==0 ? mint : white);
        }
    }
}
