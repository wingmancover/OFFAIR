using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private float labDiscTime, labDiscDuration, labFocus;
    private FVector labDiscStart, labDiscEnd;
    private AActor? labContact;
    private AActor? labTakeTarget;
    private FTransform labTakePose;
    private const double LabTakeDuration = .84;
    private double labTakeTime;
    private double LabTakePhase => labTakeTime / LabTakeDuration;
    internal bool LabFocus => labFocus > .3;
    internal bool LabInFlight => labDiscTime > 0;
    internal bool LabPanelInSight { get; private set; }

    private void ResetLabEquipment()
    {
        HideLabProps();
        LabPanelInSight = false;
        labDiscTime = labFocus = 0;
        labContact = null;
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

    private void LabInteract(bool interact, bool link)
    {
        if (LabPress("One")) LabTool = 1;
        if (LabPress("Two")) LabTool = 2;
        if (LabPress("Three"))
        {
            if (HasGun) LabTool = 3;
            else LabMessage("Simulator at the far end of the stage");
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
            LabDiscReady = true;
            LabMessage("Training blade recovered");
            return;
        }
        if (SecurityDisabled && !HasGun && LabPickup(LabUnlock,"Take range simulator",interact))
        {
            HasGun = true;
            LabTool = 3;
            LabMessage("Simulator ready   /   collect cells");
            return;
        }
        foreach (var cell in LabCells)
        {
            if (!SecurityDisabled || !LabPickup(cell,"Collect 3 rounds",interact)) continue;
            Ammo += 3;
            LabMessage("+3   /   range rounds");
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

        if (LabTool == 1 || labRecharge > 0 || !LabPress("LeftMouseButton")) return;
        bool disc = LabTool == 2;
        if (disc && !LabDiscReady) { LabMessage("Recover the marked blade first"); return; }
        if (!disc && (!HasGun || Ammo == 0)) { LabMessage("Empty   /   collect a floor pickup"); return; }
        controller!.GetPlayerViewPoint(out var eye, out var view);
        var forward = MathLibrary.GetForwardVector(view);
        var end = eye + forward * (disc ? 1350 : 4200);
        bool contact = SystemLibrary.LineTraceByChannel(eye,end,ETraceTypeQuery.TraceTypeQuery1,false,
            new List<AActor>{player!,LabDisc},EDrawDebugTrace.None,out var hit,true);
        AActor? target = contact ? hit.Actor : null;
        if (contact) end = (FVector)hit.ImpactPoint - forward * 5;
        labRecharge = disc ? .45f : .22f;
        labAction = .28f;
        bodyMotion?.Impulse(disc ? .25 : .47);
        if (disc)
        {
            LabDiscReady = false;
            labDiscStart = eye + forward * 24 + new FVector(0,0,-10);
            labDiscEnd = end;
            labContact = target;
            labDiscTime = labDiscDuration = (float)Math.Clamp((end-eye).Length()/1950,.09,.72);
            LabDisc.SetActorLocation(labDiscStart,false,out _,true);
            LabDisc.ActorHiddenInGame = false;
            if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],.4f,1.3f);
        }
        else
        {
            Ammo--;
            if (RelayCue is not null) UGameplayStatics.PlaySound2D(RelayCue,.6f,1.65f);
            if (FeedbackShape is not null && PlayerTracerMaterial is not null)
            {
                var begin = eye + forward * 60 + new FVector(0,0,-12);
                var streak = CreateEffect(begin,PlayerTracerMaterial);
                streak.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(begin,end),(begin+end)*.5,
                    new FVector((end-begin).Length()/100,.017,.017)),false,out _,true);
                ExpireEffect(streak,.055f);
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
        labAction = .28f;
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
        bool focus = !RemoteActive && !labClimbing && labTakeTarget is null && !LabSliding && LabTool != 1
            && controller!.IsInputKeyDown(new FKey("RightMouseButton"));
        labFocus = Math.Clamp(labFocus + (focus ? 1 : -1)*delta*6,0,1);
        if (!LabInFlight) return;
        labDiscTime = Math.Max(0,labDiscTime-delta);
        double progress = 1 - labDiscTime/labDiscDuration;
        var position = labDiscStart + (labDiscEnd - labDiscStart)*progress;
        if (labDiscTime == 0)
        {
            LabTag(labContact);
            labContact = null;
            position.Z = Math.Max(22,position.Z);
            if (SystemLibrary.LineTraceByChannel(position,position-new FVector(0,0,4000),ETraceTypeQuery.TraceTypeQuery1,
                false,new List<AActor>{player!,LabDisc},EDrawDebugTrace.None,out var hit,true))
                position = (FVector)hit.ImpactPoint + new FVector(0,0,13);
            if (position.Z < 0 || position.Z > 210)
                position = new FVector(labDiscStart.X,labDiscStart.Y,18);
        }
        LabDisc.SetActorLocationAndRotation(position,new FRotator(0,progress*720,0),false,out _,true);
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
        bool remote = stage.RemoteActive;
        var tint = remote ? amber : mint;
        if (stage.LabShade > 0 && stage.LabEdge is { } edge)
            DrawTexture(edge,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,1,1,stage.LabShade));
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
            string rounds = stage.HasGun ? stage.Ammo.ToString("00") : "LOCKED";
            float x = Key("1","Hands",46,viewH-56,28,stage.LabTool==1);
            x = Key("2","Blade  " + disc,x,viewH-56,28,stage.LabTool==2);
            x = Key("3","Range  " + rounds,x,viewH-56,28,stage.LabTool==3);
            Key("TAB","Controls",x,viewH-56);
            string tally = $"DRONES   {stage.LabOffline} / {stage.LabDrones.Count}";
            Label(tally,viewW-48-WidthOf(tally,23),viewH-55,23,mint);
        }
        float cx = viewW/2, cy = viewH/2;
        Dot(cx,cy,4,shadow);
        Dot(cx,cy,2.5f,white);
        if (stage.LabPulse > 0 || stage.LabPanelInSight || stage.LabFocus)
            Outline(cx-15,cy-15,30,30,tint,8);
        if (!string.IsNullOrEmpty(stage.PromptText)) Center(stage.PromptText,viewH*.63f,27,white);
        if (stage.LabToast.Length>0) Center(stage.LabToast,viewH-123,24,mint);
        if (stage.LabControls)
        {
            Box(cx-365,cy-200,730,400,shadow);
            string[] lines = {"TEST STAGE     /     TAB TO CLOSE","WASD    Move       SHIFT    Hold to sprint",
                "CTRL    Sneak    /    slide while sprinting","SPACE    Jump    /    vault or climb at a ledge",
                "E    Pick up / operate     F    Sneak behind drone","Q    Link camera    /    return to body",
                "1  2  3    Select       LMB    Use       RMB    Focus","BACKSPACE    Reset stage"};
            for (int row=0;row<lines.Length;row++) Center(lines[row],cy-161+46*row,25,row==0 ? mint : white);
        }
    }
}
