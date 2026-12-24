using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double FinishContact=.58, FinishFirst=.40;
    private double ExecuteSeconds => PairedFinish
        ? (LastContact+FinishRecovery+(InchFinish ? InchExtraFrames : 0))/60.0
        : labRearFinish ? 1.02 : 1.74;
    private bool StandingChain => ExecutingSentry && !labRearFinish && !PairedFinish;
    private bool labRearFinish;
    private FRotator labCutView;
    private FVector finishAxis, finishShoulder, finishHead;
    private double FinishGrip => PairedFinish ? HandSeat : !labRearFinish ? 0 : RampLab(labTakeTime,.03,.25)-RampLab(labTakeTime,FinishContact,.82);
    private double FinishDrive => RampLab(labTakeTime,.39,FinishContact)-RampLab(labTakeTime,.63,.94);

    // Only the aimed kneeling finish gets the extended reach.
    private const double FinishReach=142, KneelStepReach=400;

    // Share the reticle sample between group selection, the prompt and E. Test
    // the vertical span of the falling body, not just the animated chest point.
    private void UpdateKneelAim(double dt)
    {
        opponent.KneelScore=0;
        opponent.KneelGrace=Math.Max(0,opponent.KneelGrace-dt);
        if (!LabGuardFinishable || !Alive(labSentry) || labSentryDown || labSentry!.ActorHiddenInGame ||
            !Alive(controller) || RemoteActive || LabFinishing || bodyEye is null ||
            GuardOffset(opponent).Length()>KneelStepReach)
        {
            opponent.KneelGrace=0;
            return;
        }
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var aim=MathLibrary.GetForwardVector(view);
        var ray=labSentry.ActorLocation-eye;
        double xy=aim.X*aim.X+aim.Y*aim.Y;
        if (xy<.01) return;
        double travel=(ray.X*aim.X+ray.Y*aim.Y)/xy;
        if (travel<=0) return;
        double across=Math.Abs(ray.X*aim.Y-ray.Y*aim.X)/Math.Sqrt(xy);
        double height=travel*aim.Z-ray.Z;
        double top=LockChest.Z-labSentry.ActorLocation.Z+53;
        double outside=Math.Max(0,Math.Max(32-height,height-top));
        // A small release margin tolerates camera sway during a tap. It never
        // extends reach, crosses cover or transfers to another guard.
        double margin=opponent.KneelGrace>0 ? 16 : 0;
        if (across>48+margin || outside>margin || !ClearLabSight(eye,LockChest)) return;
        if (across<=48 && outside<=0) opponent.KneelGrace=.15;
        opponent.KneelScore=2-(across+outside)/80;
    }

    private bool CanReachLabGuard(FVector? stableChest=null,bool allowStep=false)
    {
        if (labHammerCombo || opponent.HammerRising || LabClashActive || !Alive(labSentry) ||
            labSentry!.ActorHiddenInGame || labSentryDown || labTakeTarget is not null ||
            RemoteActive || LabScanning || LabSwitching || LabReloading || labCasting ||
            labClimbing || LabSliding || labInspect>0 || labAction>0 || LabControls ||
            player!.CharacterMovement.IsFalling() || LabDazed || labStrikeSide!=0 && labStrikeAge<LabStrikeContact)
            return false;
        var to=labSentry.ActorLocation-player.ActorLocation;
        if (to.Z is < -165 or > -30) return false;
        to.Z=0;
        double gap=to.Length();
        if (gap<1 || gap>(allowStep ? KneelStepReach : FinishReach)) return false;
        var eye=bodyEye!.GetSocketLocation(default);
        if (gap>FinishReach)
            return opponent.KneelScore>0 && ClearLabSight(eye,LockChest);
        // At point blank the attacking spine may pass under the lens. Use the lock anchor for a dodge finish.
        var chest=stableChest ?? labManny!.GetSocketLocation("spine_04");
        return FVector.Dot(FVector.Normalize(chest-eye),MathLibrary.GetForwardVector(controller!.ControlRotation))>.81
            && ClearLabSight(eye,chest);
    }

    private bool TryLabGrapple()
    {
        if (!CanReachLabGuard(allowStep:LabGuardFinishable)) return false;
        if (LabGuardFinishable)
        {
            if (GuardOffset(opponent).Length()>FinishReach)
            {
                ClearLabSlip();
                ResetFistString();
                labStrikeSide=0;
                labCounterStrike=false;
                StartFinishEntry(kneeling:true);
            }
            else FinishWeakGuard();
            return true;
        }
        if (LabWeak) return false;
        if (!LabMeleeEquipped || !LabGuardAggressive || labCounterStrike || opponent.Flinch>0) return false;
        var delta=player!.ActorLocation-labSentry!.ActorLocation;
        delta.Z=0;
        if (!InGuardArc(delta)) return false;
        if (LabSentryGuarding) BeginLabBreak(delta.Length());
        else
        {
            // A bad grab leaves the player open. Never cancel a committed enemy blow.
            ResetFistString();
            labStrikeSide=0;
            labReadyTime=0;
            ClearLabSlip();
            SetLabGuardStun(.28);
            StartLabImpact(LabImpact.Rebound,-1);
            player.LaunchCharacter(FVector.Normalize(delta)*245,true,false);
            if (opponent.PunchSide==0 && AdaptiveGuard) Tactic(Duel.Reply);
            LabMessage("Grab evaded",.35f);
        }
        return true;
    }

    private void FinishWeakGuard()
    {
        var gap=-GuardOffset(opponent);
        if (opponent.FaultCounter==SlipFinish.Clash && InGuardArc(gap)) BeginClashFinish();
        else BeginFrontFinish(throwFirst:gap.Length()<104 && InGuardArc(gap) &&
            (opponent.FaultCounter==SlipFinish.None || throwDue));
    }

    private void BeginLabFinish(bool rear)
    {
        ClearLabFight(keepLock:true);
        ClearDuel();
        opponent.PunchSide=0;
        opponent.PunchTime=opponent.Flinch=0;
        opponent.Closing=false;
        labRearFinish=rear;
        labCutView=controller!.ControlRotation;
        var to=labSentry!.ActorLocation-player!.ActorLocation;
        to.Z=0;
        finishAxis=FVector.Normalize(to);
        currentFinish=rear ? (rearKnee ? FinishMove.Knee : FinishMove.Chop) : nextFront;
        var clip=currentFinish==FinishMove.Classic ? null : finishClips[currentFinish].Value;
        if (clip is null) currentFinish=FinishMove.Classic;
        if (clip is not null)
        {
            labManny!.PlayAnimation(clip,false);
            labManny.Stop();
            labManny.SetPosition(0,false);
        }
        else if (rear) IdleLabSentry();
        else
        {
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/Characters/Mannequins/Anims/Death/MM_Death_Back_01.MM_Death_Back_01"),false);
            labManny.Stop();
            labManny.SetPosition(0,false);
        }
        BeginLabTakedown(labSentry);
        UpdateFinishContacts();
    }

    private void UpdateFinishContacts()
    {
        var mesh=labManny!;
        var left=mesh.GetSocketLocation("upperarm_l");
        var right=mesh.GetSocketLocation("upperarm_r");
        var across=FVector.Cross(new FVector(0,0,1),finishAxis);
        finishShoulder=(FVector.Dot(left-right,across)<0 ? left : right)+new FVector(0,0,5);
        finishHead=LabGuardHead-finishAxis*8;
    }

    private void AdvanceLabFinish(double previous,double t)
    {
        if (!labSentryDown) UpdateFinishContacts();
        if (PairedFinish) { AdvancePairedFinish(previous); return; }
        if (previous<.36 && t>=.36) StartPunchSleeve(.24f,.82f);
        if (!labRearFinish)
        {
            if (!labSentryDown)
            {
                // Recoil between contacts, without advancing into the death animation.
                double recoil=RampLab(ChainFrame,0,5)*.042+Math.Min(.12,ChainPulse)*.49;
                labManny!.SetPosition((float)recoil,false);
                AdvanceChain(previous-FinishFirst,t-FinishFirst,true);
            }
        }
        else if (previous<FinishContact && t>=FinishContact)
        {
            StartLabSparks(finishHead,finishAxis);
            bodyMotion?.Impulse(1.1);
            PlayLabFoley(LabFoley.Heavy,.94f,.94f);
            DropLabSentry(finishAxis);
        }
        if (t>=ExecuteSeconds) EndLabTakedown();
    }

    private void ApplyLabExecutionView(ref FVector offset)
    {
        if (PairedFinish) { FramePairedFinish(ref offset); return; }
        double t=labTakeTime;
        double follow=RampLab(t,.02,.32)-RampLab(t,labRearFinish ? .66 : 1.49,ExecuteSeconds);
        double load=labRearFinish ? RampLab(t,.22,.39)-RampLab(t,.39,FinishContact)
            : RampLab(ChainFrame,49,55)-RampLab(ChainFrame,55,62);
        double drive=labRearFinish ? FinishDrive : ChainPulse;
        // On rapid hits the knuckles track the live head socket, but the camera
        // holds a stable point just below it instead of chasing every recoil.
        var focus=labRearFinish ? finishHead-new FVector(0,0,11)
            : labTakePose.Location+new FVector(0,0,155);
        var look=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),focus);
        var view=labCutView;
        view.Pitch+=Math.IEEERemainder(look.Pitch-view.Pitch,360)*follow;
        view.Yaw+=Math.IEEERemainder(look.Yaw-view.Yaw,360)*follow;
        view.Roll+=4*load-3*drive;
        controller!.ControlRotation=view;
        offset+=finishAxis*(9*drive-4*load);
        if (labRearFinish) offset.Z+=13*follow;
        else
        {
            offset+=finishAxis*(13*follow);
            offset.Z+=follow*(player!.IsCrouched ? 18 : -3);
        }
        bodyEye!.FieldOfView-=(float)(6*follow);
    }

    private LabHand PoseLabExecution(LabHand pose,int side)
    {
        if (PairedFinish) return PairedHand(side);
        if (StandingChain) return PoseChainFist(side);
        if (side<0) return new LabHand(new FVector(22+9*FinishGrip,15,-14+10*FinishGrip),
            .1,.8*(1-FinishGrip),.5,0,0,0);
        double wind=RampLab(labTakeTime,.12,.39)*(1-FinishDrive);
        return new LabHand(new FVector(20-6*wind+14*FinishDrive,15+11*wind-9*FinishDrive,-13+12*FinishDrive),
            .03,0,.7,1,0,0);
    }

    private void SeatLabFinish()
    {
        if (PairedFinish) { SeatPairedFinish(); return; }
        if (StandingChain) { SeatChainFists(); return; }
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var eye=bodyEye!.GetSocketLocation(default);
        var rotation=controller!.ControlRotation.ToQuaternion;
        void Seat(FName top,FName knuckle,FVector world,double weight)
        {
            if (weight<=0) return;
            var local=LabRipostePoint(world,35);
            local.Y=Math.Clamp(local.Y,-27,27);
            local.Z=Math.Clamp(local.Z,-22,18);
            var shift=eye+rotation.RotateVector(local)-arms.GetBoneLocationByName(knuckle,space);
            arms.SetBoneLocationByName(top,arms.GetBoneLocationByName(top,space)+shift*weight,space);
        }
        Seat("upperarm_l","middle_01_l",finishShoulder,FinishGrip);
        Seat("upperarm_r","middle_01_r",finishHead,FinishDrive);
    }

    private FVector LabRipostePoint(FVector world,double depth)
    {
        var view = controller!.ControlRotation;
        var ray = world-bodyEye!.GetSocketLocation(default);
        double z = Math.Max(12,FVector.Dot(ray,MathLibrary.GetForwardVector(view)));
        double scale = depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
            / (z*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
        return new FVector(depth,FVector.Dot(ray,MathLibrary.GetRightVector(view))*scale,
            FVector.Dot(ray,MathLibrary.GetUpVector(view))*scale);
    }
}
