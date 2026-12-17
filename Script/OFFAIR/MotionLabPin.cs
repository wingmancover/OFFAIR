using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The stun belongs to this living sentry. It never starts the respawn timer.
    private const double StunSeconds = 3.2, PinSeconds = 2.52, PinImpact = .34;
    private double labStun;
    private FVector labStunOrigin;
    private bool labPinQueued, labPinning, labStunLift;
    internal float LabPinFraction { get; private set; }

    private void StunLabSentry(bool uppercut)
    {
        labStunLift = uppercut;
        labAssisting = false;
        labStunOrigin = labSentry!.ActorLocation;
        labStun = StunSeconds;
        labPunchSide = 0;
        labPunchTime = labFlinch = 0;
        labPinQueued = labClosing = labFollowUp = labParryArmed = false;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            "/Game/Characters/Mannequins/Anims/Death/MM_Death_Front_01.MM_Death_Front_01"),false);
        labManny.Stop();
    }

    private bool CanPinLabSentry()
    {
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || labTakeTarget is not null
            || RemoteActive || LabScanning || LabSwitching || LabReloading || LabThrowing || LabInFlight
            || labClimbing || LabSliding || labInspect>0 || labAction>0) return false;
        var to = labStunOrigin-player!.ActorLocation;
        if (to.Z is < -165 or > -30) return false;
        to.Z = 0;
        if (to.Length() is < 1 or > 165) return false;
        var eye = bodyEye!.GetSocketLocation(default);
        var aim = MathLibrary.GetForwardVector(controller!.ControlRotation);
        var chest = labStunOrigin+new FVector(0,0,132);
        if (FVector.Dot(FVector.Normalize(chest-eye),aim)<.76) return false;
        var ignore = new List<AActor>{player,labSentry};
        if (SystemLibrary.LineTraceByChannel(eye,chest,ETraceTypeQuery.TraceTypeQuery1,
            false,ignore,EDrawDebugTrace.None,out _,true)) return false;
        return HasLabFallSpace(labStunOrigin,FVector.Normalize(to),ignore);
    }

    private bool HasLabFallSpace(FVector origin,FVector direction,List<AActor> ignore)
    {
        // Leave space for the shoulders and head to go down on the far side.
        var start = origin+new FVector(0,0,36);
        return !SystemLibrary.SphereTraceByChannel(start,start+direction*108,30,
            ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true);
    }

    private void TickLabStun(double delta,bool pressed,bool available)
    {
        LabPinFraction = 0;
        if (labStun<=0) return;
        if (!Alive(labSentry))
        {
            labStun = 0;
            labPinQueued = false;
            return;
        }
        if (LabSettingsOpen) { labPinQueued = false; return; }
        var guard = labSentry!;
        double age = StunSeconds-labStun;
        // Preserve the uppercut's lift without releasing the rig into ragdoll.
        if (labStunLift && age<.5)
        {
            double sample = age+delta;
            double rise = RampLab(sample,0,.14)-RampLab(sample,.14,.45);
            guard.SetActorLocation(labStunOrigin+new FVector(0,0,34*rise),false,out _,true);
        }
        double slump = (labStunLift ? RampLab(age,.12,.46) : RampLab(age,0,.20))
            *(1-RampLab(age,StunSeconds-.18,StunSeconds));
        labManny!.SetPosition((float)(.17*slump),false);
        labStun = Math.Max(0,labStun-delta);
        if (labStun<=0)
        {
            labPinQueued = false;
            IdleLabSentry();
            labPunchTime = -.3;
            return;
        }

        if (!available || !CanPinLabSentry())
        {
            labPinQueued = false;
            return;
        }
        LabPinFraction = (float)(labStun/StunSeconds);
        PromptText = "[E]  Execute   /   Pin and tear out core";
        // Accept a fresh tap during hit recovery, rechecking the target until landing.
        labPinQueued |= pressed;
        if (!labPinQueued || labStrikeSide!=0 || player!.CharacterMovement.IsFalling()) return;
        var direction = labStunOrigin-player.ActorLocation;
        direction.Z = 0;
        ClearLabFight();
        labStun = LabPinFraction = 0;
        labPinQueued = false;
        labPinning = true;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        BeginLabExecution(guard,FVector.Normalize(direction));
    }

    private void CancelLabPin()
    {
        labSentry!.SetActorTransform(labTakePose,false,out _,true);
        labSentryBody!.CollisionEnabled = ECollisionEnabled.QueryOnly;
        IdleLabSentry();
        labPunchTime = -.45;
    }

    private void PosePinnedSentry(double previous,double t)
    {
        var mesh = labManny!;
        double turn = RampLab(t,.095,.273);
        double drive = RampLab(t,.19,PinImpact);
        if (previous<.18 && t>=.18)
        {
            mesh.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/Characters/Mannequins/Anims/Death/MM_Death_Back_01.MM_Death_Back_01"),false);
            mesh.Stop();
        }
        mesh.SetPosition((float)(t<.18 ? .17*(1-RampLab(t,.095,.18)) : .3*drive),false);

        // Manny faces local +Y. Turn the stunned torso away, then drive it forward
        // around the feet. Compensate for the forward travel baked into the fall.
        var start = new FRotator(labTakePose.Rotation).Yaw;
        double sweep = Math.IEEERemainder(MathLibrary.MakeRotFromX(labCutForward).Yaw-90-start,360);
        var yaw = new FRotator(0,start+turn*sweep,0);
        var angle = yaw.ToQuaternion*FQuat.CreateFromAxisAngle(new FVector(1,0,0),-1.12*drive);
        var root = InCut(-66*drive,Math.Sign(sweep)*9*Math.Sin(turn*Math.PI),23*drive);
        labSentry!.SetActorLocationAndRotation(root,new FRotator(angle),false,out _,true);
        if (previous<PinImpact && t>=PinImpact)
        {
            bodyMotion?.Impulse(.92);
            if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.65f,.66f);
        }
    }

    private void PinLabView(double t,double yank,ref double weight,ref FVector close,ref FVector point,out double roll)
    {
        double turn = RampLab(t,.085,.265);
        double drive = RampLab(t,.19,PinImpact);
        double impact = RampLab(t,.31,.346)-RampLab(t,.346,.398);
        weight = RampLab(t,0,.14)-RampLab(t,.74,1);
        close = InCut(-75+13*turn+90*drive-9*yank,-8-14*Math.Sin(turn*Math.PI),
            150-7*turn-50*drive-7*impact+13*yank);
        double follow = RampLab(t,.19,.27)-RampLab(t,.32,.37);
        point = InCut(6+60*drive,0,136-101*drive+6*yank+14*follow);
        roll = -8*Math.Sin(turn*Math.PI)+6*impact;
    }

    private void PinLabHands(double t,int side,ref double reach,ref double close,ref double blend,ref FVector contact)
    {
        bool left = side<0;
        reach = RampLab(t,left ? .01 : .025,left ? .105 : .13);
        blend = reach*(1-RampLab(t,left ? .50 : .79,left ? .68 : .94));
        double grab = RampLab(t,.085,.14);
        double shift = left ? 0 : RampLab(t,.30,.396);
        close = grab*(left ? 1 : .48)*(1-shift)+RampLab(t,.365,.426);
        var shoulder = labManny!.GetSocketLocation("spine_05")+labCutRight*(side*15)
            -labCutForward*6+new FVector(0,0,9);
        contact = shoulder+(contact-shoulder)*shift;
    }
}
