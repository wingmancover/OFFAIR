using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum WeakJoint { ShoulderL, ShoulderR, Chest, Abdomen, KneeL, KneeR }
    private WeakJoint labJoint;
    private bool labBlueStrike;
    private double labBlueArc;
    private FVector? labAlignedPoint;
    internal bool LabBlueWindow => ShowingLabPunch && labPunch==LabPunch.Blue;
    private bool LabBlueKick => labBlueStrike && labStrikeSide!=0 && !LabBladeEquipped &&
        labJoint is WeakJoint.KneeL or WeakJoint.KneeR;
    private double LabKickWeight => LabBlueKick
        ? RampLab(labStrikeAge,0,.15)-RampLab(labStrikeAge,.23,.48) : 0;

    private void ChooseLabJoint()
    {
        labJoint=CurrentBeat.Move switch
        {
            GuardMove.FrontKick or GuardMove.PlantedHeel or GuardMove.Wheel => WeakJoint.KneeL,
            GuardMove.Knee => WeakJoint.KneeR,
            GuardMove.Thrust or GuardMove.Press or GuardMove.Hammer => WeakJoint.Chest,
            GuardMove.Elbow or GuardMove.Split or GuardMove.Brush => WeakJoint.Abdomen,
            _ => labPunchSide<0 ? WeakJoint.ShoulderL : WeakJoint.ShoulderR
        };
        // If a limb is outside this first-person framing, prefer a visible
        // chest. Never move the selected target to another bone during a beat.
        if (!LabTargetProjection(out _)) labJoint=WeakJoint.Chest;
        if (labStepCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.55f,1.36f);
    }

    internal FVector LabJointPoint => labManny!.GetSocketLocation(labJoint switch
    {
        WeakJoint.ShoulderL => "upperarm_l", WeakJoint.ShoulderR => "upperarm_r",
        WeakJoint.KneeL => "calf_l", WeakJoint.KneeR => "calf_r",
        WeakJoint.Abdomen => "spine_02", _ => "spine_04"
    });

    // Test the square in viewport pixels at input time. HUD uses the same
    // bone and half-size but projects to its own canvas (e.g. HighResShot).
    internal const float LabFrameRadius=55;
    internal bool LabTargetProjection(out bool inside,FVector? previousAim=null)
    {
        inside=false;
        if (!LabBlueWindow || !LabGuardAggressive || !Alive(controller) || labManny is null || RemoteActive) return false;
        var target=LabJointPoint;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        controller.GetViewportSize(out int w,out int h);
        if (w<=0 || h<=0 || (target-eye).Length()>380 || FVector.Dot(target-eye,MathLibrary.GetForwardVector(view))<=0 ||
            !ClearLabSight(eye,target) || !UGameplayStatics.ProjectWorldToScreen(controller,target,out var pixel,true)) return false;
        float radius=LabFrameRadius*Math.Min(w/1600f,h/900f);
        if (pixel.X<radius || pixel.X>w-radius || pixel.Y<radius || pixel.Y>h-radius) return false;
        bool Centered(FVector2D p) => Math.Abs(p.X-w*.5)<=radius && Math.Abs(p.Y-h*.5)<=radius;
        // During the final swing the joint can move a full square between
        // the displayed frame and the input sample. Reproject that one
        // aligned point with the current view, never keep a sticky lock.
        inside=Centered(pixel) || previousAim is { } last &&
            UGameplayStatics.ProjectWorldToScreen(controller,last,out var oldPixel,true) && Centered(oldPixel);
        return true;
    }

    private bool CanBreakLabWindup(FVector toBody,FVector? previousAim)
    {
        return LabBlueWindow && LabGuardAggressive && toBody.Length()<=StepReach+1 &&
            FVector.Dot(toBody,MathLibrary.GetRightVector(labSentry!.ActorRotation))>.72*toBody.Length() &&
            LabTargetProjection(out bool aligned,previousAim) && aligned;
    }

    private void BreakLabGuard(FVector forward)
    {
        var point=LabJointPoint;
        StartLabSparks(point-forward*6,forward);
        labBlueArc=.22;
        if (labClashCue?.Value is { } ring) UGameplayStatics.SpawnSound2D(ring,.88f,1.39f);
        if (labUpperCue?.Value is { } bass) UGameplayStatics.SpawnSound2D(bass,.8f,.83f);
        labContact=GuardContact.Parried;
        labStepTaken=labStepDistance=0;
        labClosing=pressureFinish=answering=jabProbe=false;
        labBlocks=0;
        labPunchSide=0;
        labPunchTime=0;
        if (AdaptiveGuard) Tactic(Duel.Recover,.08);
        if (labJoint is WeakJoint.KneeL or WeakJoint.KneeR)
        {
            labFlinch=labFlinchDuration=1.2;
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/OFFAIR/MotionLab/AS_LabKneeBuckle.AS_LabKneeBuckle"),false);
            labManny.Stop();
        }
        else PlayLabRecoil(labJoint switch
        {
            WeakJoint.ShoulderL => "MM_Death_Left_01", WeakJoint.ShoulderR => "MM_Death_Right_01",
            WeakJoint.Chest => "MM_Death_Back_01", _ => "MM_Death_Front_01"
        },1.2);
        LabMessage("Joint interrupted",.47f);
    }

    internal float LabBreakArc(out FVector point)
    {
        point=labSparkOrigin;
        if (labBlueArc<=0 || !Alive(controller)) return 0;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        return FVector.Dot(point-eye,MathLibrary.GetForwardVector(view))>0 && ClearLabSight(eye,point)
            ? (float)(labBlueArc/.22) : 0;
    }
}

public partial class ARegionHUD
{
    private void DrawLabWeakPoint(ARegionLoopDirector stage)
    {
        if (!stage.LabTargetProjection(out bool aimed)) return;
        var pixel=Project(stage.LabJointPoint,true);
        float x=(float)pixel.X/unit, y=(float)pixel.Y/unit, half=ARegionLoopDirector.LabFrameRadius;
        var line=aimed ? white : new FLinearColor(.055f,.65f,1,1);
        Box(x-half,y-half,2*half,2*half,new FLinearColor(.01f,.28f,.96f,.105f));
        for (int i=-1;i<=1;i+=2)
        for (int j=-1;j<=1;j+=2)
        {
            float a=x+i*half, b=y+j*half;
            float span=aimed ? 36 : 25;
            Stroke(a-i*span,b,a,b,shadow,7);
            Stroke(a,b-j*span,a,b,shadow,7);
            Stroke(a-i*span,b,a,b,line,3.6f);
            Stroke(a,b-j*span,a,b,line,3.6f);
            if (aimed) Stroke(a-i*9,b-j*9,a-i*16,b-j*16,line,3);
        }
    }

    private void DrawLabBreakArc(ARegionLoopDirector stage)
    {
        float fade=stage.LabBreakArc(out var point);
        if (fade<=0) return;
        var p=Project(point,true);
        float x=(float)p.X/unit,y=(float)p.Y/unit;
        var blue=new FLinearColor(.01f,.42f,1,fade);
        var hot=new FLinearColor(.63f,.96f,1,fade);
        for (int i=0;i<7;i++)
        {
            float phase=i*2.4f;
            float dx=MathF.Cos(phase),dy=MathF.Sin(phase);
            float r=24+(1-fade)*(55+i*8);
            float kink=(i%2==0 ? 1 : -1)*r*.14f;
            float a=x+dx*r*.48f+dy*kink, b=y+dy*r*.48f-dx*kink;
            Stroke(x,y,a,b,blue,5);
            Stroke(a,b,x+dx*r,y+dy*r,blue,4);
            Stroke(x,y,a,b,hot,1.8f);
            Stroke(a,b,x+dx*r,y+dy*r,hot,1.3f);
        }
    }
}
