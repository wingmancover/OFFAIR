using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // One life per lab sentry. Body shots share HP, but can kill; melee
    // stops at the last point so the player can choose a manual execution.
    private const int LabMeleeFloor = 1;
    internal const int LabMaxIntegrity = 100, LabFinishThreshold = 25;
    private double labDamageAge;
    private int labHealthBeforeHit;
    private bool LabWeak => LabSentryHealth is >0 and <=LabFinishThreshold;
    private int CoreLamps => (LabSentryHealth*3+LabMaxIntegrity-1)/LabMaxIntegrity;
    private const int LabCounterDamage = 40, LabBreakDamage = 28;

    private void ResetLabIntegrity()
    {
        LabSentryHealth=labHealthBeforeHit=LabMaxIntegrity;
        labDamageAge=3;
        ResetLabPressure();
        labBlueArc=0;
    }

    private void ShowLabLamps()
    {
        for (int i=0;i<labFuseBars.Count;i++)
            labFuseBars[i].SetVisibility(i>=labFuseBars.Count-CoreLamps);
    }

    private void DamageLabSentry(int damage,bool melee)
    {
        int previous=LabSentryHealth;
        int trail=(int)Math.Ceiling(LabTrailHealth);
        LabSentryHealth=Math.Max(melee ? LabMeleeFloor : 0,previous-damage);
        if (LabSentryHealth==previous) return;
        labHealthBeforeHit=Math.Max(previous,trail);
        labDamageAge=0;
        ShowLabLamps();
    }

    internal double LabTrailHealth => LabSentryHealth+
        (labHealthBeforeHit-LabSentryHealth)*(1-RampLab(labDamageAge,.13,.54));
    internal bool LabGuardFinishable => labStun>0
        ? labStun>(labStunLift ? GroundRecovery : 0)
        : LabSentryHealth==LabMeleeFloor;
    internal bool LabHealthAnchor(out FVector anchor)
    {
        anchor=default;
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || RemoteActive || !Alive(controller) || labManny is null
            || (!LabGuardAggressive && labDamageAge>2.6 && labStun<=0 && !LabPerfect)) return false;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        // Neck sensor takes over when the shell is gone. On the ground use
        // the higher of head and shoulders to keep the strip off the body.
        var head=LabGuardHead;
        var chest=labManny.GetSocketLocation("spine_04");
        var delta=head-eye;
        if (delta.Length()>950 || FVector.Dot(delta,MathLibrary.GetForwardVector(view))<=0 ||
            !(ClearLabSight(eye,head) || ClearLabSight(eye,chest))) return false;
        anchor=head;
        anchor.Z=Math.Max(head.Z,chest.Z)+13;
        return true;
    }
}

public partial class ARegionHUD
{
    private bool DrawLabHealth(ARegionLoopDirector stage)
    {
        if (!stage.LabHealthAnchor(out var anchor)) return false;
        var point=Project(anchor,true);
        float cx=(float)point.X/unit, y=(float)point.Y/unit-21;
        if (cx<0 || cx>viewW || y<3 || y>viewH-16) return false;
        float w=Math.Min(192,viewW*.21f), left=cx-w*.5f;
        const float max=ARegionLoopDirector.LabMaxIntegrity;
        float notch=w*ARegionLoopDirector.LabFinishThreshold/max;
        int hp=stage.LabSentryHealth;
        bool weak=hp<=ARegionLoopDirector.LabFinishThreshold;
        var ink=stage.LabGuardFinishable ? amber : weak ? coral : white;
        var dark=new FLinearColor(.008f,.014f,.021f,.88f);
        Box(left-3,y-3,w+6,15,dark);
        Box(left,y,w,9,new FLinearColor(.085f,.115f,.125f,.94f));
        Box(left,y,notch,9,new FLinearColor(.30f,.045f,.025f,1));
        Box(left,y,w*(float)stage.LabTrailHealth/max,9,amber);
        Box(left,y,w*hp/max,9,ink);
        Box(left+notch-2,y-2,4,13,dark);
        Box(left+notch-1,y-3,2,15,coral);
        Label(hp.ToString(),left+w+10,y+10,18,ink);
        if (weak && y>30)
            Label(stage.LabGuardFinishable ? "EXPOSED" : "LAND A COUNTER",cx,y-11,17,ink,true);
        if (stage.LabSentryGuarding)
        {
            float shield=left-20;
            for (int pass=0;pass<2;pass++)
            {
                float pen=pass==0 ? 6 : 2.6f;
                var color=pass==0 ? dark : mint;
                Stroke(shield-8,y-4,shield+8,y-4,color,pen);
                for (int s=-1;s<=1;s+=2)
                {
                    Stroke(shield+8*s,y-4,shield+7*s,y+7,color,pen);
                    Stroke(shield+7*s,y+7,shield,y+14,color,pen);
                }
            }
        }
        return true;
    }
}
