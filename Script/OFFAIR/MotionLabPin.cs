using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The stun belongs to this living sentry. It never starts the respawn timer.
    private const double StunSeconds = 3.2;
    private double labStun;
    private FVector labStunOrigin;
    private bool labPinQueued, labPinning, labStunLift, labOnMat;
    private bool LabKnifeFinish => !labStunLift && LabBladeEquipped &&
        FVector.Dot(player!.ActorLocation-labSentry!.ActorLocation,MathLibrary.GetRightVector(labSentry.ActorRotation))>0;
    internal float LabPinFraction { get; private set; }

    private void StunLabSentry(bool uppercut,bool grounded=false)
    {
        ClearDuel();
        SetLabLock(false);
        labStunOrigin = labSentry!.ActorLocation;
        labOnMat=grounded;
        labStunLift = grounded || uppercut && HasLabFallSpace(labStunOrigin,GroundForward,
            new List<AActor>{player!,labSentry},GroundTravel);
        labStun = StunSeconds+(labStunLift ? GroundRecovery : 0);
        labPunchSide = 0;
        labPunchTime = labFlinch = 0;
        labPinQueued = labClosing = labParryArmed = false;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            labStunLift ? "/Game/OFFAIR/MotionLab/AS_LabUppercutRoll.AS_LabUppercutRoll"
            : "/Game/Characters/Mannequins/Anims/Death/MM_Death_Front_01.MM_Death_Front_01"),false);
        labManny.Stop();
    }

    private bool CanPinLabSentry()
    {
        if (labHammerCombo || labHammerRising || LabClashCombo || !LabWeak || !Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || labTakeTarget is not null
            || RemoteActive || LabScanning || LabSwitching || LabReloading || LabThrowing || LabInFlight
            || labClimbing || LabSliding || labInspect>0 || labAction>0) return false;
        var to = labSentry.ActorLocation-player!.ActorLocation;
        if (to.Z is < -165 or > -30) return false;
        to.Z = 0;
        if (to.Length() is < 1 or > 165) return false;
        var eye = bodyEye!.GetSocketLocation(default);
        var aim = MathLibrary.GetForwardVector(controller!.ControlRotation);
        var chest = labSentry.ActorLocation+new FVector(0,0,132);
        // Accept the original counter sight line or the torso as it falls to the floor.
        var body = labStunLift ? labManny!.GetSocketLocation("spine_04") : chest;
        if (Math.Max(FVector.Dot(FVector.Normalize(chest-eye),aim),
            FVector.Dot(FVector.Normalize(body-eye),aim))<.76) return false;
        var ignore = new List<AActor>{player,labSentry};
        if (SystemLibrary.LineTraceByChannel(eye,body,ETraceTypeQuery.TraceTypeQuery1,
            false,ignore,EDrawDebugTrace.None,out _,true)) return false;
        return labStunLift ? HasLabFallSpace(labStunOrigin,GroundForward,ignore,labOnMat ? 0 : GroundTravel)
            : HasLabFallSpace(labSentry.ActorLocation,FVector.Normalize(to),ignore);
    }

    private bool HasLabFallSpace(FVector origin,FVector direction,List<AActor> ignore,double travel=0)
    {
        // Leave space for the shoulders and head to go down on the far side.
        var start = origin+new FVector(0,0,36);
        return !SystemLibrary.SphereTraceByChannel(start,start+direction*(108+travel),30,
            ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true);
    }

    private void TickLabStun(double delta,bool pressed,bool available)
    {
        LabPinFraction = 0;
        if (labStun<=0)
        {
            // The last point is a standing opportunity, not an indefinite stun.
            if (!LabGuardFinishable || !available || LabSettingsOpen || !CanPinLabSentry())
            {
                labPinQueued = false;
                return;
            }
            labStunOrigin = labSentry!.ActorLocation;
            OfferLabPin(labSentry,pressed,true);
            return;
        }
        if (!Alive(labSentry))
        {
            labStun = 0;
            labPinQueued = false;
            return;
        }
        if (LabSettingsOpen) { labPinQueued = false; return; }
        var guard = labSentry!;
        double recovery = labStunLift ? GroundRecovery : 0;
        double age = StunSeconds+recovery-labStun;
        if (labStunLift)
        {
            // The clip supplies the vertical arc. Move the blocking capsule back
            // with the pelvis, then step back into reach during an unclaimed rise.
            if (!labOnMat && age<.60)
            {
                double f = Math.Min(1,(age+delta)/.60);
                guard.SetActorLocation(labStunOrigin+GroundForward*(GroundTravel*f*(2-f)),false,out _,true);
            }
            double rise = Math.Max(0,age+delta-StunSeconds);
            if (!labOnMat && rise>0)
            {
                var step = labStunOrigin+GroundForward*(GroundTravel*(1-RampLab(rise,.28,GroundRecovery)));
                var gap = player!.ActorLocation-step;
                gap.Z = 0;
                if (gap.Length()>player.CapsuleComponent.ScaledCapsuleRadius+labSentryBody!.ScaledCapsuleRadius+2)
                    guard.SetActorLocation(step,false,out _,true);
            }
            double sample = rise>0 ? 4.10+rise : labOnMat ? GroundRest : Math.Min(GroundRest,age+delta);
            if (!labOnMat && age<.60 && age+delta>=.60) GroundImpact(.60,.78f);
            labManny!.SetPosition((float)sample,false);
        }
        else
        {
            double slump = RampLab(age,0,.20)*(1-RampLab(age,StunSeconds-.18,StunSeconds));
            labManny!.SetPosition((float)(.17*slump),false);
        }
        labStun = Math.Max(0,labStun-delta);
        if (labStun<=0)
        {
            labPinQueued = false;
            IdleLabSentry();
            labPunchTime = labStunLift ? -.14 : -.3;
            labOnMat=labStunLift = false;
            return;
        }

        if (labStun<=recovery || !available || !CanPinLabSentry())
        {
            labPinQueued = false;
            return;
        }
        // Ease down only while the counter target remains in front. Leave yaw,
        // wide turns and a player's own steeper downward look alone.
        if (labStunLift && !labOnMat && age<GroundRest && LabFistsEquipped)
        {
            var view = controller!.ControlRotation;
            var pitch = Math.IEEERemainder(view.Pitch,360);
            double follow = RampLab(age+delta,.29,.77)-RampLab(age,.29,.77);
            if (follow>0 && pitch is > -28 and < 3 &&
                FVector.Dot(MathLibrary.GetForwardVector(view),GroundForward)>.82)
            {
                view.Pitch = Math.Max(-28,pitch-18*follow);
                controller.ControlRotation = view;
            }
        }
        LabPinFraction = (float)((labStun-recovery)/StunSeconds);
        OfferLabPin(guard,pressed && age>0,labOnMat || !labStunLift || age>=GroundRest);
    }

    private void OfferLabPin(ASkeletalMeshActor guard,bool pressed,bool ready)
    {
        // A standing guard can still attack. Keep the live tell alongside E.
        bool incoming = LabPerfect || labPunchSide!=0 && labPunchTime<PunchContact;
        PromptText = labStun<=0 && incoming && LabMeleeEquipped && !string.IsNullOrEmpty(PromptText)
            ? "[E]  Execute   /   "+PromptText
            : labStunLift ? "[E]  Execute   /   Roll over and tear out core"
            : LabKnifeFinish ? "[E]  Execute   /   Stomp knee and stab core"
            : "[E]  Execute   /   Kneel and tear out core";
        // Accept a fresh tap during hit recovery, rechecking the target until landing.
        labPinQueued |= pressed;
        if (!ready || !labPinQueued || labStrikeSide!=0 || player!.CharacterMovement.IsFalling()) return;
        var direction = labStunOrigin-player.ActorLocation;
        direction.Z = 0;
        labStun = LabPinFraction = 0;
        labPinQueued = false;
        if (LabKnifeFinish)
        {
            BeginLabRiposte(FVector.Normalize(direction));
            return;
        }
        ClearLabFight();
        labPinning = true;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        BeginLabExecution(guard,labStunLift ? GroundForward : FVector.Normalize(direction));
    }

    private void CancelLabPin()
    {
        if (labPinning)
        {
            labPlate!.SetRelativeTransform(FTransform.Identity,false,out _,true);
            foreach (var lead in labLeads) lead.SetVisibility(false);
        }
        ShowLabLamps();
        labSentry!.SetActorTransform(labTakePose,false,out _,true);
        labSentryBody!.CollisionEnabled = ECollisionEnabled.QueryOnly;
        IdleLabSentry();
        labPunchTime = -.45;
    }

    // Standing stun. Reuse the knife counter's shoulder / boot beats, then
    // line up both hands with the same physical rails used on the ground.
    private bool KneelingExtraction => labPinning && !labStunLift;
    private bool PinFromBehind => KneelingExtraction && FVector.Dot(labCutForward,
        MathLibrary.GetRightVector(new FRotator(labTakePose.Rotation)))>0;
    private const double PinLoad = KneelAt+.52, PinDelay = PinLoad-1.92;
    private const double PinTear = GroundTear+PinDelay, PinSeconds = GroundSeconds+PinDelay;

    private void AdvanceLabPin(double previous,double t)
    {
        bool Crossed(double at) => previous<at && t>=at;
        if (previous<PinLoad) AdvanceLabKneeEntry(previous,Math.Min(t,PinLoad));
        if (Crossed(KneelAt+.26) && labBlockCue?.Value is { } latch)
            UGameplayStatics.SpawnSound2D(latch,.49f,1.19f);
        if (Crossed(PinLoad-.08) && CardDropSound is not null)
            UGameplayStatics.PlaySound2D(CardDropSound,.57f,.78f);

        double load = t-PinDelay;
        if (previous<PinTear+.24 && t>=PinLoad)
        {
            var (first,second,final) = GroundEffort(load);
            // Pull the spine back at each stop and let it snap forward as the
            // latch catches. Sample only the upper-body flex with both knees down.
            double catchBack = Beat(load,FirstStop,FirstReset,2.48)
                +Beat(load,SecondStop,SecondReset,3.19);
            double sample = 1.20+.14*(first+second+final)-.174*catchBack+.16*RampLab(t,PinTear,PinTear+.24);
            labManny!.SetPosition((float)sample,false);
            if (previous<PinTear)
            {
                var lever = GroundLever(load);
                labPlate!.SetRelativeTransform(lever,false,out _,true);
                PoseLabLeads(lever.Location.Length()>1 ? 0 : 1);
            }
        }
        if (Crossed(FirstTug+PinDelay) || Crossed(SecondTug+PinDelay))
        {
            bool second = load>=SecondTug;
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,second ? .67f : .49f,second ? .65f : .87f);
            if (second) StartLabSparks(LabFuseFace,labCutForward);
        }
        if (Crossed(FirstReset+PinDelay) || Crossed(SecondReset+PinDelay))
            GroundImpact(.24,.83f);
        if (Crossed(PinTear-.28) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.59f,.66f);
        if (Crossed(PinTear))
        {
            DetachLabCore();
            if (labUpperCue?.Value is { } snap) UGameplayStatics.SpawnSound2D(snap,.91f,.75f);
        }
        if (Crossed(PinTear+.24)) DropLabSentry(labCutForward);
        FinishCoreThrow(previous-PinDelay,load);
    }

    private void ApplyPinView(ref FVector offset)
    {
        double t = labTakeTime;
        double age = t-PinTear;
        double transfer = RampLab(t,KneelAt,KneelAt+.38);
        double weight = 1-RampLab(t,PinSeconds-.47,PinSeconds);
        double snap = Beat(age,0,.16,.44);
        double look = RampLab(age,.24,.74)-RampLab(age,1.14,1.53);
        double toss = Beat(age,1.14,1.39,1.66);
        double step = RampLab(age,0,.23);
        var (first,second,_) = GroundEffort(t-PinDelay);
        // Maintain standing height. The housing moves against a steady frame
        // until the latch gives way and the player actually steps back.
        double height = Math.Max(167,labCutEye.Z-labCutOrigin.Z);
        double kick = 1-RampLab(t,BootAt+.05,KneelAt+.06);
        double fall = RampLab(age,.10,.62);
        var close = InCut(-61+5*transfer-15*step-4*snap,-13+12*kick+11*transfer+5*toss,height);
        var point = InCut(56*fall-10*transfer,9*kick,82+4*transfer+12*kick-45*fall);
        point += (InCut(-13,-9,133)-point)*look;
        var aim = MathLibrary.FindLookAtRotation(close,point);
        double floorHit = 1-RampLab(t,KneelAt,KneelAt+.19);
        aim.Roll = 2*kick+2*floorHit-1.6*first+2.3*second+4*snap-4*toss;
        aim.Pitch += -1.2*floorHit+3*snap+7*toss;
        aim.Yaw += 10*toss;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var lens = bodyEye!;
        offset = labCutEye+(close-labCutEye)*weight
            -MathLibrary.TransformLocation(lens.AttachParent.GetSocketTransform(lens.AttachSocketName),originalEye);
        lens.FieldOfView = (float)(95-4*weight-4*transfer*weight+5*snap-4*look);
        if (age>=0) CarryExtractedCore(age);
    }

    private static double PinTransfer(double t,int side) =>
        side<0 ? RampLab(t,KneelAt+.06,PinLoad-.05) : RampLab(t,KneelAt-.20,KneelAt+.26);

    private double ExtractionGrip(int side)
    {
        if (GroundExtraction) return GroundGrip(side);
        double land = side<0 ? RampLab(labTakeTime,.075,GripAt) : PinFromBehind
            ? RampLab(labTakeTime,.12,.36) : RampLab(labTakeTime,KneelAt-.19,KneelAt+.26);
        return land*(1-CoreRelease(side,labTakeTime-PinDelay));
    }

    private FVector PinContact(int side,FVector shoulder)
    {
        if (side>0)
            shoulder = labManny!.GetSocketLocation("upperarm_r")-labCutForward*5+new FVector(0,0,8);
        double slide = PinTransfer(labTakeTime,side);
        return shoulder+(CoreRail(side)-shoulder)*slide+new FVector(0,0,6*Math.Sin(slide*Math.PI));
    }

    private LabHand PosePinHands(LabHand pose,int side)
    {
        double t = labTakeTime;
        double slide = PinTransfer(t,side);
        if (slide>=1) return PoseGroundHands(pose,side,t-PinDelay);
        if (side<0 && !PinFromBehind && slide<=0) return PoseLabRiposte(pose,side);
        // On a rear approach the second hand arrests the opposite shoulder.
        // On a frontal turn it stays clear until the back is exposed.
        double reach = side<0 || PinFromBehind ? RampLab(t,.02,.36) : slide;
        double clamp = side<0 || PinFromBehind ? RampLab(t,.28,.42) : slide;
        var cap = labManny!.GetSocketLocation("upperarm_l")+new FVector(0,0,6);
        var point = LabRipostePoint(PinContact(side,cap),42);
        var target = new FVector(35,Math.Clamp(point.Y*side+5,2,35),Math.Clamp(point.Z-3,-23,18));
        return pose with { Wrist=pose.Wrist+(target-pose.Wrist)*reach, Gesture=reach-.52*slide,
            Open=pose.Open*(1-reach)+reach*(1-clamp+.42*Math.Sin(slide*Math.PI)),
            Token=.48*slide, Fist=.52*slide, Brace=reach*(1-slide) };
    }
}
