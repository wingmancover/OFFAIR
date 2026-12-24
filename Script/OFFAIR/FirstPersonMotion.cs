namespace Offair.Managed;

internal sealed record MotionProfile(
    float CruiseSpeed = 460,
    float RunSpeed = 660,
    float Acceleration = 2350,
    float Braking = 1800,
    double RunRamp = .22,
    double RunKick = .74,
    double RunFootfall = .30,
    double StrideLength = 335,
    double StepHeight = .72,
    double StepWidth = .85,
    double LateralWeight = 1.9,
    double LandingWeight = 3.4,
    double ShakeScale = 1,
    double ArmScale = 1,
    double ExtraFov = 5.5,
    double MotionScale = 1,
    bool AllowStrafeSprint = false);

internal readonly record struct BodyFrame(float SpeedLimit, float FovOffset, double Forward, double Side, double Height);

internal sealed class FirstPersonMotion(MotionProfile profile)
{
    private double ramp, phase, amplitude, run, sideLean, forwardLean, lift;
    private double previousForward, previousSide, fallSpeed, landingAge, impact;
    private bool airborne, running;
    private double kickAge, kick;
    private double pulseAge, pulseStrength, contactCooldown;
    public double Phase => phase;
    public double Swing => Math.Sin(phase) * amplitude * profile.ArmScale;
    public double Drive => amplitude * profile.ArmScale;
    public double Run => run;
    public double Landing { get; private set; }
    public bool Footfall { get; private set; }
    public bool Takeoff { get; private set; }

    public void Impulse(double strength)
    {
        pulseStrength = Math.Clamp(strength, 0, 1);
        pulseAge = 0;
    }

    private static double Approach(double value, double target, double rate, double delta) =>
        target + (value - target) * Math.Exp(-rate * delta);

    public BodyFrame Step(double delta, double forward, double side, double vertical, bool falling, bool sprintRequested)
    {
        delta = Math.Clamp(delta, 0, .1);
        double speed = Math.Sqrt(forward * forward + side * side);
        // The Lab already filters direction on input. Let velocity drive the
        // gait, but never restart the sprint ramp during a direction reversal.
        bool advancing = (profile.AllowStrafeSprint && sprintRequested) ||
            (speed > profile.CruiseSpeed * .45 && forward > Math.Abs(side) * .85);
        bool sprint = sprintRequested && (falling ? running : advancing);
        if (sprint != running)
        {
            kick = falling ? 0 : profile.RunKick * (sprint ? 1 : -ramp);
            kickAge = 0;
            running = sprint;
        }
        double change = delta / Math.Max(.01, profile.RunRamp);
        ramp = running ? Math.Min(1, ramp + change) : advancing ? Math.Max(0, ramp - change) : 0;
        double stride = ramp * ramp * (3 - 2 * ramp);
        double limit = profile.CruiseSpeed + (profile.RunSpeed - profile.CruiseSpeed) * stride;
        double pace = Math.Clamp(speed / profile.RunSpeed, 0, 1);
        run = Approach(run, stride * pace, 11, delta);
        amplitude = Approach(amplitude, falling ? 0 : pace, 13, delta);
        double priorPhase = phase;
        if (!falling) phase = (phase + Math.Tau * speed * delta / profile.StrideLength) % Math.Tau;
        contactCooldown = Math.Max(0, contactCooldown - delta);
        Footfall = !falling && !airborne && contactCooldown == 0 && speed > 100 &&
            (phase < priorPhase || (priorPhase < Math.PI && phase >= Math.PI));
        Takeoff = !airborne && falling && vertical > 80;
        Landing = 0;
        if (Footfall)
        {
            contactCooldown = .15;
            if (pulseAge > .15) Impulse(.1 * pace * pace + profile.RunFootfall * run);
        }

        double surge = Math.Clamp((forward - previousForward) / profile.RunSpeed, -1, 1);
        double sway = Math.Clamp((side - previousSide) / profile.RunSpeed, -1, 1);
        forwardLean = Approach(forwardLean - 2.4 * surge, 0, 12, delta);
        sideLean = Approach(sideLean - 1.6 * sway, profile.LateralWeight * Math.Clamp(side / profile.RunSpeed, -1, 1), 9, delta);
        previousForward = forward;
        previousSide = side;

        if (falling) fallSpeed = Math.Max(fallSpeed, -vertical);
        else if (airborne)
        {
            Landing = Math.Clamp((fallSpeed - 120) / 420, 0, 1);
            impact = profile.LandingWeight * Landing;
            if (Landing > 0)
            {
                Impulse(Landing);
                contactCooldown = .19;
            }
            landingAge = fallSpeed = 0;
        }
        airborne = falling;
        lift = Approach(lift, falling ? Math.Clamp(-vertical / 340, -1.2, 1.2) : 0, 16, delta);
        landingAge = Math.Min(landingAge + delta, 1);
        double compression = impact * Math.Sin(landingAge * 19) * Math.Exp(-landingAge * 10);
        double scale = profile.MotionScale;
        pulseAge = Math.Min(1, pulseAge + delta);
        double shock = profile.ShakeScale * pulseStrength * Math.Exp(-17 * pulseAge);
        kickAge = Math.Min(1, kickAge + delta);
        double push = profile.ShakeScale * kick * Math.Sin(33 * kickAge) * Math.Exp(-12 * kickAge);
        return new BodyFrame((float)limit, (float)(profile.ExtraFov * run * scale),
            (forwardLean - push - shock * Math.Sin(47 * pulseAge)) * scale,
            (sideLean + profile.StepWidth * amplitude * Math.Sin(phase) + .73 * shock * Math.Sin(83 * pulseAge)) * scale,
            (lift - compression - .65 * push - profile.StepHeight * amplitude * Math.Cos(2 * phase) + shock * Math.Sin(109 * pulseAge)) * scale);
    }
}
