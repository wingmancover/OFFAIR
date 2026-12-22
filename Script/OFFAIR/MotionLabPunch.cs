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

    // Read the active beat, not the selected target or moving fist. When
    // interrupted the windup ceases immediately, including between chain links.
    internal bool LabThreat(out float angle,out float progress,out float flash,out bool red,out bool pending)
    {
        angle=progress=flash=0;
        red=pending=false;
        if (LabFinishing || LabClashActive || LabSettingsOpen || !Alive(controller) ||
            !Alive(labSentry) || labSentryDown || labSentry!.ActorHiddenInGame) return false;
        if (!WindingUp)
        {
            // Outside the field of view the guard gives a brief approach cue
            // before committing. Don't predict an attack that hasn't been chosen.
            if (opponent!=leadGuard || opponent.PunchSide!=0 || blindTell<=0 ||
                attackTurn>=0 || Math.Abs(GuardBearing(opponent))<=80) return false;
            pending=true;
            progress=(float)Math.Clamp(blindTell/BlindLead,0,1);
        }
        else
        {
            red=HammerWinding;
            progress=(float)LabCharge;
            // Don't invite a dodge early. The outer crescent finishes closing
            // just as a new Ctrl press qualifies for the perfect outcome.
            flash=PunchContact-opponent.PunchTime<=PerfectSlipLead ? 1 : 0;
        }
        var from=labSentry.ActorLocation-player!.ActorLocation;
        from.Z=0;
        if (from.Length()>380 || !ClearLabSight(labSentry.ActorLocation+new FVector(0,0,136),
            player.ActorLocation)) return false;
        angle=(float)GuardBearing(opponent);
        return true;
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
        if (stage.LabThreatArc is not { } arc ||
            !stage.LabThreat(out float angle,out float progress,out float flash,out bool red,out bool pending)) return;
        float yaw=Math.Abs(angle);
        // A pair in front, one on the threatening side, bending down behind
        // the player. Both sides meet at the back without a +/-180 degree pop.
        float rear=Math.Clamp((yaw-95)/85,0,1);
        float opposite=1-Math.Clamp((yaw-12)/24,0,1)+Math.Clamp((yaw-154)/25,0,1);
        float radius=pending ? 139-14*progress : 125-47*progress;
        float length=pending ? 57+18*progress : (red ? 107 : 86)+35*progress;
        for (int sign=-1;sign<=1;sign+=2)
        {
            float side=angle*sign>=0 ? 1 : opposite;
            if (side<=0) continue;
            float a=90-sign*(90-54*rear);
            float alpha=side*(pending ? .28f+.31f*progress : .65f+.35f*progress);
            var tint=red ? new FLinearColor(.82f+.18f*progress,.014f,.006f,alpha)
                         : new FLinearColor(1,1,1,alpha);
            ThreatArc(arc,a,radius,length,tint);
            // The short inner stroke lights at the actual perfect-dodge boundary.
            if (flash>0)
                ThreatArc(arc,a,radius-15,59+12*flash,new FLinearColor(1,red ? .35f : 1,red ? .2f : 1,side*flash));
        }
    }
}
