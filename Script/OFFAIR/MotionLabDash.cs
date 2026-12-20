using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double DashDuration = .24, DashCooldown = 1.0;
    private double labDashCooldown, labRunHold;
    internal float LabDashRecovery => (float)(labDashCooldown/DashCooldown);
    private FightButton labShiftButton;
    private bool labDashArmed, labDashing;
    private double labDashAge;
    private FVector labDashAxis, labDashLocal;
    private float labDashFriction;
    private double DashPhase => labDashAge / DashDuration;
    private double DashWeight => labDashing ? RampLab(DashPhase,0,.28)*(1-RampLab(DashPhase,.55,1)) : 0;

    // Read intention rather than inertia: a side dodge must work during a forward stride.
    private FVector LabMoveIntent()
    {
        double Key(string name) => controller!.IsInputKeyDown(new FKey(name)) ? 1 : 0;
        var keys = new FVector(Key("W")-Key("S"),Key("D")-Key("A"),0);
        if (keys.Length()>.01) return FVector.Normalize(keys);
        var stick = new FVector(controller!.GetInputAnalogKeyState(new FKey("Gamepad_LeftY")),
            controller.GetInputAnalogKeyState(new FKey("Gamepad_LeftX")),0);
        return stick.Length()>.22 ? FVector.Normalize(stick) : default;
    }

    // Both shifts are one button. Holding before moving arms a single launch.
    // Sample even while blocked so a held key cannot launch on leaving a menu.
    private void TickLabDash(float delta, FVector forward, FVector right)
    {
        var movement = player!.CharacterMovement;
        // Releasing one Shift can mask the other for a single input sample.
        bool down = ShiftDown;
        bool pressed = labShiftButton.Sample(down,down || LabPress("LeftShift") || LabPress("RightShift"));
        bool held = labShiftButton.Held;
        bool blocked = LabCarryBusy || LabSettingsOpen || LabWheelOpen || labTakeTarget is not null
            || labClimbing || LabSliding || labLow || player.IsCrouched || LabPerfect
            || labImpact==LabImpact.Hurt || (labCounterStrike && labStrikeSide!=0);
        var input = held || pressed ? LabMoveIntent() : default;
        // Only straight ahead qualifies. A little stick drift is tolerated.
        bool forwardHeld = held && input.X>.985;
        if (blocked || movement.IsFalling())
        {
            labDashArmed = false;
            EndLabDash(LabProfile.CruiseSpeed);
            SprintEnabled = !blocked && forwardHeld && SprintEnabled;
            if (!SprintEnabled) labRunHold = 0;
            return;
        }

        // A press during cooldown is consumed immediately, never queued for later.
        // Run independently of the cooldown, but ignore brief taps when recovering.
        labRunHold = forwardHeld && (!labDashing || labDashLocal.X>.985) ? labRunHold+delta : 0;
        SprintEnabled = labRunHold>=.12;
        if (labDashing)
        {
            labDashAge += delta;
            if (labDashAge>=DashDuration)
                EndLabDash(SprintEnabled ? LabProfile.RunSpeed : LabProfile.CruiseSpeed);
            return;
        }

        labDashArmed = (pressed && labDashCooldown<=0) || (labDashArmed && held);
        if (!labDashArmed || input.Length()<.5) return;
        labDashArmed = false;
        labDashing = true;
        labDashCooldown = DashCooldown;
        labDashAge = 0;
        labDashLocal = input;
        labDashAxis = forward*input.X+right*input.Y;
        // Keep UE walking, floor tests and capsule collisions. Remove steering
        // and braking for the burst so releasing a key cannot shorten the step.
        labDashFriction = movement.GroundFriction;
        movement.GroundFriction = movement.MaxAcceleration = movement.BrakingDecelerationWalking = 0;
        if (MovementCues.Count==6)
        {
            UGameplayStatics.PlaySound2D(MovementCues[soleIndex],.32f,.91f);
            UGameplayStatics.PlaySound2D(MovementCues[5],.34f,1.16f);
        }
    }

    private void DriveLabDash()
    {
        var movement = player!.CharacterMovement;
        double t = DashPhase;
        double speed = 650 + 530*RampLab(t,0,.22)
            - (1180-(SprintEnabled ? LabProfile.RunSpeed : LabProfile.CruiseSpeed))*RampLab(t,.42,1);
        movement.MaxWalkSpeed = (float)speed;
        movement.Velocity = labDashAxis*speed;
    }

    private void EndLabDash(float limit)
    {
        if (!labDashing) return;
        labDashing = false;
        labDashAge = 0;
        labDashAxis = labDashLocal = default;
        if (!Alive(player)) return;
        var movement = player!.CharacterMovement;
        movement.GroundFriction = labDashFriction;
        movement.MaxAcceleration = LabProfile.Acceleration;
        movement.BrakingDecelerationWalking = LabProfile.Braking;
        var v = movement.Velocity;
        double speed = Math.Sqrt(v.X*v.X+v.Y*v.Y);
        if (speed>limit) movement.Velocity = new FVector(v.X*limit/speed,v.Y*limit/speed,v.Z);
    }

    private void ResetLabDash()
    {
        EndLabDash(LabProfile.CruiseSpeed);
        labDashArmed = false;
        labRunHold = 0;
        // A reset can run between input ticks. Preserve the debounced hold until release.
        if (Alive(controller) && ShiftDown) labShiftButton.Sample(true,true);
        labShiftButton.ConsumeHold();
    }

    private void ApplyLabDashView(ref FVector offset)
    {
        double t = DashPhase, drive = DashWeight;
        // Lag in the launch frame, even if the player turns. Leave aim rotation alone.
        double lag = RampLab(t,0,.33)*(1-RampLab(t,.38,.91));
        double settle = RampLab(t,.61,.84)-RampLab(t,.84,1);
        double scale = 1-.8*LabAim;
        offset += labDashAxis*((-13.5*lag+1.6*settle)*scale)
            + new FVector(0,0,(-6.4*drive+1.1*settle)*scale);
        bodyEye!.FieldOfView += (float)(6.5*drive*(1-LabAim)*(1-bodyMotion!.Run));
    }

    private LabHand PoseLabDash(LabHand pose, int side)
    {
        // Let a live grip travel with the wrist. Keep sight alignment and two-hand actions intact.
        if (LabReloading || LabThrowing || LabSwitching || labCasting || labGuard>0) return pose;
        double t = DashPhase, weight = DashWeight;
        // Y is measured outwards for each arm. Move both wrists against the step.
        double lateral = labDashLocal.Y;
        double sweep = RampLab(t,.08,.55);
        double across = -side*lateral;
        if (pose.Token>0 || pose.Reader>0)
        {
            var tuck = new FVector(-2.8,1.2+across*5*sweep,-3.6);
            return pose with { Wrist=pose.Wrist+tuck*(weight*(1-LabAim)) };
        }

        var trailing = new FVector(25-5*sweep,23+3*sweep,-14-6*sweep);
        var reach = new FVector(31+8*sweep,16-5*sweep,-8-1.5*sweep);
        var target = side<0 ? reach : trailing;
        double fold = 0;
        if (labDashLocal.X<-.985)
        {
            // Lead with the left elbow and fold an open hand in front of the chest.
            if (side<0)
            {
                target = new FVector(29-6*sweep,14-13*sweep,-10.5+3.4*sweep);
                fold = sweep;
            }
        }
        else if (Math.Abs(lateral)>.2)
        {
            double retreat = Math.Max(0,-labDashLocal.X);
            if (across<0)
            {
                // The inside arm sweeps across the body, underneath the sightline.
                target = new FVector(31+3*sweep-7*retreat,16-(17+4*retreat)*sweep,-11+3.6*sweep);
                fold = .82*sweep;
            }
            else
            {
                target = new FVector(30-2*sweep,18+8*sweep,-10-4*sweep);
            }
        }
        return pose with {
            Wrist=pose.Wrist+(target-pose.Wrist)*weight,
            Open=pose.Open+(.84-.19*fold-pose.Open)*weight,
            Pitch=pose.Pitch+(.16-.12*sweep-pose.Pitch)*weight,
            Brace=(.57+.3*fold)*weight, Gesture=fold*weight, Fist=pose.Fist*(1-weight)
        };
    }
}
