using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Reuse the wrist pull and vary the follow-through by reach.
    private TStrongObjectPtr<UAnimSequence>? labClashClip;
    private const double PullHit=.25, KneeHit=.55, FinishHit=.96;
    private bool LabClashCombo, elbowBreak;
    private bool LabClashActive => LabClashCombo;
    private string ClashStance => labStrikeAge<.31 ? "WRIST PULL" : elbowBreak ? "ELBOW" : "KNEE";
    private FVector ClashAxis => MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private double ClashKnee => LabClashCombo && !elbowBreak
        ? RampLab(labStrikeAge,.27,KneeHit)-RampLab(labStrikeAge,.60,.80) : 0;
    private double ClashGrip => LabClashCombo
        ? RampLab(labStrikeAge,0,.135)-RampLab(labStrikeAge,.57,.76) : 0;

    // Move along the committed attack lane. Never drag either capsule through
    // cover, the opponent, a ledge, or the patrol boundary.
    private void ShiftClashGuard(double travel)
    {
        if (Math.Abs(travel)<.00001) return;
        var guard=labSentry!;
        var start=guard.ActorLocation;
        double gap=FVector.Dot(player!.ActorLocation-start,ClashAxis);
        if (travel>0) travel=Math.Min(travel,Math.Max(0,gap-92));
        var next=start+ClashAxis*travel;
        if (travel==0 || (next-labSentryPost).Length()>PostRadius || !CanStepLabGuard(start,next)) return;
        RememberLabStep(start);
        guard.SetActorLocation(next,false,out _,false);
    }

    // A rendered-only dip follows the grab. Do not rewrite control rotation,
    // hard-lock aim, or use this offset when testing reach and line of sight.
    private void FrameLabClash()
    {
        if (!LabClashCombo)
        {
            ClearClashView();
            return;
        }
        EnsureLabImpactCamera();
        double t=labStrikeAge;
        double down=RampLab(t,.06,.26)-RampLab(t,.56,.78);
        double knee=ClashKnee;
        double turn=elbowBreak ? RampLab(t,.59,.81)-RampLab(t,.81,1.01) : 0;
        double follow=elbowBreak ? RampLab(t,.88,1.02)-RampLab(t,1.02,1.19) : 0;
        if (labImpactCamera is not null)
            labImpactCamera.Framing=new FRotator(-15*down-9*knee, -3*down+3*turn-4*follow, -3*down+3*turn-4*follow);
    }

    private void ClearClashView()
    {
        if (labImpactCamera is null || !SystemLibrary.IsValid(labImpactCamera)) return;
        labImpactCamera.Framing=default;
        if (labImpact==LabImpact.None) ClearLabImpact();
    }

    private void CancelLabClash()
    {
        if (!LabClashCombo) return;
        ClearClashView();
        LabClashCombo=false;
        labCounterStrike=false;
        labStrikeSide=0;
        if (!Alive(labSentry) || labSentryDown || ExecutingSentry) return;
        IdleLabSentry();
        Tactic(Duel.Recover,.28);
    }

    private void BeginLabBreak(double gap)
    {
        ClearLabSlip();
        ClearDuel();
        ResetFistString();
        elbowBreak=gap<104;
        labStrikeAge=0;
        labStrikeSide=1;
        labCounterStrike=LabClashCombo=true;
        labGuard=1;
        labManny!.PlayAnimation(labClashClip!.Value!,false);
        labManny.Stop();
        labManny.SetPosition(1,false);
        if (labServoCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.57f,.78f);
    }

    private void AdvanceLabClash(double delta,bool facing)
    {
        if (!facing) { CancelLabClash(); return; }
        double from=labStrikeAge;
        // Keep the grip and camera on a continuous clock through both variants.
        double t=labStrikeAge=from+delta*(elbowBreak ? 1.80 : 1.17);
        double pull=RampLab(t,.08,.27)-RampLab(from,.08,.27);
        ShiftClashGuard(16*pull);
        labManny!.SetPosition((float)(1+t),false);
        if (from<PullHit && t>=PullHit)
        {
            StartLabImpact(LabImpact.Jab,-1);
            bodyMotion?.Impulse(.39);
        }
        double at=elbowBreak ? FinishHit : KneeHit;
        if (from<at && t>=at)
        {
            DamageLabSentry(20);
            contactStop=.075;
            PlayShell(elbowBreak ? LabShell.Head : LabShell.Body,.96f,.86f);
            StartLabSparks(labManny.GetSocketLocation(elbowBreak ? "head" : "spine_02")+ClashAxis*7,-ClashAxis);
            StartLabImpact(LabImpact.Upper,1);
            bodyMotion?.Impulse(.95);
            LabPulse=.11f;
        }
        if (t<at+.23) return;
        CancelLabClash();
        ReactLab(LabReaction.Open,.32);
        opponent.PunchTime=-.38;
    }

    private void ApplyLabClashView(ref FVector offset,FVector forward,FVector right)
    {
        double t=labStrikeAge;
        double tug=RampLab(t,.05,PullHit)-RampLab(t,.29,.56);
        double load=elbowBreak ? RampLab(t,.60,.81)-RampLab(t,.81,FinishHit) : 0;
        double strike=elbowBreak ? RampLab(t,.82,1.01)-RampLab(t,1.01,1.19) : 0;
        offset+=forward*(-4*tug+6*ClashKnee-4*load+9*strike)
            +right*(-4*tug+5*load-6*strike);
        offset.Z+=-10*tug-11*ClashKnee+2*load;
        bodyEye!.FieldOfView-=(float)(12*(1-RampLab(t,0,.32))+4*ClashKnee+5*strike);
    }

    private LabHand PoseLabClash(int side)
    {
        double t=LabClashCombo ? labStrikeAge : 0;
        static FVector Blend(FVector a,FVector b,double alpha) => a+(b-a)*alpha;
        if (side<0)
        {
            double weight=ClashGrip;
            double open=RampLab(t,.005,.06)-RampLab(t,.065,.13);
            double clamp=RampLab(t,.055,.135)-RampLab(t,.55,.75);
            var target=LabRipostePoint(labManny!.GetSocketLocation("hand_r"),31);
            var fist=new FVector(27,Math.Clamp(-target.Y,-12,20),Math.Clamp(target.Z,-19,12));
            var wrist=Blend(new FVector(21,14,-11),fist,weight);
            wrist+=new FVector(2,4,2)*open+new FVector(-2,3,3)*clamp;
            return new LabHand(wrist,.12,open,-1.38+2.4*weight,1-Math.Max(open,.35*clamp),0,0,
                Math.Max(open,.35*clamp));
        }
        double pull=RampLab(t,.08,.27)-RampLab(t,.46,.65);
        double wind=elbowBreak ? RampLab(t,.56,.81) : 0;
        double across=RampLab(t,.82,1.074);
        double unwind=RampLab(t,1.01,1.19);
        var ready=new FVector(20,14,-10);
        var cocked=Blend(ready,new FVector(24,35,1),wind)+new FVector(0,5,-3)*pull;
        var path=Blend(cocked,new FVector(18,-18,-12),across);
        return new LabHand(Blend(path,ready,unwind),0,0,-1.38+.62*wind*(1-unwind),1,0,0);
    }

    // Work on the freshly copied owner mesh. The live wrist and torso are
    // projected through the separate first-person lens, including during zoom.
    private void SeatLabClash()
    {
        var arms=movingArms!;
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        var eye=bodyEye!.GetSocketLocation(default);
        var ahead=view.RotateVector(new FVector(1,0,0));
        var right=view.RotateVector(new FVector(0,1,0));
        var up=view.RotateVector(new FVector(0,0,1));
        FVector Joint(FName b) => arms.GetBoneLocationByName(b,space);
        void Place(FName top,FName joint,FVector target,double depth,double weight)
        {
            var point=LabRipostePoint(target,depth);
            point.Y=Math.Clamp(point.Y,-depth,depth);
            point.Z=Math.Clamp(point.Z,-depth,depth*.8);
            var shift=eye+view.RotateVector(point)-Joint(joint);
            arms.SetBoneLocationByName(top,Joint(top)+shift*weight,space);
        }
        void Aim(FName b,FName tip,FVector to,double weight)
        {
            var from=FVector.Normalize(Joint(tip)-Joint(b));
            to=FVector.Normalize(to);
            var q=new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (q.Length()<.0001) return;
            var current=new FQuat(arms.GetBoneRotationByName(b,space));
            arms.SetBoneRotationByName(b,new FRotator(FQuat.Slerp(current,FQuat.Normalize(q)*current,weight)),space);
        }
        double t=LabClashCombo ? labStrikeAge : 0;
        if (ClashGrip>0)
        {
            var wrist=labManny!.GetSocketLocation("hand_r");
            Place("upperarm_l","middle_01_l",wrist+up*3.1+right*1.4,31,ClashGrip);
        }
        if (!LabClashCombo) return;
        double knee=ClashKnee;
        if (knee>0)
        {
            var gut=labManny!.GetSocketLocation("spine_02")+ClashAxis*8;
            Aim("thigh_r","calf_r",ahead+up*.54-right*.16,knee);
            Aim("calf_r","foot_r",-up-ahead*.58,knee);
            Place("thigh_r","calf_r",gut,55,knee);
        }
        double hit=RampLab(t,.80,FinishHit)-RampLab(t,1.005,1.19);
        if (hit<=0) return;
        var jaw=labManny!.GetSocketLocation("head")+ClashAxis*6+right*4;
        // Fold the wrist back across the chest and lead with the elbow.
        Aim("upperarm_r","lowerarm_r",ahead-right*.34+up*.22,hit);
        Aim("lowerarm_r","hand_r",-right-ahead*.43-up*.31,hit);
        Place("upperarm_r","lowerarm_r",jaw,43,hit);
    }
}
