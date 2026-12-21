using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double ExecuteSeconds=1.02, FinishContact=.58;
    private bool labRearFinish;
    private FRotator labCutView;
    private FVector finishAxis, finishShoulder, finishHead;
    private double FinishGrip => RampLab(labTakeTime,.03,.25)-RampLab(labTakeTime,FinishContact,.82);
    private double FinishDrive => RampLab(labTakeTime,.39,FinishContact)-RampLab(labTakeTime,.63,.94);

    // A tap only belongs to melee when a real, unobstructed opponent is in reach.
    private bool CanReachLabGuard()
    {
        if (labHammerCombo || labHammerRising || LabClashActive || !Alive(labSentry) ||
            labSentry!.ActorHiddenInGame || labSentryDown || labTakeTarget is not null ||
            RemoteActive || LabScanning || LabSwitching || LabReloading || labCasting ||
            labClimbing || LabSliding || labInspect>0 || labAction>0 || LabControls ||
            player!.CharacterMovement.IsFalling() || LabDazed || labStrikeSide!=0 && labStrikeAge<LabStrikeContact)
            return false;
        var to=labSentry.ActorLocation-player.ActorLocation;
        if (to.Z is < -165 or > -30) return false;
        to.Z=0;
        if (to.Length() is < 1 or > 142) return false;
        var eye=bodyEye!.GetSocketLocation(default);
        var chest=labManny!.GetSocketLocation("spine_04");
        return FVector.Dot(FVector.Normalize(chest-eye),MathLibrary.GetForwardVector(controller!.ControlRotation))>.81
            && ClearLabSight(eye,chest);
    }

    private bool TryLabGrapple()
    {
        if (!CanReachLabGuard()) return false;
        if (LabGuardFinishable)
        {
            BeginLabFinish(false);
            return true;
        }
        if (!LabMeleeEquipped || !LabGuardAggressive || labCounterStrike || labFlinch>0) return false;
        var delta=player!.ActorLocation-labSentry!.ActorLocation;
        delta.Z=0;
        if (!InGuardArc(delta)) return false;
        if (LabSentryGuarding) BeginLabBreak(delta.Length());
        else
        {
            // A bad grab leaves the player open. Never cancel a committed enemy blow.
            labStrikeSide=0;
            labReadyTime=0;
            ClearLabSlip();
            SetLabGuardStun(.28);
            StartLabImpact(LabImpact.Rebound,-1);
            player.LaunchCharacter(FVector.Normalize(delta)*245,true,false);
            if (labPunchSide==0 && AdaptiveGuard) Tactic(Duel.Reply);
            LabMessage("Grab evaded",.35f);
        }
        return true;
    }

    private void BeginLabFinish(bool rear)
    {
        ClearLabFight();
        ClearDuel();
        labPunchSide=0;
        labPunchTime=labFlinch=0;
        labClosing=false;
        labRearFinish=rear;
        labCutView=controller!.ControlRotation;
        var to=labSentry!.ActorLocation-player!.ActorLocation;
        to.Z=0;
        finishAxis=FVector.Normalize(to);
        IdleLabSentry();
        BeginLabTakedown(labSentry);
        UpdateFinishContacts();
    }

    private void UpdateFinishContacts()
    {
        var mesh=labManny!;
        var left=mesh.GetSocketLocation("upperarm_l");
        var right=mesh.GetSocketLocation("upperarm_r");
        var across=FVector.Cross(new FVector(0,0,1),finishAxis);
        finishShoulder=(FVector.Dot(left-right,across)<0 ? left : right)+new FVector(0,0,5);
        finishHead=LabGuardHead-finishAxis*8;
    }

    private void AdvanceLabFinish(double previous,double t)
    {
        if (!labSentryDown) UpdateFinishContacts();
        if (previous<.36 && t>=.36 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.48f,.82f);
        if (previous<FinishContact && t>=FinishContact)
        {
            StartLabSparks(finishHead,finishAxis);
            bodyMotion?.Impulse(1.1);
            if (labUpperCue?.Value is { } hit) UGameplayStatics.SpawnSound2D(hit,.92f,.86f);
            DropLabSentry(finishAxis);
        }
        if (t>=ExecuteSeconds) EndLabTakedown();
    }

    private void ApplyLabExecutionView(ref FVector offset)
    {
        double t=labTakeTime;
        double follow=RampLab(t,.02,.32)-RampLab(t,.66,ExecuteSeconds);
        double load=RampLab(t,.22,.39)-RampLab(t,.39,FinishContact);
        var look=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),finishHead-new FVector(0,0,11));
        var view=labCutView;
        view.Pitch+=Math.IEEERemainder(look.Pitch-view.Pitch,360)*follow;
        view.Yaw+=Math.IEEERemainder(look.Yaw-view.Yaw,360)*follow;
        view.Roll+=4*load-3*FinishDrive;
        controller!.ControlRotation=view;
        offset+=finishAxis*(9*FinishDrive-4*load);
        offset.Z+=labRearFinish ? 13*follow : -3*FinishGrip;
        bodyEye!.FieldOfView-=(float)(6*follow);
    }

    private LabHand PoseLabExecution(LabHand pose,int side)
    {
        if (side<0) return new LabHand(new FVector(22+9*FinishGrip,15,-14+10*FinishGrip),
            .1,.8*(1-FinishGrip),.5,0,0,0);
        double wind=RampLab(labTakeTime,.12,.39)*(1-FinishDrive);
        return new LabHand(new FVector(20-6*wind+14*FinishDrive,15+11*wind-9*FinishDrive,-13+12*FinishDrive),
            .03,0,.7,1,0,0);
    }

    private void SeatLabFinish()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var eye=bodyEye!.GetSocketLocation(default);
        var rotation=controller!.ControlRotation.ToQuaternion;
        void Seat(FName top,FName knuckle,FVector world,double weight)
        {
            if (weight<=0) return;
            var local=LabRipostePoint(world,35);
            local.Y=Math.Clamp(local.Y,-27,27);
            local.Z=Math.Clamp(local.Z,-22,18);
            var shift=eye+rotation.RotateVector(local)-arms.GetBoneLocationByName(knuckle,space);
            arms.SetBoneLocationByName(top,arms.GetBoneLocationByName(top,space)+shift*weight,space);
        }
        Seat("upperarm_l","middle_01_l",finishShoulder,FinishGrip);
        Seat("upperarm_r","middle_01_r",finishHead,FinishDrive);
    }

    private FVector LabRipostePoint(FVector world,double depth)
    {
        var view = controller!.ControlRotation;
        var ray = world-bodyEye!.GetSocketLocation(default);
        double z = Math.Max(12,FVector.Dot(ray,MathLibrary.GetForwardVector(view)));
        double scale = depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
            / (z*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
        return new FVector(depth,FVector.Dot(ray,MathLibrary.GetRightVector(view))*scale,
            FVector.Dot(ray,MathLibrary.GetUpVector(view))*scale);
    }
}
