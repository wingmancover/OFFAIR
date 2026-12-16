using UnrealSharp;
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

    private bool CanDriveBodyView => Initialized && Transition == 0 && !FirstReturnActive &&
        GuideShot == 0 && !VistaActive && !RecordsOpen && !RemoteActive && !GMOpen &&
        !PuzzleSubmitting && controller!.ViewTarget == player;

    private void TickBodyMotion(float delta)
    {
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
