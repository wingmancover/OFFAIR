using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum LabPunch { Plain, Blue, Red }
    private LabPunch labPunch;
    private UPointLightComponent? labPunchLight;
    private double labGuardStun,labRedHold;
    private const double BraceSeconds=.18;
    internal bool LabHeavyDeflect => labPunch==LabPunch.Red;
    internal float LabBraceFraction => (float)Math.Min(1,labRedHold/BraceSeconds);
    internal bool LabReleaseNow => labPunchTime>=PunchContact-ParryLead && LabBraceFraction>=1;
    private const double GuardStunTime = .35;
    private const float PunchDamage = 20, RedDamage = 30, RedChip = 8;
    private bool LabDazed => labGuardStun>0;
    internal float LabStagger => (float)(labGuardStun/GuardStunTime);

    private LabPunch RollLabPunch()
    {
        var weights = LabAttackWeights;
        double plain = Math.Max(0,weights.X), blue = Math.Max(0,weights.Y), red = Math.Max(0,weights.Z);
        if (plain+blue+red<=0) return DuelColour();
        double roll = Random.Shared.NextDouble()*(plain+blue+red);
        return roll<plain ? LabPunch.Plain : roll<plain+blue ? LabPunch.Blue : LabPunch.Red;
    }

    private void BuildLabWarning(ASkeletalMeshActor guard)
    {
        labPunch = LabPunch.Plain;
        labPunchGlow ??= new TStrongObjectPtr<UTexture2D>(MakePunchGlow());
        labPunchLight = guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility = EComponentMobility.Movable;
            c.CastShadows = false;
            c.IntensityUnits = ELightUnits.Candelas;
            c.AttenuationRadius = 86;
            c.Intensity = 0;
        });
    }

    private bool ShowingLabPunch => labPunchSide!=0 && labPunch!=LabPunch.Plain
        && labPunchTime<PunchContact && labStun<=0 && !labSentryDown && !ExecutingSentry
        && Alive(labSentry) && !labSentry!.ActorHiddenInGame;

    private double LabPunchBeat => RampLab(labPunchTime,PunchContact-ParryLead-.055,PunchContact-ParryLead);
    private double LabTellFlash => 1-RampLab(labPunchTime,.035,LabTellLead+.04);

    private void UpdateLabWarning()
    {
        if (labPunchLight is not { } light || !SystemLibrary.IsValid(light)) return;
        // Full colour from the first frame. A second accent signals the timing window.
        light.Intensity = ShowingLabPunch ? (float)(14+21*LabTellFlash+27*LabPunchBeat) : 0;
    }

    // The far fist can tuck behind the torso. Keep the colour readable at
    // its projected position, but never reveal the attack through cover.
    private TStrongObjectPtr<UTexture2D>? labPunchGlow;
    private static UTexture2D MakePunchGlow()
    {
        const int size=64;
        var pixels=new byte[18+size*size*4];
        pixels[2]=2; pixels[12]=pixels[14]=size; pixels[16]=32; pixels[17]=40;
        for (int y=0;y<size;y++)
        for (int x=0;x<size;x++)
        {
            double u=2*(x+.5)/size-1, v=2*(y+.5)/size-1;
            int p=18+4*(y*size+x);
            pixels[p]=pixels[p+1]=pixels[p+2]=255;
            pixels[p+3]=(byte)(255*Math.Exp(-5*(u*u+v*v)));
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }

    internal UTexture2D? LabPunchGlow(out FVector hand,out bool red,out float beat)
    {
        hand=default;
        red=labPunch==LabPunch.Red;
        beat=(float)Math.Max(.84*LabTellFlash,LabPunchBeat);
        if (!ShowingLabPunch || !Alive(controller) || labManny is null) return null;
        hand=labManny.GetSocketLocation(CurrentBeat.Socket);
        // Start on the shoulder even if the chambered hand is outside the frame.
        {
            var shoulder=labManny.GetSocketLocation(CurrentBeat.Side>0 ? "upperarm_r" : "upperarm_l");
            if (CurrentBeat.Move==GuardMove.Press)
            {
                shoulder=(shoulder+labManny.GetSocketLocation("upperarm_l"))*.5;
                hand=(hand+labManny.GetSocketLocation("hand_l"))*.5;
            }
            hand=shoulder+(hand-shoulder)*RampLab(labPunchTime,PunchContact-.135,PunchContact-.045);
        }
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (FVector.Dot(hand-eye,MathLibrary.GetForwardVector(view))<=0 || (hand-eye).Length()>380
            || !ClearLabSight(eye,hand)) return null;
        return labPunchGlow?.Value;
    }

    private string LabPunchHint(string block)
    {
        string side = CurrentBeat.Move switch
        {
            GuardMove.PlantedHeel => "High kick",
            GuardMove.Fan => "Backfist punch",
            GuardMove.Hook => "Hook punch",
            GuardMove.Thrust => "Spear palm",
            GuardMove.Split => "Chopping palm",
            GuardMove.Wheel => "Sweeping kick",
            GuardMove.FrontKick => "Front kick",
            GuardMove.Elbow => "Elbow strike",
            GuardMove.Knee => "Knee strike",
            GuardMove.Reel => "Rising punch",
            GuardMove.Brush => "Brush palm",
            GuardMove.Whip => "Whip punch",
            GuardMove.Press => "Twin palms",
            GuardMove.Hammer => "Heavy punch",
            GuardMove.Jab => "Quick punch",
            _ => labPunchSide>0 ? "Right punch" : "Left punch"
        };
        bool now = labPunchTime>=PunchContact-ParryLead;
        return labPunch switch
        {
            LabPunch.Blue => $"{side}   /   BLUE   {block}  "+(now ? "Parry now" : "Time your block"),
            LabPunch.Red => $"{side}   /   RED   {block}  "+(labParryArmed ? "Deflect"
                : LabReleaseNow ? "Release now" : "Hold, then release"),
            _ => $"{side}   /   {block}  Guard"
        };
    }

    // Blue catches a new press. Red stores tension during the visible
    // wind-up of this strike only. Release both guard keys at contact.
    private void ReadLabDefence(double dt,bool pressed,bool facing,bool exposed,FVector toBody,double t)
    {
        bool window=t>=PunchContact-ParryLead;
        if (labPunch==LabPunch.Blue)
        {
            if (pressed && window && facing && exposed) labParryArmed=true;
            return;
        }
        if (labPunch!=LabPunch.Red || labParryArmed) return;
        // A step punch starts outside melee assist. Allow the player to brace
        // on the approach, but resolve only at a real, unobstructed contact.
        bool tracking=LabGuardAggressive && LabMeleeEquipped && !LabDazed && labStrikeSide==0
            && LookingAtLabAttack(toBody) && (facing || (!exposed && CurrentBeat.Move==GuardMove.Hammer));
        if (tracking && labBlockButton.Released && window && labRedHold>=BraceSeconds && facing && exposed)
            labParryArmed=true;
        if (tracking && labBlockButton.Held && !labBlockButton.Released)
            labRedHold+=dt;
        else if (!labParryArmed) labRedHold=0;
    }

    // Own one move lock only. Looking around and resetting remain available.
    private void SetLabGuardStun(double seconds)
    {
        if (LabDazed != (seconds>0) && Alive(controller)) controller!.IgnoreMoveInput = seconds>0;
        labGuardStun = seconds;
        if (seconds<=0) return;
        player!.CharacterMovement.StopMovementImmediately();
        player.StopJumping();
        labBlockButton.ConsumeHold();
        labWaitForAimUp = labAimButton.Held;
        CancelLabSignal();
    }

    private void ResolveLabPunch(bool exposed,bool facing,FVector toBody)
    {
        bool parry = labPunch!=LabPunch.Plain && labParryArmed && facing;
        labParryArmed = false;
        labRedHold=0;
        if (!exposed) return;
        bool block = facing && (labBlockButton.Held || parry);
        bool red = !parry && labPunch==LabPunch.Red;
        labContact = !block ? GuardContact.Hit : parry ? GuardContact.Parried
            : red ? GuardContact.Broken : GuardContact.Block;
        labBlocks = labContact==GuardContact.Block ? labBlocks+1 : 0;
        if (block)
        {
            CatchLabStrike(parry,red);
            labBlockBeat = .22;
            if (parry) BeginLabCounter();
            if (red) SetLabGuardStun(GuardStunTime);
        }
        else player!.LaunchCharacter(FVector.Normalize(toBody)*(CurrentBeat.Heavy ? 610 : 470),true,false);
        // Twin palms drive straight back. Keep the lead side for the counter.
        StartLabImpact(!block ? LabImpact.Hurt : parry ? LabImpact.Parry : LabImpact.Block,
            CurrentBeat.Move==GuardMove.Press ? 0 : labPunchSide);
        if (block && !red) bodyMotion?.Impulse(.42);
        else ApplyRegionDamage(block ? RedChip : red ? RedDamage : PunchDamage,AttemptId);
    }

    private TStrongObjectPtr<UTexture2D>? labClashRay;
    internal UTexture2D? LabClashRay => labClashRay?.Value;

    // One tapered, soft alpha mask for all streaks. HUD lines render opaque on this path.
    private static UTexture2D MakeClashRay()
    {
        const int width=128, height=32;
        var pixels=new byte[18+width*height*4];
        pixels[2]=2; pixels[12]=width; pixels[14]=height; pixels[16]=32; pixels[17]=40;
        for (int x=0;x<width;x++)
        {
            double u=(x+.5)/width;
            double fade=RampLab(u,0,.76)*(1-RampLab(u,.76,1));
            for (int y=0;y<height;y++)
            {
                double v=(2*(y+.5)/height-1)/(.45+.55*fade);
                int p=18+4*(y*width+x);
                pixels[p]=pixels[p+1]=pixels[p+2]=255;
                pixels[p+3]=(byte)(255*fade*(.77*Math.Exp(-56*v*v)+.23*Math.Exp(-5*v*v)));
            }
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }
}

public partial class ARegionHUD
{
    // A short, expanding metal flash on the contact point. The counter prompt
    // remains still and readable as the hot streaks arc away from the block.
    private void DrawLabClash(ARegionLoopDirector stage)
    {
        float fade=stage.LabClash(out var point,out float power);
        if (fade<=0 || stage.LabClashRay is not { } streak || stage.LabClashGlow is not { } glow) return;
        var p=Project(point,true);
        float x=(float)p.X, y=(float)p.Y, age=1-fade;
        float r=unit*(44+125*power)*fade;
        DrawTexture(glow,x-r,y-r,2*r,2*r,0,0,1,1,new FLinearColor(1,.42f,.058f,power*fade));
        DrawTexture(glow,x-1.6f*r,y-r*.1f,3.2f*r,.2f*r,0,0,1,1,new FLinearColor(1,.87f,.48f,fade*fade));
        for (int i=0;i<28*power;i++)
        {
            float angle=i*2.39996f;
            int lane=(i*11)%17;
            float radius=unit*(9+age*(78+lane*17)*power);
            float span=unit*(37+lane*5)*fade*power;
            float height=unit*(5+lane%6);
            float dx=MathF.Cos(angle),dy=MathF.Sin(angle);
            var ink=new FLinearColor(1,.34f+lane*.029f,.04f+lane*.017f,fade);
            DrawTexture(streak,x+radius*dx-span*.5f,y+radius*dy+unit*42*age*age-height*.5f,
                span,height,0,0,1,1,ink,EBlendMode.BLEND_Translucent,1,false,
                angle*180/MathF.PI,new FVector2D(.5,.5));
        }
    }

    private void DrawLabPunch(ARegionLoopDirector stage)
    {
        if (stage.LabPunchGlow(out var hand,out bool red,out float beat) is not { } glow) return;
        var p=Project(hand,true);
        float x=(float)p.X, y=(float)p.Y, r=unit*(95+38*beat);
        var ink=red ? new FLinearColor(1,.008f,.002f,.86f) : new FLinearColor(.006f,.22f,1,.90f);
        DrawTexture(glow,x-r,y-r,r*2,r*2,0,0,1,1,ink);
        DrawTexture(glow,x-r*.63f,y-r*.10f,r*1.26f,r*.20f,0,0,1,1,
            new FLinearColor(1,1,1,.5f+.42f*beat));

        // Project and DrawTexture use pixels. Stroke uses virtual HUD units.
        x/=unit;
        y/=unit;
        float d=red ? 42-17*stage.LabBraceFraction : 26-8*beat;
        var accent=red ? stage.LabReleaseNow ? white : coral : new FLinearColor(.36f,.81f,1,1);
        for (int i=-1;i<=1;i+=2)
        {
            float a=x+i*d;
            float b=red ? a-i*10 : x;
            float start=red ? 11 : 0, end=red ? 17 : d;
            if (red) Mark(a,y-start,a,y+start);
            Mark(a,y-start,b,y-end);
            Mark(a,y+start,b,y+end);
        }

        void Mark(float ax,float ay,float bx,float by)
        {
            Stroke(ax,ay,bx,by,shadow,5);
            Stroke(ax,ay,bx,by,accent,2.5f);
        }
    }
}
