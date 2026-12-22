using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Chain 6 keeps the heavy hit rules and uses the original right straight.
    private bool HammerAttack => opponent.Chain==HammerChain;
    private const double GroundRecovery=.90;
    // In guard space +Y is behind the player's shoulder, -Y is straight ahead.
    private FVector GroundForward => -MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private FVector CastPoint(double x,double y,double z) =>
        labSentry!.ActorLocation+labSentry.ActorRotation.ToQuaternion.RotateVector(new FVector(x,y,z));

    private bool HasLabFallSpace()
    {
        var ignore=new List<AActor>{player!,labSentry!};
        bool Blocked(FVector a,FVector b,float radius) => SystemLibrary.SphereTraceByChannel(
            a,b,radius,ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true);
        // Leave space for the step past the shoulder, boot arc, landing and camera.
        if (Blocked(CastPoint(34,43,113),CastPoint(46,127,103),45) ||
            Blocked(CastPoint(21,150,72),CastPoint(16,112,192),34) ||
            Blocked(CastPoint(16,112,192),CastPoint(8,-42,188),38) ||
            Blocked(CastPoint(8,-42,188),CastPoint(0,-161,49),35) ||
            Blocked(CastPoint(0,13,49),CastPoint(0,-160,49),43) ||
            Blocked(bodyEye!.GetSocketLocation(default),CastPoint(-19,94,129),15) ||
            Blocked(CastPoint(-19,94,129),CastPoint(-10,67,103),15) ||
            Blocked(CastPoint(-10,67,103),CastPoint(0,44,91),16)) return false;
        foreach (int y in new[]{-10,-77,-159})
        {
            if (!SystemLibrary.LineTraceByChannel(CastPoint(0,y,38),CastPoint(0,y,-12),
                ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out var deck,true)
                || deck.ImpactNormal.Z<.85 || Math.Abs(deck.ImpactPoint.Z-labSentry!.ActorLocation.Z)>9)
                return false;
        }
        return true;
    }

    private void GroundImpact(double strength,float pitch)
    {
        bodyMotion?.Impulse(strength);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.66f,pitch);
    }
    private bool labHammerCombo;
    private bool HammerHands => labHammerCombo;
    internal bool LabFinishing => ExecutingSentry || labHammerCombo || clashFinish;
    private FRotator labHammerView;
    private FVector labHammerEye;
    private const double HammerLand=1.05, HammerFirst=1.40, HammerEnd=2.70;
    // Offsets at 60 fps relative to first contact. Shared with the standing finish.
    private static readonly int[] ChainHits={0,5,11,16,22,27,32,38,43,49,62};
    private bool ChainFists => StandingChain || labHammerCombo && HammerTime>=.86;
    private double ChainFrame => 60*(labHammerCombo ? HammerTime-HammerFirst : labTakeTime-FinishFirst);
    private double ChainSeat => labHammerCombo
        ? RampLab(HammerTime,.86,1.06)-RampLab(HammerTime,2.52,HammerEnd)
        : RampLab(labTakeTime,0,.22)-RampLab(labTakeTime,1.52,ExecuteSeconds);
    private double HammerTime => labStrikeAge;
    private FVector HammerCentre => (labManny!.GetSocketLocation("middle_01_l")
        +labManny.GetSocketLocation("middle_01_r"))*.5;

    // The first second of the clash clip is the full right-hand drive.
    // Frame 36 meets the player. Frame 60 duplicates the same pose for the
    // follow-up, so a miss must finish its recovery before that boundary.
    private void PoseChargedStraight(double time)
    {
        double release=PunchContact-DriveLead;
        double frame;
        if (time<release)
            frame=26*RampLab(time,0,release);
        else
        {
            if (opponent.DriveContactFrame==0)
            {
                var gap=GuardOffset(opponent).Length();
                // The knuckle advances about 10 cm per frame from 34 to 36.
                // Leave about 26 cm to the lens when the guard cannot step back.
                opponent.DriveContactFrame=Math.Clamp(36+(gap-96)/10,34,36);
            }
            double hit=opponent.DriveContactFrame;
            if (time<PunchContact)
                frame=26+(hit-26)*RampLab(time,release,PunchContact);
            else if (Focused && perfectSlip && (counterLeft>0 || labDodgeReturning))
                frame=hit;
            else
                frame=hit+(hit<36 ? -hit : 58-hit)*RampLab(time-PunchContact,.045,CurrentBeat.Recover);
        }
        labManny!.SetPosition((float)(frame/60),false);
    }

    private bool StartHammerCounter()
    {
        var pawn=player!;
        if (pawn.CharacterMovement.IsFalling() || !HasLabFallSpace()) return false;
        var cast=StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabForwardCast.AS_LabForwardCast");
        if (cast is null) return false;
        labHammerCombo=true;
        labHammerView=controller!.ControlRotation;
        labHammerEye=bodyEye!.GetSocketLocation(default);
        controller.IgnoreMoveInput=true;
        controller.IgnoreLookInput=true;
        pawn.CharacterMovement.StopMovementImmediately();
        pawn.StopJumping();
        opponent.PunchSide=0;
        opponent.StepTaken=opponent.StepDistance=0;
        opponent.Flinch=0;
        labManny!.PlayAnimation(cast,false);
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
        opponent.PunchTime=-.42;
        if (!Alive(labSentry) || labSentryDown || labManny is null || !SystemLibrary.IsValid(labManny)) return;
        if (interrupted)
        {
            IdleLabSentry();
            Tactic(Duel.Recover,.35);
        }
        else
        {
            opponent.HammerRising=true;
            opponent.Flinch=opponent.FlinchDuration=GroundRecovery;
            Tactic(Duel.Recover,GroundRecovery+.20);
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/OFFAIR/MotionLab/AS_LabUppercutRoll.AS_LabUppercutRoll"),false);
            labManny.Stop();
            labManny.SetPosition(4.1f,false);
        }
    }

    private void RiseFromHammer(double delta)
    {
        opponent.Flinch=Math.Max(0,opponent.Flinch-delta);
        labManny!.SetPosition((float)(5-opponent.Flinch),false);
        if (opponent.Flinch>0) return;
        opponent.HammerRising=false;
        IdleLabSentry();
        opponent.PunchTime=-.24;
    }

    private void AdvanceHammerCounter(double delta)
    {
        double from=labStrikeAge;
        double t=labStrikeAge=Math.Min(HammerEnd,from+delta);
        if (!labSentryDown) labManny!.SetPosition((float)t,false);
        if (from<.56 && t>=.56)
        {
            bodyMotion?.Impulse(.45);
            if (labJabCue?.Value is { } grip) UGameplayStatics.SpawnSound2D(grip,.47f,.73f);
        }
        if (from<.76 && t>=.76 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.85f,.62f);
        if (from<HammerLand && t>=HammerLand)
        {
            GroundImpact(1.4,.59f);
            StartLabImpact(LabImpact.Upper,1);
            StartLabSparks(CastPoint(0,-36,10),GroundForward);
        }
        if (!labSentryDown) AdvanceChain(from-HammerFirst,t-HammerFirst,false);
        if (t>=HammerEnd) EndHammerCounter(false);
    }

    // The player steps under the arm without chasing the guard around with the lens.
    // The pelvis passes behind the eye, over the right shoulder and into the central lane.
    private void HammerView(ref FVector offset)
    {
        double t=HammerTime;
        double enter=RampLab(t,0,.31), load=RampLab(t,.26,.59);
        double lift=RampLab(t,.59,.85), cast=RampLab(t,.85,1.10);
        double settle=RampLab(t,1.06,1.34), rise=RampLab(t,2.45,HammerEnd);
        double impact=RampLab(t,1.01,1.06)-RampLab(t,1.06,1.19);
        static FVector Mix(FVector a,FVector b,double f) => a+(b-a)*f;
        var eye=Mix(labHammerEye,CastPoint(-19,94,129),enter);
        eye=Mix(eye,CastPoint(-10,67,103),load);
        eye=Mix(eye,CastPoint(-16,96,117),lift);
        eye=Mix(eye,CastPoint(-4,76,109),cast);
        eye=Mix(eye,CastPoint(0,44,91),settle);
        eye.Z-=7*impact+4*ChainPulse;
        var anchor=bodyEye!.AttachParent;
        var baseEye=MathLibrary.TransformLocation(anchor.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset=Mix(eye-baseEye,offset,rise);

        var right=MathLibrary.GetForwardVector(labSentry!.ActorRotation);
        var up=new FVector(0,0,1);
        double glance=.48*enter-.16*load-.10*lift-.22*cast;
        double pitch=-.13*enter+.25*load+.15*lift-.98*cast;
        var focus=Mix(eye+(GroundForward+right*glance+up*pitch)*100,CastPoint(2,-11,27),settle);
        var aim=MathLibrary.FindLookAtRotation(eye,focus);
        aim.Roll=4*enter-10*load+8*lift-2*cast+3*impact;
        controller!.ControlRotation=new FRotator(FQuat.Slerp(labHammerView.ToQuaternion,aim.ToQuaternion,
            RampLab(t,0,.24)*(1-rise)));
        bodyEye.FieldOfView+=(float)(-4*(enter-load)+18*(load-cast)+5*(cast-settle)-3*ChainPulse);
    }

    // Both finishers commit the takedown only on the last authored contact.
    private void AdvanceChain(double before,double now,bool standing)
    {
        for (int n=0;n<ChainHits.Length;n++)
        {
            double at=ChainHits[n]/60.0;
            if (before>=at || now<at) continue;
            bool last=n==ChainHits.Length-1;
            int sign=n%2==0 ? -1 : 1;
            var axis=standing ? finishAxis : GroundForward;
            var point=standing ? finishHead : LabGuardHead+new FVector(0,0,2);
            if (n%3==0 || last) StartLabSparks(point,axis);
            if (last)
            {
                GroundImpact(1.45,.68f);
                LabPulse=.18f;
                if (!standing) StartLabImpact(LabImpact.Upper,sign);
                if (labUpperCue?.Value is { } hit) UGameplayStatics.SpawnSound2D(hit,.92f,.86f);
                contactStop=.117;
                PlayShell(LabShell.Heavy,1,.81f);
                DropLabSentry(axis,hold:true);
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
        (side<0 ? RampLab(HammerTime,.73,.86) : RampLab(HammerTime,.71,.84));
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
        if (t>=.86) return PoseChainFist(side);
        double release=side<0 ? .73 : .71;
        double open=(RampLab(t,0,.06)-RampLab(t,.07,.14))
            +.52*(RampLab(t,release,release+.08)-RampLab(t,release+.08,release+.20));
        // Bring the palm over the arm, close the fingers around it, then let go on the cast.
        double cup=(side<0 ? .76 : .56)*grip;
        double spread=Math.Max(open,(side<0 ? .44 : .63)*grip);
        return new LabHand(wrist,.09-.09*grip,open,
            -1.38*(1-grip)+cup+.36*cross,1-spread,0,0,spread);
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
                var forearm=labManny!.GetSocketLocation("lowerarm_l");
                var hold=labManny.GetSocketLocation(side<0 ? "hand_l" : "upperarm_l");
                var seat=LabRipostePoint(hold+(forearm-hold)*(side<0 ? .12 : .58),side<0 ? 39 : 34);
                // Draw the wrist across the chest while the other hand lifts under the arm.
                double tuck=RampLab(HammerTime,.37,.65);
                seat.Y=Math.Clamp(seat.Y,side<0 ? -22 : 6,side<0 ? 14-17*tuck : 22);
                seat.Z=Math.Clamp(seat.Z+(side<0 ? 2 : -.8),-12,10);
                Align(ahead-right*(side*.32)+up*.27,grab*.8);
                var move=eye+view.RotateVector(seat)-Joint(digit);
                arms.SetBoneLocationByName(top,Joint(top)+move*grab,space);
            }
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
