using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;
using V2 = System.Numerics.Vector2;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private TStrongObjectPtr<UTexture2D>? labWindSheet;
    internal UTexture2D? LabWindSheet => labWindSheet?.Value;

    // Distances in screen widths. Track the punching hand until contact,
    // then let the wake drift independently of hit stop and retraction.
    internal struct PunchWake
    {
        public V2 Start, Tip, Direction;
        public float Length, Width, Opacity, Drift;
        public bool Started, Released;
    }
    private PunchWake punchWind, leftPalmWind;
    internal PunchWake LabWind => punchWind;
    internal PunchWake LeftPalmWind => leftPalmWind;

    private void TickPunchWind(double delta)
    {
        if (labStrikeSide==0 || LabAirStrike || labCounterStrike || LabFinishing || LabClashActive
            || LabSwitching || LabDazed || RemoteActive || LabWheelOpen || LabSettingsOpen
            || !posingArms || movingArms is null || bodyEye is null || controller is null)
        {
            punchWind=leftPalmWind=default;
            return;
        }

        // The palms may approach an off-centre target. Trace each wrist
        // independently rather than mirroring a trail about the crosshair.
        TracePunchWind(ref punchWind,labStrikeSide,delta);
        if (TwinStrike) TracePunchWind(ref leftPalmWind,-1,delta);
        else leftPalmWind=default;
    }

    private void TracePunchWind(ref PunchWake wind,int side,double delta)
    {
        bool heavy=PowerCross || powerFist;
        if (wind.Released)
        {
            wind.Drift=Math.Min(1,wind.Drift+(float)delta/(heavy ? .148f : .112f));
            return;
        }

        bool left=side<0;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var curl=movingArms!.GetBoneLocationByName(TwinStrike
            ? (left ? "hand_l" : "hand_r") : (left ? "middle_03_l" : "middle_03_r"),space);
        var joint=movingArms.GetBoneLocationByName(left ? "middle_01_l" : "middle_01_r",space);
        var view=controller!.ControlRotation;
        var ray=(curl+joint)*.5-bodyEye!.GetSocketLocation(default);
        double depth=FVector.Dot(ray,MathLibrary.GetForwardVector(view));
        if (depth<10) { wind=default; return; }
        double scale=.5/(depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360));
        wind.Tip=new V2((float)(FVector.Dot(ray,MathLibrary.GetRightVector(view))*scale),
            -(float)(FVector.Dot(ray,MathLibrary.GetUpVector(view))*scale));
        double time=FistPoseTime;
        double start=PowerCross ? .082 : CurvedPunch ? .069 : .055;
        if (!wind.Started || time<=start)
        {
            wind.Started=true;
            wind.Start=wind.Tip;
        }
        if (windingFist || time<=start) return;

        // Bias very short traces towards the authored punch axis (low FPS).
        var axis=V2.Normalize(new V2(-side,TwinStrike ? -.1f : WideSwing ? .07f : RisingHook ? -1.78f : -.72f));
        var travel=wind.Tip-wind.Start;
        wind.Direction=V2.Dot(travel,axis)>.015f ? V2.Normalize(travel+axis*.09f) : axis;
        float surge=(float)RampLab(time,start,.106);
        wind.Length=(WideSwing ? .345f : heavy ? .32f : RisingHook ? .265f : .235f)*(.57f+.43f*surge);
        wind.Width=(heavy ? .266f : .223f)*(1.18f-.18f*surge);
        wind.Opacity=surge*(TwinStrike ? .69f : heavy ? 1 : .82f);
        wind.Released=labStrikeAge>=LabStrikeContact;
    }

    // One soft, hollow slipstream per punch. A cool shadow under the bright
    // ridge keeps the air readable against both the ring floor and dark walls.
    private static UTexture2D MakePunchWind()
    {
        const int width=384, height=192;
        var pixels=new byte[18+width*height*4];
        pixels[2]=2; pixels[12]=width&255; pixels[13]=width>>8;
        pixels[14]=height; pixels[16]=32; pixels[17]=40;
        static double Soft(double x) => Math.Exp(-x*x);
        for (int x=0;x<width;x++)
        {
            double u=(x+.5)/width;
            for (int y=0;y<height;y++)
            {
                double v=2*(y+.5)/height-1;
                double t=u+(v<0 ? .045 : 0);
                double fade=RampLab(t,.02,.69)*(1-RampLab(t,.8,1));
                if (fade==0) continue;
                double d=Math.Abs(v)-(.655+.265*(1-t)*(1-t)-.18*Math.Pow(t,7)+.024*v);
                double w=.008+.025*fade;
                double ridge=.73*Soft(d/w)+.22*Soft(d/.108);
                double split=d-.063-.37*(t-.64)*(t-.64);
                ridge+=.51*Soft(split/(w*.56))*(1-RampLab(t,.52,.9));
                ridge+=.42*Soft((d+.07+.21*(1-t))/(w*.61))*RampLab(t,.35,.74);
                double shade=.46*Soft((d+.044)/.081);
                double alpha=ridge+shade;
                double light=ridge/Math.Max(1e-8,alpha);
                int p=18+4*(y*width+x);
                pixels[p]=(byte)(105+150*light);
                pixels[p+1]=(byte)(69+184*light);
                pixels[p+2]=(byte)(32+197*light);
                pixels[p+3]=(byte)(255*fade*Math.Min(1,alpha)*RampLab(1-Math.Abs(v),0,.1));
            }
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }
}

public partial class ARegionHUD
{
    private void DrawPunchWind(ARegionLoopDirector stage)
    {
        DrawWake(stage,stage.LabWind);
        DrawWake(stage,stage.LeftPalmWind);
    }

    private void DrawWake(ARegionLoopDirector stage,ARegionLoopDirector.PunchWake wind)
    {
        float t=wind.Drift;
        if (wind.Opacity<=0 || t>=1 || stage.LabWindSheet is not { } sheet) return;
        float width=wind.Length*CanvasWidth*(1-.38f*t);
        float height=wind.Width*CanvasWidth*(1+.48f*t);
        var center=new V2(CanvasWidth*.5f,CanvasHeight*.5f)+wind.Tip*CanvasWidth
            +wind.Direction*(CanvasWidth*.036f*t-width*.38f);
        float angle=MathF.Atan2(wind.Direction.Y,wind.Direction.X)*180/MathF.PI;
        float opacity=wind.Opacity*(1-t)*(1-.53f*t);
        DrawTexture(sheet,center.X-width*.5f,center.Y-height*.5f,width,height,0,0,1,1,
            new FLinearColor(1,1,1,opacity),EBlendMode.BLEND_Translucent,1,false,angle,new FVector2D(.5,.5));
    }
}
