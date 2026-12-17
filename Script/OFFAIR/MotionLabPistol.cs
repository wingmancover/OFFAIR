using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private TStrongObjectPtr<USoundBase>? labHushCue;
    private float labPistolFeedback;
    private const float LabPistolBeat = .19f;

    // Constant rest rotation in Hush's visual frame. Its inverse is applied only once to the socket.
    private static FQuat LabPistolPalm => MathLibrary.MakeRotFromXZ(new(1,-.45,.32),new(0,-.14,1)).ToQuaternion;

    private LabHand PoseLabPistol(FVector free, double pitch, double open, double run, double low,
        double walk, double swing, double rise, double breath)
    {
        double equip = SmoothLab(labEquip);
        double focus = SmoothLab(labFocus);
        double t = 1 - labPistolFeedback / LabPistolBeat;
        double pulse = RampLab(t,0,.17) - RampLab(t,.17,.83);
        double settle = RampLab(t,.58,.81) - RampLab(t,.81,1);
        double gait = walk*(1-.84*focus);
        double carry = run*(1-focus);
        var rest = new FVector(32.1-.45*low,18.8-.7*low,-14.65+.4*low);
        var wrist = rest + (new FVector(31,5.47,-12.15)-rest)*focus;
        wrist += new FVector(-2.3,2.5,-1.2)*carry
            + new FVector(1.25*swing,-.9*swing,.92*rise)*(gait*(.62+carry))
            + new FVector(-1.35*pulse,0,.87*pulse-.18*settle+breath*(.7-.52*focus));
        var facing = new FRotator(-2.8*(1-focus)-2.4*carry+5.4*pulse-.85*settle+.45*rise*gait,
            -11*(1-focus)+3*carry+1.4*gait*swing,-4*(1-focus)-5*carry+.9*rise*gait);
        return new(free+(wrist-free)*equip,pitch,open*(1-equip),0,RampLab(run,.08,.78)*(1-equip),
            0,equip,PistolPalm:facing.ToQuaternion*LabPistolPalm);
    }
}
