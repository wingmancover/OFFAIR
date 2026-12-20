using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // One life per lab sentry. Body shots share HP, but can kill; melee
    // must leave a live target until a low-health counter and a fresh E.
    internal const int LabMaxIntegrity = 100, LabFinishThreshold = 25;
    private double labDamageAge;
    private int labHealthBeforeHit;
    private bool LabWeak => LabSentryHealth is >0 and <=LabFinishThreshold;
    private int CoreLamps => (LabSentryHealth*3+LabMaxIntegrity-1)/LabMaxIntegrity;
    private int LabCounterDamage => labPunch==LabPunch.Red ? 34 : 26;

    private void ResetLabIntegrity()
    {
        LabSentryHealth=labHealthBeforeHit=LabMaxIntegrity;
        labDamageAge=3;
        labRedHold=0;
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
        LabSentryHealth=Math.Max(melee ? 1 : 0,previous-damage);
        if (LabSentryHealth==previous) return;
        labHealthBeforeHit=Math.Max(previous,trail);
        labDamageAge=0;
        ShowLabLamps();
    }

    internal double LabTrailHealth => LabSentryHealth+
        (labHealthBeforeHit-LabSentryHealth)*(1-RampLab(labDamageAge,.13,.54));
    internal bool LabGuardFinishable => labStun>(labStunLift ? GroundRecovery : 0);
    internal bool ShowLabHealth()
    {
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || RemoteActive || !Alive(controller) || labManny is null
            || (!LabGuardAggressive && labDamageAge>2.6 && labStun<=0 && !LabPerfect)) return false;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var chest=labManny.GetSocketLocation("spine_04");
        var delta=chest-eye;
        return delta.Length()<950 && FVector.Dot(delta,MathLibrary.GetForwardVector(view))>delta.Length()*.46
            && (ClearLabSight(eye,chest) || ClearLabSight(eye,LabGuardHead));
    }
}

public partial class ARegionHUD
{
    // Fixed position keeps the threshold legible when a fist or a kick
    // crosses the face. Never give away the guard behind a wall.
    private void DrawLabHealth(ARegionLoopDirector stage)
    {
        const float max=ARegionLoopDirector.LabMaxIntegrity;
        float cx=viewW*.5f, y=58, w=Math.Min(380,viewW*.31f), left=cx-w*.5f;
        float notch=w*ARegionLoopDirector.LabFinishThreshold/max;
        int hp=stage.LabSentryHealth;
        bool weak=hp<=ARegionLoopDirector.LabFinishThreshold;
        var ink=stage.LabGuardFinishable ? amber : weak ? coral : white;
        var dark=new FLinearColor(.008f,.014f,.021f,.88f);
        Label("SENTRY   /   01",left,y-11,19,white);
        var value=hp.ToString("D3");
        Label(value,left+w-WidthOf(value,19),y-11,19,ink);
        Box(left-3,y-3,w+6,16,dark);
        Box(left,y,w,10,new FLinearColor(.085f,.115f,.125f,.94f));
        Box(left,y,notch,10,new FLinearColor(.30f,.045f,.025f,1));
        Box(left,y,w*(float)stage.LabTrailHealth/max,10,amber);
        Box(left,y,w*hp/max,10,ink);
        Box(left+notch-2,y-2,4,14,dark);
        Box(left+notch-1,y-3,2,16,coral);
        if (weak)
            Center(stage.LabGuardFinishable ? "EXPOSED" : "LAND A COUNTER",y+31,18,ink);
    }
}
