using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum WeakJoint { ShoulderL, ShoulderR, Chest, Abdomen, KneeL, KneeR }
    private WeakJoint labJoint;
    private bool labBlueStrike;
    private double labBlueArc;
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
        if (labStepCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.55f,1.36f);
    }

    internal FVector LabJointPoint => labManny!.GetSocketLocation(labJoint switch
    {
        WeakJoint.ShoulderL => "upperarm_l", WeakJoint.ShoulderR => "upperarm_r",
        WeakJoint.KneeL => "calf_l", WeakJoint.KneeR => "calf_r",
        WeakJoint.Abdomen => "spine_02", _ => "spine_04"
    });

    // The move selects the reaction. No reticle or screen projection test.
    private bool CanBreakLabWindup(FVector toBody)
    {
        if (!LabBlueWindow || !LabGuardAggressive || toBody.Length()>StepReach+1 ||
            !LookingAtLabAttack(toBody)) return false;
        return FVector.Dot(toBody,MathLibrary.GetRightVector(labSentry!.ActorRotation))>.72*toBody.Length() &&
            ClearLabSight(bodyEye!.GetSocketLocation(default),LabJointPoint);
    }

    private void BreakLabGuard(FVector forward)
    {
        var point=LabClashAttack ? LabClashPoint : LabJointPoint-forward*6;
        StartLabSparks(point,forward);
        labBlueArc=.22;
        if (labClashCue?.Value is { } ring) UGameplayStatics.SpawnSound2D(ring,.88f,1.39f);
        if (labUpperCue?.Value is { } bass) UGameplayStatics.SpawnSound2D(bass,.8f,.83f);
        labContact=GuardContact.Parried;
        labStepTaken=labStepDistance=0;
        labClosing=pressureFinish=false;
        labPunchSide=0;
        labPunchTime=0;
        if (AdaptiveGuard) Tactic(Duel.Recover,.08);
        if (LabClashAttack)
        {
            labManny!.SetPosition(.60f,false);
            return;
        }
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
