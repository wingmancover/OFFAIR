using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private readonly List<UStaticMeshComponent> labHousing = new();
    private readonly List<UStaticMeshComponent> labHiddenHousing = new();

    private void CacheLabHousing(AActor actor)
    {
        if (actor is not AStaticMeshActor piece) return;
        // The nonblocking shell, bezel and hanging rod share the short segment
        // between the tagged lens and the optical centre. No actor labels.
        var start = TutorialCameraTarget.ActorLocation;
        var axis = TutorialCamera.ActorLocation-start;
        if (axis.Length()<1) return;
        var delta = actor.ActorLocation-start;
        double t = Math.Clamp(FVector.Dot(delta,axis)/FVector.Dot(axis,axis),0,1);
        var gap = delta-axis*t;
        actor.GetActorBounds(false,out _,out var half);
        if (actor==TutorialCameraTarget || (!actor.ActorEnableCollision &&
            Math.Abs(gap.X)<40 && Math.Abs(gap.Y)<40 && Math.Abs(gap.Z)<half.Z+10))
            labHousing.Add(piece.StaticMeshComponent);
    }

    private void ShowLabHousing(bool visible)
    {
        if (visible)
        {
            foreach (var part in labHiddenHousing)
                if (SystemLibrary.IsValid(part)) part.SetVisibility(true,false);
            labHiddenHousing.Clear();
            return;
        }
        foreach (var part in labHousing)
        {
            if (!SystemLibrary.IsValid(part) || !part.IsVisible()) continue;
            labHiddenHousing.Add(part);
            part.SetVisibility(false,false);
        }
    }

    // One normal-scale character for shadows and non-owner views. CharacterMesh0
    // remains the animation source, including its locomotion graph and sockets.
    private UPoseableMeshComponent? labWorldBody;
    private USceneComponent? labWorldReader, labWorldHush, labWorldPuck;
    private bool labSourceVisible;
    private FName[] labGripBones = Array.Empty<FName>();
    private readonly List<USceneComponent> labWorldParts = new();

    private void BuildLabWorldBody()
    {
        if (movingArms is null) return;
        var pawn = player!;
        var source = pawn.Mesh;
        var body = pawn.AddComponentByClass<UPoseableMeshComponent>(true,FTransform.Identity,mesh =>
        {
            mesh.SetSkinnedAssetAndUpdate(source.SkinnedAsset,true);
            mesh.SetMaterial(0,source.GetMaterial(0));
            mesh.CollisionEnabled = ECollisionEnabled.NoCollision;
            mesh.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.WorldSpaceRepresentation;
            mesh.CastShadow = true;
            mesh.BoundsScale = 1.65f;
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        if (!body.AttachToComponent(source,default,snap,snap,snap,false))
        {
            body.DestroyComponent(pawn);
            return;
        }
        labWorldBody = body;
        // World rotations must be applied parent first on both hands.
        labGripBones = fingerBones.OrderBy(b => b.ToString().Contains("_metacarpal_") ? 0 : 1).ToArray();
        labSourceVisible = source.IsVisible();
        body.CopyPoseFromSkeletalComponent(source);
        source.SetVisibility(false,false);
        labWorldParts.Add(body);
        USceneComponent Anchor(FName bone)
        {
            var anchor = pawn.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
            anchor.AttachToComponent(body,bone,snap,snap,snap,false);
            labWorldParts.Add(anchor);
            return anchor;
        }
        labWorldReader = Anchor("hand_l");
        labWorldPuck = Anchor("hand_l");
        labWorldHush = Anchor("hand_r");
    }

    private void AddLabWorldDetail(USceneComponent? first,UStaticMeshComponent source,FTransform local)
    {
        if (labWorldBody is null || first is null) return;
        var anchor = first==labReaderView ? labWorldReader
            : first==labRangeView ? labWorldHush : first==labPuckPalm ? labWorldPuck : null;
        if (anchor is null) return;
        var part = player!.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility = EComponentMobility.Movable;
            c.CollisionEnabled = ECollisionEnabled.NoCollision;
            c.DisallowNanite = true;
            c.SetStaticMesh(source.StaticMesh);
            c.SetMaterial(0,source.GetMaterial(0));
            c.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.WorldSpaceRepresentation;
            c.CastShadow = true;
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        part.AttachToComponent(anchor,default,snap,snap,snap,false);
        part.SetRelativeTransform(local,false,out _,true);
        labWorldParts.Add(part);
    }

    private void ReleaseLabWorldBody()
    {
        ShowLabHousing(true);
        for (int i=labWorldParts.Count-1;i>=0;i--)
            if (SystemLibrary.IsValid(labWorldParts[i])) labWorldParts[i].DestroyComponent(labWorldParts[i].Owner);
        labWorldParts.Clear();
        labHousing.Clear();
        if (labWorldBody is not null && Alive(player) && SystemLibrary.IsValid(player!.Mesh))
            player.Mesh.SetVisibility(labSourceVisible,false);
        labWorldBody = null;
        labWorldReader = labWorldHush = labWorldPuck = null;
    }

    private void ResetLabWorldBody()
    {
        ShowLabHousing(true);
        labWorldReader?.SetVisibility(false,true);
        labWorldPuck?.SetVisibility(false,true);
        labWorldHush?.SetVisibility(false,true);
        if (labWorldBody is not null)
        {
            labWorldBody.SetRelativeTransform(FTransform.Identity,false,out _,true);
            labWorldBody.CopyPoseFromSkeletalComponent(player!.Mesh);
        }
    }

    private void PoseLabWorldBody()
    {
        var mesh = labWorldBody;
        var arms = movingArms;
        if (mesh is null || arms is null || !SystemLibrary.IsValid(mesh) || !SystemLibrary.IsValid(arms)) return;
        var pawn = player!;
        var source = pawn.Mesh;
        var look = RemoteActive ? bodyRotation : controller!.ControlRotation;
        var yaw = new FRotator(0,look.Yaw,0);
        var forward = MathLibrary.GetForwardVector(yaw);
        var right = MathLibrary.GetRightVector(yaw);
        var up = new FVector(0,0,1);
        var floor = pawn.ActorLocation.Z-pawn.CapsuleComponent.ScaledCapsuleHalfHeight;
        var eye = bodyEye?.GetSocketLocation(default) ?? pawn.ActorLocation;
        double crouch = RemoteActive ? (pawn.IsCrouched ? 1 : 0) : SmoothLab(labBlend);
        var root = source.GetSocketLocation(default);
        double dodge=DodgeSwing;
        crouch+=(forwardSlip ? .19 : .12)*dodge*(1-crouch);
        if (ExecutingSentry || labHammerCombo)
        {
            // Only the presentation follows the execution camera. Do not move the pawn.
            root = new FVector(eye.X,eye.Y,floor)-forward*10;
            // The inch punch travels through the hips and spine, not the feet.
            if (InchFinish)
                root += (new FVector(pawn.ActorLocation.X,pawn.ActorLocation.Y,floor)-root)*HandSeat;
            crouch = Math.Clamp((floor+167-eye.Z)/64,0,1);
        }
        var basis = yaw.ToQuaternion*source.RelativeRotation.ToQuaternion;
        mesh.SetWorldTransform(new FTransform(basis,root),false,out _,true);
        mesh.CopyPoseFromSkeletalComponent(source);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => mesh.GetBoneLocationByName(bone,space);
        FQuat Rotation(FName bone) => new(mesh.GetBoneRotationByName(bone,space));
        void Rotate(FName bone,FQuat q) => mesh.SetBoneRotationByName(bone,new FRotator(q),space);
        void Aim(FName bone,FName child,FVector goal)
        {
            var from = FVector.Normalize(Joint(child)-Joint(bone));
            var to = FVector.Normalize(goal-Joint(bone));
            var turn = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (turn.Length()>.0001) Rotate(bone,FQuat.Normalize(turn)*Rotation(bone));
        }
        void Limb(FName top,FName mid,FName end,FVector target,FVector pole,FQuat rotation)
        {
            var origin = Joint(top);
            double a = (Joint(mid)-origin).Length(), b = (Joint(end)-Joint(mid)).Length();
            var ray = target-origin;
            if (a<1 || b<1 || ray.Length()<.01) return;
            var axis = FVector.Normalize(ray);
            double d = Math.Clamp(ray.Length(),Math.Abs(a-b)+.1,a+b-.05);
            double along = (a*a-b*b+d*d)/(2*d);
            var outward = pole-axis*FVector.Dot(pole,axis);
            if (outward.Length()<.01) outward = FVector.Cross(axis,right);
            var hinge = origin+axis*along+FVector.Normalize(outward)*Math.Sqrt(Math.Max(0,a*a-along*along));
            Aim(top,mid,hinge);
            Aim(mid,end,origin+axis*d);
            Rotate(end,rotation);
        }

        var leftFoot = Joint("foot_l");
        var rightFoot = Joint("foot_r");
        var leftShoe = Rotation("foot_l");
        var rightShoe = Rotation("foot_r");
        double slide = LabSliding ? Math.Sin(Math.PI*labSlideTime/.58) : 0;
        double vault = labClimbing ? Math.Sin(Math.PI*LabCrossPhase) : 0;
        double surge=InchSurge;
        // Shift over the planted lead foot. Never add a gameplay lunge or
        // override the locomotion footfalls when moving, jumping or sliding.
        double slapWeight=SlapBlend;
        double stance=(FormStrike || (powerFist && BoxingPose)) && !RemoteActive && !labClimbing && !LabSliding
            && !pawn.CharacterMovement.IsFalling() ? (1-crouch)*(1-FistCoil)*(1-slapWeight) : 0;
        double transfer=stance*(powerFist ? JabReach(FistPoseTime) : FormWeight);
        double sink=stance*FormGather;
        double crouchLoad=chargedSlap ? (1-crouch)*slapWeight*SlapGather : 0;
        // Transfer weight onto the planted left leg before extending the
        // right shin. Keep the ankle in reach as the opponent lifts.
        double kickDrive=ClashLeg;
        double kickLoad=LabClashActive ? kickDrive*(1-ClashStretch) : 0;
        if (crouch>0 || slide>0 || (vault>0 && !labStepOver) || surge>0 || transfer>0 || sink>0 || crouchLoad>0 || kickDrive>0)
        {
            // Sink the pelvis, leave the animated footfalls on the floor and bend the knees.
            mesh.SetBoneLocationByName("pelvis",Joint("pelvis")-forward*(13*crouch+5*slide)
                -up*(7*kickLoad+49*crouch+7*slide+12*vault+2*surge+4.5*(sink+crouchLoad)+transfer*(PowerCross ? 1.8 : .55))
                +forward*(18*kickDrive+10*surge+transfer*(powerFist ? 9 : BoxTravel*.62)-3*(sink+crouchLoad))
                +right*(-3*kickDrive+labStrikeSide*(1.5*sink-(WideSwing ? 4.7 : RisingHook ? 3.4 : PowerCross ? 3.0 : RearCross ? 2.25 : 1.3)*transfer)),space);
            if (transfer>0)
                Rotate("pelvis",FQuat.CreateFromAxisAngle(up,-labStrikeSide*(WideSwing ? .30 : RisingHook ? .24 : PowerCross ? .22 : RearCross ? .18 : .09)*transfer)*Rotation("pelvis"));
            Limb("thigh_l","calf_l","foot_l",leftFoot+forward*(22*slide+19*vault)+up*26*vault,
                forward-right*.36,leftShoe);
            Limb("thigh_r","calf_r","foot_r",rightFoot+forward*43*slide+up*12*vault,
                forward+right*.36,rightShoe);
        }
        double pitch = Math.Clamp(Math.IEEERemainder(look.Pitch,360),-82,82);
        // Keep the loaded shoulder level as the head turns to look up or down.
        double spinePitch = pitch*(1-.84*LabShoulderGrip);
        double lean = 32*crouch*(1-.62*LabShoulderGrip)-45*slide+(labStepOver ? 10 : 17)*vault;
        void Tilt(FName bone,double degrees) =>
            Rotate(bone,FQuat.CreateFromAxisAngle(right,degrees*Math.PI/180)*Rotation(bone));
        lean+=14*surge-12*kickDrive;
        Tilt("spine_01",lean-.27*spinePitch);
        if (surge>0)
            Rotate("spine_01",FQuat.CreateFromAxisAngle(up,-.32*surge)*Rotation("spine_01"));
        Tilt("spine_04",-.19*spinePitch);
        if (labHammerCombo && MatRise>0)
        {
            double drive=MatDrive;
            Tilt("spine_01",8*drive-4*MatCoil);
            var twist=FQuat.CreateFromAxisAngle(up,.23*MatCoil-.29*drive);
            Rotate("spine_01",twist*Rotation("spine_01"));
        }
        if (HandPair)
        {
            bool elbow=currentFinish==FinishMove.Elbow;
            double turn=elbow ? .56*ElbowTurn-.67*ElbowDrive : -.23*CoilPalms+.16*PalmDrive;
            Tilt("spine_01",elbow ? 7*ElbowTurn+12*ElbowDrive : 8*CoilPalms+16*PalmDrive);
            Rotate("spine_01",FQuat.CreateFromAxisAngle(up,turn)*Rotation("spine_01"));
        }
        if (dodge>0)
        {
            if (forwardSlip) Tilt("spine_01",12*slipIntent.X*dodge);
            var twist=FQuat.CreateFromAxisAngle(up,slipIntent.Y*.24*dodge);
            var leanSide=FQuat.CreateFromAxisAngle(forward,-slipIntent.Y*.16*dodge);
            Rotate("spine_01",leanSide*twist*Rotation("spine_01"));
        }
        if (slapWeight>0)
        {
            Tilt("spine_01",slapWeight*(10*SlapDrive-4*SlapGather));
            Rotate("spine_01",FQuat.CreateFromAxisAngle(up,slapWeight*SlapTurn)*Rotation("spine_01"));
        }
        if (labStrikeSide!=0 && !labCounterStrike && slapWeight<1)
        {
            double drive=FormStrike ? FormDrive : JabReach(FistPoseTime);
            double gather=FormGather;
            Tilt("spine_01",(1-slapWeight)*((powerFist ? 10 : PowerCross ? 14 : RearCross ? 10 : WideSwing ? 8 : RisingHook ? -2 : FormStrike ? 6 : 7)*drive
                +3*gather-4*FistCoil-(FormStrike ? .55 : 2)*JabLoad));
            var twist=FQuat.CreateFromAxisAngle(up,(1-slapWeight)*(.29*FistCoil+labStrikeSide*(.13*JabLoad+.18*gather-FormTwist*drive)));
            Rotate("spine_01",twist*Rotation("spine_01"));
        }
        Tilt("neck_01",-.54*pitch-.22*(pitch-spinePitch)-lean*.88);

        if (labClimbing)
        {
            // The locomotion graph also tucks the spine in the air. Use the
            // final head joint as the reference, not a fixed pelvis offset.
            double follow = RampLab(LabCrossPhase,0,.19)-RampLab(LabCrossPhase,.79,1);
            var change = (eye-labRimForward*6-up*8-Joint("head"))*follow;
            mesh.SetWorldLocation(root+change,false,out _,true);
            double ground = labFrom.Z-pawn.CapsuleComponent.ScaledCapsuleHalfHeight+8;
            if (labStepOver)
            {
                // Lead with the left knee. Fold the trailing leg until it clears the rail.
                double t = LabCrossPhase;
                void Step(FName hip,FName knee,FName ankle,int side,FQuat shoe)
                {
                    bool lead = side<0;
                    double tuck = lead ? RampLab(t,.02,.28)-RampLab(t,.62,.91)
                        : RampLab(t,.14,.39)-RampLab(t,.76,.99);
                    var sideways = FVector.Cross(up,labRimForward)*side;
                    var foot = Joint(ankle);
                    var target = Joint(hip) + labRimForward*(lead ? 32 : -25) + sideways*5;
                    target.Z = labRim.Z+(lead ? 26 : 19);
                    Limb(hip,knee,ankle,foot+(target-foot)*tuck,labRimForward+sideways*.32,shoe);
                }
                Step("thigh_l","calf_l","foot_l",-1,leftShoe);
                Step("thigh_r","calf_r","foot_r",1,rightShoe);
            }
            FVector AboveGround(FVector foot) => new(foot.X,foot.Y,Math.Max(foot.Z,ground));
            if (Joint("foot_l").Z<ground)
                Limb("thigh_l","calf_l","foot_l",AboveGround(Joint("foot_l")),forward-right*.36,leftShoe);
            if (Joint("foot_r").Z<ground)
                Limb("thigh_r","calf_r","foot_r",AboveGround(Joint("foot_r")),forward+right*.36,rightShoe);
        }

        // Transfer the hand targets and rotations, never the near-camera scale
        // or the displaced first-person shoulder joints.
        void Arm(int side,FName top,FName mid,FName hand)
        {
            FVector wrist = arms.GetBoneLocationByName(hand,space);
            var orientation = new FQuat(arms.GetBoneRotationByName(hand,space));
            // In the remote view the hidden arms retain the last device grip.
            // Only contact poses that actually extend the first-person rig
            // need to undo the view model's special projection.
            if ((ExecutingSentry || LabClashActive || HammerHands) && bodyEye is not null)
            {
                double seated = PairedFinish ? HandSeat : ChainFists ? ChainSeat
                    : HammerHands ? HammerGrab(side)
                    : LabClashActive ? (side<0 ? 0 : ClashFist) : side<0 ? FinishGrip : FinishDrive;
                if (seated>0)
                {
                    bodyEye.GetCameraView(0,out var camera);
                    wrist += (UGameplayStatics.TransformWorldToFirstPerson(camera,wrist,false)-wrist)*seated;
                }
            }
            double tuck=FormStrike && labStrikeSide==side ? (1-slapWeight)*(WideSwing ? -1.5 : RisingHook ? .13 : .5)*JabLine(FistPoseTime) : 0;
            double slap=side>0 && SlapStrike ? SlapDrive : 0;
            if (slap>0)
            {
                var knuckle=arms.GetBoneLocationByName("middle_01_r",space);
                var palm=(knuckle-wrist)*.58-right*1.5;
                wrist+=(SlapCheek()-palm-wrist)*slap*(1-SlapThrough);
            }
            Limb(top,mid,hand,wrist,right*(side*(.7-tuck))-up*(1-.67*slap),orientation);
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r");
        foreach (var finger in labGripBones)
            mesh.SetBoneRotationByName(finger,arms.GetBoneRotationByName(finger,space),space);
        if ((LabClashActive || PairedFinish || MatLeg>0) && bodyEye is not null)
        {
            double kick = PairedFinish ? FinishLeg : labHammerCombo ? MatLeg : ClashLeg;
            if (kick>0)
            {
                bodyEye.GetCameraView(0,out var camera);
                if (labHammerCombo)
                    Limb("thigh_l","calf_l","foot_l",leftFoot+(MatPlant-leftFoot)*kick,
                        GroundForward-MatRight*.25,leftShoe);
                var foot = arms.GetBoneLocationByName("foot_r",space);
                // The clash leg is already seated at actual world depth.
                var planted = LabClashActive ? foot
                    : UGameplayStatics.TransformWorldToFirstPerson(camera,foot,false);
                var pose = new FQuat(arms.GetBoneRotationByName("foot_r",space));
                var target=rightFoot+(planted-rightFoot)*kick;
                if (labHammerCombo || LabClashActive)
                {
                    // Keep the shadow's knee in the same plane as the view
                    // model while solving for the actual world hip position.
                    var hinge=new FQuat(arms.GetBoneRotationByName("calf_r",space)).RotateVector(up);
                    var pole=FVector.Normalize(FVector.Cross(target-Joint("thigh_r"),hinge));
                    Limb("thigh_r","calf_r","foot_r",target,forward*(1-kick)+pole*kick,rightShoe);
                    var upper=Joint("calf_r")-Joint("thigh_r");
                    var lower=Joint("foot_r")-Joint("calf_r");
                    var axis=FVector.Normalize(FVector.Cross(upper,lower));
                    if (axis.Length()>.5)
                    {
                        MatSegment(mesh,"thigh_r","calf_r",upper,axis);
                        MatSegment(mesh,"calf_r","foot_r",lower,axis);
                    }
                    Rotate("foot_r",FQuat.Slerp(rightShoe,pose,kick));
                }
                else Limb("thigh_r","calf_r","foot_r",target,forward+right*.52+up,FQuat.Slerp(rightShoe,pose,kick));
            }
        }
        if (LabArena) return;
        labWorldReader!.SetVisibility(RemoteActive || labReaderView!.IsVisible(),true);
        labWorldPuck!.SetVisibility(!RemoteActive && labPuckPalm!.IsVisible(),true);
        labWorldHush!.SetVisibility(RemoteActive ? labHandTool==3 && HasGun : labRangeView!.IsVisible(),true);
    }
}
