using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // One right-hand slap. Local hit stop freezes the sweep at cheek contact.
    private const double SlapRelease=.169, SlapContact=.283, SlapLength=.705;
    // The hold borrows only the counter's pose. The normal heavy still owns
    // its reach, guard break, damage and recovery, with no focus or auto-entry.
    private const double SlapWindStart=.10;
    private const double SlapCarry=.083;
    private bool chargedSlap, slapLink;
    private bool SlapCounter => labCounterStrike && labStrikeSide!=0 && counterStyle==SlipFinish.Chain
        && !LabClashActive && !labHammerCombo;
    private bool SlapStrike => SlapCounter || (chargedSlap && powerFist);
    private double SlapBlend => SlapStrike ? 1 : !chargedSlap ? 0 :
        RampLab(fistHold,SlapWindStart,.30)*(windingFist ? 1 : 1-RampLab(labStrikeAge,.05,LabStrikeContact));
    private double SlapClock
    {
        get
        {
            if (!chargedSlap) return labStrikeAge;
            if (!powerFist) return SlapRelease*(fistHold-SlapWindStart)/(FistChargeTime-SlapWindStart);
            if (labStrikeAge<PowerContact)
                return SlapRelease+(SlapContact-SlapRelease)*labStrikeAge/PowerContact;
            // The palm crosses the cheek at the same speed on hits and
            // misses. Put the extra weight into the return, not contact.
            const double across=.396;
            double elapsed=labStrikeAge-PowerContact;
            return elapsed<SlapCarry
                ? SlapContact+(across-SlapContact)*elapsed/SlapCarry
                : across+(SlapLength-across)*(elapsed-SlapCarry)/(PowerRecovery-SlapCarry);
        }
    }
    private double SlapGather => RampLab(SlapClock,0,.134)-RampLab(SlapClock,SlapRelease,.26);
    private double SlapDrive => RampLab(SlapClock,SlapRelease,SlapContact)-RampLab(SlapClock,.318,.526);
    private double SlapOpen => 1-RampLab(SlapClock,.456,.646);
    private double SlapThrough => RampLab(SlapClock,SlapContact,.396)-RampLab(SlapClock,.425,.599);
    // Only the held heavy raises the hand. The dodge counter stays compact.
    // Cock the palm down and in, then visibly snap it back open on full
    // charge. Fade this cue on the same clock as the release, even on a tap.
    private double SlapSet => chargedSlap ? (RampLab(LabHeavyCharge,.65,.875)-RampLab(LabHeavyCharge,.875,1))
        *SlapGather : 0;
    private double SlapLift => chargedSlap ? SlapGather-.36*SlapSet : 0;
    private double SlapTurn => .52*SlapGather-.46*SlapDrive-.48*SlapThrough;

    private LabHand PoseSlap(int side)
    {
        double load=SlapGather, hit=SlapDrive, pass=SlapThrough;
        // Drop the lead fist while winding up, then bring it back as the shoulder turns.
        if (side<0)
        {
            double drop=chargedSlap ? RampLab(SlapClock,0,.134)-RampLab(SlapClock,SlapRelease+.016,SlapContact) : 0;
            var guard=BoxGuard(-1)+new FVector(-3*load-4*hit,1.1*load+.55*hit,2*load-17*drop+.55*hit-5*pass);
            return new LabHand(guard,.08,0,-1.38,1,0,0);
        }
        var wrist=BoxGuard(1)+new FVector(-3*load+13*hit,16*load-8*hit-22*pass,7*load+6*SlapLift+8*hit-4*pass);
        return new LabHand(wrist,.08,SlapOpen,-1.38+.78*load+.86*hit,1-SlapOpen,0,0);
    }

    private void SlapView(ref FVector offset,FVector forward)
    {
        double load=SlapGather, hit=SlapDrive, pass=SlapThrough;
        // Lead with the body. The palm lags behind the shoulder, then whips
        // through the target. Preserve the player's control rotation.
        double drive=RampLab(SlapClock,SlapRelease,SlapContact-.022)-RampLab(SlapClock,.32,.52);
        offset+=forward*(15*drive-5.5*load-3.5*pass);
        offset+=MathLibrary.GetRightVector(controller!.ControlRotation)*(5.1*load-4.1*hit-4.7*pass);
        offset.Z+=1.8*drive-5.6*load-3.6*pass;
        bodyEye!.FieldOfView+=(float)(3*load-4.6*hit+2*pass);
    }

    private FVector SlapCheek()
    {
        var view=controller!.ControlRotation;
        var target=PunchTarget;
        var forward=MathLibrary.GetForwardVector(view);
        // The cheek is on the player's right. Aim across the face, never
        // snap to a distant opponent or a second target during recovery.
        if ((SlapCounter || connected || punchAssist.Target==target) && Alive(target.Actor)
            && target.Mesh is { } mesh && SystemLibrary.IsValid(mesh))
            return mesh.GetSocketLocation("head")+MathLibrary.GetRightVector(view)*8-forward*5;
        return bodyEye!.GetSocketLocation(default)+forward*95;
    }

    private void SeatSlap(UPoseableMeshComponent arms)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        double time=SlapClock, blend=SlapBlend;
        double seat=blend*(RampLab(time,0,.095)-RampLab(time,.475,SlapLength));
        // The regular fist solver has already applied this scale on blended frames.
        if (blend>=1) arms.SetBoneScaleByName("hand_r",arms.GetBoneScaleByName("hand_r",space)*.82,space);
        if (seat<=0) return;
        double load=SlapGather, pass=SlapThrough;
        // Let the shoulder start the turn before extending the wrist.
        double reach=SlapDrive*RampLab(time,SlapRelease,SlapContact-.03);
        double depth=35-2.6*load+12.5*reach-6.5*pass;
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

        // Drive the elbow first. The open palm catches up on the cheek and
        // the fingertips lead the follow-through across the centre line.
        double u=Math.Clamp((time-SlapRelease)/(SlapContact-SlapRelease),0,1);
        double approach=u*u*(.54+.46*u);
        double sweep=approach*(1-RampLab(time,.39,.57));
        // The hold timer clamps when charged. Use the live pose clock for a
        // small uneven tremor and damp it before the hand gets to the cheek.
        double lift=SlapLift;
        double effort=lift*RampLab(fistHold,.23,FistChargeTime)*(1-RampLab(time,SlapRelease,.218));
        double wave=labTime*Math.Tau;
        double shake=effort*(.71*Math.Sin(9.3*wave)+.29*Math.Sin(13.1*wave));
        double flex=effort*Math.Sin(11.7*wave+.7);
        var fore=new FVector(.57+.46*sweep,-.13-.42*sweep-.57*pass,.91-.44*sweep-.21*pass);
        Aim("lowerarm_r","hand_r",fore,seat);
        var along=FVector.Normalize(new FVector(.48+.53*sweep-.64*pass,
            -.08+.02*load-.19*SlapSet-.06*sweep-1.03*pass+.031*shake,1-.65*sweep-.28*pass+.025*flex));
        var edge=FVector.Normalize(new FVector(-along.Z,-.17-.57*load+.20*pass,along.X+.58*pass));
        var inward=FVector.Normalize(FVector.Cross(along,edge));
        AlignKnuckles(arms,1,"hand_r",along,edge,seat);
        double spread=seat*SlapOpen;
        for (int i=0;i<rightDigits.Count;i++)
        {
            var (baseJoint,mid,tip)=rightDigits[i];
            var line=along+edge*((1.5-i)*(-.014+.036*load+.027*SlapSet));
            Aim(baseJoint,mid,line+inward*.045,spread);
            Aim(mid,tip,line+inward*(.10+.08*load),spread);
        }
        Aim("thumb_01_r","thumb_02_r",along+edge*.56+inward*.24,spread);
        Aim("thumb_02_r","thumb_03_r",along-edge*.13+inward*.12,spread);

        var palm=Joint("hand_r")+(Joint("middle_01_r")-Joint("hand_r"))*.58+view.RotateVector(inward)*1.25;
        var arc=new FVector(depth+.19*flex,half*(.405+.401*load-.082*lift-.15*SlapSet)+.36*flex,
            half*(-.24+.079*load+.241*lift)+.48*shake);
        if (approach>0)
        {
            var target=LabRipostePoint(SlapCheek(),depth);
            target.Y=Math.Clamp(target.Y,-half*.34,half*.38);
            target.Z=Math.Clamp(target.Z,-half*.22,half*.20);
            // Shoulder-height arc into contact, then a single low return to guard.
            double carry=Math.Clamp((time-SlapContact)/.092,0,1);
            // Let the arm finish below the chin so the stagger stays visible.
            var finish=new FVector(depth,-.61*half,-.36*half);
            target+=(finish-target)*(carry*(2-carry));
            arc+=(target-arc)*approach;
            arc.Y+=half*.185*Math.Sin(Math.PI*u);
            arc.Z+=half*.122*Math.Sin(Math.PI*u);
            double back=RampLab(time,.398,.594);
            arc+=(new FVector(depth,.40*half,-.235*half)-arc)*back;
            arc.Z-=half*.165*4*back*(1-back);
        }
        var delta=eye+view.RotateVector(arc)-palm;
        arms.SetBoneLocationByName("upperarm_r",Joint("upperarm_r")+delta*seat,space);
    }
}
