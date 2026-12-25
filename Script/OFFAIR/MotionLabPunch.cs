using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private bool WindingUp => opponent.PunchSide!=0 && opponent.PunchTime<PunchContact && !labSentryDown;
    private bool HammerWinding => WindingUp && HammerAttack;
    private double LabCharge => RampLab(opponent.PunchTime,0,PunchContact-PerfectSlipLead);
    private double LabFlare => RampLab(opponent.PunchTime,PunchContact-PerfectSlipLead-.085,PunchContact-PerfectSlipLead);

    private void StartHammerWarning()
    {
        opponent.Charging=true;
        PlayBoxSound(LabFoley.Sleeve,.42f,.76f);
    }

    private void BuildHammerWarning(ASkeletalMeshActor guard)
    {
        opponent.PunchLight=guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CastShadows=false;
            c.IntensityUnits=ELightUnits.Candelas;
            c.AttenuationRadius=94;
            c.SetLightColor(new FLinearColor(1,.011f,.003f,1),false);
            c.Intensity=0;
        });

        // Manny's head joint uses local X up, Y forward, Z across the face.
        // Attach to the bone so the eyes follow the lean without a frame of lag.
        UPointLightComponent Eye(double side)
        {
            var bulb=guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
            {
                c.Mobility=EComponentMobility.Movable;
                c.CastShadows=false;
                c.IntensityUnits=ELightUnits.Candelas;
                c.AttenuationRadius=6.6f;
                c.SetLightColor(new FLinearColor(1,.001f,.001f,1),false);
                c.Intensity=0;
            });
            const EAttachmentRule snap=EAttachmentRule.SnapToTarget;
            bulb.AttachToComponent(labManny!,"head",snap,snap,snap,false);
            bulb.SetRelativeLocation(new FVector(7,12.8,side*3.55),false,out _,true);
            return bulb;
        }
        opponent.LeftEye=Eye(-1);
        opponent.RightEye=Eye(1);
    }

    private void SetHammerEyes(float intensity)
    {
        if (opponent.LeftEye is { } left && SystemLibrary.IsValid(left)) left.Intensity=intensity;
        if (opponent.RightEye is { } right && SystemLibrary.IsValid(right)) right.Intensity=intensity;
    }

    private void StopHammerWarning()
    {
        if (!opponent.Charging) return;
        opponent.Charging=false;
        SetHammerEyes(0);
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
        SetHammerEyes(1.6f*HammerEyePower());
        if (opponent.PunchLight is { } light && SystemLibrary.IsValid(light))
        {
            var chest=LabLockPoint+MathLibrary.GetRightVector(labSentry.ActorRotation)*26;
            light.SetWorldLocation(chest,false,out _,true);
            light.Intensity=(float)(.6+21*LabCharge*LabCharge+18*LabFlare);
        }
    }

    private float HammerEyePower()
    {
        // A single peak at the opening of the actual perfect-dodge window.
        double peak=PunchContact-TellLead;
        double t=opponent.PunchTime;
        double charge=RampLab(t,0,peak);
        double glint=RampLab(t,peak-.085,peak)-RampLab(t,peak,peak+.09);
        return (float)((.175*charge*charge+.825*glint)*(1-RampLab(t,peak,PunchContact)));
    }

    // Project a narrow lens streak over each illuminated eye. Never draw it
    // through walls, behind the camera, or on the back of a turned head.
    internal bool LabEyeGlint(out FVector a,out FVector b,out float light)
    {
        a=b=default;
        light=0;
        if (!HammerWinding || !opponent.Charging || !Alive(controller) || !Alive(labSentry)) return false;
        light=HammerEyePower();
        if (light<=.001f) return false;
        var head=labManny!.GetSocketTransform("head");
        controller!.GetPlayerViewPoint(out var origin,out var look);
        var ray=head.Location-origin;
        var front=head.Rotation.RotateVector(new FVector(0,1,0));
        if (FVector.Dot(ray,MathLibrary.GetForwardVector(look))<16 ||
            FVector.Dot(front,ray)>-.35*ray.Length()) return false;
        a=MathLibrary.TransformLocation(head,new FVector(7,10.5,-3.55));
        b=MathLibrary.TransformLocation(head,new FVector(7,10.5,3.55));
        return ClearLabSight(origin,a) && ClearLabSight(origin,b);
    }

    // Read the active beat, not the selected target or moving fist. When
    // interrupted the windup ceases immediately, including between chain links.
    internal bool LabThreat(out float angle,out int frame,out bool red)
    {
        angle=0;
        frame=0;
        red=false;
        if (LabFinishing || LabClashActive || LabSettingsOpen || !Alive(controller) ||
            !Alive(labSentry) || labSentryDown || labSentry!.ActorHiddenInGame) return false;
        if (!WindingUp)
        {
            // Outside the field of view the guard gives a brief approach cue
            // before committing. Don't predict an attack that hasn't been chosen.
            if (opponent!=leadGuard || opponent.PunchSide!=0 || blindTell<=0 ||
                attackTurn>=0 || Math.Abs(GuardBearing(opponent))<=80) return false;
        }
        else
        {
            red=HammerWinding;
            // Uniform travel until the real timing boundary, then count down
            // the remaining perfect window. Each beat owns its own clock.
            double left=PunchContact-opponent.PunchTime;
            double lead=TellLead;
            frame=left<=lead
                ? 24+Math.Clamp((int)(8*(1-left/lead)),0,7)
                : 1+Math.Clamp((int)(23*opponent.PunchTime/(PunchContact-lead)),0,22);
        }
        var from=labSentry.ActorLocation-player!.ActorLocation;
        from.Z=0;
        // A committed punch cannot turn around after the player gets behind it.
        if (!InGuardArc(-from) || from.Length()>380 || !ClearLabSight(labSentry.ActorLocation+new FVector(0,0,136),
            player.ActorLocation)) return false;
        angle=(float)GuardBearing(opponent);
        return true;
    }

    private bool labHideAttackText;
    private double labGuardStun;
    private const double GuardStunTime=.40;
    private bool LabDazed => labGuardStun>0;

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
            dodgeSource=null;
            if (slipAge>(blindSlip ? BlindSlipLead : PerfectSlipLead))
            {
                bufferedCounter=false;
                return;
            }
            // Red always executes. The move is chosen after the attacking guard owns focus.
            // Only a white blow above half health waits for a follow-up click.
            if (!Focused) slippedPartner=opponent;
            perfectSlip=true;
            slipExecution=HammerAttack || opponent.Health<=PerfectFinishHealth;
            if (!slipExecution) BeginDodgeFocus();
            bodyMotion?.Impulse(.72);
            if (labStepCue?.Value is { } cue)
                UGameplayStatics.SpawnSound2D(cue,slipExecution ? .55f : .78f,slipExecution ? 1.17f : 1.48f);
            return;
        }

        if (!exposed) return;
        opponent.Contact=GuardContact.Hit;
        ClearLabSlip();
        bool heavy=CurrentBeat.Heavy;
        // White hits still deal damage. Do not launch a winding palm into
        // Falling, which would cancel it. Red can always stop the free-hand slap.
        bool preparing=labStrikeSide!=0 && (windingFist || powerFist && labStrikeAge<LabStrikeContact);
        // A white follow-up kick can have heavy damage without the red cue.
        bool braced=preparing && (chargedSlap ? !HammerAttack : fistHold>=SlapWindStart || LabLeftOccupied);
        if (!braced && (heavy || preparing))
        {
            labJabButton.ConsumeHold();
            ResetFistString();
            labStrikeSide=0;
            labCounterStrike=false;
            labReadyTime=0;
            if (heavy)
            {
                SetLabGuardStun(GuardStunTime);
                bodyMotion?.Impulse(1.1);
            }
        }
        if (!braced)
            player!.LaunchCharacter(FVector.Normalize(toBody)*(heavy ? 530 : 260),true,false);
        else bodyMotion?.Impulse(heavy ? .55 : .30);
        StartLabImpact(heavy && !braced ? LabImpact.Break : LabImpact.Hurt,opponent.PunchSide);
        float before=Health;
        int attempt=AttemptId;
        ApplyRegionDamage(heavy ? 28 : 18,attempt);
        if (attempt==AttemptId && Health>0 && (LabInvulnerable || Health<before)) RecordLabInjury(-toBody,heavy);
    }
}

public partial class ARegionHUD
{
    // Degrees clockwise from screen right. The centre stays free for the
    // reticle and lock dot, including on a close approach or a wide viewport.
    private void ThreatArc(UTexture2D texture,float degrees,float radius,float height,FLinearColor color)
    {
        float a=degrees*MathF.PI/180;
        float w=height*.4f;
        DrawTexture(texture,(viewW*.5f+radius*MathF.Cos(a)-w*.5f)*unit,
            (viewH*.5f+radius*MathF.Sin(a)-height*.5f)*unit,w*unit,height*unit,
            0,0,1,1,color,EBlendMode.BLEND_Translucent,1,false,degrees,new FVector2D(.5,.5));
    }

    private void DrawLabThreat(ARegionLoopDirector stage)
    {
        if (stage.LabThreatDial is not { } dial ||
            !stage.LabThreat(out float angle,out int frame,out bool red)) return;
        if (red && stage.LabRushRay is { } ray && stage.LabEyeGlint(out var a3,out var b3,out float power))
        {
            var left=Project(a3,true);
            var right=Project(b3,true);
            float dx=(float)(right.X-left.X),dy=(float)(right.Y-left.Y);
            float gap=Math.Clamp(MathF.Sqrt(dx*dx+dy*dy),6*unit,68*unit);
            float roll=MathF.Atan2(dy,dx)*180/MathF.PI;
            float strength=MathF.Sqrt(power);
            void Flare(float cx,float cy,float width,float height,FLinearColor color)
            {
                // Mirror the existing tapered ray around its brightest texel.
                for (int side=0;side<2;side++)
                    DrawTexture(ray,cx-width*.76f,cy-height*.5f,width,height,0,0,1,1,
                        color,EBlendMode.BLEND_Translucent,1,false,roll+180*side,new FVector2D(.76,.5));
            }
            void Eye(float cx,float cy)
            {
                Flare(cx,cy,gap*.83f,gap*2.1f,new FLinearColor(.8f,0,0,.84f*strength));
                Flare(cx,cy,gap*(.55f+1.9f*power),gap*.53f,new FLinearColor(1,.001f,0,strength));
                Flare(cx,cy,gap*.39f,gap*.51f,new FLinearColor(1,.71f,.36f,power));
            }
            Eye((float)left.X,(float)left.Y);
            Eye((float)right.X,(float)right.Y);
        }
        // Top is ahead, bottom is behind. Use the same world bearing as the
        // hit indicator, without snapping to a quadrant when the player turns.
        float a=angle*MathF.PI/180;
        float scale=(frame==0 ? .73f : .85f)*unit;
        float x=viewW*.5f*unit+134*scale*MathF.Sin(a);
        float y=viewH*.5f*unit-134*scale*MathF.Cos(a);
        float opacity=frame==0 ? .62f : Math.Min(1,.82f+.01f*frame);
        var tint=red ? new FLinearColor(1,.018f,.008f,opacity) : new FLinearColor(1,1,1,opacity);
        DrawTexture(dial,x-128*scale,y-64*scale,256*scale,128*scale,
            frame%8/8f,frame/8*.25f,.125f,.25f,tint,EBlendMode.BLEND_Translucent,
            1,false,angle,new FVector2D(.5,.5));
    }
}
