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
            // Contact is consumed once. Follow-ups require a fresh button press.
            bool precise=slipAge<=(blindSlip ? BlindSlipLead : PerfectSlipLead);
            counterLeft=precise ? CounterDuration : CounterWindow;
            // A partner may be ticking inside GuardVisit. Commit focus after
            // the entire group has ticked so neither actor advances twice.
            dodgeSource=null;
            // A regular sidestep out of view evades the blow but should not
            // grant a counter against an unrelated, selected bystander.
            if (!Focused && !precise) { counterLeft=0; return; }
            if (!Focused) slippedPartner=opponent;
            // Keep the incoming attack type even if that animation ends before E.
            slipFinish=!precise ? SlipFinish.None :
                HammerAttack ? SlipFinish.Clash : SlipFinish.Chain;
            // Red enters the paired animation automatically after the squad
            // visit has ended. Only a low-health white attack opens slow E.
            slipExecution=slipFinish==SlipFinish.Clash ||
                perfectSlip && LabNeedsFinish && opponent.Health is >0 and <=PerfectFinishHealth;
            if (slipFinish==SlipFinish.Chain && slipExecution) BeginDodgeFocus();
            bool heavyReady=perfectSlip && !slipExecution;
            if (heavyReady) bodyMotion?.Impulse(.72);
            if (labStepCue?.Value is { } cue)
                UGameplayStatics.SpawnSound2D(cue,heavyReady ? .78f : .55f,heavyReady ? 1.48f : 1.17f);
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
        if (stage.LabThreatDial is not { } dial ||
            !stage.LabThreat(out float angle,out int frame,out bool red)) return;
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
        // The small approach tell never asks for an early dodge.
        if (frame>0 && stage.LabShowKeys && stage.LabDodgeReady)
            ActionBadge("CTRL",viewW*.5f+181*MathF.Sin(a),viewH*.5f-181*MathF.Cos(a),
                frame>=24 ? (red ? coral : amber) : white,-1,frame>=24 ? 34 : 27);
    }
}
