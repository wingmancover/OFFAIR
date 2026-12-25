using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    internal const int LabMaxIntegrity = 100, LabFinishThreshold = 10;
    internal const int StunHealth = 50;
    private const int RecoveryHealth = 25;
    internal const int PerfectFinishHealth = LabMaxIntegrity / 2;
    // Eight seconds including the entry and settling poses. Neither extra
    // hits nor selecting a different opponent restarts this clock.
    private const double FaultDrop=.5, FaultEnd=8, FaultRise=FaultEnd-FaultDrop;
    private bool LabWeak => opponent.InFault;
    private const int SlapCounterDamage = 40;

    private void ResetLabIntegrity()
    {
        opponent.Health=opponent.HealthBeforeHit=LabMaxIntegrity;
        opponent.InFault=opponent.RecoveredFromFault=false;
        opponent.KneelScore=opponent.KneelGrace=0;
        opponent.FaultCounter=SlipFinish.None;
        opponent.DamageAge=3;
    }

    private void DamageLabSentry(int damage,bool melee)
    {
        int previous=opponent.Health;
        int trail=(int)Math.Ceiling(LabTrailHealth);
        if (previous<=0) return;
        int remaining=Math.Max(0,previous-damage);
        // The triggering blow starts a new, finite pool. Only later hits
        // spend that pool, and neither hitstun nor target changes refill it.
        if (!opponent.InFault && !opponent.RecoveredFromFault &&
            remaining<=LabFinishThreshold && (melee || remaining>0))
        {
            opponent.InFault=true;
            opponent.Health=opponent.HealthBeforeHit=StunHealth;
            opponent.DamageAge=0;
            return;
        }
        opponent.Health=remaining;
        opponent.HealthBeforeHit=Math.Max(previous,trail);
        opponent.DamageAge=0;
    }

    internal double LabTrailHealth => opponent.Health+
        (opponent.HealthBeforeHit-opponent.Health)*(1-RampLab(opponent.DamageAge,.13,.54));
    internal bool LabNeedsFinish => !LabWeak && !opponent.RecoveredFromFault;
    internal bool LabDizzy => LabWeak && !HammerWinding && !LabFinishing;
    internal float LabDizzyTime => (float)opponent.FaultAge;
    internal bool LabGuardFinishable => LabWeak && opponent.FaultAge<FaultEnd && !HammerWinding && !opponent.HammerRising && !labHammerCombo && !LabClashActive;
    internal bool ShowRingBar => Focused || WindingUp || LabSentryGuarding || LabDizzy || opponent.DamageAge<2.6;
    internal bool LabHealthAnchor(out FVector anchor)
    {
        anchor=default;
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || RemoteActive || !Alive(controller) || labManny is null
            || (!LabGuardAggressive && !LabDizzy && opponent.DamageAge>2.6)) return false;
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

    // Draw a back and front pass on a shallow ellipse above the visible
    // head. Phase comes from this opponent's stun clock, not wall time.
    private void DrawDizzyBirds(float cx,float cy,float time)
    {
        var outline=new FLinearColor(.054f,.027f,.008f,.94f);
        var gold=new FLinearColor(1,.61f,.04f,1);
        var wing=new FLinearColor(1,.94f,.53f,1);
        var beak=new FLinearColor(1,.25f,.02f,1);
        for (int layer=0;layer<2;layer++)
        for (int i=0;i<3;i++)
        {
            float a=time*4.7f+i*(MathF.Tau/3);
            float z=MathF.Sin(a);
            if ((z>=0)!=(layer==1)) continue;
            float x=cx+57*MathF.Cos(a), y=cy+10*z+2*MathF.Sin(13*time+i);
            float s=1.24f+.24f*z, d=-Math.Clamp(z*4,-1,1);
            float flap=5+5*MathF.Sin(time*28+i*2);
            void Line(float ax,float ay,float bx,float by,float w,FLinearColor ink) =>
                Stroke(x+ax*d*s,y+ay*s,x+bx*d*s,y+by*s,ink,w*s);
            Line(-12,0,-3,3,5,outline);
            Dot(x,y+2*s,7*s,outline);
            Dot(x+5*d*s,y-2*s,6*s,outline);
            Line(7,-2,13,-1,4,outline);
            Line(7,-2,12,-1,2.5f,beak);
            Line(-11,0,-3,3,2.5f,gold);
            Dot(x,y+2*s,5.4f*s,gold);
            Dot(x+5*d*s,y-2*s,4.6f*s,gold);
            Dot(x+6*d*s,y-3*s,1.4f*s,outline);
            Stroke(x-2*d*s,y+2*s,x-(4*d+3)*s,y+(2-flap)*s,outline,6*s);
            Stroke(x-2*d*s,y+2*s,x-(4*d+3)*s,y+(2-flap)*s,wing,3.7f*s);
        }
    }

    private bool DrawLabHealth(ARegionLoopDirector stage)
    {
        if (!stage.LabHealthAnchor(out var anchor)) return false;
        // Off-duty ring opponents do not need five full bars across the view.
        if (stage.LabArena && !stage.ShowRingBar) return true;
        var point=Project(anchor,true);
        float cx=(float)point.X/unit, y=(float)point.Y/unit-21;
        if (cx<0 || cx>viewW || y<3 || y>viewH-16) return false;
        float w=Math.Min(stage.LabArena ? 132 : 192,viewW*.21f);
        // Keep the bearing dial clear even before the guard starts winding up.
        // Ease the strip back onto the head as it moves away from the reticle.
        float side=Math.Max(0,Math.Abs(cx-viewW*.5f)-w*.5f-48);
        float lift=Math.Clamp((255-side)/90,0,1)*Math.Clamp((viewH*.5f+200-y)/180,0,1);
        // Leave the direction and timing arc unobstructed.
        y-=Math.Max(0,y-(viewH*.5f-230))*lift;
        if (stage.LabArena)
        {
            // Reserve room for the guard shield and dizzy birds.
            cx=Math.Clamp(cx,w*.5f+32,Math.Max(w*.5f+32,viewW-w*.5f-47));
            for (int i=0;i<arenaBars.Count;i++)
            {
                bool overlap=false;
                foreach (var bar in arenaBars)
                    if (Math.Abs(cx-bar.X)<w+78 && Math.Abs(y-bar.Y)<(stage.LabDizzy ? 74 : 48))
                    {
                        y=bar.Y-(stage.LabDizzy ? 74 : 48);
                        overlap=true;
                        break;
                    }
                if (!overlap) break;
            }
            if (y<3) return false;
            arenaBars.Add((cx,y));
        }
        if (stage.LabDizzy && y>38)
            DrawDizzyBirds(cx,Math.Max(24,y-48),stage.LabDizzyTime);
        float left=cx-w*.5f;
        float max=stage.LabDizzy ? ARegionLoopDirector.StunHealth : ARegionLoopDirector.LabMaxIntegrity;
        float notch=w*ARegionLoopDirector.LabFinishThreshold/max;
        int hp=stage.CurrentGuardHealth;
        bool weak=stage.LabDizzy;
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
        if (!weak) Box(left+w*.5f-1,y-1,2,11,inRange ? counterGold : dark);
        if (stage.LabNeedsFinish)
        {
            Box(left+notch-2,y-2,4,13,dark);
            Box(left+notch-1,y-3,2,15,coral);
        }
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
