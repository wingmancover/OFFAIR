using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    internal const int LabMaxIntegrity = 100, LabFinishThreshold = 10;
    private const int RecoveryHealth = 25;
    internal const int PerfectFinishHealth = LabMaxIntegrity / 2;
    private const double FaultDrop=.5, FaultHold=3, FaultRise=FaultDrop+FaultHold, FaultEnd=FaultRise+FaultDrop;
    private bool LabWeak => opponent.InFault;
    private const int SlapCounterDamage = 40;

    private void ResetLabIntegrity()
    {
        opponent.Health=opponent.HealthBeforeHit=LabMaxIntegrity;
        opponent.RecoveredFromFault=false;
        opponent.KneelScore=opponent.KneelGrace=0;
        opponent.FaultCounter=SlipFinish.None;
        opponent.DamageAge=3;
    }

    private void DamageLabSentry(int damage,bool melee)
    {
        int previous=opponent.Health;
        int trail=(int)Math.Ceiling(LabTrailHealth);
        // A first melee knockout requires an explicit finish. A recovered
        // guard, firearm damage and the existing direct kills bypass this floor.
        if (previous<=0 || melee && LabWeak) return;
        opponent.Health=Math.Max(melee && !opponent.RecoveredFromFault ? 1 : 0,previous-damage);
        if (opponent.Health==previous) return;
        opponent.HealthBeforeHit=Math.Max(previous,trail);
        opponent.DamageAge=0;
    }

    internal double LabTrailHealth => opponent.Health+
        (opponent.HealthBeforeHit-opponent.Health)*(1-RampLab(opponent.DamageAge,.13,.54));
    internal bool LabNeedsFinish => !opponent.RecoveredFromFault;
    internal bool LabGuardFinishable => LabWeak && opponent.FaultAge<FaultRise && !HammerWinding && !opponent.HammerRising && !labHammerCombo && !LabClashActive;
    internal bool LabHealthAnchor(out FVector anchor)
    {
        anchor=default;
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || RemoteActive || !Alive(controller) || labManny is null
            || (!LabGuardAggressive && opponent.DamageAge>2.6)) return false;
        controller!.GetPlayerViewPoint(out var eye,out var view);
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
    private readonly List<(float X,float Y)> arenaBars=new(5);

    private bool DrawLabHealth(ARegionLoopDirector stage)
    {
        if (!stage.LabHealthAnchor(out var anchor)) return false;
        var point=Project(anchor,true);
        float cx=(float)point.X/unit, y=(float)point.Y/unit-21;
        if (cx<0 || cx>viewW || y<3 || y>viewH-16) return false;
        float w=Math.Min(stage.LabArena ? 132 : 192,viewW*.21f);
        // Keep the bearing dial clear even before the guard starts winding up.
        // Ease the strip back onto the head as it moves away from the reticle.
        float side=Math.Max(0,Math.Abs(cx-viewW*.5f)-w*.5f-48);
        float lift=Math.Clamp((255-side)/90,0,1)*Math.Clamp((viewH*.5f+200-y)/180,0,1);
        // Leave the outer Ctrl keycap clear of the strip and its HP digits.
        y-=Math.Max(0,y-(viewH*.5f-230))*lift;
        if (stage.LabArena)
        {
            // Reserve room for the shield, HP number and weak-state caption.
            cx=Math.Clamp(cx,w*.5f+32,Math.Max(w*.5f+32,viewW-w*.5f-47));
            for (int i=0;i<arenaBars.Count;i++)
            {
                bool overlap=false;
                foreach (var bar in arenaBars)
                    if (Math.Abs(cx-bar.X)<w+78 && Math.Abs(y-bar.Y)<48)
                    {
                        y=bar.Y-48;
                        overlap=true;
                        break;
                    }
                if (!overlap) break;
            }
            if (y<3) return false;
            arenaBars.Add((cx,y));
        }
        float left=cx-w*.5f;
        const float max=ARegionLoopDirector.LabMaxIntegrity;
        float notch=w*ARegionLoopDirector.LabFinishThreshold/max;
        int hp=stage.CurrentGuardHealth;
        bool weak=stage.LabNeedsFinish && hp<=ARegionLoopDirector.LabFinishThreshold;
        bool inRange=hp<=ARegionLoopDirector.PerfectFinishHealth;
        var ink=stage.LabGuardFinishable ? amber : weak ? coral : inRange ? counterGold : white;
        var dark=new FLinearColor(.008f,.014f,.021f,.88f);
        if (inRange && !weak)
            Box(left-5,y-5,w+10,19,new FLinearColor(1,.56f,.10f,.34f));
        Box(left-3,y-3,w+6,15,dark);
        Box(left,y,w,9,new FLinearColor(.085f,.115f,.125f,.94f));
        if (stage.LabNeedsFinish) Box(left,y,notch,9,new FLinearColor(.30f,.045f,.025f,1));
        Box(left,y,w*(float)stage.LabTrailHealth/max,9,amber);
        Box(left,y,w*hp/max,9,ink);
        Box(left+w*.5f-1,y-1,2,11,inRange ? counterGold : dark);
        if (stage.LabNeedsFinish)
        {
            Box(left+notch-2,y-2,4,13,dark);
            Box(left+notch-1,y-3,2,15,coral);
        }
        Label(hp.ToString(),left+w+10,y+10,18,ink);
        if (weak && y>30)
            Label(stage.LabGuardFinishable ? "EXPOSED" : "WEAK",cx,y-11,17,ink,true);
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
