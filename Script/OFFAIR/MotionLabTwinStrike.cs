using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Both arms share one strike and one damage event. Local contact stop
    // freezes this clock together with the guard, without a second slow-mo.
    private const double TwinRelease=.169, TwinContact=.283, TwinLength=.705;
    private bool TwinStrike => labCounterStrike && labStrikeSide!=0 && counterStyle==SlipFinish.Chain
        && !LabClashActive && !labHammerCombo;
    private double TwinGather => RampLab(labStrikeAge,0,.134)-RampLab(labStrikeAge,TwinRelease,.26);
    private double TwinDrive => RampLab(labStrikeAge,TwinRelease,TwinContact)-RampLab(labStrikeAge,.318,.526);
    private double TwinRecoil => RampLab(labStrikeAge,.303,.389)-RampLab(labStrikeAge,.389,.592);

    private LabHand PoseTwinStrike(int side)
    {
        double load=TwinGather, hit=TwinDrive;
        var wrist=new FVector(21+(side<0 ? 2 : 0)-3*load+12*hit,14+10*load-2*hit,
            -12+(7-side*3)*load+8*hit);
        return new LabHand(wrist,.08,0,-1.30+.72*load+.9*hit,1,0,0);
    }

    private void TwinStrikeView(ref FVector offset,FVector forward)
    {
        // Drop on the rear leg, drive both shoulders, let the head follow
        // through the impact. The recoil settles before the hands reset.
        double load=TwinGather, hit=TwinDrive, recoil=TwinRecoil;
        offset+=forward*(13*hit-4*load-2.8*recoil);
        offset+=MathLibrary.GetRightVector(controller!.ControlRotation)*(2.4*load-1.3*hit);
        offset.Z+=1.4*hit-6*load-2.2*recoil;
        bodyEye!.FieldOfView+=(float)(3.3*load-5.3*hit+1.6*recoil);
    }

    private FVector TwinTemple(int side)
    {
        var view=controller!.ControlRotation;
        var head=Alive(labSentry) && labManny is not null && SystemLibrary.IsValid(labManny)
            ? LabGuardHead : bodyEye!.GetSocketLocation(default)+MathLibrary.GetForwardVector(view)*95;
        return head+new FVector(0,0,6)+MathLibrary.GetRightVector(view)*(side*11.5);
    }

    private void SeatTwinStrike(UPoseableMeshComponent arms)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        double seat=RampLab(labStrikeAge,0,.109)-RampLab(labStrikeAge,.411,TwinLength);
        if (seat<=0) return;
        double hit=TwinDrive;
        double depth=32+13*hit-2*TwinGather-4*TwinRecoil;
        double half=depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360);
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Place(int side,FName top,FName elbow,FName wrist,FName knuckle)
        {
            // Stack wrist and forearm around the elbow, then seat each knuckle
            // on its own projected temple, preserving the gap between them.
            var from=FVector.Normalize(Joint(wrist)-Joint(elbow));
            // Both elbows enter from below the frame. The left leads
            // the wind-up and the right comes back first, but they land together.
            bool left=side<0;
            double open=RampLab(labStrikeAge,left ? 0 : .030,left ? .131 : .163)
                -RampLab(labStrikeAge,TwinRelease,TwinContact);
            double close=RampLab(labStrikeAge,TwinRelease,TwinContact)-
                RampLab(labStrikeAge,left ? .346 : .310,left ? .535 : .495);
            var ready=new FVector(.55,-side*.28,1);
            var strike=new FVector(.74,-side,.76);
            var to=FVector.Normalize(view.RotateVector(ready+(strike-ready)*close));
            var turn=new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (turn.Length()>.0001)
            {
                var baseRot=new FQuat(arms.GetBoneRotationByName(elbow,space));
                arms.SetBoneRotationByName(elbow,new FRotator(FQuat.Slerp(baseRot,FQuat.Normalize(turn)*baseRot,seat)),space);
            }
            var axis=FQuat.Inverse(view).RotateVector(FVector.Normalize(Joint(wrist)-Joint(elbow)));
            var edge=new FVector(.30,-side,-.08);
            AlignKnuckles(arms,side,wrist,axis,edge+(new FVector(-.10,-side,-.60)-edge)*close,seat);
            // Clamp around the guard, not the crosshair. His head moves
            // sideways on the first frame of the heavy recoil.
            var target=LabRipostePoint(TwinTemple(side),depth);
            // Allow for the width of the curled fingers inside the knuckle.
            target.Y=Math.Clamp(target.Y+side*half*.013,-half*.38,half*.38);
            target.Z=Math.Clamp(target.Z,-half*.23,half*.20);
            var chamber=new FVector(depth,side*half*(.37+.28*open+.13*TwinRecoil),
                half*(-.225+(left ? .30 : .19)*open-.075*TwinRecoil));
            var arc=chamber+(target-chamber)*close;
            // Curve around the outside before closing in, then recoil down.
            double sweep=4*close*(1-close);
            arc.Y+=side*half*.186*sweep;
            arc.Z+=half*(labStrikeAge<TwinContact ? .116 : -.066)*sweep;
            var delta=eye+view.RotateVector(arc)-Joint(knuckle);
            arms.SetBoneLocationByName(top,Joint(top)+delta*seat,space);
        }
        Place(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Place(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
