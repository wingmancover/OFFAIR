using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Selection belongs to the player, not the currently visited guard. Only a
    // completed finish advances its sequence. A new attempt starts with the originals.
    private enum FinishMove { Classic, Lift, Crush, Sweep, Drive }
    private readonly Dictionary<FinishMove,TStrongObjectPtr<UAnimSequence>> finishClips=new();
    private FinishMove currentFinish, nextFront;
    private bool nextSweep, nextDrive, lastThrow;

    private void LoadFinishClips()
    {
        foreach (var move in Enum.GetValues<FinishMove>())
        {
            if (move==FinishMove.Classic) continue;
            string name="AS_LabFinish"+move;
            finishClips[move]=new(StaticLoadObject<UAnimSequence>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        }
    }

    private void ResetFinishRotation()
    {
        currentFinish=nextFront=FinishMove.Classic;
        lastThrow=nextSweep=nextDrive=false;
    }

    private void RecordFinish()
    {
        if (clashFinish || currentFinish==FinishMove.Drive) nextDrive=!nextDrive;
        else if (labRearFinish) nextSweep=!nextSweep;
        else if (labHammerCombo)
        {
            lastThrow=true;
            // A throw already ends with the full chain on the ground.
            if (nextFront==FinishMove.Classic) nextFront=FinishMove.Lift;
        }
        else
        {
            lastThrow=false;
            nextFront=currentFinish switch
            {
                FinishMove.Classic=>FinishMove.Lift,
                FinishMove.Lift=>FinishMove.Crush,
                _=>FinishMove.Classic
            };
        }
    }

    private bool PairedFinish => ExecutingSentry && currentFinish!=FinishMove.Classic;
    private double MoveFrame => labTakeTime*60;
    private int LastContact => currentFinish switch
    {
        FinishMove.Lift=>54, FinishMove.Crush=>57, FinishMove.Sweep=>37, FinishMove.Drive=>45,
        _=>0
    };
    private double FinishWeight => RampLab(MoveFrame,0,10)-RampLab(MoveFrame,LastContact+3,LastContact+20);
    private double HandSeat => currentFinish==FinishMove.Drive ? 1-RampLab(MoveFrame,50,65) : FinishWeight;
    private double Beat(double a,double b,double c,double d) =>
        RampLab(MoveFrame,a,b)-RampLab(MoveFrame,c,d);

    // The guard clip, hands and view all use the local contact clock. Check
    // crossings instead of comparing frame numbers for slower machines.
    private void AdvancePairedFinish(double previous)
    {
        double f=MoveFrame;
        if (!labSentryDown) labManny!.SetPosition((float)labTakeTime,false);
        bool Crossed(int at) => previous*60<at && f>=at;
        void Strike(int frame,FName bone,LabShell shell,double stop,float pitch,double power)
        {
            if (!Crossed(frame)) return;
            contactStop=stop;
            PlayShell(shell,(float)Math.Min(1,power),pitch);
            if (labJabCrack?.Value is { } crack && currentFinish!=FinishMove.Sweep)
                UGameplayStatics.SpawnSound2D(crack,.53f,pitch);
            StartLabSparks(labManny!.GetSocketLocation(bone)-finishAxis*7,finishAxis);
            bodyMotion?.Impulse(power);
        }
        if (!labSentryDown)
        {
            switch (currentFinish)
            {
                case FinishMove.Lift:
                    Strike(13,"head",LabShell.Head,.045,1.10f,.57);
                    Strike(29,"spine_03",LabShell.Body,.072,.88f,.88);
                    break;
                case FinishMove.Crush:
                    Strike(24,"head",LabShell.Head,.086,.93f,.98);
                    break;
                case FinishMove.Drive:
                    Strike(18,"spine_03",LabShell.Body,.078,.82f,.94);
                    break;
            }
            bool quiet=currentFinish==FinishMove.Sweep;
            if (Crossed(LastContact-10) && labJabAir?.Value is { } rush)
                UGameplayStatics.SpawnSound2D(rush,quiet ? .29f : .78f,quiet ? .83f : .72f);
            if (Crossed(LastContact))
            {
                Strike(LastContact,currentFinish==FinishMove.Drive ? "spine_04" : "head",
                    quiet ? LabShell.Fault : LabShell.Heavy,quiet ? .064 : .119,quiet ? .96f : .76f,quiet ? .68 : 1.34);
                if (!quiet && labUpperCue?.Value is { } hit) UGameplayStatics.SpawnSound2D(hit,.84f,.85f);
                var side=FVector.Cross(new FVector(0,0,1),finishAxis);
                var force=currentFinish switch
                {
                    FinishMove.Lift=>finishAxis*.96+side*.25+new FVector(0,0,.96),
                    FinishMove.Crush=>finishAxis*.61-side*.69-new FVector(0,0,.54),
                    FinishMove.Sweep=>finishAxis*.24-side*.82-new FVector(0,0,.35),
                    _=>finishAxis*1.42
                };
                DropLabSentry(force,hold:true);
            }
        }
        if (labTakeTime>=ExecuteSeconds) EndLabTakedown();
    }

    private void FramePairedFinish(ref FVector offset)
    {
        double weight=FinishWeight;
        double impact=Beat(LastContact-8,LastContact,LastContact+2,LastContact+14);
        double load=Beat(LastContact-21,LastContact-9,LastContact-9,LastContact);
        double side,roll,height,focus;
        switch (currentFinish)
        {
            case FinishMove.Lift:
                double jab=Beat(6,13,14,23), body=Beat(18,29,30,45);
                side=-4*jab+6*body-5*impact;
                roll=2.3*jab-4*body+4.1*impact;
                height=-10*body-8*load+6*impact;
                focus=151-28*body-14*load-5*impact;
                break;
            case FinishMove.Crush:
                double elbow=Beat(11,24,25,39);
                side=7*load-7*elbow-5*impact;
                roll=5*load-5*elbow-5*impact;
                height=5*load-4*impact;
                focus=152-6*elbow+9*impact;
                break;
            case FinishMove.Sweep:
                double turn=Beat(12,36,39,53);
                side=-9*turn;
                roll=-6*turn;
                height=24*weight-8*impact;
                focus=153-11*impact;
                break;
            default:
                double rib=Beat(5,18,20,31);
                side=5*rib;
                roll=3*load-4*rib-2*impact;
                height=-8*rib-5*load;
                focus=146-23*rib-11*load-13*impact;
                break;
        }
        var at=labTakePose.Location+new FVector(0,0,focus);
        if (currentFinish==FinishMove.Sweep)
            at-=FVector.Cross(new FVector(0,0,1),finishAxis)*(13*Beat(14,37,40,55));
        var aim=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),at);
        var view=labCutView;
        view.Yaw+=Math.IEEERemainder(aim.Yaw-view.Yaw,360)*weight;
        view.Pitch+=Math.IEEERemainder(aim.Pitch-view.Pitch,360)*weight;
        view.Roll+=roll;
        controller!.ControlRotation=view;
        offset+=finishAxis*(10*weight-6*load+10*impact)+FVector.Cross(new FVector(0,0,1),finishAxis)*side;
        offset.Z+=height+(player!.IsCrouched && !labRearFinish ? 17*weight : 0);
        bodyEye.FieldOfView-=(float)(5*weight+3*load-3*impact);
    }

    private double OpenFinishHand(int side) => currentFinish switch
    {
        FinishMove.Crush when side<0=>Beat(0,6,10,17)*.6+.35*Beat(2,9,55,66),
        FinishMove.Sweep=>side<0 ? .8*Beat(0,5,8,17)+.26*Beat(5,10,37,47) : .46*Beat(5,14,31,45),
        FinishMove.Drive=>.88*Beat(side<0 ? 1 : 21,side<0 ? 7 : 32,49,62),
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
            double elbowHit=0;
            void Reach(FVector world,double depth,double w,FVector direction)
            {
                if (w<=0) return;
                var local=LabRipostePoint(world,depth);
                local.Y=Math.Clamp(local.Y,-depth*.80,depth*.80);
                local.Z=Math.Clamp(local.Z,-depth*.56,depth*.56);
                point+=(local-point)*w;
                axis+=(direction-axis)*w;
            }
            var straight=new FVector(1,-side*.56,.43);
            switch (currentFinish)
            {
                case FinishMove.Lift:
                    if (side<0)
                    {
                        Reach(finishHead-right*5,49,Beat(5,13,14,23),straight);
                        point+=new FVector(-5,2,-9)*Beat(28,43,45,54);
                        Reach(finishHead-up*4,46,Beat(44,54,57,69),new FVector(.48,.20,1));
                        point.Z+=6*Beat(54,60,61,69);
                    }
                    else
                    {
                        point.Y+=8*Beat(13,21,21,29);
                        Reach(labManny!.GetSocketLocation("spine_03")+right*8-finishAxis*10,
                            50,Beat(20,29,31,43),new FVector(1,-.94,.24));
                    }
                    break;
                case FinishMove.Crush:
                    if (side<0) Reach(finishShoulder-right*3,45,Beat(0,10,56,66),straight);
                    else
                    {
                        point+=new FVector(-4,11,4)*Beat(1,13,13,23);
                        elbowHit=Beat(13,24,26,38);
                        point+=new FVector(-3,6,21)*Beat(31,43,47,57);
                        Reach(finishHead+up*5,51,Beat(46,57,59,73),new FVector(1,-.9,-.56));
                        point.Z-=7*Beat(58,64,64,73);
                    }
                    break;
                case FinishMove.Sweep:
                    if (side<0) Reach(finishShoulder,45,Beat(0,10,37,48),straight);
                    else
                    {
                        point+=new FVector(3,9,6)*Beat(0,11,13,25);
                        Reach(finishHead+right*2-up*8,49,Beat(12,25,38,51),new FVector(.28,-1,.16));
                        Aim(top,elbow,new FVector(.58,-1,.74),Beat(10,24,38,52));
                        point.Y-=3*Beat(32,41,42,51);
                    }
                    break;
                case FinishMove.Drive:
                    if (side>0)
                    {
                        Reach(ClashPoint,43,1-RampLab(MoveFrame,0,10),new FVector(1,-.7,.36));
                        Reach(labManny!.GetSocketLocation("spine_03")+right*5-finishAxis*10,52,
                            Beat(9,18,19,30),new FVector(1,-.75,.32));
                    }
                    else Reach(labManny!.GetSocketLocation("hand_r"),35,Beat(0,6,13,22),straight);
                    point+=new FVector(-5,side*3,-3)*Beat(21,32,34,45);
                    Reach(labManny!.GetSocketLocation("spine_04")+right*(side*17)+up*9-finishAxis*11,
                        50,Beat(34,45,48,62),new FVector(1,-side*.34,.30));
                    break;
            }
            if (elbowHit>0)
            {
                Aim(top,elbow,new FVector(1,-.82,.79),elbowHit);
                Aim(elbow,wrist,new FVector(-.42,-1,-.43),elbowHit);
                var jaw=LabRipostePoint(finishHead+right*8-up*4,60);
                point+=(jaw+FQuat.Inverse(view).RotateVector(Joint(knuckle)-Joint(elbow))-point)*elbowHit;
            }
            double seat=HandSeat;
            Aim(elbow,wrist,axis,seat*(1-elbowHit));
            // Match the plane across the knuckles as well as the direction of
            // the hand. A punch rolls palm-down, a push extends the wrist.
            double push=currentFinish==FinishMove.Drive ? Beat(23,35,48,62) : 0;
            var fingers=axis+(new FVector(.46,-side*.10,1)-axis)*push;
            var across=new FVector(0,-side,.22);
            if (side<0 && currentFinish is (FinishMove.Sweep or FinishMove.Crush))
                fingers.Z-=.36;
            if (side>0 && currentFinish==FinishMove.Sweep) across.X=-.84;
            if (side<0 && currentFinish==FinishMove.Lift)
                across.Z+=1.5*Beat(31,45,57,70);
            var edge=Joint(side<0 ? "index_01_l" : "index_01_r")-Joint(side<0 ? "pinky_01_l" : "pinky_01_r");
            var old=MathLibrary.MakeRotFromXZ(Joint(knuckle)-Joint(wrist),edge).ToQuaternion;
            var goal=view*MathLibrary.MakeRotFromXZ(fingers,across).ToQuaternion;
            var hand=new FQuat(arms.GetBoneRotationByName(wrist,space));
            var turn=FQuat.Slerp(FQuat.Identity,goal*FQuat.Inverse(old),seat*(1-elbowHit));
            arms.SetBoneRotationByName(wrist,new FRotator(turn*hand),space);
            var shift=eye+view.RotateVector(point)-Joint(knuckle);
            arms.SetBoneLocationByName(top,Joint(top)+shift*seat,space);
        }
        Arm(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Arm(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
