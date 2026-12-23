using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Reuse the wrist pull and vary the follow-through by reach.
    private TStrongObjectPtr<UAnimSequence>? labClashClip;
    private const double PullHit=.25, KneeHit=.55, FinishHit=.96;
    private bool LabClashCombo, elbowBreak, clashFinish;
    private const double ClashLead=.37, ClashPress=.24;
    // Keep both fists planted while the shoulders compress, then resume
    // the wrist-pull clip. E guard breaks play without this contact phase.
    private double ClashTime => clashFinish ? labStrikeAge-Math.Clamp(labStrikeAge,0,ClashPress) : labStrikeAge;
    private double ClashDraw => clashFinish ? RampLab(labStrikeAge,-ClashLead,-.15)-RampLab(labStrikeAge,-.15,0) : 0;
    private double ClashPush => clashFinish ? RampLab(labStrikeAge,.025,.19)-RampLab(labStrikeAge,.19,.39) : 0;
    private FRotator clashLook, clashFacing;
    private double clashStartFrame, clashSpacing;
    private double ClashFist => clashFinish
        ? RampLab(ClashTime,-.15,0)-RampLab(ClashTime,.025,.17) : 0;
    private FVector ClashPoint => labManny!.GetSocketLocation("middle_01_r");
    private bool LabClashActive => LabClashCombo;
    private string ClashStance => clashFinish ? "CLASH"
        : labStrikeAge<.31 ? "WRIST PULL" : elbowBreak ? "ELBOW" : "KNEE";
    private FVector ClashAxis => MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private double ClashKnee => LabClashCombo && (!elbowBreak || clashFinish)
        ? RampLab(ClashTime,.27,KneeHit)-RampLab(ClashTime,.60,.80) : 0;
    private double ClashGrip => LabClashCombo
        ? RampLab(ClashTime,0,.135)-RampLab(ClashTime,.57,.76) : 0;

    // Move along the committed attack lane. Never drag either capsule through
    // cover, the opponent, a ledge, or the patrol boundary.
    private void ShiftClashGuard(double travel)
    {
        if (Math.Abs(travel)<.00001) return;
        var guard=labSentry!;
        var start=guard.ActorLocation;
        double gap=FVector.Dot(player!.ActorLocation-start,ClashAxis);
        if (travel>0) travel=Math.Min(travel,Math.Max(0,gap-92));
        var next=start+ClashAxis*travel;
        if (travel==0 || (next-labSentryPost).Length()>PostRadius || !CanStepLabGuard(start,next)) return;
        RememberLabStep(start);
        guard.SetActorLocation(next,false,out _,false);
    }

    // A rendered-only dip follows the grab. Do not rewrite control rotation,
    // hard-lock aim, or use this offset when testing reach and line of sight.
    private void FrameLabClash()
    {
        if (!LabClashCombo)
        {
            ClearClashView();
            return;
        }
        EnsureLabImpactCamera();
        double t=ClashTime;
        double down=RampLab(t,.06,.26)-RampLab(t,.56,.78);
        double knee=ClashKnee;
        double turn=(elbowBreak ? RampLab(t,.59,.81)-RampLab(t,.81,1.01) : 0)+.85*ClashDraw-.42*ClashPush;
        double follow=elbowBreak ? RampLab(t,.88,1.02)-RampLab(t,1.02,1.19) : 0;
        if (labImpactCamera is not null)
            labImpactCamera.Framing=new FRotator(-15*down-9*knee, -3*down+3*turn-4*follow, -3*down+3*turn-4*follow);
    }

    private void ClearClashView()
    {
        if (labImpactCamera is null || !SystemLibrary.IsValid(labImpactCamera)) return;
        labImpactCamera.Framing=default;
        if (labImpact==LabImpact.None) ClearLabImpact();
    }

    private void CancelLabClash()
    {
        if (!LabClashCombo) return;
        ClearClashView();
        if (clashFinish)
        {
            clashFinish=false;
            if (Alive(controller))
            {
                controller!.IgnoreLookInput=false;
                controller.IgnoreMoveInput=false;
                controller.ControlRotation=clashLook;
            }
        }
        LabClashCombo=false;
        labCounterStrike=false;
        labStrikeSide=0;
        if (!Alive(labSentry) || labSentryDown || ExecutingSentry) return;
        IdleLabSentry();
        Tactic(Duel.Recover,.28);
    }

    // E has already placed the player on the original attacker's fist line.
    private void BeginClashFinish()
    {
        var guard=labSentry!;
        var pawn=player!;
        clashStartFrame=HammerAttack && opponent.PunchSide!=0 ? opponent.DriveContactFrame : 26;
        clashSpacing=Math.Clamp(114-GuardOffset(opponent).Length(),-21,35);
        ClearLabSlip();
        ClearDuel();
        ResetFistString();
        clashLook=controller!.ControlRotation;
        clashFacing=guard.ActorRotation;
        controller.IgnoreLookInput=true;
        controller.IgnoreMoveInput=true;
        pawn.CharacterMovement.StopMovementImmediately();
        pawn.StopJumping();
        opponent.PunchSide=0;
        opponent.Flinch=opponent.PunchTime=0;
        StopHammerWarning();
        labStrikeAge=-ClashLead;
        labStrikeSide=1;
        labGuard=1;
        elbowBreak=clashFinish=LabClashCombo=labCounterStrike=true;
        labManny!.PlayAnimation(labClashClip!.Value!,false);
        labManny.Stop();
        labManny.SetPosition((float)(clashStartFrame/60),false);
        if (labJabAir?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.82f,.82f);
    }

    private void AdvanceClashFinish(double delta)
    {
        double from=ClashTime;
        labStrikeAge+=delta;
        double t=ClashTime;
        if (nextDrive && t>0 && finishClips[FinishMove.Drive].Value is not null)
        {
            // The new clip starts on the same two knuckles at frame 60.
            // Exchange input ownership once, after the full clash and push.
            var matchedView=controller!.ControlRotation;
            BeginLabFinish(false,drive:true);
            controller.ControlRotation=labCutView=matchedView;
            return;
        }
        var guard=labSentry!;
        double enter=RampLab(t,-ClashLead,-.035);
        double yaw=MathLibrary.MakeRotFromX(-GuardOffset(opponent)).Yaw-90;
        guard.SetActorRotation(new FRotator(0,clashFacing.Yaw+
            Math.IEEERemainder(yaw-clashFacing.Yaw,360)*enter,0),false);
        double Travel(double age) => -clashSpacing*RampLab(age,-ClashLead,-.02)+16*RampLab(age,.08,.27);
        ShiftClashGuard(Travel(t)-Travel(from));
        if (from<-.15 && t>=-.15 && labJabAir?.Value is { } rush)
            UGameplayStatics.SpawnSound2D(rush,.88f,1.09f);
        var aim=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),
            guard.ActorLocation+new FVector(0,0,146));
        controller!.ControlRotation=new FRotator(
            clashLook.Pitch+Math.IEEERemainder(aim.Pitch-clashLook.Pitch,360)*enter,
            clashLook.Yaw+Math.IEEERemainder(aim.Yaw-clashLook.Yaw,360)*enter,0);
        // Frame 36 and frame 60 have the same knuckle and wrist positions.
        double load=clashStartFrame+(26-clashStartFrame)*RampLab(t,-ClashLead,-.15);
        double drive=load+(36-load)*RampLab(t,-.15,0);
        labManny!.SetPosition((float)(t<0 ? drive/60 : 1+t),false);
        if (from<0 && t>=0)
        {
            contactStop=.155;
            StartLabImpact(LabImpact.Clash,1);
            PlayShell(LabShell.Heavy,1,.75f);
            StartLabSparks(ClashPoint,-ClashAxis);
            bodyMotion?.Impulse(1.24);
        }
        if (from<PullHit && t>=PullHit)
        {
            StartLabImpact(LabImpact.Jab,-1);
            bodyMotion?.Impulse(.48);
        }
        if (from<KneeHit && t>=KneeHit)
        {
            contactStop=.068;
            PlayShell(LabShell.Body,.86f);
            StartLabImpact(LabImpact.Upper,1);
            bodyMotion?.Impulse(.92);
        }
        if (from<.81 && t>=.81 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.82f,.74f);
        if (from<FinishHit && t>=FinishHit)
        {
            contactStop=.128;
            StartLabSparks(labManny.GetSocketLocation("head")+ClashAxis*5,-ClashAxis);
            PlayShell(LabShell.Head,1,.8f);
            StartLabImpact(LabImpact.Slam,1);
            bodyMotion?.Impulse(1.28);
        }
        if (t<FinishHit+.14) return;
        DropLabSentry(-ClashAxis);
        CancelLabClash();
    }

    private void BeginLabBreak(double gap)
    {
        ClearLabSlip();
        ClearDuel();
        ResetFistString();
        elbowBreak=gap<104;
        labStrikeAge=0;
        labStrikeSide=1;
        labCounterStrike=LabClashCombo=true;
        labGuard=1;
        labManny!.PlayAnimation(labClashClip!.Value!,false);
        labManny.Stop();
        labManny.SetPosition(1,false);
        if (labServoCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.57f,.78f);
    }

    private void AdvanceLabClash(double delta,bool facing)
    {
        if (!facing) { CancelLabClash(); return; }
        double from=labStrikeAge;
        // Keep the grip and camera on a continuous clock through both variants.
        double t=labStrikeAge=from+delta*(elbowBreak ? 1.80 : 1.17);
        double pull=RampLab(t,.08,.27)-RampLab(from,.08,.27);
        ShiftClashGuard(16*pull);
        labManny!.SetPosition((float)(1+t),false);
        if (from<PullHit && t>=PullHit)
        {
            StartLabImpact(LabImpact.Jab,-1);
            bodyMotion?.Impulse(.39);
        }
        double at=elbowBreak ? FinishHit : KneeHit;
        if (from<at && t>=at)
        {
            DamageLabSentry(20);
            contactStop=.075;
            PlayShell(elbowBreak ? LabShell.Head : LabShell.Body,.96f,.86f);
            StartLabSparks(labManny.GetSocketLocation(elbowBreak ? "head" : "spine_02")+ClashAxis*7,-ClashAxis);
            StartLabImpact(LabImpact.Upper,1);
            bodyMotion?.Impulse(.95);
            LabPulse=.11f;
        }
        if (t<at+.23) return;
        CancelLabClash();
        ReactLab(LabReaction.Open,.32);
        opponent.PunchTime=-.38;
    }

    private void ApplyLabClashView(ref FVector offset,FVector forward,FVector right)
    {
        double t=ClashTime;
        double tug=RampLab(t,.05,PullHit)-RampLab(t,.29,.56);
        double load=elbowBreak ? RampLab(t,.60,.81)-RampLab(t,.81,FinishHit) : 0;
        double strike=elbowBreak ? RampLab(t,.82,1.01)-RampLab(t,1.01,1.19) : 0;
        offset+=forward*(-5*ClashDraw+4*ClashPush-4*tug+6*ClashKnee-4*load+9*strike)
            +right*(-4*tug+5*load-6*strike);
        offset.Z+=-10*tug-11*ClashKnee+2*load;
        bodyEye!.FieldOfView-=(float)(12*(1-RampLab(t,0,.32))+4*ClashKnee+5*strike
            - (clashFinish ? 12*(1-RampLab(t,-ClashLead,-.035)) : 0)+3*ClashPush);
    }

    private LabHand PoseLabClash(int side)
    {
        double t=ClashTime;
        static FVector Blend(FVector a,FVector b,double alpha) => a+(b-a)*alpha;
        if (side<0)
        {
            double weight=ClashGrip;
            double open=RampLab(t,.005,.06)-RampLab(t,.065,.13);
            double clamp=RampLab(t,.055,.135)-RampLab(t,.55,.75);
            var target=LabRipostePoint(labManny!.GetSocketLocation("hand_r"),31);
            var fist=new FVector(27,Math.Clamp(-target.Y,-12,20),Math.Clamp(target.Z,-19,12));
            var wrist=Blend(new FVector(21,14,-11),fist,weight);
            wrist+=new FVector(2,4,2)*open+new FVector(-2,3,3)*clamp;
            return new LabHand(wrist,.12,open,-1.38+2.4*weight,1-Math.Max(open,.35*clamp),0,0,
                Math.Max(open,.35*clamp));
        }
        double pull=RampLab(t,.08,.27)-RampLab(t,.46,.65);
        double wind=elbowBreak ? RampLab(t,.56,.81) : 0;
        double across=RampLab(t,.82,1.074);
        double unwind=RampLab(t,1.01,1.19);
        var ready=new FVector(20,14,-10);
        var cocked=Blend(ready,new FVector(24,35,1),wind)+new FVector(0,5,-3)*pull+new FVector(-3,5,-3)*ClashDraw;
        if (ClashFist>0)
        {
            var p=LabRipostePoint(ClashPoint,43);
            var fist=new FVector(30,Math.Clamp(p.Y+5,-15,18),Math.Clamp(p.Z-2,-19,12));
            double reach=ClashFist;
            var wrist=Blend(cocked,fist,reach);
            wrist.Z-=4*reach*(1-reach)*(t>0 ? 6 : 2);
            return new LabHand(wrist,.12,0,-1.38+2.40*reach,1,0,0);
        }
        var path=Blend(cocked,new FVector(18,-18,-12),across);
        return new LabHand(Blend(path,ready,unwind),0,0,-1.38+.62*wind*(1-unwind),1,0,0);
    }

    // Work on the freshly copied owner mesh. The live wrist and torso are
    // projected through the separate first-person lens, including during zoom.
    private void SeatLabClash()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var ahead=view.RotateVector(new FVector(1,0,0));
        var right=view.RotateVector(new FVector(0,1,0));
        var up=view.RotateVector(new FVector(0,0,1));
        FVector Joint(FName b) => arms.GetBoneLocationByName(b,space);
        void Place(FName top,FName joint,FVector target,double depth,double weight)
        {
            var point=LabRipostePoint(target,depth);
            point.Y=Math.Clamp(point.Y,-depth,depth);
            point.Z=Math.Clamp(point.Z,-depth,depth*.8);
            var shift=eye+view.RotateVector(point)-Joint(joint);
            arms.SetBoneLocationByName(top,Joint(top)+shift*weight,space);
        }
        void Aim(FName b,FName tip,FVector to,double weight)
        {
            var from=FVector.Normalize(Joint(tip)-Joint(b));
            to=FVector.Normalize(to);
            var q=new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (q.Length()<.0001) return;
            var current=new FQuat(arms.GetBoneRotationByName(b,space));
            arms.SetBoneRotationByName(b,new FRotator(FQuat.Slerp(current,FQuat.Normalize(q)*current,weight)),space);
        }
        double t=ClashTime;
        if (ClashFist>0)
        {
            Aim("lowerarm_r","hand_r",ahead-right*(.82-.16*ClashPush)+up*(.32+.07*ClashPush),ClashFist);
            Aim("hand_r","middle_01_r",Joint("hand_r")-Joint("lowerarm_r"),ClashFist);
            Place("upperarm_r","middle_01_r",ClashPoint,43,ClashFist);
        }
        if (ClashGrip>0)
        {
            var wrist=labManny!.GetSocketLocation("hand_r");
            Place("upperarm_l","middle_01_l",wrist+up*3.1+right*1.4,31,ClashGrip);
        }
        if (!LabClashCombo) return;
        double knee=ClashKnee;
        if (knee>0)
        {
            var gut=labManny!.GetSocketLocation("spine_02")+ClashAxis*8;
            Aim("thigh_r","calf_r",ahead+up*.54-right*.16,knee);
            Aim("calf_r","foot_r",-up-ahead*.58,knee);
            Place("thigh_r","calf_r",gut,55,knee);
        }
        double hit=RampLab(t,.80,FinishHit)-RampLab(t,1.005,1.19);
        if (hit<=0) return;
        var jaw=labManny!.GetSocketLocation("head")+ClashAxis*6+right*4;
        // Fold the wrist back across the chest and lead with the elbow.
        Aim("upperarm_r","lowerarm_r",ahead-right*.34+up*.22,hit);
        Aim("lowerarm_r","hand_r",-right-ahead*.43-up*.31,hit);
        Place("upperarm_r","lowerarm_r",jaw,43,hit);
    }
}
