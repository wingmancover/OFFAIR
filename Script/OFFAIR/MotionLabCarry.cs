using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double CarryHold = .65, LiftTime = .62, LowerTime = .43;
    private enum CarryPhase { Free, Lifting, Shoulder, Lowering }
    private CarryPhase labCarry;
    private double labHoldTime, labCarryTime;
    private FVector labLiftStart, labLanding, labLowerStart;
    private double labLowerYaw;
    private FQuat labLiftFacing;
    private bool labMovedSentry, labCarriedKnife;
    internal bool CarryingLabSentry => labCarry!=CarryPhase.Free;
    private bool LabCarryBusy => CarryingLabSentry || labHoldTime>0;
    internal float LabCarryFraction => (float)Math.Min(1,labHoldTime/CarryHold);
    private string? LabCarryStance => labCarry switch
    {
        CarryPhase.Lifting => "LIFT",
        CarryPhase.Shoulder => "CARRY",
        CarryPhase.Lowering => "LOWER",
        _ => null
    };

    private void ClearLabCarry()
    {
        labCarry = CarryPhase.Free;
        labHoldTime = labCarryTime = 0;
        labMovedSentry = labCarriedKnife = false;
    }

    private void FreeLabCarriedKnife()
    {
        // UE can detach a child before the sentry's destruction is observed.
        if (!labCarriedKnife || LabDiscReady || !Alive(LabDisc)) return;
        ReleaseLabDisc();
        var start = player!.ActorLocation;
        var rest = start-new FVector(0,0,player.CapsuleComponent.ScaledCapsuleHalfHeight);
        if (SystemLibrary.LineTraceByChannel(start,start-new FVector(0,0,320),ETraceTypeQuery.TraceTypeQuery1,
            false,new List<AActor>{player,LabDisc},EDrawDebugTrace.None,out var hit,true))
            rest = hit.ImpactPoint;
        LabDisc.SetActorLocationAndRotation(rest+new FVector(0,0,4),new FRotator(-80,0,0),false,out _,true);
    }

    // Ragdoll bodies move away from the actor origin. Do not aim at the post, the
    // detached battery or the sparks included in the actor's aggregate bounds.
    private static readonly FName[] CarryBones = { "pelvis", "spine_04", "spine_02", "neck_01",
        "thigh_l", "thigh_r", "calf_l", "calf_r", "upperarm_l", "upperarm_r" };

    private bool LookingAtLabBody()
    {
        if (!labSentryDown || !Alive(labSentry) || labSentry!.ActorHiddenInGame || labManny is null
            || LabThrowing || LabReloading || LabSwitching || labInspect>0 || LabControls
            || player!.CharacterMovement.IsFalling()) return false;
        var step = labManny.GetSocketLocation("pelvis")-player.ActorLocation;
        step.Z = 0;
        if (step.Length()>185) return false;
        controller!.GetPlayerViewPoint(out var eye,out var rotation);
        var aim = MathLibrary.GetForwardVector(rotation);
        var ignore = new List<AActor>{player,this};
        if (SystemLibrary.LineTraceByChannel(eye,eye+aim*260,ETraceTypeQuery.TraceTypeQuery1,false,
            ignore,EDrawDebugTrace.None,out var hit,true) && hit.Actor==labSentry) return true;
        // Some physics profiles ignore Visibility. Require an unobstructed ray to the
        // actual bone as well as a narrow radius around the reticle in that case.
        foreach (var bone in CarryBones)
        {
            var point = labManny.GetSocketLocation(bone);
            var ray = point-eye;
            double depth = FVector.Dot(ray,aim);
            if (depth is < 1 or > 260 || (ray-aim*depth).Length()>18) continue;
            if (!SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
                ignore,EDrawDebugTrace.None,out hit,true) || hit.Actor==labSentry) return true;
        }
        return false;
    }

    // Resolve a short press on release so the same E can still recover an embedded blade.
    private bool TryLabLift(float delta,bool pressed)
    {
        if (!LookingAtLabBody())
        {
            labHoldTime = 0;
            return false;
        }
        bool knife = !LabDiscReady && !LabInFlight && Alive(LabDisc) && AimAt(LabDisc,295,.95);
        PromptText = knife ? "[E]  Recover blade     /     [HOLD E]  Carry sentry" : "[HOLD E]  Carry sentry";
        if (!pressed && labHoldTime<=0) return false;
        if (!interactHeld)
        {
            labHoldTime = 0;
            // A short tap can still pick up a cell, blade or key under the body.
            LabInteract(0,true,false);
            return true;
        }
        labHoldTime += delta;
        if (labHoldTime<CarryHold) return true;

        labHoldTime = labCarryTime = 0;
        var clip = StaticLoadObject<UAnimSequence>("/Game/OFFAIR/MotionLab/AS_LabShoulderCarry.AS_LabShoulderCarry");
        if (clip is null) { LabMessage("Carry animation unavailable"); return true; }
        var mesh = labManny!;
        labCarriedKnife = !LabDiscReady && Alive(LabDisc) && LabDisc.AttachParentActor==labSentry;
        labLiftStart = mesh.GetSocketLocation("pelvis");
        var facing = MathLibrary.FindLookAtRotation(labLiftStart,mesh.GetSocketLocation("spine_04"));
        labLiftFacing = new FRotator(0,facing.Yaw-90,0).ToQuaternion;
        mesh.SimulatePhysics = false;
        mesh.SetCollisionProfileName("NoCollision",true);
        mesh.PlayAnimation(clip,false);
        labCarry = CarryPhase.Lifting;
        CancelLabSignal();
        LabControls = false;
        PromptText = "";
        return true;
    }

    private bool LabLandingSpot(out FVector spot)
    {
        var body = player!;
        var floor = body.ActorLocation-new FVector(0,0,body.CapsuleComponent.ScaledCapsuleHalfHeight);
        var forward = MathLibrary.GetForwardVector(new FRotator(0,body.ActorRotation.Yaw,0));
        var origin = floor+new FVector(0,0,83);
        var ignore = new List<AActor>{body,labSentry!,this};
        spot = default;
        // Sweep the whole folded torso past the player, then find supporting ground.
        if (SystemLibrary.CapsuleTraceByChannel(origin,origin+forward*149,37,73,
            ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true)) return false;
        var end = origin+forward*107;
        if (!SystemLibrary.LineTraceByChannel(end,end-new FVector(0,0,135),ETraceTypeQuery.TraceTypeQuery1,
            false,ignore,EDrawDebugTrace.None,out var hit,true) || hit.ImpactNormal.Z<.65) return false;
        spot = hit.ImpactPoint+new FVector(0,0,85);
        return true;
    }

    private void AdvanceLabCarry(float delta,bool pressed)
    {
        labCarryTime += delta;
        if (labCarry==CarryPhase.Lifting && labCarryTime>=LiftTime)
        {
            labCarry = CarryPhase.Shoulder;
            labCarryTime = 0;
            if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.22f,.73f);
        }
        if (labCarry!=CarryPhase.Shoulder || !pressed) return;
        if (player!.CharacterMovement.IsFalling() || !LabLandingSpot(out labLanding))
        {
            LabMessage("Find open ground to put down");
            return;
        }
        LabToast = "";
        labLowerStart = labSentry!.ActorLocation;
        labLowerYaw = labSentry.ActorRotation.Yaw;
        labCarry = CarryPhase.Lowering;
        labCarryTime = 0;
    }

    private double LabCarryDip => labCarry switch
    {
        CarryPhase.Lifting => 22*(RampLab(labCarryTime,0,.14)-RampLab(labCarryTime,.14,.54)),
        CarryPhase.Lowering => 11*Math.Sin(Math.PI*Math.Min(1,labCarryTime/LowerTime)),
        _ => 0
    };

    // Yaw follows the character. Looking at the floor must not rotate the chassis into the lens.
    private void PoseLabCarry()
    {
        var body = player!;
        var guard = labSentry!;
        var flat = new FRotator(0,body.ActorRotation.Yaw,0);
        var shoulder = bodyEye!.GetSocketLocation(default)-MathLibrary.GetRightVector(flat)*39
            -MathLibrary.GetForwardVector(flat)*13+new FVector(0,0,5+Math.Sin(labTime*3)*.4);
        var turn = new FRotator(0,flat.Yaw-90,0);
        var point = shoulder;
        if (labCarry==CarryPhase.Lifting)
        {
            double t = RampLab(labCarryTime,.07,LiftTime);
            point = labLiftStart+(shoulder-labLiftStart)*t;
            turn = new FRotator(FQuat.Slerp(labLiftFacing,turn.ToQuaternion,t));
            // Raise the pelvis ahead of the knees, including from the lower crouched eye.
            double floor = body.ActorLocation.Z-body.CapsuleComponent.ScaledCapsuleHalfHeight;
            double tuck = RampLab(labCarryTime,.055,.41);
            point.Z = Math.Max(point.Z+22*Math.Sin(Math.PI*t),floor+18+75*tuck);
        }
        else if (labCarry==CarryPhase.Lowering)
        {
            double t = RampLab(labCarryTime,0,LowerTime);
            point = labLowerStart+(labLanding-labLowerStart)*t;
            turn.Yaw = labLowerYaw;
        }
        guard.SetActorLocationAndRotation(point,turn,false,out _,true);
        if (labCarry!=CarryPhase.Lowering || labCarryTime<LowerTime) return;

        var mesh = labManny!;
        mesh.SetCollisionProfileName("Ragdoll",true);
        mesh.SetCollisionResponseToChannel(ECollisionChannel.ECC_Pawn,ECollisionResponse.ECR_Ignore);
        mesh.SimulatePhysics = true;
        mesh.WakeAllRigidBodies();
        mesh.SetAllPhysicsAngularVelocityInDegrees(default,false);
        mesh.SetAllPhysicsLinearVelocity(new FVector(0,0,-80),false);
        labCarry = CarryPhase.Free;
        labMovedSentry = true;
        labCarriedKnife = false;
        labReturnTime = SentryDelay;
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.36f,.69f);
    }

    // The supporting hand follows the near arm of the sentry, even when the
    // player's head turns down. Transfer the same contact to the shadow rig.
    private double LabShoulderGrip => labCarry switch
    {
        CarryPhase.Lifting => RampLab(labCarryTime,.26,.57),
        CarryPhase.Shoulder => 1,
        CarryPhase.Lowering => 1-RampLab(labCarryTime,.02,.24),
        _ => 0
    };

    private FVector LabCarryContact()
    {
        var shoulder = labManny!.GetSocketLocation("upperarm_r");
        var elbow = labManny.GetSocketLocation("lowerarm_r");
        return shoulder+(elbow-shoulder)*.33;
    }

    private LabHand PoseLabCarryArm(int side)
    {
        double pull = labCarry==CarryPhase.Lifting ? RampLab(labCarryTime,.12,.54)
            : labCarry==CarryPhase.Lowering ? 1-RampLab(labCarryTime,0,LowerTime) : 1;
        var reach = new FVector(39,10,-8);
        if (labCarry==CarryPhase.Lifting)
        {
            var hip = LabRipostePoint(labManny!.GetSocketLocation("pelvis"),43);
            reach = new FVector(37,Math.Clamp(13+hip.Y*side,12,23),Math.Clamp(hip.Z-2,-15,7));
        }
        var grip = side<0 ? new FVector(30,20,-10) : new FVector(27,18,-22);
        if (side<0 && LabShoulderGrip>0)
        {
            var target = LabRipostePoint(LabCarryContact(),37);
            var wrist = new FVector(30,Math.Clamp(-target.Y+6,12,35),Math.Clamp(target.Z+1.3,-37,21));
            grip += (wrist-grip)*LabShoulderGrip;
        }
        return new LabHand(reach+(grip-reach)*pull,.21,.46-.20*pull,.47,0,0,0);
    }
}
