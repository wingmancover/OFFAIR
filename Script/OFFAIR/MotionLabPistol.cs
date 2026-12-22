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

    private AStaticMeshActor? labHushStreak;
    private FVector labHushEnd, labHushLightLocal;

    // Sample the just-posed hand, before UE propagates the socket to its scene children.
    private void AlignLabHushLight()
    {
        if (!Alive(labHushStreak)) { labHushStreak = null; return; }
        var effect = labHushStreak!;
        if (LabTool!=3 || !HasGun || RemoteActive || labEquip<=.12 || bodyEye is null || movingArms is null)
        {
            effect.DestroyActor();
            labHushStreak = null;
            return;
        }
        const EBoneSpaces world = EBoneSpaces.WorldSpace;
        var hand = new FName("hand_r");
        var rotation = new FQuat(movingArms.GetBoneRotationByName(hand,world));
        var point = movingArms.GetBoneLocationByName(hand,world)+rotation.RotateVector(labHushLightLocal);
        bodyEye.GetCameraView(0,out var camera);
        var begin = UGameplayStatics.TransformWorldToFirstPerson(camera,point,false);
        var segment = labHushEnd-begin;
        if (FVector.Dot(segment,point-bodyEye.GetSocketLocation(default))<=0)
        {
            effect.ActorHiddenInGame = true;
            return;
        }
        effect.ActorHiddenInGame = false;
        effect.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(begin,labHushEnd),
            (begin+labHushEnd)*.5,new FVector(segment.Length()/100,.0018,.0018)),false,out _,true);
    }

    // Constant rest rotation in Hush's visual frame. Its inverse is applied only once to the socket.
    private static FQuat LabPistolPalm => MathLibrary.MakeRotFromXZ(new(1,.33,.49),new(0,-.20,1)).ToQuaternion;
    // Coordinates relative to the palm basis (+X forward, -Y inwards).
    private static readonly FVector LabHushSeat = new(7.85,-2.57,0);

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
        // Author the silhouette in view space, then solve back to the wrist.
        var rest = new FVector(36-.45*low,12.75-.4*low,-11.1+.3*low);
        var origin = rest + (new FVector(33.35,0,-10.5)-rest)*focus;
        origin += new FVector(-1.8,2.4,-1.25)*carry
            + new FVector(1.25*swing,-.9*swing,.92*rise)*(gait*(.62+carry))
            + new FVector(-1.35*pulse,0,.87*pulse-.18*settle+breath*(.7-.62*focus));
        var facing = new FRotator(2.65*(1-focus)-1.35*carry+4.6*pulse-.75*settle+.42*rise*gait,
            -6.4*(1-focus)-2*carry+1.15*gait*swing,-1.5*(1-focus)-6*carry+.8*rise*gait);
        // Carry the complete pistol rig; aiming and magazine contacts retain their own anchors.
        if (!LabSwitching)
            origin+=new FVector(-1.4*jumpRise,1.7,1.8*jumpFall-2.5*jumpRise-3*JumpCatch)
                *(SmoothLab(jumpWeight)*(1-focus)*(1-LabReloadSupport));
        var rotation = facing.ToQuaternion;
        if (LabReloading) BlendLabSwap(ref origin,ref rotation);
        var palm = rotation*LabPistolPalm;
        var wrist = origin-palm.RotateVector(LabHushSeat);
        return new(free+(wrist-free)*equip,pitch,open*(1-equip),0,RampLab(run,.08,.78)*(1-equip),
            0,equip,PistolPalm:palm);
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
