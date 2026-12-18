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
        CarryPhase.Lifting => RampLab(labCarryTime,.36,.59),
        CarryPhase.Shoulder => 1,
        CarryPhase.Lowering => 1-RampLab(labCarryTime,.02,.24),
        _ => 0
    };

    // Solve after the chassis has moved. The wrist and finger pads belong to the
    // sentry's upper arm, not to the player's pitch or to a fixed screen depth.
    private void PlantLabCarryHand()
    {
        double weight = LabShoulderGrip;
        if (weight<=0 || !posingArms || movingArms is null || bodyEye is null) return;
        var cap = labManny!.GetSocketLocation("upperarm_r");
        var elbow = labManny.GetSocketLocation("lowerarm_r");
        var down = FVector.Normalize(elbow-cap);
        var ahead = MathLibrary.GetRightVector(labSentry!.ActorRotation);
        var normal = FVector.Normalize(down*FVector.Dot(ahead,down)-ahead);
        var around = FVector.Cross(down,normal);
        var middle = cap+(elbow-cap)*.28+normal*7.2+around*3.5;
        var fingers = around*.94-down*.29-normal*.16;
        var across = down*.96+around*.29;
        bodyEye.GetCameraView(0,out var camera);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;

        void Solve(UPoseableMeshComponent mesh,bool near)
        {
            FVector Point(FVector p) => near ? UGameplayStatics.TransformFirstPersonToWorld(camera,p,false) : p;
            FVector World(FVector p) => near ? UGameplayStatics.TransformWorldToFirstPerson(camera,p,false) : p;
            FVector Joint(FName bone) => mesh.GetBoneLocationByName(bone,space);
            FQuat Rotation(FName bone) => new(mesh.GetBoneRotationByName(bone,space));
            void Aim(FName bone,FVector from,FVector to,double amount=1)
            {
                from = FVector.Normalize(from);
                to = FVector.Normalize(to);
                var delta = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
                if (delta.Length()<.0001) return;
                var q = FQuat.Slerp(FQuat.Identity,FQuat.Normalize(delta),amount);
                mesh.SetBoneRotationByName(bone,new FRotator(q*Rotation(bone)),space);
            }

            var root = Joint("upperarm_l");
            var start = Joint("hand_l");
            var palm = Joint("middle_01_l")-start;
            var rest = MathLibrary.MakeRotFromXY(palm,Joint("index_01_l")-Joint("pinky_01_l")).ToQuaternion;
            var target = Point(middle);
            var orientation = MathLibrary.MakeRotFromXY(Point(middle+fingers)-target,Point(middle+across)-target).ToQuaternion;
            var twist = orientation*FQuat.Inverse(rest);
            var attitude = FQuat.Slerp(Rotation("hand_l"),twist*Rotation("hand_l"),weight);
            double size = 1;
            if (near)
            {
                // Counter the owner's separate FOV and view model scale. Use
                // the body shoulder as the elbow origin, not the camera pivot.
                size = (Point(middle+fingers)-target).Length();
                var anchor = labWorldBody?.GetBoneLocationByName("upperarm_l",space)
                    ?? bodyEye.GetSocketLocation(default)-around*19+down*23;
                root += (Point(anchor)-root)*weight;
                mesh.SetBoneLocationByName("upperarm_l",root,space);
                var scale = mesh.GetBoneScaleByName("upperarm_l",space);
                mesh.SetBoneScaleByName("upperarm_l",scale*(1+(size-1)*weight),space);
            }
            var wrist = start+(target-twist.RotateVector(palm)*size-start)*weight;
            // Two-bone IK. Keep the elbow down and outside the shell.
            double a = (Joint("lowerarm_l")-root).Length();
            double b = (Joint("hand_l")-Joint("lowerarm_l")).Length();
            if (a<1 || b<1 || (wrist-root).Length()<.01) return;
            var axis = FVector.Normalize(wrist-root);
            double reach = Math.Clamp((wrist-root).Length(),Math.Abs(a-b)+.1,a+b-.05);
            root = wrist-axis*reach;
            mesh.SetBoneLocationByName("upperarm_l",root,space);
            var pole = Point(middle+down*.76-around*1.25+normal*.70)-target;
            var bend = FVector.Normalize(pole-axis*FVector.Dot(pole,axis));
            double along = (a*a-b*b+reach*reach)/(2*reach);
            var hinge = root+axis*along+bend*Math.Sqrt(Math.Max(0,a*a-along*along));
            Aim("upperarm_l",Joint("lowerarm_l")-root,hinge-root);
            Aim("lowerarm_l",Joint("hand_l")-Joint("lowerarm_l"),wrist-hinge);
            // Let the forearm take the roll. Spinning only the wrist pinches the
            // skin between hand and sleeve when the palm faces the chassis.
            mesh.ResetBoneTransformByName("hand_l");
            var change = attitude*FQuat.Inverse(Rotation("hand_l"));
            var forearm = FVector.Normalize(wrist-hinge);
            var roll = new FQuat(forearm*FVector.Dot(new FVector(change.X,change.Y,change.Z),forearm),change.W);
            if (roll.Length()>.0001)
            {
                var correction = FQuat.Slerp(FQuat.Identity,FQuat.Normalize(roll),weight);
                mesh.SetBoneRotationByName("lowerarm_l",new FRotator(correction*Rotation("lowerarm_l")),space);
            }
            mesh.SetBoneRotationByName("hand_l",new FRotator(attitude),space);

            // Wrap the pads around Manny's tapered shell (roughly 6 cm radius).
            // Measure each segment in rendered space so the grip holds through pitch.
            void Wrap(FName bone,FName next,double tilt,double radius)
            {
                var from = Joint(bone);
                var p = World(from);
                var delta = Joint(next)-from;
                var radial = p-cap-down*FVector.Dot(p-cap,down);
                var tangent = FVector.Normalize(FVector.Cross(down,radial));
                var step = FVector.Normalize(tangent+down*tilt)*(World(from+delta)-p).Length();
                var line = cap+down*FVector.Dot(p+step-cap,down);
                double shell = radius+1.1*(1-RampLab(FVector.Dot(line-cap,down),2,15));
                var dest = line+FVector.Normalize(p+step-line)*shell;
                Aim(bone,delta,Point(dest)-from,weight);
            }
            for (int i=0;i<leftDigits.Count;i++)
            {
                var (baseJoint,mid,tip) = leftDigits[i];
                Wrap(baseJoint,mid,-.13-.04*i,7.35);
                Wrap(mid,tip,-.08-.04*i,7.0);
                var p = World(Joint(tip));
                var radial = FVector.Normalize(p-cap-down*FVector.Dot(p-cap,down));
                var curl = FVector.Cross(down,radial)-radial*.24-down*.13;
                Aim(tip,Rotation(tip).RotateVector(new FVector(1,0,0)),Point(p+curl)-Joint(tip),weight);
            }
            Wrap("thumb_01_l","thumb_02_l",.48,8.1);
            Wrap("thumb_02_l","thumb_03_l",.06,7.4);
        }
        if (labWorldBody is not null) Solve(labWorldBody,false);
        Solve(movingArms,true);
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
        return new LabHand(reach+(grip-reach)*pull,.21,.46-.20*pull,.47,0,0,0);
    }
}
