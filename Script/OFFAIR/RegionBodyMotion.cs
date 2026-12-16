using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private static readonly MotionProfile Traversal = new(MotionScale: 1.0);
    private FirstPersonMotion? bodyMotion;
    private UCameraComponent? bodyEye;
    private FVector originalEye;
    private float restingFov, originalSpeed, originalAcceleration, originalBraking;
    private USkeletalMeshComponent? viewModel;
    private UPoseableMeshComponent? movingArms;
    private readonly List<FName> fingerBones = new();
    private bool posingArms, presentationReady;
    private int soleIndex;

    private static T? PlayerAsset<T>(string name) where T : UObject
    {
        try { return StaticLoadObject<T>($"/Game/OFFAIR/Region/Recall/Player/{name}.{name}"); }
        catch (InvalidOperationException error) { System.Diagnostics.Debug.WriteLine(error.Message); return null; }
    }

    private void InitializePlayerPresentation()
    {
        presentationReady = true;
        foreach (string name in new[] { "S_OA_Sole0", "S_OA_Sole1", "S_OA_Sole2", "S_OA_Sole3",
                                        "S_OA_Landing", "S_OA_Fabric" })
        {
            var cue = PlayerAsset<USoundBase>(name);
            if (cue is null) { MovementCues.Clear(); break; }
            MovementCues.Add(cue);
        }
        var world = PlayerAsset<USkeletalMesh>("SK_OA_Player");
        var view = PlayerAsset<USkeletalMesh>("SK_OA_View");
        var costume = PlayerAsset<UMaterialInterface>("M_OA_Player");
        if (world is null || view is null || costume is null) return;
        var stride = PlayerAsset<USkeletalMesh>("SK_OA_Stride") ?? view;
        foreach (string side in new[] { "l", "r" })
            foreach (string finger in new[] { "thumb", "index", "middle", "ring", "pinky" })
                for (int joint = 1; joint <= 3; joint++)
                    fingerBones.Add(new FName($"{finger}_0{joint}_{side}"));
        viewModel = FirstPersonModel(player);
        if (viewModel is null) return;
        player!.Mesh.SetSkinnedAssetAndUpdate(world, true);
        viewModel.SetSkinnedAssetAndUpdate(view, true);
        player.Mesh.SetMaterial(0, costume);
        viewModel.SetMaterial(0, costume);
        viewModel.BoundsScale = 3;
        viewModel.VisibilityBasedAnimTickOption = EVisibilityBasedAnimTickOption.AlwaysTickPoseAndRefreshBones;
        movingArms = player.AddComponentByClass<UPoseableMeshComponent>(true, FTransform.Identity, component =>
        {
            component.SetSkinnedAssetAndUpdate(stride, true);
            component.SetMaterial(0, costume);
            component.BoundsScale = 3;
            component.CollisionEnabled = ECollisionEnabled.NoCollision;
            component.CastShadow = false;
            component.OnlyOwnerSee = true;
            component.VisibleInRayTracing = false;
            component.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.FirstPerson;
            component.SetVisibility(false);
        });
        if (!Mount(movingArms, player.Mesh, default))
        {
            movingArms.DestroyComponent(player);
            movingArms = null;
        }
    }

    private void PlayMotionCues(FirstPersonMotion motion)
    {
        if (MovementCues.Count != 6) return;
        if (motion.Footfall)
        {
            float volume = (float)(.14 + .15 * motion.Drive);
            UGameplayStatics.PlaySound2D(MovementCues[soleIndex], volume, (float)(.94 + .13 * motion.Run));
            if (motion.Run > .35)
                UGameplayStatics.PlaySound2D(MovementCues[5], .043f, 1 + .04f * soleIndex);
            soleIndex = (soleIndex + 1) % 4;
        }
        if (motion.Takeoff) UGameplayStatics.PlaySound2D(MovementCues[5], .12f, .92f);
        if (motion.Landing > .08)
            UGameplayStatics.PlaySound2D(MovementCues[4], (float)(.12 + .38 * motion.Landing));
    }

    private void EndArmPose()
    {
        if (!posingArms) return;
        if (movingArms is not null && SystemLibrary.IsValid(movingArms)) movingArms.SetVisibility(false);
        if (viewModel is not null && SystemLibrary.IsValid(viewModel)) viewModel.SetVisibility(true, false);
        posingArms = false;
    }

    private void SwingArms(FirstPersonMotion motion, FVector right)
    {
        if (HasGun || motion.Drive < .02 || movingArms is null || viewModel is null ||
            !SystemLibrary.IsValid(movingArms) || !SystemLibrary.IsValid(viewModel))
        {
            EndArmPose();
            return;
        }
        movingArms.CopyPoseFromSkeletalComponent(viewModel);
        foreach (var finger in fingerBones) movingArms.ResetBoneTransformByName(finger);
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => movingArms.GetBoneLocationByName(bone, space);
        double weight = Math.Clamp(motion.Drive * 1.38, 0, 1);
        var eye = bodyEye!.GetSocketLocation(default);
        var ahead = MathLibrary.GetForwardVector(controller!.ControlRotation);
        var up = FVector.Cross(ahead, right);
        void AimJoint(FName bone, FName child, FVector target)
        {
            var origin = Joint(bone);
            var current = FVector.Normalize(Joint(child) - origin);
            var desired = FVector.Normalize(target - origin);
            var turn = new FQuat(FVector.Cross(current, desired), 1 + FVector.Dot(current, desired));
            if (turn.Length() < .0001) return;
            var original = new FQuat(movingArms.GetBoneRotationByName(bone, space));
            var offset = FQuat.Slerp(FQuat.Identity, FQuat.Normalize(turn), weight);
            movingArms.SetBoneRotationByName(bone, new FRotator(offset * original), space);
        }
        void Reach(FName upper, FName lower, FName hand, FName knuckle, int side)
        {
            var shoulder = Joint(upper);
            double humerus = (Joint(lower) - shoulder).Length();
            double forearm = (Joint(hand) - Joint(lower)).Length();
            if (humerus < 1 || forearm < 1) return;
            double lead = .5 - .5 * side * motion.Swing;
            var outside = right * side;
            var wrist = eye + ahead * (22 + lead * 13) + outside * (27 - lead * 8)
                - up * (25 - 13 * lead - 3 * motion.Run);
            var reach = wrist - shoulder;
            double distance = Math.Clamp(reach.Length(), Math.Abs(humerus - forearm) + .1, humerus + forearm - .1);
            var axis = FVector.Normalize(reach);
            var pole = outside * .5 - up;
            var bend = FVector.Normalize(pole - axis * FVector.Dot(pole, axis));
            double along = (humerus * humerus - forearm * forearm + distance * distance) / (2 * distance);
            var elbow = shoulder + axis * along + bend * Math.Sqrt(Math.Max(0, humerus * humerus - along * along));
            AimJoint(upper, lower, elbow);
            AimJoint(lower, hand, shoulder + axis * distance);
            AimJoint(hand, knuckle, Joint(hand) + ahead * 8 - outside * 3 + up);
        }
        Reach("upperarm_l", "lowerarm_l", "hand_l", "middle_01_l", -1);
        Reach("upperarm_r", "lowerarm_r", "hand_r", "middle_01_r", 1);
        if (posingArms) return;
        viewModel.SetVisibility(false, false);
        movingArms.SetVisibility(true);
        posingArms = true;
    }

    private bool CanDriveBodyView => Initialized && Transition == 0 && !FirstReturnActive &&
        GuideShot == 0 && !VistaActive && !RecordsOpen && !RemoteActive && !GMOpen &&
        !PuzzleSubmitting && controller!.ViewTarget == player;

    private void TickBodyMotion(float delta)
    {
        if (!presentationReady && Initialized) InitializePlayerPresentation();
        if (!CanDriveBodyView)
        {
            StopBodyMotion();
            return;
        }
        var movement = player!.CharacterMovement;
        if (bodyMotion is null)
        {
            bodyEye = player.GetComponentsByClass<UCameraComponent>().FirstOrDefault();
            if (bodyEye is null) return;
            originalEye = bodyEye.RelativeLocation;
            restingFov = bodyEye.FieldOfView;
            originalSpeed = movement.MaxWalkSpeed;
            originalAcceleration = movement.MaxAcceleration;
            originalBraking = movement.BrakingDecelerationWalking;
            movement.MaxAcceleration = Traversal.Acceleration;
            movement.BrakingDecelerationWalking = Traversal.Braking;
            bodyMotion = new(Traversal);
        }
        if (bodyEye is null || !SystemLibrary.IsValid(bodyEye))
        {
            StopBodyMotion();
            return;
        }
        var yaw = new FRotator(0, player.ActorRotation.Yaw, 0);
        var velocity = movement.Velocity;
        var ahead = MathLibrary.GetForwardVector(yaw);
        var right = MathLibrary.GetRightVector(yaw);
        var frame = bodyMotion.Step(delta, velocity.X * ahead.X + velocity.Y * ahead.Y,
            velocity.X * right.X + velocity.Y * right.Y, velocity.Z, movement.IsFalling());
        movement.MaxWalkSpeed = frame.SpeedLimit;
        PlayMotionCues(bodyMotion);
        SwingArms(bodyMotion, right);
        bodyEye.FieldOfView = restingFov + frame.FovOffset;
        var offset = ahead * frame.Forward + right * frame.Side + new FVector(0, 0, frame.Height);
        var parent = bodyEye.AttachParent;
        if (parent is not null)
            offset = MathLibrary.InverseTransformDirection(parent.GetSocketTransform(bodyEye.AttachSocketName), offset);
        bodyEye.SetRelativeLocation(originalEye + offset, false, out _, true);
    }

    private void StopBodyMotion()
    {
        if (bodyMotion is null) return;
        EndArmPose();
        soleIndex = 0;
        if (bodyEye is not null && SystemLibrary.IsValid(bodyEye))
        {
            bodyEye.SetRelativeLocation(originalEye, false, out _, true);
            bodyEye.FieldOfView = restingFov;
        }
        if (Alive(player))
        {
            var movement = player!.CharacterMovement;
            movement.MaxWalkSpeed = originalSpeed;
            movement.MaxAcceleration = originalAcceleration;
            movement.BrakingDecelerationWalking = originalBraking;
        }
        bodyEye = null;
        bodyMotion = null;
    }
}
