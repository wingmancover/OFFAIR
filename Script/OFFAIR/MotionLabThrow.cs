using UnrealSharp.CoreUObject;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Local animation clock. The release marker is crossed exactly once, including on a long frame.
    private double labThrowTime, labThrowRelease, labThrowFocus;
    private bool LabThrowing => labThrowRelease > 0;

    private void BeginLabThrow()
    {
        labThrowFocus = SmoothLab(labFocus);
        labThrowRelease = .15 - .05*labThrowFocus;
        labThrowTime = 0;
        labRecharge = .45f;
        labAction = labInspect = labRaise = 0;
    }

    private void CancelLabThrow() => labThrowRelease = labThrowTime = labThrowFocus = 0;

    private void TickLabThrow(float delta)
    {
        double flightStep = delta;
        if (LabThrowing)
        {
            bool winding = labThrowTime < labThrowRelease;
            labThrowTime += delta;
            if (winding && labThrowTime >= labThrowRelease)
            {
                controller!.GetPlayerViewPoint(out var eye,out var view);
                LaunchLabDisc(eye,view);
                // Stay in melee. LaunchLabDisc takes the physical blade away
                // and the next attack can immediately interrupt the follow-through.
                labEquip = 0;
                labCarryPose = null;
                labWaitForAimUp = labAimButton.Held;
                bodyMotion?.Impulse(.25);
                flightStep = labThrowTime - labThrowRelease;
            }
            if (labThrowTime >= labThrowRelease + .28) CancelLabThrow();
        }
        AdvanceLabDisc((float)flightStep);
    }

    private LabHand PoseLabThrow(LabHand pose, int side)
    {
        static FVector Blend(FVector a, FVector b, double t) => a + (b-a)*t;
        double ready = LabThrowing ? labThrowFocus : SmoothLab(labFocus)*SmoothLab(labEquip);
        double t = labThrowTime - labThrowRelease;
        if (side < 0)
        {
            // Let the free hand lead the framing, then clear the lower left before the sweep.
            double guide = ready * (LabThrowing ? 1-RampLab(labThrowTime,0,labThrowRelease*.85) : 1);
            var reach = new FVector(32,15.5,-9.5+.12*Math.Sin(labTime*2.35));
            return pose with {
                Wrist = Blend(pose.Wrist,reach,guide),
                Pitch = pose.Pitch + (.12-pose.Pitch)*guide,
                Brace = pose.Brace + (.84-pose.Brace)*guide,
                Open = pose.Open + (.96-pose.Open)*guide,
                Fist = pose.Fist*(1-guide), Gesture = guide
            };
        }

        var drawn = new FVector(18,39,-5);
        if (!LabThrowing)
            return pose with { Wrist = Blend(pose.Wrist,drawn,ready) };

        // Quick use and a prepared cast converge on the same release and follow-through.
        double sweep = RampLab(t,-.095,.055);
        double spread = RampLab(t,-.016,.032);
        double recover = RampLab(t,.115,.28);
        var start = Blend(pose.Wrist,drawn,ready);
        var back = Blend(new(27.5,28,-10),drawn,ready);
        var arm = Blend(start,back,RampLab(labThrowTime,0,labThrowRelease-.095));
        arm = Blend(arm,new(31,7,-9.5),sweep);
        arm = Blend(arm,new(23,-3,-17),RampLab(t,.025,.135));
        arm = Blend(arm,new(20,11,-26),RampLab(t,.12,.205));
        return pose with {
            Wrist = Blend(arm,pose.Wrist,recover),
            Pitch = .08 + (pose.Pitch-.08)*recover,
            Brace = (.36*sweep+.46*spread)*(1-recover),
            Open = spread*(1-recover) + pose.Open*recover,
            Token = 1-spread, Fist = pose.Fist*recover, Gesture = 1-recover
        };
    }
}
