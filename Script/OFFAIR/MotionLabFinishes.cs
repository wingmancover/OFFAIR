using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // A single bag for red and white auto-finishes and stunned E finishes.
    // Only a landed finisher spends its slot. A blocked throw stays available.
    private enum FrontMove { Any, Chain, Throw, Inch, Clash }
    private FrontMove entryMove, lastFront;
    private int playedFront;
    private enum FinishMove { Classic, ShortPunch, FrontKick, Elbow, DoublePalm, Chop, Knee }
    private readonly Dictionary<FinishMove,TStrongObjectPtr<UAnimSequence>> finishClips=new();
    private FinishMove currentFinish;
    private bool rearKnee;

    private void LoadFinishClips()
    {
        foreach (var move in Enum.GetValues<FinishMove>())
        {
            if (move is FinishMove.Classic or FinishMove.FrontKick or FinishMove.DoublePalm or FinishMove.Elbow) continue;
            string name=move==FinishMove.ShortPunch ? "AS_LabFinishInchStrike" : "AS_LabFinish"+move;
            finishClips[move]=new(StaticLoadObject<UAnimSequence>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        }
    }

    private void ResetFinishRotation()
    {
        currentFinish=FinishMove.Classic;
        entryMove=lastFront=FrontMove.Any;
        playedFront=0;
        rearKnee=false;
    }

    private FrontMove ChooseFrontMove(bool allowThrow=true)
    {
        Span<FrontMove> choices=stackalloc FrontMove[4];
        int count=0;
        for (var move=FrontMove.Chain;move<=FrontMove.Clash;move++)
        {
            if (move==FrontMove.Throw && (!allowThrow || !LabMeleeEquipped) ||
                move==FrontMove.Clash && (!LabMeleeEquipped || labClashClip?.Value is null) ||
                move==FrontMove.Inch && finishClips[FinishMove.ShortPunch].Value is null) continue;
            if (LabFinishDrill==(int)move) return move;
            if (move!=lastFront) choices[count++]=move;
        }
        if (count==0) return FrontMove.Chain;
        int fresh=0;
        for (int i=0;i<count;i++)
            if ((playedFront & (1<<(int)choices[i]))==0)
                choices[fresh++]=choices[i];
        return choices[Random.Shared.Next(fresh>0 ? fresh : count)];
    }

    private void RecordFinish()
    {
        if (ExecutingSentry && labRearFinish) { rearKnee=!rearKnee; return; }
        lastFront=clashFinish ? FrontMove.Clash : labHammerCombo ? FrontMove.Throw
            : InchFinish ? FrontMove.Inch : FrontMove.Chain;
        int bit=1<<(int)lastFront;
        if ((playedFront & bit)!=0) playedFront=0;
        playedFront|=bit;
    }

    private bool PairedFinish => ExecutingSentry && currentFinish!=FinishMove.Classic;
    // Let the torso settle after the deflection, then linger for the last
    // six frames. The guard, hands, camera and sound share this clock.
    private const int InchTouch=18, InchSet=30, InchDriveStart=36, InchExtraFrames=9;
    private double FinishFrame(double seconds)
    {
        double frame=seconds*60;
        if (!InchFinish) return frame;
        double held=Math.Clamp((frame-InchSet)/(InchDriveStart-InchSet+InchExtraFrames),0,1);
        return frame-InchExtraFrames*held;
    }
    private double MoveFrame => FinishFrame(labTakeTime);
    private int LastContact => currentFinish switch
    {
        FinishMove.ShortPunch or FinishMove.Elbow=>41,
        FinishMove.FrontKick or FinishMove.DoublePalm=>43,
        FinishMove.Chop=>40, FinishMove.Knee=>39, _=>0
    };
    private bool InchFinish => PairedFinish && currentFinish==FinishMove.ShortPunch;
    // The camera and the full-size body drive together, then release on the
    // same clock as the fist (including the local impact stop).
    private double InchSurge => InchFinish ? Beat(InchDriveStart-.75,LastContact,43,54) : 0;
    private double FinishRecovery => InchFinish || HandPair ? 28 : 20;
    private double ElbowTurn => Beat(14,29,33,41);
    private double ElbowDrive => Beat(31,41,44,56);
    private double CoilPalms => Beat(17,32,36,43);
    private double PalmDrive => Beat(35,43,47,60);
    private double HandSeat => RampLab(MoveFrame,0,10)
        -RampLab(MoveFrame,LastContact+(InchFinish || HandPair ? 9 : 3),LastContact+FinishRecovery);
    private double Beat(double a,double b,double c,double d) =>
        RampLab(MoveFrame,a,b)-RampLab(MoveFrame,c,d);
    private double FinishLeg => currentFinish switch
    {
        FinishMove.FrontKick=>Beat(22,35,47,62),
        FinishMove.Knee=>Beat(24,39,41,57),
        _=>0
    };
    // Hold the compressed chest on impact. Play the ten recoil frames in
    // five ticks at 60 Hz, then let the whole body leave the floor.
    private const int InchLaunchFrame=47;
    private bool HandPair => PairedFinish && currentFinish is FinishMove.Elbow or FinishMove.DoublePalm;
    private bool PlayingFinishRecoil => InchFinish && MoveFrame<InchLaunchFrame
        || HandPair && MoveFrame<LastContact+7;

    private void LaunchInchStrike(USkeletalMeshComponent mesh,FVector axis)
    {
        // Keep existing ragdoll collision. Shorten the throw near ropes or
        // cover without moving the actor through obstacles.
        var up=new FVector(0,0,1);
        var start=labTakePose.Location+up*108;
        const double lane=660;
        double power=1;
        if (SystemLibrary.SphereTraceByChannel(start,start+axis*lane,43,
            ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{player!,labSentry!},
            EDrawDebugTrace.None,out var hit,true))
            power=Math.Clamp((hit.Location-start).Length()/lane,.12,1);
        // Start a backward pitch around the hips. The upper body leads
        // and the boots trail instead of drifting back in a standing pose.
        mesh.SetAllPhysicsLinearVelocity(axis*(905*power)+up*(292*Math.Sqrt(power)),false);
        mesh.SetAllPhysicsAngularVelocityInDegrees(FVector.Cross(up,axis)*(115*power),false);
        mesh.AddImpulse((axis*265+up*35)*power,"spine_05",true);
        mesh.AddImpulse(-axis*(215*power),"calf_l",true);
        mesh.AddImpulse(-axis*(190*power),"calf_r",true);
    }
    private double KickExtension => Beat(35,43,45,54);

    // The guard clip, hands and view all use the local contact clock. Check
    // crossings instead of comparing frame numbers for slower machines.
    private void AdvancePairedFinish(double previous)
    {
        double f=MoveFrame;
        if (HandPair && !labSentryDown && f>=LastContact)
        {
            f=LastContact;
            labTakeTime=f/60;
        }
        if (!labSentryDown || PlayingFinishRecoil && pendingFall is not null)
        {
            // Let the final pose reach the mesh before the physics tick.
            double frame=(InchFinish || HandPair) && f>LastContact
                ? LastContact+Math.Min((f-LastContact)*2,10) : f;
            labManny!.SetPosition((float)(frame/60),false);
        }
        double before=FinishFrame(previous);
        bool Crossed(int at) => before<at && f>=at;
        if (!labSentryDown)
        {
            // The first contact traps a wrist or catches a shoulder. Keep it
            // lighter and shorter than the finishing blow, with no early KO.
            int touch=currentFinish switch
            {
                FinishMove.ShortPunch or FinishMove.Elbow=>13,
                FinishMove.FrontKick or FinishMove.DoublePalm=>15,
                FinishMove.Chop=>12, _=>14
            };
            if (Crossed(touch))
            {
                PlayBoxSound(labRearFinish ? LabFoley.Body : LabFoley.Block,labRearFinish ? .26f : .53f,1.16f);
                bodyMotion?.Impulse(labRearFinish ? .18 : .35);
                contactStop=labRearFinish ? .024 : .044;
            }
            if (currentFinish==FinishMove.DoublePalm && Crossed(22))
                PlayBoxSound(LabFoley.Block,.37f,.93f);
            if (InchFinish && Crossed(InchTouch))
                PlayBoxSound(LabFoley.Body,.28f,.84f);
            if (Crossed(InchFinish ? InchDriveStart : LastContact-6))
                StartPunchSleeve(labRearFinish ? .14f : InchFinish ? .42f : .35f,
                    currentFinish==FinishMove.FrontKick ? .72f : .92f);
            if (Crossed(LastContact))
            {
                var side=FVector.Cross(new FVector(0,0,1),finishAxis);
                var up=new FVector(0,0,1);
                var (target,force,stop,pitch)=currentFinish switch
                {
                    FinishMove.ShortPunch=>("spine_04",finishAxis,.085,.70f),
                    FinishMove.FrontKick=>("spine_03",finishAxis*1.76+up*.51,.103,.68f),
                    FinishMove.Elbow=>("spine_04",finishAxis*1.24-side*.98+up*.36,.094,.82f),
                    FinishMove.DoublePalm=>("spine_03",finishAxis*2.20+up*.79,.109,.62f),
                    FinishMove.Chop=>("neck_01",finishAxis*.47-side*.88-up*.36,.074,1.08f),
                    _=>("spine_03",finishAxis*1.05+side*.21-up*.22,.092,.78f)
                };
                contactStop=stop;
                if (labRearFinish) PlayBoxSound(LabFoley.Body,.61f,pitch);
                else PlayLabFoley(target=="neck_01" ? LabFoley.Heavy : LabFoley.Body,1f,.86f+pitch*.13f);
                StartLabSparks(labManny!.GetSocketLocation(target)-finishAxis*9,finishAxis);
                bodyMotion?.Impulse(labRearFinish ? .88 : currentFinish==FinishMove.ShortPunch ? 1.62 : 1.34);
                DropLabSentry(force,hold:true);
            }
        }
        if (labTakeTime>=ExecuteSeconds) EndLabTakedown();
    }

    private void FramePairedFinish(ref FVector offset)
    {
        double weight=HandSeat;
        double drive=Beat(LastContact-7,LastContact,LastContact+2,LastContact+15);
        double load=Beat(LastContact-23,LastContact-8,LastContact-8,LastContact);
        double side,roll,height,focus,advance;
        switch (currentFinish)
        {
            case FinishMove.ShortPunch:
                // The hand stays out. Load through a small dip, then drive
                // the shoulder past it and hold the extension after impact.
                double slap=Beat(6,13,15,21), brace=Beat(9,InchTouch,35,41);
                double sink=Beat(InchTouch,InchSet,InchDriveStart,42), snap=InchSurge, rebound=Beat(43,48,49,60);
                side=-5*slap+3*brace-7*snap;
                roll=3*slap-2.5*brace+3.5*snap-2*rebound;
                height=-6*brace-4*sink-8*snap+3*rebound;
                advance=7*weight-5*brace+25*snap-5*rebound;
                focus=130-15*Beat(12,InchTouch,42,51)+30*Beat(43,53,57,69);
                bodyEye!.FieldOfView+=(float)(-2*brace+7*Beat(42,49,52,66));
                break;
            case FinishMove.FrontKick:
                double spread=Beat(6,15,18,28);
                side=-9*FinishLeg;
                roll=3*spread-5*load+2*drive;
                height=-5*load+4*drive;
                advance=6*weight-9*load-5*drive;
                focus=139-24*FinishLeg;
                break;
            case FinishMove.Elbow:
                // Step outside the trapped arm so the near shoulder never covers the face.
                side=-14*ElbowTurn-6*ElbowDrive;
                roll=3*ElbowTurn-4*ElbowDrive;
                height=-10*ElbowTurn-5*ElbowDrive;
                advance=5*weight-5*ElbowTurn+12*ElbowDrive;
                focus=126-5*ElbowTurn-6*ElbowDrive;
                break;
            case FinishMove.DoublePalm:
                side=6*Beat(4,15,18,29)-5*CoilPalms+2*PalmDrive;
                roll=3*CoilPalms-2*PalmDrive;
                height=-12*CoilPalms-6*PalmDrive;
                advance=4*weight-10*CoilPalms+10*PalmDrive;
                focus=128-10*CoilPalms-5*PalmDrive;
                break;
            case FinishMove.Chop:
                double pull=Beat(12,29,40,55);
                side=9*pull-6*drive;
                roll=5*pull-7*drive;
                height=32*weight-7*drive;
                advance=12*weight-6*pull+9*drive;
                focus=148-12*pull;
                break;
            default:
                double tug=Beat(14,30,32,43);
                side=-6*FinishLeg;
                roll=-3*tug+2*drive;
                height=25*weight-8*tug+13*drive;
                advance=12*weight-11*tug+8*drive;
                focus=143-17*tug-26*drive;
                break;
        }
        var at=labTakePose.Location+new FVector(0,0,focus);
        var aim=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),at);
        var view=labCutView;
        view.Yaw+=Math.IEEERemainder(aim.Yaw-view.Yaw,360)*weight;
        view.Pitch+=Math.IEEERemainder(aim.Pitch-view.Pitch,360)*weight;
        view.Roll+=roll;
        controller!.ControlRotation=view;
        offset+=finishAxis*advance+FVector.Cross(new FVector(0,0,1),finishAxis)*side;
        offset.Z+=height+(player!.IsCrouched && !labRearFinish ? 17*weight : 0);
        bodyEye.FieldOfView-=(float)(5*weight+3*load-3*drive);
    }

    private double OpenFinishHand(int side) => currentFinish switch
    {
        FinishMove.ShortPunch when side<0=>.87*Beat(0,9,15,25)+.32*Beat(15,25,40,52),
        FinishMove.ShortPunch=>Beat(0,10,InchDriveStart,39.5),
        FinishMove.FrontKick=>.79*Beat(0,9,21,32),
        FinishMove.Elbow when side<0=>.89*Beat(0,9,14,23)+.41*Beat(14,23,37,50),
        FinishMove.DoublePalm=>.94*Beat(side>0 ? 0 : 5,side>0 ? 9 : 16,49,62),
        FinishMove.Chop when side>0=>.96*Beat(4,18,43,56),
        FinishMove.Chop or FinishMove.Knee=>.84*Beat(0,7,11,19)+.38*Beat(11,19,40,51),
        _=>0
    };

    private LabHand PairedHand(int side)
    {
        double open=OpenFinishHand(side);
        return new LabHand(new FVector(21,14,-10),.09,open,-1.35+open,1-open,0,0,open);
    }

    // Targets are on the actual animated guard, reprojected through the arm lens.
    // Place the striking joint last so elbow and hand stay on the same contact.
    private void SeatPairedFinish()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var right=view.RotateVector(new FVector(0,1,0));
        var up=new FVector(0,0,1);
        var mesh=labManny!;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Aim(FName from,FName to,FVector axis,double amount)
        {
            var a=FVector.Normalize(Joint(to)-Joint(from));
            var b=FVector.Normalize(view.RotateVector(axis));
            var q=new FQuat(FVector.Cross(a,b),1+FVector.Dot(a,b));
            if (q.Length()<.0001 || amount<=0) return;
            var old=new FQuat(arms.GetBoneRotationByName(from,space));
            arms.SetBoneRotationByName(from,new FRotator(FQuat.Slerp(old,FQuat.Normalize(q)*old,amount)),space);
        }
        void Arm(int side,FName top,FName elbow,FName wrist,FName knuckle)
        {
            var point=new FVector(34,side*14,-7);
            var axis=new FVector(1,-side*.55,.64);
            var across=new FVector(0,-side,.26);
            void Reach(FVector world,double depth,double w,FVector direction)
            {
                if (w<=0) return;
                var local=LabRipostePoint(world,depth);
                local.Y=Math.Clamp(local.Y,-depth*.80,depth*.80);
                local.Z=Math.Clamp(local.Z,-depth*.56,depth*.56);
                point+=(local-point)*w;
                axis+=(direction-axis)*w;
            }
            var straight=new FVector(1,-side*.46,.32);
            FVector fingers;
            double tipContact=0, open=OpenFinishHand(side);
            switch (currentFinish)
            {
                case FinishMove.ShortPunch:
                    if (side<0)
                    {
                        // Clear the wrist, then drop the off hand out of the strike line.
                        point.Y+=13*Beat(0,7,7,13);
                        Reach(mesh.GetSocketLocation("hand_r")+right*3+up*3-finishAxis*4,48,
                            Beat(5,13,16,25),new FVector(1,.27,.14));
                        point+=new FVector(-8,-3,-13)*Beat(16,26,49,63);
                        fingers=axis+new FVector(-.29,.22,.72)*Beat(3,10,14,24);
                    }
                    else
                    {
                        // Measure with the fingertips, edge on. The fingers
                        // fold in place as the forearm drives straight through.
                        double seatEdge=Beat(3,InchTouch,51,65);
                        double hit=RampLab(MoveFrame,InchDriveStart,41);
                        double extend=Beat(41,45,50,60);
                        // Measure the animated chest plane, including its lean. Align
                        // the entire knife-hand with its inward normal, not the lens.
                        var shoulders=mesh.GetSocketLocation("upperarm_r")-mesh.GetSocketLocation("upperarm_l");
                        var spine=mesh.GetSocketLocation("spine_05")-mesh.GetSocketLocation("spine_01");
                        var cross=FVector.Cross(spine,shoulders);
                        var inward=cross.Length()>1 ? FVector.Normalize(cross) : finishAxis;
                        if (FVector.Dot(inward,finishAxis)<0) inward=-inward;
                        var chest=mesh.GetSocketLocation("spine_04")+up*5-inward*(13-7*hit);
                        var mark=labTakePose.Location+up*128;
                        chest+=(mark-chest)*RampLab(MoveFrame,41,45);
                        tipContact=seatEdge*open;
                        var line=FQuat.Inverse(view).RotateVector(inward);
                        var drive=new FVector(1,-.33-.18*extend,.37+.20*extend);
                        Reach(chest,55+10*hit+4*extend,seatEdge,line+(drive-line)*hit);
                        // One line through elbow, wrist and the middle finger.
                        fingers=axis;
                        across=new FVector(0,-.10,1);
                    }
                    break;
                case FinishMove.FrontKick:
                    double parry=Beat(4,15,24,33);
                    Reach(mesh.GetSocketLocation(side<0 ? "hand_r" : "hand_l")-finishAxis*4+up*3,
                        45,parry,straight);
                    point+=new FVector(2,side*6,3)*FinishLeg;
                    point+=new FVector(-3,side*4,-6)*KickExtension;
                    fingers=axis+new FVector(-.38,0,.74)*parry;
                    break;
                case FinishMove.Elbow:
                    // The hand that catches the attack stays on the wrist as it drops.
                    // Fold before driving: keep the fist below and left of the elbow.
                    double fold=Beat(11,27,45,61);
                    if (side<0)
                    {
                        double trap=Beat(2,13,33,42);
                        Reach(mesh.GetSocketLocation("hand_r")+up*3-finishAxis*4,49-11*ElbowTurn,
                            trap,new FVector(1,.37,.22-.53*ElbowTurn));
                        point+=new FVector(-4,-6,-7)*ElbowDrive;
                        fingers=axis+new FVector(-.28,.34,.54)*open;
                        across=new FVector(0,.72,.72);
                    }
                    else
                    {
                        point+=new FVector(18,7,3)*fold;
                        var ribs=mesh.GetSocketLocation("spine_04")+up*6+right*5-finishAxis*8;
                        ribs+=(labTakePose.Location+up*135-right*4-ribs)*RampLab(MoveFrame,41,45);
                        Reach(ribs,68,ElbowDrive,axis);
                        point+=new FVector(2,-6,3)*Beat(41,46,46,56);
                        axis+=(new FVector(-.21,-1,-.14+.24*ElbowDrive)-axis)*fold;
                        fingers=axis;
                        // Roll into the fold with the thumb towards our chest.
                        // Leaving it upright puts all the turn into the wrist.
                        across=new FVector(-1,.32,.30);
                        Aim(top,elbow,new FVector(1,-.56,.38),fold);
                    }
                    break;
                case FinishMove.DoublePalm:
                    // Clear one arm, then the other. One hand returns high, the
                    // other low. Both heels land on the diagonal, fingers clear.
                    bool high=side>0;
                    double brush=high ? Beat(3,15,20,31) : Beat(9,22,23,30);
                    Reach(mesh.GetSocketLocation(high ? "hand_l" : "hand_r")-finishAxis*5,
                        48,brush,straight);
                    point+=new FVector(7,side*1.5,high ? 4 : 1)*CoilPalms;
                    var sternum=mesh.GetSocketLocation(high ? "spine_04" : "spine_03");
                    sternum+=right*(side*9)+up*(high ? 8 : -7)-finishAxis*8;
                    var palmMark=labTakePose.Location+right*(side*10)+up*(high ? 138 : 108);
                    sternum+=(palmMark-sternum)*RampLab(MoveFrame,43,46);
                    Reach(sternum,high ? 60 : 63,PalmDrive,new FVector(1,-side*.26,high ? .36 : .06));
                    point.X+=5*Beat(43,47,48,56);
                    fingers=high ? new FVector(.53,.37,1) : new FVector(.64,-.57,.87);
                    across=high ? new FVector(.17,-1,.38) : new FVector(.17,.87,.57);
                    break;
                case FinishMove.Chop when side>0:
                    // A flat hand arrives edge first from the right. Follow
                    // across the neck, then recover below the eye line.
                    double chamber=Beat(2,22,31,40), slice=Beat(31,40,44,54);
                    point+=new FVector(2,10,14)*chamber;
                    Reach(mesh.GetSocketLocation("neck_01")+right*9-finishAxis*2,53,
                        slice,new FVector(1,-.79,.34));
                    point+=new FVector(-2,-6,-4)*Beat(40,47,47,56);
                    fingers=axis+new FVector(0,-.34,.02)*slice;
                    across.Z+=1.7*slice;
                    break;
                default:
                    // Catch the actual shoulders before pulling the torso back.
                    // The guard's left shoulder is on screen left from behind.
                    var shoulder=mesh.GetSocketLocation(side<0 ? "upperarm_l" : "upperarm_r")+up*9+right*(side*2);
                    double catchArm=Beat(1,currentFinish==FinishMove.Chop ? 12 : 14,40,51);
                    double tug=Beat(14,30,35,42);
                    Reach(shoulder,59-5*tug,catchArm,new FVector(1,-side*.45,.64));
                    fingers=axis+new FVector(0,side*.35,-.05)*catchArm;
                    across.Z=-.14;
                    break;
            }
            double seat=HandSeat;
            Aim(elbow,wrist,axis,seat);
            var edge=Joint(side<0 ? "index_01_l" : "index_01_r")-Joint(side<0 ? "pinky_01_l" : "pinky_01_r");
            if (currentFinish==FinishMove.Elbow && side>0)
            {
                // Turn the forearm and the clenched hand together.
                var fore=FVector.Normalize(Joint(wrist)-Joint(elbow));
                var want=view.RotateVector(across);
                var a=edge-fore*FVector.Dot(fore,edge);
                var b=want-fore*FVector.Dot(fore,want);
                double angle=Math.Atan2(FVector.Dot(fore,FVector.Cross(a,b)),FVector.Dot(a,b));
                var lower=new FQuat(arms.GetBoneRotationByName(elbow,space));
                var roll=FQuat.CreateFromAxisAngle(fore,angle*Beat(11,27,45,61)*.78);
                arms.SetBoneRotationByName(elbow,new FRotator(roll*lower),space);
                edge=Joint("index_01_r")-Joint("pinky_01_r");
            }
            var old=MathLibrary.MakeRotFromXZ(Joint(knuckle)-Joint(wrist),edge).ToQuaternion;
            var goal=view*MathLibrary.MakeRotFromXZ(fingers,across).ToQuaternion;
            var hand=new FQuat(arms.GetBoneRotationByName(wrist,space));
            var turn=FQuat.Slerp(FQuat.Identity,goal*FQuat.Inverse(old),seat);
            arms.SetBoneRotationByName(wrist,new FRotator(turn*hand),space);
            // Keep straight fingers together on the plate and chop. Curl a grip
            // over the far edge of each shoulder instead of hanging down.
            if (open>.1)
            {
                var scale=arms.GetBoneScaleByName(wrist,space);
                arms.SetBoneScaleByName(wrist,scale*(1-.15*seat),space);
                var digits=side<0 ? leftDigits : rightDigits;
                bool straightDigits=side>0 && (currentFinish==FinishMove.Chop || InchFinish);
                var along=FVector.Normalize(fingers);
                var normal=FVector.Normalize(FVector.Cross(along,across))*side;
                double wrap=labRearFinish ? Beat(7,18,40,52)
                    : currentFinish==FinishMove.Elbow ? Beat(12,20,33,42) : 0;
                double poseWeight=seat*SmoothLab(InchFinish && side>0 ? open : Math.Min(1,open*3));
                if (tipContact>0)
                {
                    var edgeUp=FVector.Normalize(FVector.Cross(along,normal));
                    Aim("thumb_01_r","thumb_02_r",along+edgeUp*.28+normal*.20,tipContact);
                    Aim("thumb_02_r","thumb_03_r",along-edgeUp*.30,tipContact);
                }
                if (currentFinish==FinishMove.DoublePalm)
                {
                    var thumbEdge=FVector.Normalize(across);
                    Aim(side<0 ? "thumb_01_l" : "thumb_01_r",side<0 ? "thumb_02_l" : "thumb_02_r",
                        along+thumbEdge*.52+normal*.26,poseWeight);
                    Aim(side<0 ? "thumb_02_l" : "thumb_02_r",side<0 ? "thumb_03_l" : "thumb_03_r",
                        along-thumbEdge*.18+normal*.14,poseWeight);
                }
                // Parallel fingers while measuring. Restore the usual taper
                // as the hand closes, without moving the point of contact.
                double taper=currentFinish==FinishMove.DoublePalm ? 1.55 : 1-tipContact;
                for (int i=0;i<digits.Count;i++)
                {
                    var (root,mid,end)=digits[i];
                    var together=FVector.Normalize(across)*((i-1.5)*.063*taper);
                    var bend=straightDigits ? .035*taper : .19+.13*wrap;
                    Aim(root,mid,along+normal*bend+together,poseWeight);
                    Aim(mid,end,along*(1-.56*wrap)+normal*(straightDigits ? .04*taper : .43+.73*wrap)+together,poseWeight);
                }
            }
            var contact=Joint(knuckle);
            if (currentFinish==FinishMove.Elbow && side>0)
                contact+=(Joint(elbow)-contact)*Beat(11,27,45,61);
            if (currentFinish==FinishMove.DoublePalm)
                contact+=(Joint(wrist)-contact)*(.77*PalmDrive);
            if (tipContact>0)
            {
                var tip=Joint("middle_03_r");
                tip+=FVector.Normalize(tip-Joint("middle_02_r"))*1.5;
                contact+=(tip-contact)*tipContact;
            }
            var shift=eye+view.RotateVector(point)-contact;
            arms.SetBoneLocationByName(top,Joint(top)+shift*seat,space);
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");

        double leg=FinishLeg;
        if (leg<=0) return;
        // Use the same projection as the hands. The knee travels first.
        // Only the front kick unfolds the lower leg, heel leading, toes up.
        double extend=KickExtension;
        bool kick=currentFinish==FinishMove.FrontKick;
        Aim("thigh_r","calf_r",new FVector(1,-.08,.54-.33*extend),leg);
        Aim("calf_r","foot_r",new FVector(-.39+1.39*extend,-.12,-1+1.13*extend),leg);
        Aim("foot_r","ball_r",new FVector(1-.71*extend,-.12,-.34+1.34*extend),leg);
        var target=mesh.GetSocketLocation("spine_03")-finishAxis*10;
        var knee=LabRipostePoint(target,50)+new FVector(-5,7,0);
        if (kick)
        {
            var heel=LabRipostePoint(target-up*6,78);
            knee+=(heel+FQuat.Inverse(view).RotateVector(Joint("calf_r")-Joint("foot_r"))-knee)*extend;
        }
        else knee=LabRipostePoint(target,55);
        var shift=eye+view.RotateVector(knee)-Joint("calf_r");
        arms.SetBoneLocationByName("thigh_r",Joint("thigh_r")+shift*leg,space);
    }
}
