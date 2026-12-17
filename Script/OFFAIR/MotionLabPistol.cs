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

    internal float LabAim => (float)SmoothLab(labFocus);
    internal float LabReticleRadius => (.033f+.028f*labPistolFeedback/LabPistolBeat)*(1-LabAim);

    // The HUD and the training trace use the same disk, in fractions of the half-view width.
    private FVector LabHushDirection(FRotator view)
    {
        var center = MathLibrary.GetForwardVector(view);
        float radius = LabReticleRadius;
        if (radius<=0 || bodyEye is null) return center;
        double a = System.Random.Shared.NextDouble()*Math.Tau;
        double r = Math.Sqrt(System.Random.Shared.NextDouble())*radius
            * Math.Tan(bodyEye.FieldOfView*Math.PI/360);
        var offset = MathLibrary.GetRightVector(view)*Math.Cos(a) + MathLibrary.GetUpVector(view)*Math.Sin(a);
        return FVector.Normalize(center + offset*r);
    }

    // Constant rest rotation in Hush's visual frame. Its inverse is applied only once to the socket.
    private static FQuat LabPistolPalm => MathLibrary.MakeRotFromXZ(new(1,-.45,.32),new(0,-.14,1)).ToQuaternion;

    private LabHand PoseLabPistol(FVector free, double pitch, double open, double run, double low,
        double walk, double swing, double rise, double breath)
    {
        double equip = SmoothLab(labEquip);
        double focus = LabAim;
        double t = 1 - labPistolFeedback / LabPistolBeat;
        double pulse = RampLab(t,0,.17) - RampLab(t,.17,.83);
        double settle = RampLab(t,.58,.81) - RampLab(t,.81,1);
        double gait = walk*(1-focus);
        double carry = run*(1-focus);
        var rest = new FVector(32.1-.45*low,18.8-.7*low,-14.65+.4*low);
        var wrist = rest + (new FVector(31,5.47,-11.28)-rest)*focus;
        wrist += new FVector(-2.3,2.5,-1.2)*carry
            + new FVector(1.25*swing,-.9*swing,.92*rise)*(gait*(.62+carry))
            + new FVector(-1.35*pulse,0,.87*pulse-.18*settle+breath*(.7-.62*focus));
        var facing = new FRotator(-2.8*(1-focus)-2.4*carry+5.4*pulse-.85*settle+.45*rise*gait,
            -11*(1-focus)+3*carry+1.4*gait*swing,-4*(1-focus)-5*carry+.9*rise*gait);
        return new(free+(wrist-free)*equip,pitch,open*(1-equip),0,RampLab(run,.08,.78)*(1-equip),
            0,equip,PistolPalm:facing.ToQuaternion*LabPistolPalm);
    }
}

public partial class ARegionHUD
{
    private void DrawLabHushReticle(ARegionLoopDirector stage,float x,float y)
    {
        float gap = viewW*.5f*stage.LabReticleRadius;
        var glow = stage.LabPulse>0 ? amber : mint;
        if (gap>2)
        {
            for(int i=0;i<4;i++)
            {
                float a = i*MathF.PI/2, vx=MathF.Cos(a), vy=MathF.Sin(a);
                Stroke(x+vx*gap,y+vy*gap,x+vx*(gap+12),y+vy*(gap+12),shadow,6);
                Stroke(x+vx*gap,y+vy*gap,x+vx*(gap+12),y+vy*(gap+12),white,3);
            }
        }
        if (stage.LabAim>.55f)
        {
            // Projected OFFAIR tally, with breaks at the cardinal points.
            float radius = 23 + 24*(1-stage.LabAim);
            for (int layer=0;layer<2;layer++)
            for (int i=0;i<48;i++)
            {
                if (i%12 is 0 or 11) continue;
                float a=i*MathF.Tau/48,b=(i+1)*MathF.Tau/48;
                float x0=x+MathF.Cos(a)*radius,y0=y+MathF.Sin(a)*radius;
                float x1=x+MathF.Cos(b)*radius,y1=y+MathF.Sin(b)*radius;
                Stroke(x0,y0,x1,y1,layer==0 ? shadow : glow,layer==0 ? 5 : 3);
            }
        }
        Dot(x,y,4.5f,shadow);
        Dot(x,y,3,stage.LabAim>.55f ? glow : white);
        if (stage.LabPulse>0)
            for (int i=0;i<4;i++)
            {
                float a=(i%2==0 ? -1 : 1), b=(i<2 ? -1 : 1);
                Stroke(x+a*7,y+b*7,x+a*13,y+b*13,amber,3);
            }
    }
}
