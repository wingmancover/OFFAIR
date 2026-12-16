namespace Offair.Managed;

internal sealed record MotionProfile(
    float CruiseSpeed = 460,
    float RunSpeed = 660,
    float Acceleration = 2350,
    float Braking = 1800,
    double RunDelay = .32,
    double RunRamp = .48,
    double StrideLength = 335,
    double StepHeight = .72,
    double StepWidth = .85,
    double LateralWeight = 1.9,
    double LandingWeight = 3.4,
    double ExtraFov = 5,
    double MotionScale = 1);

internal readonly record struct BodyFrame(float SpeedLimit, float FovOffset, double Forward, double Side, double Height);

internal sealed class FirstPersonMotion(MotionProfile profile)
{
    private double travelTime, phase, amplitude, run, sideLean, forwardLean, lift;
    private double previousForward, previousSide, fallSpeed, landingAge, impact;
    private bool airborne;

    private static double Approach(double value, double target, double rate, double delta) =>
        target + (value - target) * Math.Exp(-rate * delta);

    public BodyFrame Step(double delta, double forward, double side, double vertical, bool falling)
    {
        delta = Math.Clamp(delta, 0, .1);
        double speed = Math.Sqrt(forward * forward + side * side);
        if (!falling)
        {
            bool advancing = forward > profile.CruiseSpeed * .75 && forward > Math.Abs(side) * .85;
            travelTime = advancing ? Math.Min(travelTime + delta, profile.RunDelay + profile.RunRamp) : 0;
        }
        double ramp = Math.Clamp((travelTime - profile.RunDelay) / profile.RunRamp, 0, 1);
        double stride = ramp * ramp * (3 - 2 * ramp);
        double limit = profile.CruiseSpeed + (profile.RunSpeed - profile.CruiseSpeed) * stride;
        double pace = Math.Clamp(speed / profile.RunSpeed, 0, 1);
        run = Approach(run, stride * pace, 7, delta);
        amplitude = Approach(amplitude, falling ? 0 : pace, 13, delta);
        if (!falling) phase = (phase + Math.Tau * speed * delta / profile.StrideLength) % Math.Tau;

        double surge = Math.Clamp((forward - previousForward) / profile.RunSpeed, -1, 1);
        double sway = Math.Clamp((side - previousSide) / profile.RunSpeed, -1, 1);
        forwardLean = Approach(forwardLean - 2.4 * surge, 0, 12, delta);
        sideLean = Approach(sideLean - 1.6 * sway, profile.LateralWeight * Math.Clamp(side / profile.RunSpeed, -1, 1), 9, delta);
        previousForward = forward;
        previousSide = side;

        if (falling) fallSpeed = Math.Max(fallSpeed, -vertical);
        else if (airborne)
        {
            impact = profile.LandingWeight * Math.Clamp((fallSpeed - 120) / 420, 0, 1);
            landingAge = fallSpeed = 0;
        }
        airborne = falling;
        lift = Approach(lift, falling ? Math.Clamp(-vertical / 340, -1.2, 1.2) : 0, 16, delta);
        landingAge = Math.Min(landingAge + delta, 1);
        double compression = impact * Math.Sin(landingAge * 19) * Math.Exp(-landingAge * 10);
        double scale = profile.MotionScale;
        return new BodyFrame((float)limit, (float)(profile.ExtraFov * run * scale),
            forwardLean * scale, (sideLean + profile.StepWidth * amplitude * Math.Sin(phase)) * scale,
            (lift - compression - profile.StepHeight * amplitude * Math.Cos(2 * phase)) * scale);
    }
}
