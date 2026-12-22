using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private bool WindingUp => opponent.PunchSide!=0 && opponent.PunchTime<PunchContact && !labSentryDown;
    private bool UnlitWindup => WindingUp && !HammerAttack;
    private bool HammerWinding => WindingUp && HammerAttack;
    private double LabCharge => RampLab(opponent.PunchTime,0,PunchContact-PerfectSlipLead);
    private double LabFlare => RampLab(opponent.PunchTime,PunchContact-PerfectSlipLead-.085,PunchContact-PerfectSlipLead);

    private void StartHammerWarning()
    {
        opponent.Charging=true;
        if (labLoadCue?.Value is { } load)
            opponent.ChargeSound=UGameplayStatics.SpawnSound2D(load,.72f);
    }

    private void BuildHammerWarning(ASkeletalMeshActor guard)
    {
        labPunchGlow ??= new(MakePunchGlow());
        opponent.PunchLight=guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CastShadows=false;
            c.IntensityUnits=ELightUnits.Candelas;
            c.AttenuationRadius=94;
            c.SetLightColor(new FLinearColor(1,.011f,.003f,1),false);
            c.Intensity=0;
        });
    }

    private void StopHammerWarning()
    {
        if (!opponent.Charging) return;
        opponent.Charging=opponent.ChargePaused=false;
        if (opponent.ChargeSound is not null && SystemLibrary.IsValid(opponent.ChargeSound))
            opponent.ChargeSound.Stop();
        opponent.ChargeSound=null;
        if (opponent.PunchLight is { } light && SystemLibrary.IsValid(light))
            light.Intensity=0;
    }

    private void UpdateHammerWarning()
    {
        if (!HammerWinding || !Alive(labSentry) || labSentry!.ActorHiddenInGame || ExecutingSentry)
        {
            StopHammerWarning();
            return;
        }
        if (opponent.ChargePaused!=LabSettingsOpen && opponent.ChargeSound is { } cue && SystemLibrary.IsValid(cue))
        {
            opponent.ChargePaused=LabSettingsOpen;
            cue.Paused=opponent.ChargePaused;
        }
        if (opponent.PunchLight is { } light && SystemLibrary.IsValid(light))
        {
            var chest=LabLockPoint+MathLibrary.GetRightVector(labSentry.ActorRotation)*26;
            light.SetWorldLocation(chest,false,out _,true);
            light.Intensity=(float)(.6+21*LabCharge*LabCharge+18*LabFlare);
        }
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
        if (!HammerWinding || !Alive(controller) || !Alive(labSentry) || labSentry!.ActorHiddenInGame) return null;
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

    private bool labHideAttackText;
    private double labGuardStun;
    private const double GuardStunTime=.40;
    private bool LabDazed => labGuardStun>0;
    internal float LabStagger => (float)(labGuardStun/GuardStunTime);

    // Own one move lock only. Looking around and resetting remain available.
    private void SetLabGuardStun(double seconds)
    {
        if (LabDazed != (seconds>0) && Alive(controller)) controller!.IgnoreMoveInput = seconds>0;
        labGuardStun = seconds;
        if (seconds<=0) return;
        player!.CharacterMovement.StopMovementImmediately();
        player.StopJumping();
        labDodgeButton.ConsumeHold();
        labWaitForAimUp = labAimButton.Held;
        CancelLabSignal();
    }

    private void ResolveLabPunch(bool exposed,FVector toBody)
    {
        if (DodgedLabPunch())
        {
            opponent.Contact=GuardContact.Slipped;
            opponent.ChainLimit=opponent.Beat+1;
            // Contact is consumed once. Follow-ups require a new attack edge.
            counterLeft=.44;
            dodgeThreat=false;
            perfectSlip=slipAge<=PerfectSlipLead;
            if (perfectSlip) BeginDodgeFocus();
            if (labStepCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.55f,1.17f);
            return;
        }

        if (!exposed) return;
        opponent.Contact=GuardContact.Hit;
        ClearLabSlip();
        bool heavy=CurrentBeat.Heavy;
        if (heavy)
        {
            ResetFistString();
            labStrikeSide=0;
            labCounterStrike=false;
            labReadyTime=0;
            SetLabGuardStun(GuardStunTime);
            bodyMotion?.Impulse(1.1);
        }
        player!.LaunchCharacter(FVector.Normalize(toBody)*(heavy ? 530 : 260),true,false);
        StartLabImpact(heavy ? LabImpact.Break : LabImpact.Hurt,opponent.PunchSide);
        float before=Health;
        int attempt=AttemptId;
        ApplyRegionDamage(heavy ? 28 : 18,attempt);
        if (attempt==AttemptId && Health>0 && (LabInvulnerable || Health<before)) RecordLabInjury(-toBody,heavy);
    }
}

public partial class ARegionHUD
{
    private void DrawHammerWarning(ARegionLoopDirector stage)
    {
        float incoming=stage.BlindAttackSide();
        if (incoming!=0)
        {
            float x=viewW*(incoming<0 ? .064f : .936f), y=viewH*.53f;
            float side=Math.Sign(incoming), length=10+14*Math.Abs(incoming);
            for (int sign=-1;sign<=1;sign+=2)
            {
                Stroke(x,y,x-side*length,y+sign*length*.68f,shadow,9);
                Stroke(x,y,x-side*length,y+sign*length*.68f,amber,5);
            }
        }
        if (stage.LabPunchGlow(out float charge,out float flare,out float bearing) is not { } glow) return;
        float cx=viewW*.5f, cy=viewH*.5f;
        var tint=new FLinearColor(1,.026f,.009f,1);
        var hot=new FLinearColor(1,.51f,.28f,1);
        for (int s=-1;s<=1;s+=2)
        {
            float side=1+Math.Min(0,s*bearing);
            if (side<=0) continue;
            float x=cx+s*(79-33*charge);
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
            Slash(-11,-19,3,-10);
            Slash(3,-10,3,10);
            Slash(3,10,-11,19);
            Glow(96,18,tint,charge*.75f);
            Glow(100,7,white,flare);
            Glow(30,30,white,flare);
        }
    }
}
