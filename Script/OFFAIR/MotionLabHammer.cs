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
    // Keep the floor frame independent of the released guard's physics.
    private FTransform throwOrigin;
    private FTransform MatFrame => labHammerCombo ? throwOrigin : labSentry!.ActorTransform;
    private FVector GroundForward => MatFrame.Rotation.RotateVector(new FVector(0,-1,0));
    private FVector MatRight => MatFrame.Rotation.RotateVector(new FVector(1,0,0));
    private FVector CastPoint(double x,double y,double z) =>
        MatFrame.Location+MatFrame.Rotation.RotateVector(new FVector(x,y,z));

    private FVector ThrowEntry => CastPoint(-17,106,130);
    private FVector ThrowLoad => CastPoint(-22,75,97);
    private FVector ThrowLift => CastPoint(-11,99,131);
    private FVector ThrowCast => CastPoint(-4,76,109);
    private FVector ThrowSeat => CastPoint(0,44,91);

    private bool HasLabFallSpace()
    {
        var ignore=new List<AActor>{player!,labSentry!};
        bool Blocked(FVector a,FVector b,float radius) => SystemLibrary.SphereTraceByChannel(
            a,b,radius,ETraceTypeQuery.TraceTypeQuery1,false,ignore,EDrawDebugTrace.None,out _,true);
        // Leave space for the step past the shoulder, boot arc, landing and camera.
        if (Blocked(CastPoint(34,43,113),CastPoint(46,127,103),45) ||
            Blocked(CastPoint(21,162,72),CastPoint(16,98,207),40) ||
            Blocked(CastPoint(16,98,207),CastPoint(8,-42,188),40) ||
            Blocked(CastPoint(8,-42,188),CastPoint(0,-161,49),35) ||
            Blocked(CastPoint(0,13,49),CastPoint(0,-160,49),43) ||
            Blocked(bodyEye!.GetSocketLocation(default),ThrowEntry,15) ||
            Blocked(ThrowEntry,ThrowLoad,15) ||
            Blocked(ThrowLoad,ThrowLift,15) ||
            Blocked(ThrowLift,ThrowCast,18) ||
            Blocked(ThrowCast,ThrowSeat,18) ||
            Blocked(ThrowSeat,CastPoint(-18,64,149),18) ||
            Blocked(CastPoint(53,58,25),CastPoint(8,0,17),12) ||
            Blocked(CastPoint(8,0,17),CastPoint(-38,-24,23),12)) return false;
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
    private const double HammerLand=1.05, HammerFirst=1.40, HammerKick=3.00, HammerEnd=3.57;
    // The baked guard settles at 2.70 s. Hold that pose until the boot connects.
    private FVector kickHead;
    private double MatRise => RampLab(HammerTime,2.46,2.87);
    private double MatSwing => RampLab(HammerTime,2.83,3.09);
    private double MatLeg => labHammerCombo
        ? RampLab(HammerTime,2.65,2.83)-RampLab(HammerTime,3.19,3.39) : 0;
    // Offsets at 60 fps relative to first contact. Shared with the standing finish.
    private static readonly int[] ChainHits={0,5,11,16,22,27,32,38,43,49,62};
    private const double HammerRelease=1.08;
    private bool ChainFists => StandingChain || labHammerCombo && HammerTime>=HammerRelease;
    private double ChainFrame => 60*(labHammerCombo ? HammerTime-HammerFirst : labTakeTime-FinishFirst);
    private double ChainSeat => labHammerCombo
        ? RampLab(HammerTime,HammerRelease,1.29)-RampLab(HammerTime,2.49,2.69)
        : RampLab(labTakeTime,0,.22)-RampLab(labTakeTime,1.52,ExecuteSeconds);
    private double HammerTime => labStrikeAge;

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
            else if (Focused && perfectSlip)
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
            "/Game/OFFAIR/MotionLab/AS_LabShoulderPivot.AS_LabShoulderPivot");
        if (cast is null) return false;
        throwOrigin=labSentry!.ActorTransform;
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
        kickHead=default;
        throwOrigin=default;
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
        if (!labSentryDown) labManny!.SetPosition((float)Math.Min(t,2.70),false);
        if (from<.17 && t>=.17) PlayShell(LabShell.Block,.49f,1.08f);
        if (from<.55 && t>=.55)
        {
            // Catch the weight first, then drive off the planted leg.
            bodyMotion?.Impulse(.49);
            PlayShell(LabShell.Body,.65f,.74f);
        }
        if (from<.72 && t>=.72 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.89f,.68f);
        if (from<HammerLand && t>=HammerLand)
        {
            contactStop=.048;
            GroundImpact(1.48,.59f);
            PlayShell(LabShell.Heavy,.94f,.71f);
            StartLabImpact(LabImpact.Upper,1);
            StartLabSparks(CastPoint(0,-36,10),GroundForward);
        }
        if (!labSentryDown) AdvanceChain(from-HammerFirst,t-HammerFirst,false);
        if (from<2.76 && t>=2.76) PlayShell(LabShell.Body,.35f,.82f);
        if (from<2.86 && t>=2.86 && labJabAir?.Value is { } sweep)
            UGameplayStatics.SpawnSound2D(sweep,.88f,.66f);
        if (!labSentryDown && from<HammerKick && t>=HammerKick)
        {
            labStrikeAge=HammerKick; // Present the actual contact even on a long tick.
            kickHead=labManny!.GetSocketLocation("head");
            var axis=FVector.Normalize(GroundForward*.88-MatRight);
            StartLabSparks(kickHead-axis*8,axis);
            contactStop=.094;
            GroundImpact(1.62,.61f);
            LabPulse=.18f;
            PlayShell(LabShell.Heavy,1,.74f);
            if (labUpperCue?.Value is { } boot) UGameplayStatics.SpawnSound2D(boot,.94f,.75f);
            StartLabImpact(LabImpact.Upper,1);
            DropLabSentry(axis,hold:true);
        }
        if (t>=HammerEnd) EndHammerCounter(false);
    }

    // The player steps under the arm without chasing the guard around with the lens.
    // The pelvis passes behind the eye, over the right shoulder and into the central lane.
    private void HammerView(ref FVector offset)
    {
        double t=HammerTime;
        double enter=RampLab(t,0,.30), load=RampLab(t,.28,.56);
        double lift=RampLab(t,.58,.84), cast=RampLab(t,.83,1.065);
        double settle=RampLab(t,1.06,1.34), rise=RampLab(t,3.25,HammerEnd);
        double impact=RampLab(t,1.00,HammerLand)-RampLab(t,HammerLand,1.18);
        static FVector Mix(FVector a,FVector b,double f) => a+(b-a)*f;
        // Move under the near shoulder, not around the opponent. Leave a
        // clear corridor between the eye and the captured elbow at the pivot.
        var eye=Mix(labHammerEye,ThrowEntry,enter);
        eye=Mix(eye,ThrowLoad,load);
        eye=Mix(eye,ThrowLift,lift);
        eye=Mix(eye,ThrowCast,cast);
        eye=Mix(eye,ThrowSeat,settle);
        // Push off the mat, transfer weight to the left foot, then turn
        // through the kick. The eye follows the lane, never the ragdoll.
        double sweep=MatSwing, stand=MatRise;
        eye+=CastPoint(-18*stand+8*sweep,20*stand-7*sweep,58*stand-4*sweep)-throwOrigin.Location;
        eye.Z-=8*impact+4*ChainPulse;
        var anchor=bodyEye!.AttachParent;
        var baseEye=MathLibrary.TransformLocation(anchor.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset=Mix(eye-baseEye,offset,rise);

        var right=MatRight;
        var up=new FVector(0,0,1);
        double gather=RampLab(t,.18,.45);
        double glance=.33*enter+.20*gather-.39*lift-.14*cast;
        double pitch=-.22*(1-enter)+.23*load-.35*lift-.64*cast;
        double track=RampLab(t,HammerKick,3.36);
        var focus=Mix(eye+(GroundForward+right*glance+up*pitch)*100,
            CastPoint(2-4*sweep-67*track,-11-9*stand-62*track,27-8*stand+13*track),settle);
        var aim=MathLibrary.FindLookAtRotation(eye,focus);
        aim.Roll=3*enter-10*load+11*lift-4*cast+3*impact+3*stand-5*sweep;
        controller!.ControlRotation=new FRotator(FQuat.Slerp(labHammerView.ToQuaternion,aim.ToQuaternion,
            RampLab(t,0,.18)*(1-rise)));
        bodyEye.FieldOfView+=(float)(-3*(enter-load)+9*(load-cast)+3*(cast-settle)-3*ChainPulse+4*stand-2*sweep);
    }

    // The standing chain ends on punch eleven. The mat chain sets up a separate kick.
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
                if (!standing)
                {
                    contactStop=.052;
                    PlayShell(LabShell.Heavy,.78f,.92f);
                    continue;
                }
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

    // The left foot stays on its mark while the right knee leads the boot.
    // Solve in the frozen throw frame, then project just once into the arm lens.
    private FVector MatPlant => CastPoint(-23,53,10);
    private void SeatMatKick()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        double t=HammerTime, weight=MatLeg;
        double wind=RampLab(t,2.69,2.85);
        double kneeLead=RampLab(t,2.78,2.99);
        double strike=Math.Clamp((t-2.84)/(HammerKick-2.84),0,1);
        double cut=strike*strike;
        double follow=1-Math.Pow(1-Math.Clamp((t-HammerKick)/.15,0,1),2);
        double back=RampLab(t,3.15,3.36);
        var up=new FVector(0,0,1);
        var side=MatRight;
        var ahead=GroundForward;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var head=labSentryDown ? kickHead : labManny!.GetSocketLocation("head");
        // Draw back behind the planted foot. Curve in close to the deck and
        // carry through, without following the head once physics takes over.
        var ball=head+side*(34+15*wind-41*cut-45*follow+56*back+7*cut*(1-cut))
            +ahead*(-49-13*wind+57*cut+25*follow-56*back)
            +up*(-3+wind+cut+9*follow*follow-12*back);
        double depth=FVector.Dot(ball-eye,MathLibrary.GetForwardVector(controller.ControlRotation));
        // Keep the bent knee below the sight line during the backswing.
        double tuck=1-kneeLead;
        var local=LabRipostePoint(ball,Math.Clamp(depth*(.96+.24*tuck),87,178));
        local+=new FVector(0,65,-55)*(1-weight);
        FVector Joint(FName name) => arms.GetBoneLocationByName(name,space);
        void Aim(FName a,FName b,FVector direction)
        {
            var old=FVector.Normalize(Joint(b)-Joint(a));
            var next=FVector.Normalize(direction);
            var q=new FQuat(FVector.Cross(old,next),1+FVector.Dot(old,next));
            if (q.Length()<.0001) return;
            var r=new FQuat(arms.GetBoneRotationByName(a,space));
            arms.SetBoneRotationByName(a,new FRotator(FQuat.Normalize(q)*r),space);
        }
        var toe=FVector.Normalize(ahead+side*(.42-.68*cut-.46*follow+.69*back)-up*(.38+.20*wind+.03*cut));
        var ankle=ball-toe*(Joint("ball_r")-Joint("foot_r")).Length();
        var hip=MatPlant+side*(40-4*kneeLead-10*follow)+ahead*(6*kneeLead-5)+up*(76-5*MatSwing);
        double thigh=(Joint("calf_r")-Joint("thigh_r")).Length();
        double shin=(Joint("foot_r")-Joint("calf_r")).Length();
        var line=FVector.Normalize(ankle-hip);
        double reach=Math.Clamp((ankle-hip).Length(),Math.Abs(thigh-shin)+.5,thigh+shin-.5);
        double along=(thigh*thigh-shin*shin+reach*reach)/(2*reach);
        // Open the hip to the outside of the strike. An inward pole puts
        // the knee directly between the player's eye and the contact.
        var pole=ahead*(.17-.47*tuck+.47*back)+side*(1-.41*follow);
        var bend=FVector.Normalize(pole-line*FVector.Dot(pole,line));
        var upper=line*along+bend*Math.Sqrt(Math.Max(0,thigh*thigh-along*along));
        Aim("thigh_r","calf_r",upper);
        Aim("calf_r","foot_r",line*reach-upper);
        Aim("foot_r","ball_r",toe);
        var shift=eye+view.RotateVector(local)-Joint("ball_r");
        arms.SetBoneLocationByName("thigh_r",Joint("thigh_r")+shift,space);
    }

    private void LaunchMatKick(USkeletalMeshComponent mesh,FVector axis)
    {
        var up=new FVector(0,0,1);
        var start=kickHead+up*29;
        double power=1;
        if (SystemLibrary.SphereTraceByChannel(start,start+axis*420,31,
            ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{player!,labSentry!},
            EDrawDebugTrace.None,out var hit,true))
            power=Math.Clamp((hit.Location-start).Length()/420,.10,1);
        // Start the turn at the shoulders. The far leg trails the hips.
        mesh.SetAllPhysicsLinearVelocity(axis*(380*power)+up*(155*Math.Sqrt(power)),false);
        mesh.SetAllPhysicsAngularVelocityInDegrees(up*(-117*power),false);
        mesh.AddImpulse((axis*405+up*191)*power,"spine_05",true);
        mesh.AddImpulse((axis*254+up*88)*power,"head",true);
        mesh.AddImpulse(-axis*(263*power),"calf_l",true);
        mesh.AddImpulse(-axis*(175*power),"calf_r",true);
    }

    private double HammerGrab(int side) => side<0
        ? RampLab(HammerTime,0,.155)-RampLab(HammerTime,.945,HammerRelease)
        : RampLab(HammerTime,.085,.30)-RampLab(HammerTime,.84,1.015);

    private LabHand PoseHammerArm(int side)
    {
        double t=HammerTime;
        if (t>=HammerRelease)
        {
            var pose=PoseChainFist(side);
            double clear=MatRise-RampLab(t,3.25,HammerEnd);
            return pose with { Wrist=pose.Wrist+new FVector(-4,8,side<0 ? -7 : -15)*clear };
        }
        double grip=HammerGrab(side);
        double reach=side<0 ? RampLab(t,0,.10) : RampLab(t,.07,.19);
        double close=side<0 ? RampLab(t,.10,.19) : RampLab(t,.20,.31);
        double open=(reach-(side<0 ? .79 : .54)*close)*(1-RampLab(t,.93,HammerRelease));
        double curl=(1-open)*(1-(side<0 ? .46 : .86)*grip);
        var wrist=new FVector(20+9*grip,14-5*grip,-11+7*grip);
        return new LabHand(wrist,.09,open,-1.38+1.7*grip,curl,0,0,1-curl);
    }

    private void SeatHammerArms()
    {
        if (ChainFists)
        {
            SeatChainFists();
            if (MatLeg>0) SeatMatKick();
            return;
        }
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var up=new FVector(0,0,1);
        var right=view.RotateVector(new FVector(0,1,0));
        var wristPoint=labManny!.GetSocketLocation("hand_l");
        var elbowPoint=labManny.GetSocketLocation("lowerarm_l");
        var draw=RampLab(HammerTime,.29,.57);
        var cast=RampLab(HammerTime,.61,.94);
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Arm(int side,FName top,FName elbow,FName wrist,FName digit)
        {
            double grab=HammerGrab(side);
            if (grab<=0) return;
            bool left=side<0;
            // Pull across the chest with the left hand. The other forearm
            // wedges under the same arm and carries the elbow past the eye.
            var target=left ? wristPoint+(elbowPoint-wristPoint)*.13+up*2.6-right*2
                : elbowPoint+(wristPoint-elbowPoint)*.21-up*3.8+right*2.8;
            double depth=(left ? 53 : 46)-4*draw+8*cast;
            var seat=LabRipostePoint(target,depth);
            double width=depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360);
            seat.Y=Math.Clamp(seat.Y,-width*.82,width*.82);
            seat.Z=Math.Clamp(seat.Z,-width*.43,width*.43);
            // As the hands rise, drop the elbows out of frame instead of
            // letting a forearm run back through the camera's near plane.
            double high=Math.Max(0,seat.Z/depth);
            var axis=new FVector(1,left ? .55-.20*draw : -.42,.57+high-.25*cast);
            var old=FVector.Normalize(Joint(wrist)-Joint(elbow));
            var next=FVector.Normalize(view.RotateVector(axis));
            var q=new FQuat(FVector.Cross(old,next),1+FVector.Dot(old,next));
            if (q.Length()>.0001)
            {
                var r=new FQuat(arms.GetBoneRotationByName(elbow,space));
                arms.SetBoneRotationByName(elbow,new FRotator(FQuat.Slerp(r,FQuat.Normalize(q)*r,grab)),space);
            }
            var edge=Joint(left ? "index_01_l" : "index_01_r")-Joint(left ? "pinky_01_l" : "pinky_01_r");
            var palm=MathLibrary.MakeRotFromXZ(Joint(digit)-Joint(wrist),edge).ToQuaternion;
            // Opposing palms: knuckles above the wrist, support palm up
            // under the elbow. Keep the fingertips away from the camera.
            var fingers=left ? new FVector(1,.44-.25*draw,.18-.14*cast)
                : new FVector(1,-.48,.08+.12*cast);
            var across=left ? new FVector(0,1,.08) : new FVector(0,1,.11);
            var goal=view*MathLibrary.MakeRotFromXZ(fingers,across).ToQuaternion;
            var hand=new FQuat(arms.GetBoneRotationByName(wrist,space));
            var turn=FQuat.Slerp(FQuat.Identity,goal*FQuat.Inverse(palm),grab);
            arms.SetBoneRotationByName(wrist,new FRotator(turn*hand),space);
            arms.SetBoneScaleByName(wrist,arms.GetBoneScaleByName(wrist,space)*(1-.16*grab),space);
            var move=eye+view.RotateVector(seat)-Joint(digit);
            arms.SetBoneLocationByName(top,Joint(top)+move*grab,space);
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
