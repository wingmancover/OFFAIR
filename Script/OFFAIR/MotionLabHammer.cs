using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The adaptive guard has its own two-hand clip. Numbered drills share
    // their original hammer and can still link into other moves.
    private TStrongObjectPtr<UAnimSequence>? labHammerClip;
    private bool HammerAttack => AdaptiveGuard && labPunch==LabPunch.Red && labChain==RedHammer;
    private bool HammerWindow => HammerAttack && LabPerfect;
    private bool HammerBrace => HammerWindow || HammerAttack && labPunchSide!=0 &&
        labParryArmed && labPunchTime<PunchContact;
    private bool labHammerCombo, labHammerRising;
    private bool HammerHands => labHammerCombo || HammerBrace;
    private FRotator labHammerView;
    private FVector labHammerEye;
    private const double HammerLand=.85, HammerEnd=2.5;
    // Contact frames in build_lab_shoulder_throw.py, measured from the follow-up.
    private static readonly int[] ChainHits = {72,77,83,88,94,99,104,110,115,121,134};
    private double HammerTime => labHammerCombo ? labStrikeAge : 0;
    private string HammerStance => labStrikeAge<HammerLand ? "THROW"
        : labStrikeAge<1.10 ? "PIN" : labCounterBeat==ChainHits.Length ? "FINISH" : "CHAIN";
    private FVector HammerCentre => (labManny!.GetSocketLocation("middle_01_l")
        +labManny.GetSocketLocation("middle_01_r"))*.5;

    private void PoseHammer(double time)
    {
        // 0..12 clasp, 12..40 lift, 41..54 swing, then branch at contact.
        double f = time<PunchContact ? time*60 : HammerWindow ? 54 :
            54+34*RampLab(time-PunchContact,.045,CurrentBeat.Recover);
        labManny!.SetPosition((float)(f/60),false);
    }

    private bool StartHammerCounter()
    {
        var pawn=player!;
        var origin=labSentry!.ActorLocation;
        var ignore=new List<AActor>{pawn,labSentry};
        // In a corner keep the existing standing counter. Do not stage a
        // throw through cover or leave the head beyond the walkable deck.
        var floor=origin+GroundForward*100;
        if (pawn.CharacterMovement.IsFalling() || !HasLabFallSpace(origin,GroundForward,ignore)
            || !SystemLibrary.LineTraceByChannel(floor+new FVector(0,0,38),floor-new FVector(0,0,26),
                ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true)
            || SystemLibrary.SphereTraceByChannel(origin+new FVector(0,0,160),
                origin-GroundForward*55+MathLibrary.GetForwardVector(labSentry.ActorRotation)*38+new FVector(0,0,212),
                34,ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true))
            return false;
        labHammerCombo=true;
        labHammerView=controller!.ControlRotation;
        labHammerEye=bodyEye!.GetSocketLocation(default);
        controller.IgnoreMoveInput=true;
        controller.IgnoreLookInput=true;
        pawn.CharacterMovement.StopMovementImmediately();
        pawn.StopJumping();
        labPunchSide=0;
        labStepTaken=labStepDistance=0;
        labFlinch=0;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabShoulderThrow.AS_LabShoulderThrow"),false);
        labManny.Stop();
        labManny.SetPosition(0,false);
        if (labServoCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.65f,.66f);
        return true;
    }

    private void EndHammerCounter(bool interrupted)
    {
        if (!labHammerCombo) return;
        labHammerCombo=false;
        if (Alive(controller))
        {
            controller!.IgnoreMoveInput=false;
            controller.IgnoreLookInput=false;
            controller.ControlRotation=labHammerView;
        }
        labCounterStrike=false;
        labStrikeSide=labCounterBeat=0;
        labPunchTime=-.42;
        bool vulnerable=!interrupted && labFinishEligible;
        labFinishEligible=false;
        if (!Alive(labSentry) || labSentryDown || labManny is null || !SystemLibrary.IsValid(labManny)) return;
        if (interrupted)
        {
            IdleLabSentry();
            Tactic(Duel.Recover,.35);
        }
        else if (vulnerable) StunLabSentry(uppercut:true,grounded:true);
        else
        {
            // High integrity guards get up, without ever offering an E finisher.
            labHammerRising=true;
            labFlinch=labFlinchDuration=GroundRecovery;
            Tactic(Duel.Recover,GroundRecovery+.20);
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/OFFAIR/MotionLab/AS_LabUppercutRoll.AS_LabUppercutRoll"),false);
            labManny.Stop();
            labManny.SetPosition(4.1f,false);
        }
    }

    private void RiseFromHammer(double delta)
    {
        labFlinch=Math.Max(0,labFlinch-delta);
        labManny!.SetPosition((float)(5-labFlinch),false);
        if (labFlinch>0) return;
        labHammerRising=false;
        IdleLabSentry();
        labPunchTime=-.24;
    }

    private void AdvanceHammerCounter(double delta)
    {
        double from=labStrikeAge;
        double t=labStrikeAge=Math.Min(HammerEnd,from+delta);
        labManny!.SetPosition((float)t,false);
        if (from<.31 && t>=.31 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.85f,.62f);
        if (from<HammerLand && t>=HammerLand)
        {
            GroundImpact(1.4,.59f);
            StartLabImpact(LabImpact.Upper,1);
            StartLabSparks(labSentry!.ActorLocation+GroundForward*55+new FVector(0,0,9),GroundForward);
        }
        // Count crossings, not frames spent in a window. No scheduled callbacks
        // survive a retry. The entire burst still spends one counter's damage.
        while (labCounterBeat<ChainHits.Length && 60*t>=ChainHits[labCounterBeat])
        {
            int n=labCounterBeat++;
            bool last=labCounterBeat==ChainHits.Length;
            int sign=n%2==0 ? -1 : 1;
            var point=labManny.GetSocketLocation("head")+new FVector(0,0,7);
            DamageLabSentry(last ? LabCounterDamage-3*n : 3,true);
            if (n%3==0 || last) StartLabSparks(point,GroundForward);
            if (last)
            {
                StartLabImpact(LabImpact.Upper,sign);
                GroundImpact(1.45,.68f);
                LabPulse=.18f;
            }
            else
            {
                if (labJabCrack?.Value is { } snap)
                    UGameplayStatics.SpawnSound2D(snap,.55f+.07f*(n%3),.92f+.044f*((n*3)%7));
                if (labJabCue?.Value is { } punch)
                    UGameplayStatics.SpawnSound2D(punch,.52f,1.02f+sign*.075f);
                bodyMotion?.Impulse(.16);
            }
        }
        if (t>=HammerEnd) EndHammerCounter(false);
    }

    // Render the pivot and drop on the same clock as the guard. Neither
    // collision capsule is teleported. Keep roll out of the player's aim.
    private void HammerView(ref FVector offset)
    {
        double t=HammerTime;
        var origin=labSentry!.ActorLocation;
        var front=GroundForward;
        var right=MathLibrary.GetForwardVector(labSentry.ActorRotation);
        var up=new FVector(0,0,1);
        double load=RampLab(t,0,.38);
        double dive=RampLab(t,.37,.91);
        double kneel=RampLab(t,.76,1.15);
        double rise=RampLab(t,2.25,HammerEnd);
        double impact=RampLab(t,.81,.86)-RampLab(t,.86,.99);
        var eye=labHammerEye;
        var pivot=origin-front*109-right*16+up*133;
        var follow=origin-front*28-right*22+up*108;
        var mat=origin+front*45-right*10+up*94;
        eye+=(pivot-eye)*load;
        eye+=(follow-eye)*dive;
        eye+=(mat-eye)*kneel;
        eye-=up*(6*impact+4*HammerPulse);
        var anchor=bodyEye!.AttachParent;
        var baseEye=MathLibrary.TransformLocation(anchor.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset=(eye-baseEye)*(1-rise)+offset*rise;
        // Follow the loaded shoulder, then the landing. A full turn here used to
        // make the camera race ahead of the throw and reverse on the way down.
        var focus=origin-front*40+up*118;
        focus+=(origin+right*7+up*119-focus)*RampLab(t,.26,.56);
        focus+=(origin+front*68+up*33-focus)*RampLab(t,.62,.92);
        focus+=(origin+front*99+up*32-focus)*kneel;
        var aim=MathLibrary.FindLookAtRotation(eye,focus);
        aim.Roll=-5*load*(1-dive)+2*impact;
        controller!.ControlRotation=new FRotator(FQuat.Slerp(labHammerView.ToQuaternion,aim.ToQuaternion,
            RampLab(t,0,.22)*(1-rise)));
        bodyEye.FieldOfView+=(float)(-11*(1-load)+4*(load-kneel)-3*HammerPulse);
    }

    private double HammerPulse
    {
        get
        {
            if (labCounterBeat<=0) return 0;
            double elapsed=HammerTime-ChainHits[labCounterBeat-1]/60.0;
            bool last=labCounterBeat==ChainHits.Length;
            return (last ? 1 : .12)*(1-RampLab(elapsed,0,last ? .17 : .075));
        }
    }

    private double HammerReach(int side)
    {
        double f=HammerTime*60;
        double reach=0;
        for (int i=side<0 ? 0 : 1;i<ChainHits.Length;i+=2)
        {
            int at=ChainHits[i];
            // The right hand is already going out while the left is coming back.
            bool last=i==ChainHits.Length-1;
            reach+=RampLab(f,at-(last ? 7 : 5),at)-RampLab(f,at+(last ? 3 : .4),at+(last ? 13 : 6));
        }
        return reach;
    }

    private double HammerGrab(int side) => RampLab(HammerTime,0,.13)-
        (side<0 ? RampLab(HammerTime,.53,.68) : RampLab(HammerTime,.51,.66));
    private double HammerCross => labHammerCombo ? 1-RampLab(HammerTime,0,.14)
        : HammerWindow ? 1 : RampLab(labHighGuard,0,.7);
    private LabHand PoseHammerArm(int side)
    {
        double t=HammerTime;
        double cross=HammerCross, grip=HammerGrab(side);
        double dip=labHammerCombo ? 1-RampLab(t,0,.10) : LabParryLoad;
        var ready=new FVector(20,14,-11);
        var wrist=ready;
        if (cross>0)
        {
            var meet=LabRipostePoint(HammerCentre,28);
            var x=new FVector(24+side*2,Math.Clamp(side*meet.Y-7,-14,4),
                Math.Clamp(meet.Z+4-3*dip,-7,13));
            wrist+=(x-wrist)*cross;
        }
        var cast=new FVector(26,9,-5);
        wrist+=(cast-wrist)*grip;
        double hit=HammerReach(side);
        double chamber=RampLab(t,.70,1.06)-RampLab(t,2.32,HammerEnd);
        wrist+=new FVector(2,-2,4)*chamber;
        wrist+=(new FVector(33,3,-1)-wrist)*hit;
        double release=side<0 ? .53 : .51;
        double open=(RampLab(t,0,.06)-RampLab(t,.07,.14))
            +.52*(RampLab(t,release,release+.08)-RampLab(t,release+.08,release+.20));
        return new LabHand(wrist,.09,open,-1.38+.94*cross-.15*hit,
            1-Math.Max(open,grip*.32),0,0,Math.Max(open,grip*.32));
    }

    private void SeatHammerArms()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var up=new FVector(0,0,1);
        var right=view.RotateVector(new FVector(0,1,0));
        var ahead=view.RotateVector(new FVector(1,0,0));
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Arm(int side,FName top,FName elbow,FName wrist,FName digit)
        {
            void Place(FName joint,FVector point,double depth,double weight)
            {
                var local=LabRipostePoint(point,depth);
                local.Y=Math.Clamp(local.Y,-depth*.72,depth*.72);
                local.Z=Math.Clamp(local.Z,-depth*.62,depth*.62);
                var move=eye+view.RotateVector(local)-Joint(joint);
                arms.SetBoneLocationByName(top,Joint(top)+move*weight,space);
            }
            void Align(FVector axis,double weight)
            {
                var old=FVector.Normalize(Joint(wrist)-Joint(elbow));
                var next=FVector.Normalize(axis);
                var q=new FQuat(FVector.Cross(old,next),1+FVector.Dot(old,next));
                if (q.Length()<.0001) return;
                var r=new FQuat(arms.GetBoneRotationByName(elbow,space));
                arms.SetBoneRotationByName(elbow,new FRotator(FQuat.Slerp(r,FQuat.Normalize(q)*r,weight)),space);
            }
            if (HammerCross>0)
            {
                // Keep the two wrists at different depths so the bones cross cleanly.
                double load=labHammerCombo ? 1-RampLab(HammerTime,0,.10) : LabParryLoad;
                var goal=HammerCentre-right*(side*9)+up*(4-3*load+.45*Math.Sin(labImpactAge*80));
                Align(ahead*.36-right*side+up*.86,HammerCross);
                Place(wrist,goal,26+side*2.4,HammerCross);
            }
            double grab=HammerGrab(side);
            if (grab>0)
            {
                var forearm=labManny!.GetSocketLocation("lowerarm_r");
                var hold=labManny.GetSocketLocation(side<0 ? "hand_r" : "upperarm_r");
                var seat=LabRipostePoint(hold+(forearm-hold)*(side<0 ? .18 : .22),side<0 ? 36 : 40);
                // Pull the wrist down to the left, reach across under the shoulder.
                seat.Y=side<0 ? Math.Clamp(seat.Y,-20,-6) : Math.Clamp(seat.Y+3,-7,12);
                seat.Z=Math.Clamp(seat.Z-(side<0 ? 0 : 2),-10,9);
                var move=eye+view.RotateVector(seat)-Joint(digit);
                arms.SetBoneLocationByName(top,Joint(top)+move*grab,space);
            }
            // Keep both knuckles in the first-person frustum, including the
            // returning fist and the wind-up of the final blow. Use separate
            // lanes so the two forearms never stack on the centre line.
            double weight=RampLab(HammerTime,side<0 ? .53 : .51,.76)-RampLab(HammerTime,2.32,HammerEnd);
            if (weight<=0) return;
            double hit=HammerReach(side);
            double draw=side<0 ? RampLab(HammerTime,2.01,2.12)-RampLab(HammerTime,2.12,2.23) : 0;
            double depth=32+10*hit-3*draw;
            double width=depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360);
            var seatBack=new FVector(depth,side*width*(.35+.055*draw),-width*(.142+.035*draw));
            var face=labManny!.GetSocketLocation("head")+up*6+right*(side*3.5);
            var contact=LabRipostePoint(face,depth);
            var local=seatBack+(contact-seatBack)*hit;
            local.Z-=width*.14*hit*(1-hit);
            Align(ahead-right*(side*.34)+view.RotateVector(new FVector(0,0,.34)),hit);
            var shift=eye+view.RotateVector(local)-Joint(digit);
            arms.SetBoneLocationByName(top,Joint(top)+shift*weight,space);
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
