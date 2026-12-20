using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using UnrealSharp.InputCore;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double DashDuration = .24, DashCooldown = 1.0;
    private double labDashCooldown;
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

    internal (float Phase, float Strength, float Side) LabDashLines => labDashing
        ? ((float)DashPhase,(float)DashWeight,(float)labDashLocal.Y) : default;

    private TStrongObjectPtr<UTexture2D>? labDashStreak;
    internal UTexture2D? LabDashStreak => labDashStreak?.Value;

    // One tapered, soft alpha mask for all streaks. HUD lines render opaque on this path.
    private static UTexture2D MakeDashStreak()
    {
        const int width=128, height=32;
        var pixels=new byte[18+width*height*4];
        pixels[2]=2; pixels[12]=width; pixels[14]=height; pixels[16]=32; pixels[17]=40;
        for (int x=0;x<width;x++)
        {
            double u=(x+.5)/width;
            double fade=RampLab(u,0,.76)*(1-RampLab(u,.76,1));
            for (int y=0;y<height;y++)
            {
                double v=(2*(y+.5)/height-1)/(.45+.55*fade);
                int p=18+4*(y*width+x);
                pixels[p]=pixels[p+1]=pixels[p+2]=255;
                pixels[p+3]=(byte)(255*fade*(.77*Math.Exp(-56*v*v)+.23*Math.Exp(-5*v*v)));
            }
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }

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
        bool blocked = LabDazed || LabCarryBusy || LabSettingsOpen || LabWheelOpen || labTakeTarget is not null
            || labClimbing || LabSliding || labLow || player.IsCrouched || (LabPerfect && !(LabDodgeCounter && labDashing && labReturnStep==0))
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
            EndLabDash();
            SprintEnabled = !blocked && forwardHeld && SprintEnabled;
            return;
        }

        // A straight run uses normal gait acceleration and never spends a dodge.
        SprintEnabled = forwardHeld && !labDashing;
        if (labDashing)
        {
            labDashAge += delta;
            if (labDashAge>=DashDuration) EndLabDash();
            return;
        }

        // Consume the first direction even for a run. Turning with Shift held cannot launch.
        labDashArmed = (pressed && labDashCooldown<=0) || (labDashArmed && held);
        // W vetoes the press even when S cancels its axis. Releasing W must not
        // trigger a delayed dodge while the same Shift is still down.
        if (labDashArmed && (controller!.IsInputKeyDown(new FKey("W")) || LabPress("W")))
            labDashArmed = false;
        if (!labDashArmed || input.Length()<.5) return;
        labDashArmed = false;
        if (input.X>.985) return;
        labSlipping = labSlipReady;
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
            - (1180-LabProfile.CruiseSpeed)*RampLab(t,.42,1);
        movement.MaxWalkSpeed = (float)speed;
        movement.Velocity = labDashAxis*speed;
    }

    private void EndLabDash()
    {
        if (!labDashing) return;
        labDashing = labSlipping = false;
        labDashAge = 0;
        labDashAxis = default; // The settling arms still use the original local direction.
        if (!Alive(player)) return;
        var movement = player!.CharacterMovement;
        movement.GroundFriction = labDashFriction;
        movement.MaxAcceleration = LabProfile.Acceleration;
        movement.BrakingDecelerationWalking = LabProfile.Braking;
        var v = movement.Velocity;
        double speed = Math.Sqrt(v.X*v.X+v.Y*v.Y);
        double limit = LabProfile.CruiseSpeed;
        if (speed>limit) movement.Velocity = new FVector(v.X*limit/speed,v.Y*limit/speed,v.Z);
    }

    private void ResetLabDash()
    {
        EndLabDash();
        labDashArmed = labDashHands = false;
        labDashLocal = default;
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
        double sweep;
        double recoil = RampLab(t,.17,.255);
        var ready = new FVector(26+4*load,21+3*load,-17+8*load);
        FVector end, fingers, thumb;
        double open = .83;
        if (labDashLocal.X<-.985)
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
            // Only the arm on the launch side sweeps. Keep the far hand below
            // the lens throughout windup and follow-through, even with gear selected.
            if (side*labDashLocal.Y<0)
                return new DashHand(new FVector(13,25,-32),new FVector(.86,-.08,-.5),
                    new FVector(0,-.72,.65),.45,weight);
            sweep = RampLab(t,.043,.144);
            end = new FVector(32+3*labDashLocal.X,-10+3*recoil,-3.7-1.6*recoil);
            fingers = new FVector(.52,-.8,.32);
            thumb = new FVector(-.73,-.42,.59);
        }
        var tips = new FVector(1,-.18,.15);
        var edge = new FVector(0,-.82,.52);
        return new DashHand(ready+(end-ready)*sweep,tips+(fingers-tips)*sweep,
            edge+(thumb-edge)*sweep,open,weight);
    }
}

public partial class ARegionHUD
{
    private void DrawLabDashLines(ARegionLoopDirector stage)
    {
        var (phase,strength,side) = stage.LabDashLines;
        if (strength<=0 || stage.LabDashStreak is not { } streak) return;
        bool back = Math.Abs(side)<.18f;
        // Fixed lanes drift with the scenery. Backsteps draw in from both edges.
        for (int edge=-1;edge<=1;edge+=2)
        {
            float flow = back ? 1 : edge*Math.Sign(side);
            for (int i=0;i<10;i++)
            {
                int seed = (i*7+edge+11)%11;
                float y = (i-4.5f)*.076f + (seed-5)*.004f;
                float depth = .094f + (seed-5)*.008f + flow*(phase-.5f)*.26f;
                float length = (.086f+.013f*seed)*strength;
                float slope = y*(back ? 2f : .64f);
                float x = (edge<0 ? depth : 1-depth)*CanvasWidth;
                float cy = (.5f+y-slope*depth)*CanvasHeight;
                float dx = -edge*flow*length*CanvasWidth, dy = -slope*flow*length*CanvasHeight;
                float span = MathF.Sqrt(dx*dx+dy*dy), height = (13+seed*1.3f)*unit;
                var ink = new FLinearColor(.68f,.9f,1,(.28f+.035f*seed)*strength);
                DrawTexture(streak,x-span*.5f,cy-height*.5f,span,height,0,0,1,1,ink,
                    EBlendMode.BLEND_Translucent,1,false,MathF.Atan2(dy,dx)*180/MathF.PI,new FVector2D(.5,.5));
            }
        }
    }
}
