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
    internal bool LabInterruptCounter => LabPerfect && labPunch==LabPunch.Blue;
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
            c.AttenuationRadius = 25;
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

    // Use the bearing of the attacker, never the side of a swinging limb.
    internal UTexture2D? LabPunchGlow(out float charge,out float flare,out float bearing)
    {
        charge=flare=bearing=0;
        if (!ShowingLabPunch || !Alive(controller) || !LabGuardAggressive) return null;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var chest=labSentry!.ActorLocation+new FVector(0,0,146);
        var delta=chest-eye;
        if (delta.Length()>380 || FVector.Dot(delta,MathLibrary.GetForwardVector(view))<=0
            || !ClearLabSight(eye,chest)) return null;
        charge=(float)LabCharge;
        flare=(float)LabFlare;
        double yaw=Math.IEEERemainder(MathLibrary.MakeRotFromX(delta).Yaw-view.Yaw,360);
        bearing=(float)(Math.Sign(yaw)*RampLab(Math.Abs(yaw),15,33));
        return labPunchGlow?.Value;
    }

    private string LabPunchHint(string block)
    {
        if (labHideAttackText) return "";
        string side = CurrentBeat.Move switch
        {
            GuardMove.PlantedHeel => "High kick",
            GuardMove.Fan => LabClashAttack ? "Drive punch" : "Backfist punch",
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
        if (labPunch==LabPunch.Red) labBreakerDue=false;
        bool red=labPunch==LabPunch.Red;
        // Settle once on the contact frame, even if the red swing misses.
        // A cancelled wind-up spends nothing and a red parry never pays twice.
        bool deflect=parry && LabCanDeflect;
        if (red || (exposed && parry)) EaseLabPressure(deflect ? 1 : 2);
        if (!exposed) return;
        bool high=facing && labBlockButton.Held;
        bool block=high && !parry && !red;
        bool broken=red && !parry;
        int side=HammerAttack || CurrentBeat.Move==GuardMove.Press ? 0 : labPunchSide;
        labContact=deflect ? GuardContact.Deflected : parry ? GuardContact.Parried : block ? GuardContact.Block
            : broken ? GuardContact.Broken : GuardContact.Hit;
        if (parry || high)
        {
            CatchLabStrike(parry,broken);
            labBlockBeat=.22;
        }
        if (deflect)
        {
            // Contact is settled once. Keep this punch and the next link alive.
            StartLabImpact(LabImpact.Deflect,side);
            bodyMotion?.Impulse(.21);
            return;
        }
        if (parry)
        {
            StartLabImpact(LabImpact.Parry,side);
            chainLimit=labBeat+1;
            BeginLabCounter();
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
        if (stage.LabPunchGlow(out float charge,out float flare,out float bearing) is not { } glow) return;
        float cx=viewW*.5f, cy=viewH*.5f;
        bool blue=stage.LabBlueWindow;
        var tint=blue ? new FLinearColor(.012f,.33f,1,1) : new FLinearColor(1,.026f,.009f,1);
        var hot=blue ? new FLinearColor(.47f,.94f,1,1) : new FLinearColor(1,.51f,.28f,1);
        for (int s=-1;s<=1;s+=2)
        {
            float side=1+Math.Min(0,s*bearing);
            if (side<=0) continue;
            float x=cx+s*(blue ? 47+9*charge : 79-33*charge);
            float strength=side*(.48f+.52f*charge);
            void Glow(float w,float h,FLinearColor color,float opacity)
            {
                color.A=side*opacity;
                DrawTexture(glow,(x-w*.5f)*unit,(cy-h*.5f)*unit,w*unit,h*unit,0,0,1,1,color);
            }
            void Slash(float ax,float ay,float bx,float by)
            {
                ax=x+s*ax;
                bx=x+s*bx;
                ay+=cy;
                by+=cy;
                // HUD line primitives draw opaque on some renderers. Sample the
                // white centre of the glow so both bearing and charge fade smoothly.
                float dx=bx-ax,dy=by-ay;
                float length=MathF.Sqrt(dx*dx+dy*dy)*unit;
                float angle=MathF.Atan2(dy,dx)*180/MathF.PI;
                void Band(FLinearColor colour,float opacity,float width)
                {
                    float height=width*unit, span=length+height*.48f;
                    colour.A=opacity;
                    DrawTexture(glow,unit*.5f*(ax+bx)-span*.5f,unit*.5f*(ay+by)-height*.5f,
                        span,height,.48f,.48f,.04f,.04f,colour,EBlendMode.BLEND_Translucent,1,false,
                        angle,new FVector2D(.5,.5));
                }
                Band(shadow,.84f*strength,11);
                Band(tint,strength,8);
                Band(hot,side*(.18f+.68f*charge),4);
                if (flare>0) Band(white,side*flare,3);
            }
            Glow(97,82,tint,.30f+.46f*charge);
            if (blue)
            {
                Slash(-14,12,-2,-12);
                Slash(3,12,15,-12);
                Glow(48,66,hot,flare*.61f);
            }
            else
            {
                Slash(-11,-19,3,-10);
                Slash(3,-10,3,10);
                Slash(3,10,-11,19);
                Glow(96,18,tint,charge*.75f);
                Glow(100,7,white,flare);
                Glow(30,30,white,flare);
            }
        }
    }
}
