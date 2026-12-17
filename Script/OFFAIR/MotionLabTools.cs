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
    private double LabTakePhase => labTakeTime / LabTakeDuration;
    internal bool LabFocus => labFocus > .3;
    internal bool LabPanelInSight { get; private set; }

    private void ResetLabEquipment()
    {
        HideLabProps();
        LabPanelInSight = false;
        labFocus = 0;
        ReleaseLabDisc();
    }

    private void LabRemote(bool interact, bool exit)
    {
        if (exit || !Alive(remoteTarget) || !Alive(TutorialCameraTarget))
        {
            LabPanelInSight = false;
            ExitRemote(false);
            return;
        }
        PanTutorialCamera((float)controller!.GetInputVectorKeyState(new FKey("MouseX")).X,
            (float)controller.GetInputVectorKeyState(new FKey("MouseY")).X);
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

    private void LabInteract(bool interact, bool link, bool usePressed)
    {
        if (LabPress("One")) LabTool = 1;
        if (LabPress("Two")) LabTool = 2;
        if (LabPress("Three"))
        {
            if (HasGun) LabTool = 3;
            else LabMessage("HUSH pistol at the far end of the stage");
        }

        bool camera = Alive(TutorialCamera) && Alive(TutorialCameraTarget) && AimAt(TutorialCameraTarget,2900,.988);
        labAtCamera = camera;
        if (camera && LabLinked) PromptText = "[Q]  Link camera";
        if (link)
        {
            if (camera && LabLinked)
            {
                CameraLearned = true;
                labFocus = 0;
                EnterTutorialRemote(TutorialCamera,false);
                return;
            }
            LabMessage(!LabLinked ? "Collect the earpiece + signal key" : "Aim at the overhead camera");
        }

        if (!LabLinked && LabPickup(LabReceiver,"Take earpiece + signal key",interact))
        {
            LabLinked = true;
            labInspect = 1.25f;
            LabMessage("SIGNAL KEY   /   Q to link");
            return;
        }
        if (!LabDiscReady && !LabInFlight && LabPickup(LabDisc,"Recover training blade",interact))
        {
            ReleaseLabDisc();
            CancelLabThrow();
            LabDiscReady = true;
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
                labTakeTarget = bot;
                labTakePose = bot.ActorTransform;
                labTakeTime = labAction = labInspect = 0;
                labAtCamera = false;
                player.CharacterMovement.StopMovementImmediately();
                player.StopJumping();
                controller!.IgnoreMoveInput = true;
                controller.IgnoreLookInput = true;
                PromptText = "";
                if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],.34f);
                return;
            }
            break;
        }

        if (LabTool == 1 || LabReloading || labRecharge > 0 || !usePressed) return;
        bool disc = LabTool == 2;
        if (disc && !LabDiscReady) { LabMessage("Recover the marked blade first"); return; }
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
            LabTag(target);
        }
    }

    private void AdvanceLabTakedown(float delta)
    {
        var target = labTakeTarget!;
        if (!Alive(target) || target.ActorHiddenInGame || !player!.IsCrouched || player.CharacterMovement.IsFalling())
        {
            EndLabTakedown();
            return;
        }
        double previous = LabTakePhase;
        labTakeTime = Math.Min(LabTakeDuration, labTakeTime + delta);
        double t = LabTakePhase;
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

    private void EndLabTakedown()
    {
        if (labTakeTarget is null) return;
        if (Alive(labTakeTarget))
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
        PromptText = "[E]  " + label;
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
        bool focus = !LabReloading && !LabWheelOpen && !RemoteActive && !labClimbing && labTakeTarget is null && !LabSliding
            && (LabTool == 3 || (LabTool == 2 && LabDiscReady))
            && controller!.IsInputKeyDown(new FKey("RightMouseButton"));
        labFocus = Math.Clamp(labFocus + (focus ? 1 : -1)*delta*6,0,1);
        labPistolFeedback = Math.Max(0,labPistolFeedback-delta);
        TickLabThrow(delta);
    }
}

public partial class ARegionHUD
{
    private void DrawMotionLab(ARegionLoopDirector stage)
    {
        if (!stage.Initialized)
        {
            if (!string.IsNullOrEmpty(stage.FailureText)) Center(stage.FailureText,viewH/2,32,coral);
            return;
        }
        if (stage.LabWheelOpen && stage.LabWheelSheet is { } sheet)
        {
            DrawLabWheel(stage,sheet);
            return;
        }
        bool remote = stage.RemoteActive;
        var tint = remote ? amber : mint;
        bool hush = !remote && stage.LabTool==3 && stage.HasGun;
        float shade = Math.Max(stage.LabShade,hush ? .24f*stage.LabAim : 0);
        if (shade>0 && stage.LabEdge is { } edge)
            DrawTexture(edge,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,1,1,shade));
        ShadeEdge(false);
        ShadeEdge(true);
        Stroke(46,36,46,110,tint,3);
        Label(remote ? "CAM  01    /    LIVE" : "STAGE  03    /    MOVEMENT",66,50,22,tint);
        Label(remote ? "Mouse to pan    /    Q to disconnect" : stage.LabObjective,66,90,29,white);
        string state = remote ? "LINKED" : $"{stage.LabStance}    {stage.LabSpeed / 100:0.0} m/s";
        Label(state,viewW-48-WidthOf(state,25),52,25,tint);
        if (remote)
        {
            Outline(28,24,viewW-56,viewH-48,amber,16);
            Center(stage.SecurityDisabled ? "GATE OPEN" : "REMOTE",viewH-60,24,amber);
        }
        else
        {
            string disc = stage.LabDiscReady ? "1" : stage.LabInFlight ? "IN FLIGHT" : "RECOVER";
            string rounds = stage.HasGun ? stage.LabAmmoReadout : "LOCKED";
            if (hush || stage.LabInfinite)
            {
                string supply = (hush ? "[R]  Reload      " : "") + (stage.LabInfinite ? "[I]  Infinite ON" : "[I]  Infinite OFF");
                Label(supply,viewW-48-WidthOf(supply,22),95,22,stage.LabInfinite ? amber : mint);
            }
            float x = Key("1","Hands",46,viewH-56,28,stage.LabTool==1);
            x = Key("2","Blade  " + disc,x,viewH-56,28,stage.LabTool==2);
            x = Key("3","HUSH  " + rounds,x,viewH-56,28,stage.LabTool==3);
            Key("TAB","Hold for gear",x,viewH-56);
            string tally = $"DRONES   {stage.LabOffline} / {stage.LabDrones.Count}";
            Label(tally,viewW-48-WidthOf(tally,23),viewH-55,23,mint);
        }
        float cx = viewW/2, cy = viewH/2;
        if (hush && stage.LabReloading)
        {
            Box(66,122,246,6,shadow);
            Box(66,122,246*(float)stage.LabSwapPhase,6,mint);
        }
        else if (hush)
            DrawLabHushReticle(stage,cx,cy);
        else
        {
            Dot(cx,cy,4,shadow);
            Dot(cx,cy,2.5f,white);
            if (stage.LabPulse > 0 || stage.LabPanelInSight || stage.LabFocus)
                Outline(cx-15,cy-15,30,30,tint,8);
        }
        if (!string.IsNullOrEmpty(stage.PromptText)) Center(stage.PromptText,viewH*.63f,27,white);
        if (stage.LabToast.Length>0 && !stage.LabReloading) Center(stage.LabToast,viewH-123,24,mint);
        if (stage.LabControls)
        {
            Box(cx-365,cy-223,730,446,shadow);
            string[] lines = {"TAP TAB   /   CLOSE      HOLD TAB   /   GEAR","WASD    Move       SHIFT    Hold to sprint",
                "CTRL    Sneak    /    slide while sprinting","SPACE    Jump    /    vault or climb at a ledge",
                "E    Pick up / operate     F    Sneak behind drone","Q    Link camera    /    return to body",
                "1  Hands    2  Blade    3  HUSH    LMB  Use    RMB  Aim",
                "R    Reload    /    I    Toggle infinite reserve","BACKSPACE    Reset stage"};
            for (int row=0;row<lines.Length;row++) Center(lines[row],cy-184+46*row,25,row==0 ? mint : white);
        }
    }
}
