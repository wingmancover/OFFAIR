using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double DashDuration = .24;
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
        bool airborne = movement.IsFalling();
        if (blocked || airborne)
        {
            labDashArmed = false;
            EndLabDash(LabProfile.CruiseSpeed);
            SprintEnabled = !blocked && held && SprintEnabled;
            return;
        }

        if (labDashing)
        {
            labDashAge += delta;
            if (labDashAge>=DashDuration)
                EndLabDash(held ? LabProfile.RunSpeed : LabProfile.CruiseSpeed);
        }
        else
        {
            labDashArmed = pressed || (labDashArmed && held);
            if (labDashArmed)
            {
                var input = LabMoveIntent();
                if (input.Length()>.5)
                {
                    labDashArmed = false;
                    labDashing = true;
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
            }
        }
        // Start blending the gait under the recovery, without a dip to walking speed.
        SprintEnabled = held && !labDashArmed && (!labDashing || DashPhase>=.36);
    }

    private void DriveLabDash()
    {
        var movement = player!.CharacterMovement;
        double t = DashPhase;
        double speed = 650 + 530*RampLab(t,0,.22)
            - (1180-(labShiftButton.Held ? LabProfile.RunSpeed : LabProfile.CruiseSpeed))*RampLab(t,.42,1);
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
        // A reset can run between input ticks. Preserve the debounced hold until release.
        if (Alive(controller) && ShiftDown) labShiftButton.Sample(true,true);
        labShiftButton.ConsumeHold();
    }

    private void ApplyLabDashView(ref FVector offset)
    {
        double t = DashPhase, drive = DashWeight;
        double settle = RampLab(t,.57,.81)-RampLab(t,.81,1);
        offset += labDashAxis*(3.2*drive-1.1*settle) + new FVector(0,0,-6.4*drive+1.1*settle);
        bodyEye!.FieldOfView += (float)(6.5*drive*(1-LabAim)*(1-bodyMotion!.Run));
    }

    private LabHand PoseLabDash(LabHand pose, int side)
    {
        // Let a live grip travel with the wrist. Keep sight alignment and two-hand actions intact.
        if (LabReloading || LabThrowing || LabSwitching || labCasting || labGuard>0) return pose;
        double t = DashPhase, weight = DashWeight;
        if (pose.Token>0 || pose.Reader>0)
        {
            var tuck = new FVector(-2.8,2.2,-3.6);
            return pose with { Wrist=pose.Wrist+tuck*(weight*(1-LabAim)) };
        }

        // Lead with the left arm on forward starts. Counterbalance a side step
        // with the opposite hand, and float both palms forward when retreating.
        double lateral = labDashLocal.Y;
        double lead = side<0 ? 1+Math.Min(0,lateral) : Math.Max(0,-lateral);
        // Keep the free hand in view when the opposite hand has to retain a weapon.
        if (side<0 && LabHandHasProp) lead = Math.Max(.72,lead);
        double back = Math.Max(0,-labDashLocal.X);
        lead += (.74-lead)*back;
        double reach = RampLab(t,.08,.48);
        var trailing = new FVector(24-5*reach,26+2*reach,-15-6*reach);
        var leading = new FVector(31+6*reach,16-3*reach,-7-3*reach);
        var target = trailing+(leading-trailing)*lead;
        target.Y += 3*side*lateral + 3*back;
        return pose with {
            Wrist=pose.Wrist+(target-pose.Wrist)*weight,
            Open=pose.Open+(.84-pose.Open)*weight,
            Pitch=pose.Pitch+(.18-.14*reach-pose.Pitch)*weight,
            Brace=.57*weight, Fist=pose.Fist*(1-weight)
        };
    }
}
