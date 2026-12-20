using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double DashDuration = .24, DashCooldown = 1.0;
    private double labDashCooldown, labRunHold;
    internal float LabDashRecovery => (float)(labDashCooldown/DashCooldown);
    // The hands follow through after movement ends. A real hand action can take over early.
    private const double DashHandDuration = .40;
    private double DashHandTime => DashCooldown-labDashCooldown;
    private bool labDashHands;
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
        bool freeHands = !LabReloading && !LabThrowing && !LabSwitching && !labCasting
            && labGuard<=0 && labPistolFeedback<=0;
        if (!freeHands || DashHandTime>=DashHandDuration) labDashHands = false;
        if (blocked || movement.IsFalling())
        {
            labDashArmed = labDashHands = false;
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
        labDashHands = freeHands;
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
        labDashAxis = default; // The settling arms still use the original local direction.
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
        labDashArmed = labDashHands = false;
        labDashLocal = default;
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

    // Y is outward from each shoulder. Negative Y reaches across the chest.
    private readonly record struct DashHand(FVector Wrist,FVector Fingers,FVector Thumb,double Open,double Weight)
    {
        public LabHand Blend(LabHand pose)
        {
            double keep = 1-Weight;
            return pose with
            {
                Wrist=pose.Wrist*keep+Wrist*Weight, Open=pose.Open*keep+Open*Weight,
                Brace=pose.Brace*keep+.72*Weight, Fist=pose.Fist*keep,
                Reader=pose.Reader*keep, Token=pose.Token*keep, Gesture=pose.Gesture*keep
            };
        }
    }

    private DashHand PoseLabDash(int side)
    {
        double t = DashHandTime;
        double weight = RampLab(t,0,.065)*(1-RampLab(t,.235,DashHandDuration));
        double load = RampLab(t,0,.065);
        double sweep = RampLab(t,.045,.155);
        double recoil = RampLab(t,.17,.255);
        var ready = new FVector(26+4*load,21+3*load,-17+8*load);
        FVector end, fingers, thumb;
        double open = .83;
        if (labDashLocal.X>.985)
        {
            // Drive an upright left palm forward and pull the other elbow behind the ribs.
            if (side<0)
            {
                end = new FVector(42-4*recoil,14+2*recoil,-5.8-1.6*recoil);
                fingers = new FVector(.32,-.08,.95);
                thumb = new FVector(0,-1,.06);
                open = 1;
            }
            else
            {
                end = new FVector(12,29,-23);
                fingers = new FVector(1,-.1,-.2);
                thumb = new FVector(0,-.65,.7);
            }
        }
        else if (labDashLocal.X<-.985)
        {
            // Spread, then cross the forearms on two different planes, left above right.
            bool high = side<0;
            ready.Y += 5*load;
            ready.Z += high ? 3 : -3;
            sweep = high ? RampLab(t,.035,.128) : RampLab(t,.049,.139);
            end = new FVector(high ? 29 : 34,-8.8+2*recoil,(high ? -1.4 : -9.5)-1.2*recoil);
            fingers = new FVector(.34,-.9,high ? .2 : -.1);
            thumb = new FVector(-.72,-.32,.62);
            open = .79;
        }
        else
        {
            // The outside hand reaches first. The other follows over that forearm.
            bool across = side*labDashLocal.Y>0;
            double diagonal = labDashLocal.X;
            if (across)
            {
                sweep = RampLab(t,.043,.144);
                end = new FVector(32+3*diagonal,-10+3*recoil,-3.7-1.6*recoil);
                fingers = new FVector(.52,-.8,.32);
                thumb = new FVector(-.73,-.42,.59);
            }
            else
            {
                sweep = RampLab(t,.025,.135);
                end = new FVector(40+3*diagonal,21-2*recoil,-8.5-2*recoil);
                fingers = new FVector(.71,.62,.33);
                thumb = new FVector(.68,-.72,.18);
                open = .94;
            }
        }
        var tips = new FVector(1,-.18,.15);
        var edge = new FVector(0,-.82,.52);
        return new DashHand(ready+(end-ready)*sweep,tips+(fingers-tips)*sweep,
            edge+(thumb-edge)*sweep,open,weight);
    }
}
