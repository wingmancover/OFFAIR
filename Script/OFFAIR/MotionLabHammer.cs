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
        PlayBoxSound(LabFoley.Body,.66f,pitch);
    }
    private bool labHammerCombo;
    private bool HammerHands => labHammerCombo;
    internal bool LabFinishing => ExecutingSentry || labHammerCombo || clashFinish;
    private FRotator labHammerView;
    private FVector labHammerEye;
    private const double HammerLand=1.05, HammerFirst=1.40, HammerKick=3.00, HammerEnd=3.55;
    // The baked guard settles at 2.70 s. Hold that pose until the boot connects.
    private FVector kickHead;
    // Separate the plant, loaded pause and hip drive from the late shin snap.
    private double MatRise => RampLab(HammerTime,2.46,2.745);
    private double MatCoil => RampLab(HammerTime,2.56,2.745)-RampLab(HammerTime,2.855,3.015);
    private double MatSwing => RampLab(HammerTime,2.855,3.045);
    private double MatDrive => MatSwing-RampLab(HammerTime,3.07,3.32);
    private double MatLeg => labHammerCombo
        ? RampLab(HammerTime,2.65,2.83)-RampLab(HammerTime,3.19,3.39) : 0;
    // Offsets at 60 fps relative to first contact. Shared with the standing finish.
    private static readonly int[] ChainHits={0,5,11,16,22,27,32,38,43,49,62};
    private const double HammerRelease=1.08;
    private bool ChainFists => StandingChain || labHammerCombo && HammerTime>=HammerRelease;
    private double ChainFrame => 60*(labHammerCombo ? HammerTime-HammerFirst : labTakeTime-FinishFirst);
    private double ChainSeat => labHammerCombo
        ? RampLab(HammerTime,HammerRelease,1.29)-RampLab(HammerTime,2.49,2.69)
        : RampLab(labTakeTime,0,.22)-RampLab(ChainFrame,HookFrame+12,HookFrame+24);
    private const int HookFrame=78;
    private double HookCoil => RampLab(ChainFrame,54,67)-RampLab(ChainFrame,69,HookFrame);
    private double HookSwing => RampLab(ChainFrame,69,HookFrame+2)-RampLab(ChainFrame,HookFrame+6,HookFrame+21);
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
        if (labStepCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.65f,.66f);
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
        if (from<.17 && t>=.17) PlayBoxSound(LabFoley.Block,.49f,1.08f);
        if (from<.55 && t>=.55)
        {
            // Catch the weight first, then drive off the planted leg.
            bodyMotion?.Impulse(.49);
            PlayBoxSound(LabFoley.Body,.65f,.74f);
        }
        if (from<.72 && t>=.72 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.89f,.68f);
        if (from<HammerLand && t>=HammerLand)
        {
            contactStop=.048;
            GroundImpact(1.48,.59f);
            StartLabImpact(LabImpact.Upper,1,LabFoley.Body);
            StartLabSparks(CastPoint(0,-36,10),GroundForward);
        }
        if (!labSentryDown) AdvanceChain(from-HammerFirst,t-HammerFirst,false);
        if (from<2.705 && t>=2.705 && labStepCue?.Value is { } plant)
            UGameplayStatics.SpawnSound2D(plant,.62f,.78f);
        if (from<2.875 && t>=2.875 && labJabAir?.Value is { } sweep)
            UGameplayStatics.SpawnSound2D(sweep,.93f,.83f);
        if (!labSentryDown && from<HammerKick && t>=HammerKick)
        {
            labStrikeAge=HammerKick; // Present the actual contact even on a long tick.
            kickHead=labManny!.GetSocketLocation("head");
            var axis=FVector.Normalize(GroundForward*.88-MatRight);
            StartLabSparks(kickHead-axis*8,axis);
            // Hold only the local pair. Slam supplies a downward camera
            // catch, low thump and transient while the boot is still seated.
            contactStop=.120;
            GroundImpact(1.72,.61f);
            LabPulse=.18f;
            StartLabImpact(LabImpact.Slam,1);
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
        double sweep=MatSwing, stand=MatRise, coil=MatCoil;
        double drive=MatDrive;
        eye+=CastPoint(-18*stand-5*coil+8*sweep,20*stand+6*coil-7*sweep-7*drive,
            61*stand-5*coil-4*sweep-6*drive)-throwOrigin.Location;
        eye.Z-=8*impact+4*ChainPulse;
        var anchor=bodyEye!.AttachParent;
        var baseEye=MathLibrary.TransformLocation(anchor.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset=Mix(eye-baseEye,offset,rise);

        var right=MatRight;
        var up=new FVector(0,0,1);
        double gather=RampLab(t,.18,.45);
        double glance=.33*enter+.20*gather-.39*lift-.14*cast;
        double pitch=-.22*(1-enter)+.23*load-.35*lift-.64*cast;
        double track=RampLab(t,HammerKick+.045,3.36);
        var focus=Mix(eye+(GroundForward+right*glance+up*pitch)*100,
            CastPoint(2+6*coil-4*sweep-6*drive-67*track,-11-9*stand-14*drive-62*track,27-8*stand+13*track),settle);
        var aim=MathLibrary.FindLookAtRotation(eye,focus);
        aim.Roll=3*enter-10*load+11*lift-4*cast+3*impact+3*stand+3.4*coil-5*sweep-2.3*drive;
        controller!.ControlRotation=new FRotator(FQuat.Slerp(labHammerView.ToQuaternion,aim.ToQuaternion,
            RampLab(t,0,.18)*(1-rise)));
        bodyEye.FieldOfView+=(float)(-3*(enter-load)+9*(load-cast)+3*(cast-settle)-3*ChainPulse+4*stand-4*coil-2*sweep+2.5*drive);
    }

    // Eleven alternating punches set up a right hook standing, or a kick on the mat.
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
                GroundImpact(standing ? .68 : 1.45,.68f);
                PlayLabFoley(LabFoley.Heavy,standing ? .72f : 1f,.94f);
                LabPulse=.18f;
                contactStop=standing ? .038 : .052;
            }
            else
            {
                PlayLabFoley(LabFoley.Jab,n%4==0 ? .76f : .55f+.035f*(n%3),1.12f+sign*.06f);
                bodyMotion?.Impulse(.16);
            }
        }
        if (!standing) return;
        const double impact=HookFrame/60.0;
        if (before<impact-.15 && now>=impact-.15) StartPunchSleeve(.55f,.78f);
        if (before>=impact || now<impact) return;
        GroundImpact(1.72,.69f);
        PlayLabFoley(LabFoley.Heavy,1.12f,.86f);
        StartLabSparks(finishHead,finishAxis);
        LabPulse=.20f;
        contactStop=.113;
        DropLabSentry(finishAxis,hold:true);
    }

    // Apply the hook once. Chaos owns the entire flight, including any
    // deflection by the ropes. Never move the capsule to fake an extra turn.
    private void LaunchChainHook(USkeletalMeshComponent mesh,FVector axis)
    {
        var up=new FVector(0,0,1);
        var right=FVector.Cross(up,axis);
        var away=FVector.Normalize(axis-right*.47);
        var center=labTakePose.Location+up*100;
        double power=1;
        const double lane=475;
        if (SystemLibrary.CapsuleTraceByChannel(center,center+away*lane,52,94,
            ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{player!,labSentry!},
            EDrawDebugTrace.None,out var hit,true))
            power=Math.Clamp((hit.Location-center).Length()/lane,.04,1);
        var spin=(up*1300+right*415+axis*215)*Math.Sqrt(power);
        mesh.SetAllPhysicsLinearVelocity(away*(630*power)+up*(299*Math.Sqrt(power)),false);
        mesh.SetAllPhysicsAngularVelocityInDegrees(spin,false);
        // Angular velocity alone rotates each body in place. Give the
        // shoulders the full tangential impulse and let the feet trail.
        var omega=spin*(Math.PI/180);
        var pivot=mesh.GetSocketLocation("spine_02");
        void Turn(FName bone,double share)
        {
            var arm=mesh.GetSocketLocation(bone)-pivot;
            mesh.AddImpulse(FVector.Cross(omega,arm)*share,bone,true);
        }
        Turn("pelvis",.76); Turn("spine_01",.88); Turn("spine_05",1); Turn("head",1);
        Turn("upperarm_l",1); Turn("upperarm_r",1);
        Turn("lowerarm_l",.85); Turn("lowerarm_r",.70);
        Turn("hand_l",.64); Turn("hand_r",.48);
        Turn("thigh_l",.6); Turn("thigh_r",.45);
        Turn("calf_l",.31); Turn("calf_r",.23);
        Turn("foot_l",.20); Turn("foot_r",.12);
        mesh.AddImpulse((axis*125-right*155)*power,"spine_05",true);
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
            if (StandingChain && side<0)
                local.Z-=width*.34*(RampLab(ChainFrame,71,79)-RampLab(ChainFrame,92,99));
            if (StandingChain && side>0 && ChainFrame>54)
            {
                // Arc from the right edge through the near cheek, then let
                // the elbow follow the knuckles across the centre line.
                double f=ChainFrame-HookFrame;
                double pull=RampLab(f,-24,-11), sweep=RampLab(f,-9,0);
                double pass=RampLab(f,1,9), recover=RampLab(f,9,20);
                var wind=new FVector(28,width*.72,-width*.07);
                var cheek=LabRipostePoint(target+right*3-new FVector(0,0,2),41);
                var through=new FVector(33,-width*.53,cheek.Z-3);
                var path=wind+(cheek-wind)*sweep+(through-cheek)*pass;
                path.Y+=width*.19*4*sweep*(1-sweep);
                path.Z+=width*.12*4*sweep*(1-sweep);
                hit=pull*(1-recover);
                local+=(path-local)*hit;
                next=FVector.Normalize(view.RotateVector(new FVector(1-.52*sweep,-.22-1.1*sweep,.55-.36*sweep)));
            }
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

    // The rig's local Z is the lateral axis of the right thigh, shin and shoe.
    // Control both the lengthwise axis and roll. A single-vector aim leaves
    // animation-dependent twist at the kneecap and ankle on the return swing.
    private static void MatSegment(UPoseableMeshComponent mesh,FName joint,FName child,FVector aim,FVector hinge)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var original=new FQuat(mesh.GetBoneRotationByName(joint,space));
        var from=mesh.GetBoneLocationByName(child,space)-mesh.GetBoneLocationByName(joint,space);
        var basis=MathLibrary.MakeRotFromXZ(from,original.RotateVector(new FVector(0,0,1))).ToQuaternion;
        var goal=MathLibrary.MakeRotFromXZ(aim,hinge).ToQuaternion;
        mesh.SetBoneRotationByName(joint,new FRotator(goal*FQuat.Inverse(basis)*original),space);
    }

    private FVector MatPlant => CastPoint(-23,53,10);
    private void SeatMatKick()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        double t=HammerTime;
        double wind=RampLab(t,2.63,2.75);
        double lead=RampLab(t,2.80,2.99);
        double snap=RampLab(t,2.89,3.028);
        // Accelerate into the contact frame. Finish the arc after hit-stop,
        // then let the leg settle before withdrawing it under the camera.
        double phase=Math.Clamp((t-HammerKick+.13)/.13,0,1);
        double cut=.22*RampLab(t,2.815,2.955)+.58*phase*phase+.20*RampLab(t,HammerKick,3.058);
        double follow=RampLab(t,HammerKick,3.11);
        double back=RampLab(t,3.175,3.37);
        var up=new FVector(0,0,1);
        var side=MatRight;
        var ahead=GroundForward;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var head=labSentryDown ? kickHead : labManny!.GetSocketLocation("head");

        // One rotating plane for the whole leg. Lead from the hip, let the
        // shin catch up late and keep a soft bend past contact. The instep
        // follows the shin, instead of pointing independently at the victim.
        const double rad=Math.PI/180;
        double yaw=rad*(11-33*cut-6*follow+36*back);
        double bank=rad*(-4+25*cut+3*follow-24*back);
        var front=ahead*Math.Cos(yaw)+side*Math.Sin(yaw);
        var across=side*Math.Cos(yaw)-ahead*Math.Sin(yaw);
        var down=-up*Math.Cos(bank)-across*Math.Sin(bank);
        var hinge=across*Math.Cos(bank)-up*Math.Sin(bank);
        FVector Segment(double pitch) => down*Math.Cos(rad*pitch)+front*Math.Sin(rad*pitch);
        double thigh=12+7*wind+35*lead+6*follow-41*back;
        double knee=26+32*wind-43*snap-5*follow+25*back;
        double ankle=58-9*snap+4*back;
        MatSegment(arms,"thigh_r","calf_r",Segment(thigh),hinge);
        MatSegment(arms,"calf_r","foot_r",Segment(thigh-knee),hinge);
        MatSegment(arms,"foot_r","ball_r",Segment(thigh-knee+ankle),hinge);

        // Match the boot to the head in the owner lens by translating the
        // whole chain once. No change of segment lengths or camera-driven roll.
        var ball=head+side*(31+19*wind-53*cut-40*follow+68*back)
            +ahead*(-59-7*wind+78*cut+13*follow-68*back)
            +up*(-4+4*wind-2*cut+12*follow-13*back);
        double depth=FVector.Dot(ball-eye,MathLibrary.GetForwardVector(controller.ControlRotation));
        var local=LabRipostePoint(ball,Math.Clamp(depth*.96,98,178));
        // The chamber is below the lens. Ease the thigh into the lower
        // corner as the knee opens, keeping the head in view throughout.
        local+=new FVector(26,10,-49)*(1-RampLab(t,2.825,HammerKick));
        local+=new FVector(0,50,-72)*(1-MatLeg);
        var shift=eye+view.RotateVector(local)-arms.GetBoneLocationByName("ball_r",space);
        arms.SetBoneLocationByName("thigh_r",arms.GetBoneLocationByName("thigh_r",space)+shift,space);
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
