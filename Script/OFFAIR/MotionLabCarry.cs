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
        var clip = StaticLoadObject<UAnimSequence>("/Game/OFFAIR/MotionLab/AS_LabFiremanCarry.AS_LabFiremanCarry");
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
        // The player camera is released when another camera observes the pawn.
        // Keep the load on the player's shoulder through that handover.
        double crouch = SmoothLab(labBlend);
        var eye = bodyEye?.GetSocketLocation(default) ?? body.ActorLocation+new FVector(0,0,
            167-body.CapsuleComponent.ScaledCapsuleHalfHeight-64*crouch);
        // Fireman's carry. The abdomen passes behind the neck, the right
        // thigh over the right shoulder and the head down the left side.
        var forward = MathLibrary.GetForwardVector(flat);
        var shoulder = eye+MathLibrary.GetRightVector(flat)*18-forward*22
            +new FVector(0,0,-6+12*crouch+Math.Sin(labTime*3)*.4);
        // Lift clear of the head before crossing the camera in either direction.
        var front = shoulder+forward*64;
        double clearance = 39-12*crouch;
        var turn = new FRotator(0,flat.Yaw-180,0);
        var point = shoulder;
        if (labCarry==CarryPhase.Lifting)
        {
            double t = RampLab(labCarryTime,.055,.36);
            point = labLiftStart+(front-labLiftStart)*t+(shoulder-front)*RampLab(labCarryTime,.31,.53);
            point.Z += clearance*(RampLab(labCarryTime,.18,.38)-RampLab(labCarryTime,.48,LiftTime));
            turn = new FRotator(FQuat.Slerp(labLiftFacing,turn.ToQuaternion,t));
        }
        else if (labCarry==CarryPhase.Lowering)
        {
            var ahead = labLowerStart+MathLibrary.GetForwardVector(new FRotator(0,labLowerYaw+180,0))*64;
            point = labLowerStart+(ahead-labLowerStart)*RampLab(labCarryTime,.095,.295)
                +(labLanding-ahead)*RampLab(labCarryTime,.235,LowerTime);
            point.Z += clearance*(RampLab(labCarryTime,0,.128)-RampLab(labCarryTime,.224,.365));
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

    // Reach underneath the load before settling the hands onto the limbs.
    private double LabShoulderGrip => labCarry switch
    {
        CarryPhase.Lifting => RampLab(labCarryTime,.16,.32),
        CarryPhase.Shoulder => 1,
        CarryPhase.Lowering => 1-RampLab(labCarryTime,.24,.39),
        _ => 0
    };

    // Resolve both hands after the sentry and world body have moved this frame.
    private void PlantLabCarryHand()
    {
        double weight = LabShoulderGrip;
        if (weight<=0) return;
        double seated = labCarry switch
        {
            CarryPhase.Lifting => RampLab(labCarryTime,.375,.515),
            CarryPhase.Lowering => 1-RampLab(labCarryTime,.095,.24),
            _ => 1
        };
        var lens = bodyEye ?? player!.GetComponentsByClass<UCameraComponent>().FirstOrDefault();
        if (lens is null) return;
        var flat = new FRotator(0,player!.ActorRotation.Yaw,0);
        var forward = MathLibrary.GetForwardVector(flat);
        var right = MathLibrary.GetRightVector(flat);
        var up = new FVector(0,0,1);
        lens.GetCameraView(0,out var camera);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;

        void Plant(bool leg,FName upper,FName lower,FName hand,FName knuckle,FName index,
            FName pinky,FName thumbBase,FName thumbMid,FName thumbTip)
        {
            // Both contacts use the near side of the draped sentry. The left
            // palm closes around the wrist, the right cups just above the knee.
            var cap = labManny!.GetSocketLocation(leg ? "thigh_r" : "lowerarm_r");
            var end = labManny.GetSocketLocation(leg ? "calf_r" : "hand_r");
            var down = FVector.Normalize(end-cap);
            var front = FVector.Normalize(forward-down*FVector.Dot(forward,down));
            var outer = FVector.Cross(down,front)*(leg ? -1 : 1);
            var radial = FVector.Normalize(leg ? front*.42+outer*.91 : front*.64+outer*.76);
            var tangent = FVector.Cross(down,radial)*(leg ? 1 : -1);
            var middle = cap+(end-cap)*(leg ? .76 : .78)+radial*(leg ? 8.05 : 5.55);
            var fingers = FVector.Normalize(tangent+radial*(leg ? .41 : .54)+down*(leg ? .13 : .06));
            var across = -down;
            var poleDir = leg ? right*.85-up-forward*.52 : -right*.92-up-forward*.5;
            var digits = leg ? rightDigits : leftDigits;

            // Start under the rib cage and pelvis. Slide out to the final
            // contacts as the weight passes over the head, then reverse to let go.
            if (seated<1)
            {
                var brace = labSentry!.ActorLocation+right*(leg ? 2 : -36)-up*12-forward*7;
                middle = brace+(middle-brace)*seated;
                var palmIn = forward+right*(leg ? -.32 : .32);
                fingers = FVector.Normalize(palmIn+(fingers-palmIn)*seated);
                across = -down*seated+right*((leg ? 1 : -1)*(1-seated));
                if (labWorldBody is not null)
                {
                    var reach = middle-fingers*9.5-labWorldBody.GetBoneLocationByName(upper,space);
                    if (reach.Length()>54) middle -= FVector.Normalize(reach)*(reach.Length()-54);
                }
            }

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

                var root = Joint(upper);
                var start = Joint(hand);
                var palm = Joint(knuckle)-start;
                var rest = MathLibrary.MakeRotFromXY(palm,Joint(index)-Joint(pinky)).ToQuaternion;
                var target = Point(middle);
                var orientation = MathLibrary.MakeRotFromXY(Point(middle+fingers)-target,Point(middle+across)-target).ToQuaternion;
                var twist = orientation*FQuat.Inverse(rest);
                var attitude = FQuat.Slerp(Rotation(hand),twist*Rotation(hand),weight);
                double size = 1;
                if (near)
                {
                    // Counter the owner's separate FOV and view model scale. Use
                    // the body shoulder as the elbow origin, not the camera pivot.
                    size = (Point(middle+fingers)-target).Length();
                    var anchor = labWorldBody?.GetBoneLocationByName(upper,space)
                        ?? lens.GetSocketLocation(default)-new FVector(0,0,23);
                    root += (Point(anchor)-root)*weight;
                    mesh.SetBoneLocationByName(upper,root,space);
                    var scale = mesh.GetBoneScaleByName(upper,space);
                    mesh.SetBoneScaleByName(upper,scale*(1+(size-1)*weight),space);
                }
                var wrist = start+(target-twist.RotateVector(palm)*size-start)*weight;
                // Two-bone IK. Keep the elbow down and outside the shell.
                double a = (Joint(lower)-root).Length();
                double b = (Joint(hand)-Joint(lower)).Length();
                if (a<1 || b<1 || (wrist-root).Length()<.01) return;
                var axis = FVector.Normalize(wrist-root);
                double reach = Math.Clamp((wrist-root).Length(),Math.Abs(a-b)+.1,a+b-.05);
                root = wrist-axis*reach;
                mesh.SetBoneLocationByName(upper,root,space);
                var pole = Point(middle+poleDir)-target;
                var bend = FVector.Normalize(pole-axis*FVector.Dot(pole,axis));
                double along = (a*a-b*b+reach*reach)/(2*reach);
                var hinge = root+axis*along+bend*Math.Sqrt(Math.Max(0,a*a-along*along));
                var handScale = mesh.GetBoneScaleByName(hand,space);
                if (near && labWorldBody is not null)
                {
                    // The view mesh has a narrower lens and a different depth scale.
                    // Preserve the same load-bearing elbow as the world skeleton.
                    hinge += (Point(labWorldBody.GetBoneLocationByName(lower,space))-hinge)*weight;
                    var upperScale = mesh.GetBoneScaleByName(upper,space);
                    var lowerScale = mesh.GetBoneScaleByName(lower,space);
                    double width = (Point(middle+across)-target).Length()/size;
                    double cross = 1+(width-1)*weight;
                    upperScale.X *= (hinge-root).Length()/a;
                    lowerScale.X *= (wrist-hinge).Length()/b;
                    upperScale.Y *= cross;
                    upperScale.Z *= cross;
                    lowerScale.Y *= cross;
                    lowerScale.Z *= cross;
                    mesh.SetBoneScaleByName(upper,upperScale,space);
                    mesh.SetBoneScaleByName(lower,lowerScale,space);
                }
                Aim(upper,Joint(lower)-root,hinge-root);
                Aim(lower,Joint(hand)-Joint(lower),wrist-hinge);
                // Let the forearm take the roll. Spinning only the wrist pinches the
                // skin between hand and sleeve when the palm faces the chassis.
                mesh.ResetBoneTransformByName(hand);
                if (near && labWorldBody is not null)
                {
                    mesh.SetBoneScaleByName(hand,handScale,space);
                    mesh.SetBoneLocationByName(lower,hinge,space);
                    mesh.SetBoneLocationByName(hand,wrist,space);
                }
                var change = attitude*FQuat.Inverse(Rotation(hand));
                var forearm = FVector.Normalize(wrist-hinge);
                var roll = new FQuat(forearm*FVector.Dot(new FVector(change.X,change.Y,change.Z),forearm),change.W);
                if (roll.Length()>.0001)
                {
                    var correction = FQuat.Slerp(FQuat.Identity,FQuat.Normalize(roll),weight);
                    mesh.SetBoneRotationByName(lower,new FRotator(correction*Rotation(lower)),space);
                }
                mesh.SetBoneRotationByName(hand,new FRotator(attitude),space);

                if (seated<=0) return;
                // The taper and circumference differ at the cuff and the thigh.
                // Measure each segment in rendered space so the grip holds through pitch.
                void Wrap(FName bone,FName next,double tilt,double radius,bool thumb=false)
                {
                    var from = Joint(bone);
                    var p = World(from);
                    var delta = Joint(next)-from;
                    var offset = p-cap-down*FVector.Dot(p-cap,down);
                    var curl = FVector.Normalize(FVector.Cross(down,offset))*(leg!=thumb ? 1 : -1);
                    var step = FVector.Normalize(curl+down*tilt)*(World(from+delta)-p).Length();
                    var line = cap+down*FVector.Dot(p+step-cap,down);
                    double shell = radius+(leg ? .9 : 1.45)*(1-RampLab(FVector.Dot(line-cap,down)/(end-cap).Length(),.42,.96));
                    var dest = line+FVector.Normalize(p+step-line)*shell;
                    Aim(bone,delta,Point(dest)-from,seated);
                }
                for (int i=0;i<digits.Count;i++)
                {
                    var (baseJoint,mid,tip) = digits[i];
                    Wrap(baseJoint,mid,-.10+.04*i,leg ? 7.95 : 4.65);
                    Wrap(mid,tip,-.12+.04*i,leg ? 7.65 : 4.15);
                    var p = World(Joint(tip));
                    var outwards = FVector.Normalize(p-cap-down*FVector.Dot(p-cap,down));
                    var curl = FVector.Cross(down,outwards)*(leg ? 1 : -1)-outwards*.29-down*.08;
                    Aim(tip,Rotation(tip).RotateVector(new FVector(1,0,0)),Point(p+curl)-Joint(tip),seated);
                }
                Wrap(thumbBase,thumbMid,-.22,leg ? 8.65 : 5.1,true);
                Wrap(thumbMid,thumbTip,.15,leg ? 8.05 : 4.15,true);
                var thumb = Joint(thumbTip);
                var pad = World(thumb);
                var away = FVector.Normalize(pad-cap-down*FVector.Dot(pad-cap,down));
                var over = FVector.Cross(down,away)*(leg ? -1 : 1)-away*.58;
                Aim(thumbTip,Rotation(thumbTip).RotateVector(new FVector(1,0,0)),Point(pad+over)-thumb,seated);
            }
            if (labWorldBody is not null) Solve(labWorldBody,false);
            if (posingArms && movingArms is not null) Solve(movingArms,true);
        }
        Plant(false,"upperarm_l","lowerarm_l","hand_l","middle_01_l","index_01_l",
            "pinky_01_l","thumb_01_l","thumb_02_l","thumb_03_l");
        Plant(true,"upperarm_r","lowerarm_r","hand_r","middle_01_r","index_01_r",
            "pinky_01_r","thumb_01_r","thumb_02_r","thumb_03_r");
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
        var grip = side<0 ? new FVector(20,28,-35) : new FVector(16,34,-20);
        return new LabHand(reach+(grip-reach)*pull,.21,.46-.20*pull,.47,0,0,0);
    }
}
