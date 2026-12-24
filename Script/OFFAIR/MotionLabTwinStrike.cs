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

    // Stay open through contact. Curl into the boxing guard only on recovery.
    private double TwinOpen => 1-RampLab(labStrikeAge,.483,.668);
    private LabHand PoseTwinStrike(int side)
    {
        double load=TwinGather, hit=TwinDrive;
        var wrist=new FVector(21+(side<0 ? 2 : 0)-3*load+12*hit,14+10*load-2*hit,
            -12+(7-side*3)*load+8*hit);
        double open=TwinOpen;
        wrist+=(BoxGuard(side)-wrist)*(1-open);
        return new LabHand(wrist,.08,open,-1.30+.72*load+.9*hit,1-open,0,0);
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

    private FVector TwinEar(int side)
    {
        var view=controller!.ControlRotation;
        var head=Alive(labSentry) && labManny is not null && SystemLibrary.IsValid(labManny)
            ? LabGuardHead : bodyEye!.GetSocketLocation(default)+MathLibrary.GetForwardVector(view)*95;
        return head+new FVector(0,0,.8)+MathLibrary.GetRightVector(view)*(side*10.4);
    }

    private void SeatTwinStrike(UPoseableMeshComponent arms)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        double seat=RampLab(labStrikeAge,0,.095)-RampLab(labStrikeAge,.461,TwinLength);
        double depth=35+12*TwinDrive-2*TwinGather-3*TwinRecoil;
        double half=depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360);
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Aim(FName bone,FName child,FVector direction,double amount)
        {
            var from=FVector.Normalize(Joint(child)-Joint(bone));
            var to=FVector.Normalize(view.RotateVector(direction));
            var turn=new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (turn.Length()<.0001 || amount<=0) return;
            var old=new FQuat(arms.GetBoneRotationByName(bone,space));
            arms.SetBoneRotationByName(bone,new FRotator(FQuat.Slerp(old,FQuat.Normalize(turn)*old,amount)),space);
        }
        void Place(int side,FName top,FName elbow,FName wrist,FName knuckle)
        {
            bool left=side<0;
            double open=RampLab(labStrikeAge,left ? 0 : .030,left ? .131 : .163)
                -RampLab(labStrikeAge,TwinRelease,TwinContact);
            double close=RampLab(labStrikeAge,TwinRelease,TwinContact)-
                RampLab(labStrikeAge,left ? .346 : .310,left ? .535 : .495);
            var scale=arms.GetBoneScaleByName(wrist,space);
            arms.SetBoneScaleByName(wrist,scale*.82,space);
            if (seat<=0) return;

            // Swing from the elbow. At contact the fingers point up and past
            // the ear, while each palm faces directly toward the other.
            var fore=new FVector(.61+.39*close,-side*(.18+.38*close),.92-.36*close);
            Aim(elbow,wrist,fore,seat);
            var along=FVector.Normalize(new FVector(.44+.44*close,side*(.31-.18*close),1-.44*close));
            var edge=FVector.Normalize(new FVector(-along.Z,-side*(.57-.44*close),along.X));
            var inward=FVector.Normalize(FVector.Cross(along,edge))*side;
            AlignKnuckles(arms,side,wrist,along,edge,seat);
            double spread=seat*TwinOpen;
            var fingers=left ? leftDigits : rightDigits;
            for (int i=0;i<fingers.Count;i++)
            {
                var (baseJoint,mid,tip)=fingers[i];
                var line=along+edge*((i-1.5)*(.014*close-.015*(1-close)));
                Aim(baseJoint,mid,line+inward*(.04+.03*close),spread);
                Aim(mid,tip,line+inward*(.16+.04*close),spread);
            }
            FName thumb=left ? "thumb_02_l" : "thumb_02_r";
            Aim(left ? "thumb_01_l" : "thumb_01_r",thumb,along+edge*.42+inward*.19,spread);
            Aim(thumb,left ? "thumb_03_l" : "thumb_03_r",along-edge*.14+inward*.09,spread);

            // The surface of the palm, not the fingertips, is the contact point.
            var palm=Joint(wrist)+(Joint(knuckle)-Joint(wrist))*.58+view.RotateVector(inward)*1.25;
            var target=LabRipostePoint(TwinEar(side),depth);
            target.Y=Math.Clamp(target.Y,-half*.38,half*.38);
            target.Z=Math.Clamp(target.Z,-half*.23,half*.20);
            var chamber=new FVector(depth,side*half*(.395+.275*open+.13*TwinRecoil),
                half*(-.235+(left ? .24 : .16)*open-.05*TwinRecoil));
            var arc=chamber+(target-chamber)*close;
            double sweep=4*close*(1-close);
            arc.Y+=side*half*.165*sweep;
            arc.Z+=half*(labStrikeAge<TwinContact ? .068 : -.061)*sweep;
            var delta=eye+view.RotateVector(arc)-palm;
            arms.SetBoneLocationByName(top,Joint(top)+delta*seat,space);
        }
        Place(-1,"upperarm_l","lowerarm_l","hand_l","middle_01_l");
        Place(1,"upperarm_r","lowerarm_r","hand_r","middle_01_r");
    }
}
