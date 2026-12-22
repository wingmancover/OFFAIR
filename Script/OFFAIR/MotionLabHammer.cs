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
    private bool HammerAttack => labChain==HammerChain;
    private const double GroundRecovery=.90;
    private FVector GroundForward => -MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private bool HasLabFallSpace(FVector origin,FVector direction,List<AActor> ignore,double travel=0)
    {
        // Leave space for the shoulders and head to go down on the far side.
        var start = origin+new FVector(0,0,36);
        return !SystemLibrary.SphereTraceByChannel(start,start+direction*(108+travel),30,
            ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true);
    }
    private void GroundImpact(double strength,float pitch)
    {
        bodyMotion?.Impulse(strength);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.66f,pitch);
    }
    private bool labHammerCombo, labHammerRising;
    private bool HammerHands => labHammerCombo;
    private FRotator labHammerView;
    private FVector labHammerEye;
    private const double HammerLand=.85, HammerFirst=1.20, HammerEnd=2.50;
    // Offsets at 60 fps relative to first contact. Shared with the standing finish.
    private static readonly int[] ChainHits={0,5,11,16,22,27,32,38,43,49,62};
    private bool ChainFists => StandingChain || labHammerCombo && HammerTime>=.66;
    private double ChainFrame => 60*(labHammerCombo ? HammerTime-HammerFirst : labTakeTime-FinishFirst);
    private double ChainSeat => labHammerCombo
        ? RampLab(HammerTime,.66,.86)-RampLab(HammerTime,2.32,HammerEnd)
        : RampLab(labTakeTime,0,.22)-RampLab(labTakeTime,1.52,ExecuteSeconds);
    private double HammerTime => labStrikeAge;
    private FVector HammerCentre => (labManny!.GetSocketLocation("middle_01_l")
        +labManny.GetSocketLocation("middle_01_r"))*.5;

    private void PoseHammer(double time)
    {
        // 0..12 clasp, 12..40 lift, 41..54 swing, then branch at contact.
        double f = time<PunchContact ? time*60 :
            54+34*RampLab(time-PunchContact,.045,CurrentBeat.Recover);
        labManny!.SetPosition((float)(f/60),false);
    }

    private bool StartHammerCounter()
    {
        var pawn=player!;
        var origin=labSentry!.ActorLocation;
        var ignore=new List<AActor>{pawn,labSentry};
        // Fall back to a standing counter in a corner.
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
        labStrikeSide=0;
        labPunchTime=-.42;
        if (!Alive(labSentry) || labSentryDown || labManny is null || !SystemLibrary.IsValid(labManny)) return;
        if (interrupted)
        {
            IdleLabSentry();
            Tactic(Duel.Recover,.35);
        }
        else
        {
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
        AdvanceChain(from-HammerFirst,t-HammerFirst,false);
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
        eye-=up*(6*impact+4*ChainPulse);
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
        bodyEye.FieldOfView+=(float)(-11*(1-load)+4*(load-kneel)-3*ChainPulse);
    }

    // Cross each authored beat once even on a long frame. The ordinary counter
    // spends 36 damage in total, while only a deliberate E can finish the target.
    private void AdvanceChain(double before,double now,bool execute)
    {
        for (int n=0;n<ChainHits.Length;n++)
        {
            double at=ChainHits[n]/60.0;
            if (before>=at || now<at) continue;
            bool last=n==ChainHits.Length-1;
            int sign=n%2==0 ? -1 : 1;
            var axis=execute ? finishAxis : GroundForward;
            var point=execute ? finishHead : LabGuardHead+new FVector(0,0,2);
            if (n%3==0 || last) StartLabSparks(point,axis);
            if (!execute) DamageLabSentry(last ? LabCounterDamage-3*n : 3,true);
            if (last)
            {
                GroundImpact(1.45,.68f);
                LabPulse=.18f;
                if (execute)
                {
                    if (labUpperCue?.Value is { } hit) UGameplayStatics.SpawnSound2D(hit,.92f,.86f);
                    DropLabSentry(axis);
                }
                else StartLabImpact(LabImpact.Upper,sign);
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
    }

    private double ChainPulse
    {
        get
        {
            double frame=ChainFrame;
            for (int i=ChainHits.Length-1;i>=0;i--)
            {
                double elapsed=frame-ChainHits[i];
                if (elapsed<0) continue;
                bool last=i==ChainHits.Length-1;
                return (last ? 1 : .12)*(1-RampLab(elapsed,0,last ? 10 : 5));
            }
            return 0;
        }
    }

    private double ChainReach(int side)
    {
        double f=ChainFrame;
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

    private LabHand PoseChainFist(int side)
    {
        double hit=ChainReach(side);
        var ready=new FVector(20,14,-11)+new FVector(2,-2,4)*ChainSeat;
        return new LabHand(ready+(new FVector(33,3,-1)-ready)*hit,.09,0,-1.38-.15*hit,1,0,0);
    }

    private void SeatChainFists()
    {
        double weight=ChainSeat;
        if (weight<=0) return;
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var right=view.RotateVector(new FVector(0,1,0));
        var target=labHammerCombo ? LabGuardHead+new FVector(0,0,1) : finishHead;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Seat(int side,FName top,FName elbow,FName wrist,FName digit)
        {
            double hit=ChainReach(side);
            double draw=side<0 ? RampLab(ChainFrame,49,55)-RampLab(ChainFrame,55,62) : 0;
            double depth=32+10*hit-3*draw;
            double width=depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360);
            // Keep the returning fist visible below the other forearm's path.
            var back=new FVector(depth,side*width*(.35+.055*draw),-width*(.142+.035*draw));
            var contact=LabRipostePoint(target+right*(side*5.4),depth);
            contact.Y=Math.Clamp(contact.Y,-width*.54,width*.54);
            contact.Z=Math.Clamp(contact.Z,-width*.29,width*.29);
            var local=back+(contact-back)*hit;
            local.Z-=width*.14*hit*(1-hit);
            var old=FVector.Normalize(Joint(wrist)-Joint(elbow));
            var next=FVector.Normalize(view.RotateVector(new FVector(1,-side*.36,.34)));
            var q=new FQuat(FVector.Cross(old,next),1+FVector.Dot(old,next));
            if (hit>0 && q.Length()>.0001)
            {
                var r=new FQuat(arms.GetBoneRotationByName(elbow,space));
                arms.SetBoneRotationByName(elbow,new FRotator(FQuat.Slerp(r,FQuat.Normalize(q)*r,hit)),space);
            }
            var shift=eye+view.RotateVector(local)-Joint(digit);
            arms.SetBoneLocationByName(top,Joint(top)+shift*weight,space);
        }
        Seat(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Seat(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }

    private double HammerGrab(int side) => RampLab(HammerTime,0,.13)-
        (side<0 ? RampLab(HammerTime,.53,.68) : RampLab(HammerTime,.51,.66));
    private double HammerCross => RampLab(HammerTime,0,.05)-RampLab(HammerTime,.05,.14);
    private LabHand PoseHammerArm(int side)
    {
        double t=HammerTime;
        double cross=HammerCross, grip=HammerGrab(side);
        double dip=1-RampLab(t,0,.10);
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
        if (t>=.70) return PoseChainFist(side);
        double release=side<0 ? .53 : .51;
        double open=(RampLab(t,0,.06)-RampLab(t,.07,.14))
            +.52*(RampLab(t,release,release+.08)-RampLab(t,release+.08,release+.20));
        return new LabHand(wrist,.09,open,-1.38+.94*cross,
            1-Math.Max(open,grip*.32),0,0,Math.Max(open,grip*.32));
    }

    private void SeatHammerArms()
    {
        if (ChainFists) { SeatChainFists(); return; }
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
                double load=1-RampLab(HammerTime,0,.10);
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
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
