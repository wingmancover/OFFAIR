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
    private double labGuardStun;
    internal bool LabHeavyDeflect => labPunch==LabPunch.Red;
    internal bool LabParryNow => labPunchTime>=PunchContact-ParryLead;
    private const double GuardStunTime = .52;
    private const float PunchDamage = 20, RedDamage = 30;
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
            c.AttenuationRadius = 48;
            c.Intensity = 0;
        });
    }

    internal bool ShowingLabPunch => labPunchSide!=0 && labPunch!=LabPunch.Plain
        && labPunchTime<PunchContact && labStun<=0 && !labSentryDown && !ExecutingSentry
        && Alive(labSentry) && !labSentry!.ActorHiddenInGame;

    // One continuous rise. The bright core, release sound and parry window
    // share the same clock, even when a blue interrupt reserves the last frame.
    private double LabCharge => RampLab(labPunchTime,0,PunchContact-ParryLead);
    private double LabFlare => RampLab(labPunchTime,PunchContact-ParryLead-.075,PunchContact-ParryLead);
    private bool labHideAttackText, labWarningActive, labChargePaused;
    private UAudioComponent? labChargeSound;

    private void StartLabCharge()
    {
        StopLabWarning();
        labWarningActive=true;
        bool blue=labPunch==LabPunch.Blue;
        if ((blue ? labChargeCue : labLoadCue)?.Value is { } cue)
            labChargeSound=UGameplayStatics.SpawnSound2D(cue,blue ? .53f : .72f);
    }

    private void StopLabWarning()
    {
        if (!labWarningActive) return;
        labWarningActive=labChargePaused=false;
        if (labChargeSound!=null && SystemLibrary.IsValid(labChargeSound))
            labChargeSound.Stop();
        labChargeSound=null;
        if (labPunchLight!=null && SystemLibrary.IsValid(labPunchLight))
            labPunchLight.Intensity=0;
    }

    private void UpdateLabWarning()
    {
        if (!ShowingLabPunch)
        {
            StopLabWarning();
            return;
        }
        if (labChargePaused!=LabSettingsOpen && labChargeSound!=null && SystemLibrary.IsValid(labChargeSound))
        {
            labChargePaused=LabSettingsOpen;
            labChargeSound.Paused=labChargePaused;
        }
        if (labPunchLight is { } light && SystemLibrary.IsValid(light))
            light.Intensity=(float)(.6+(labPunch==LabPunch.Blue ? 37.4 : 52.4)*LabCharge*LabCharge+28*LabFlare);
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

    internal UTexture2D? LabPunchGlow(out FVector hand,out FVector shoulder,out float charge,out float flare)
    {
        hand=shoulder=default;
        charge=flare=0;
        if (!ShowingLabPunch || !Alive(controller) || labManny is null) return null;
        charge=(float)LabCharge;
        flare=(float)LabFlare;
        var move=CurrentBeat.Move;
        bool leg=move is GuardMove.Knee or GuardMove.FrontKick or GuardMove.Wheel or GuardMove.PlantedHeel;
        var origin=labManny.GetSocketLocation(leg ? "thigh_r" : CurrentBeat.Side>0 ? "upperarm_r" : "upperarm_l");
        var tip=labManny.GetSocketLocation(CurrentBeat.Socket);
        if (move==GuardMove.Press)
        {
            origin=(origin+labManny.GetSocketLocation("upperarm_l"))*.5;
            tip=(tip+labManny.GetSocketLocation("hand_l"))*.5;
        }
        hand=origin+(tip-origin)*(.22+.78*charge);
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (FVector.Dot(hand-eye,MathLibrary.GetForwardVector(view))<=0 || (hand-eye).Length()>380
            || !ClearLabSight(eye,hand)) return null;
        shoulder=leg ? labManny.GetSocketLocation("upperarm_r") : origin;
        if (FVector.Dot(shoulder-eye,MathLibrary.GetForwardVector(view))<=0 || !ClearLabSight(eye,shoulder))
            shoulder=hand;
        return labPunchGlow?.Value;
    }

    private string LabPunchHint(string block)
    {
        if (labHideAttackText) return "";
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
        return labPunch switch
        {
            LabPunch.Blue => $"{side}   /   BLUE   [LMB]  Interrupt    {block}  Guard",
            LabPunch.Red => $"{side}   /   RED   {block}  "+(LabParryNow ? "Parry now" : "Time your block"),
            _ => $"{side}   /   {block}  Guard"
        };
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
        bool parry = labParryArmed && facing && labPunch!=LabPunch.Blue;
        labParryArmed=false;
        if (AdaptiveGuard && labPunch==LabPunch.Plain)
            plainBeats=Math.Min(PlainBeforeBlue,plainBeats+1);
        bool red=labPunch==LabPunch.Red;
        // Settle once on the contact frame, even if the red swing misses.
        // A cancelled wind-up spends nothing and a red parry never pays twice.
        if (red || (exposed && parry)) EaseLabPressure();
        if (!exposed) return;
        bool high=facing && labBlockButton.Held;
        bool block=high && !parry && !red;
        bool broken=red && !parry;
        int side=CurrentBeat.Move==GuardMove.Press ? 0 : labPunchSide;
        labContact=parry ? GuardContact.Parried : block ? GuardContact.Block
            : broken ? GuardContact.Broken : GuardContact.Hit;
        if (parry || high)
        {
            CatchLabStrike(parry,broken);
            labBlockBeat=.22;
        }
        if (parry)
        {
            StartLabImpact(LabImpact.Parry,side);
            if (labPunch==LabPunch.Red) BeginLabCounter();
            else TurnLabBlow();
            bodyMotion?.Impulse(.42);
            return;
        }
        if (block)
        {
            TakeLabBlock(toBody);
            StartLabImpact(LabImpact.Block,side);
            bodyMotion?.Impulse(.42+.28*labCompression);
            return;
        }

        labYield=labCompression=0;
        if (red)
        {
            // A failed red defence forces both hands apart, even from held guard.
            labBlockBeat=0;
            labStrikeSide=0;
            labBlueStrike=labCounterStrike=false;
            labReadyTime=0;
            SetLabGuardStun(GuardStunTime);
            bodyMotion?.Impulse(1.25);
        }
        player!.LaunchCharacter(FVector.Normalize(toBody)*(red ? 675 : CurrentBeat.Heavy ? 610 : 470),true,false);
        StartLabImpact(red ? LabImpact.Break : LabImpact.Hurt,side);
        float before=Health;
        int attempt=AttemptId;
        ApplyRegionDamage(red ? RedDamage : PunchDamage,attempt);
        if (attempt==AttemptId && Health>0 && Health<before) RecordLabInjury(-toBody,red);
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
        if (stage.LabPunchGlow(out var hand,out var shoulder,out float charge,out float flare) is not { } glow) return;
        var p=Project(hand,true);
        float x=(float)p.X,y=(float)p.Y;
        // In close quarters slide along the striking side when a boot or a
        // raised fist would disappear behind the HUD. Never pin offscreen enemies.
        float h=unit*viewH;
        float edge=Math.Clamp(y,.12f*h,.79f*h);
        if (edge!=y)
        {
            var anchor=Project(shoulder,true);
            if (anchor.Y>0 && anchor.Y<h && Math.Abs(anchor.Y-y)>1)
            {
                float mix=Math.Clamp((edge-y)/((float)anchor.Y-y),0,1);
                x+=((float)anchor.X-x)*mix;
                y+=((float)anchor.Y-y)*mix;
            }
        }
        bool blue=stage.LabBlueWindow;
        // A cold, tightening star for interruptible moves. A widening band
        // with a white-hot centre for breakers. Do not wash out the silhouette.
        var colour=blue ? new FLinearColor(.008f,.18f+.18f*charge,.58f+.42f*charge,1)
            : new FLinearColor(.32f+.68f*charge,.006f+.006f*charge,.004f,1);
        var core=blue ? new FLinearColor(.52f,.94f,1,1) : new FLinearColor(1,.43f,.22f,1);
        void Ray(float width,float height,FLinearColor tint,float opacity,float angle=0)
        {
            float w=unit*width,h=unit*height;
            tint.A=opacity;
            DrawTexture(glow,x-w*.5f,y-h*.5f,w,h,0,0,1,1,tint,
                EBlendMode.BLEND_Translucent,1,false,angle,new FVector2D(.5,.5));
        }
        float size=blue ? 234-76*charge : 118+154*charge;
        Ray(size,size,colour,.36f+.46f*charge);
        Ray(size*.57f,size*.57f,colour,.46f+.50f*charge);
        float span=blue ? 90+135*charge+181*flare : 132+258*charge+408*flare;
        Ray(span,24+32*charge,colour,.52f+.46f*charge);
        Ray(span,5+6*flare,colour,.82f+.18f*charge);
        if (blue)
        {
            Ray(56+130*charge,8+10*flare,colour,.4f+.58f*charge,90);
            Ray(110+150*flare,4+5*flare,core,.86f*charge,90);
        }
        Ray(22+52*charge,22+52*charge,core,.06f+.84f*charge);
        Ray(span*.70f,3+5*flare,core,.21f+.59f*charge+.20f*flare);
        Ray(17+24*flare,17+24*flare,white,.12f+.51f*charge+.37f*flare);
        Ray(span*.52f,4+4*flare,white,flare);
        if (blue) return;
        // Project and DrawTexture use pixels. Stroke uses virtual HUD units.
        x/=unit;
        y/=unit;
        float d=54-21*charge-8*flare;
        var accent=stage.LabParryNow ? white : coral;
        for (int i=-1;i<=1;i+=2)
        {
            float a=x+i*d;
            float b=a-i*10;
            const float start=11, end=17;
            Mark(a,y-start,a,y+start);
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
