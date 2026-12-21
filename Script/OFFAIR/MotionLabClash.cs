using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Only the adaptive sentry uses the two-person clip. Drills retain their
    // joint-specific interrupt, including kicks and the original backfist.
    private TStrongObjectPtr<UAnimSequence>? labClashClip;
    private const double ClashContact=.165, PullHit=.25, KneeHit=.55, FinishHit=.96, ClashEnd=1.50;
    private bool LabClashAttack => AdaptiveGuard && labChain==BlueStraight && labPunch==LabPunch.Blue;
    private bool LabClashLead => LabClashAttack && labBlueStrike && labStrikeSide!=0;
    private bool LabClashWindow => LabClashAttack && LabPerfect;
    private bool LabClashCombo => LabClashAttack && labCounterStrike && labStrikeSide!=0;
    private bool LabClashActive => LabClashLead || LabClashWindow || LabClashCombo;
    private bool labClashReturning;
    private string ClashStance => labCounterBeat<=1 ? "WRIST PULL" : labCounterBeat==2 ? "KNEE" : "ELBOW";
    private FVector ClashAxis => MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private bool FrontOfClash(FVector offset) => FVector.Dot(offset,ClashAxis)>.72*offset.Length();
    private double ClashKnee => LabClashCombo ? RampLab(labStrikeAge,.27,KneeHit)-RampLab(labStrikeAge,.60,.80) : 0;
    // Meet right fist with right fist. The left hand takes the wrist only
    // once the player confirms the follow-up, freeing the right elbow.
    private double ClashFist => LabClashLead ? RampLab(labStrikeAge,.02,ClashContact)
        : LabClashWindow ? 1 : LabClashCombo ? 1-RampLab(labStrikeAge,.025,.17) : 0;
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
        if (travel<0 && labClashReturning && LabGuardFinishable)
            travel=Math.Max(travel,Math.Min(0,gap-157));
        if (travel>0) travel=Math.Min(travel,Math.Max(0,gap-92));
        var next=start+ClashAxis*travel;
        if (travel==0 || (next-labSentryPost).Length()>PostRadius || !CanStepLabGuard(start,next)) return;
        RememberLabStep(start);
        guard.SetActorLocation(next,false,out _,false);
    }

    private FVector LabClashPoint => labManny!.GetSocketLocation("middle_01_r");
    private void HoldLabClash()
    {
        // The first 80 ms of the real-time window are a local contact hold.
        double time=Math.Max(0,labCounterDuration*(1-LabCounterFraction)-.08);
        double strain=(1-Math.Cos(time*46))*.0035;
        labManny!.SetPosition((float)(.60-strain),false);
        labSparkOrigin=LabClashPoint;
        labBlueArc=Math.Min(labBlueArc,.22*(1-RampLab(time,0,.35)));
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
        double down=RampLab(t,.06,.26)-RampLab(t,.59,.86);
        double knee=RampLab(t,.27,.52)-RampLab(t,.56,.78);
        double turn=RampLab(t,.59,.81)-RampLab(t,.81,1.01);
        double follow=RampLab(t,.88,1.06)-RampLab(t,1.06,1.36);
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
        ClearClashView();
        if (!LabClashActive && !labClashReturning) return;
        labBlueArc=0;
        if (labClashReturning) labFlinch=0;
        labClashReturning=false;
        if (LabClashLead || !Alive(labSentry) || labSentryDown || labStun>0 || ExecutingSentry) return;
        IdleLabSentry();
    }

    private void ReleaseLabClash(bool timeout)
    {
        labBlueArc=0;
        labClashReturning=true;
        labFlinch=labFlinchDuration=.30;
        Tactic(Duel.Recover,.32);
        if (!timeout) return;
        StartLabImpact(LabImpact.Rebound,-1);
        var body=player!;
        double space=FVector.Dot(body.ActorLocation-labSentry!.ActorLocation,ClashAxis);
        double push=LabGuardFinishable ? Math.Clamp(157-space,0,7) : 7;
        body.SetActorLocation(body.ActorLocation+ClashAxis*push,true,out _,false);
    }

    private void ReturnLabClash(double delta)
    {
        double from=labFlinchDuration-labFlinch;
        labFlinch=Math.Max(0,labFlinch-delta);
        double t=labFlinchDuration-labFlinch;
        ShiftClashGuard(-13*(RampLab(t,0,.21)-RampLab(from,0,.21)));
        labManny!.SetPosition((float)(.60+.38*RampLab(t,0,.30)),false);
        if (labFlinch>0) return;
        labClashReturning=false;
        IdleLabSentry();
    }

    private void StartLabClashCombo()
    {
        labBlueArc=0;
        labManny!.SetPosition(1,false);
        if (labServoCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.66f,.78f);
    }

    private void AdvanceLabClash(double delta,bool facing)
    {
        double from=labStrikeAge;
        if (!facing && from<FinishHit)
        {
            CancelLabClash();
            labStrikeSide=0;
            labCounterStrike=labFinishEligible=false;
            Tactic(Duel.Recover,.32);
            return;
        }
        double t=labStrikeAge=Math.Min(ClashEnd,from+delta);
        // Match foot plants in build_lab_clash.py. Use the same game clock
        // for the sentry, player, camera and all three damage thresholds.
        double Travel(double age) => 16*RampLab(age,5.0/60,16.0/60)
            -18*RampLab(age,59.0/60,1.2)-20*RampLab(age,1.2,86.0/60);
        ShiftClashGuard(Travel(t)-Travel(from));
        labManny!.SetPosition((float)(1+t),false);
        if (from<PullHit && t>=PullHit)
        {
            labCounterBeat=1;
            DamageLabSentry(LightCounterDamage,true);
            StartLabImpact(LabImpact.Jab,-1);
            bodyMotion?.Impulse(.48);
        }
        if (from<KneeHit && t>=KneeHit)
        {
            labCounterBeat=2;
            DamageLabSentry(LightCounterDamage,true);
            StartLabImpact(LabImpact.Upper,1);
            bodyMotion?.Impulse(.92);
            LabPulse=.10f;
        }
        if (from<.81 && t>=.81 && labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,.82f,.74f);
        if (from<FinishHit && t>=FinishHit)
        {
            labCounterBeat=3;
            labStrikeSide=1;
            DamageLabSentry(LabCounterDamage-2*LightCounterDamage,true);
            StartLabSparks(labManny.GetSocketLocation("head")+ClashAxis*5,-ClashAxis);
            StartLabImpact(LabImpact.Cut,1);
            if (labUpperCue?.Value is { } bass) UGameplayStatics.SpawnSound2D(bass,1.08f,.72f);
            if (labClashCue?.Value is { } ring) UGameplayStatics.SpawnSound2D(ring,.78f,.91f);
            bodyMotion?.Impulse(1.38);
            LabPulse=.19f;
        }
        if (from<1.20 && t>=1.20 && labStepCue?.Value is { } boot)
            UGameplayStatics.SpawnSound2D(boot,.55f,.79f);
        if (t<ClashEnd) return;
        labStrikeSide=0;
        labCounterStrike=false;
        if (labFinishEligible) StunLabSentry(uppercut:false);
        else
        {
            IdleLabSentry();
            Tactic(Duel.Recover,.38);
            labPunchTime=-.38;
        }
        labFinishEligible=false;
    }

    private void ApplyLabClashView(ref FVector offset,FVector forward,FVector right)
    {
        double t=labStrikeAge;
        if (!LabClashCombo)
        {
            offset+=forward*(LabClashWindow ? 1 : 4*ClashFist)-right*(1.6*ClashFist);
            return;
        }
        double tug=RampLab(t,.05,PullHit)-RampLab(t,.29,.56);
        double load=RampLab(t,.60,.81)-RampLab(t,.81,FinishHit);
        double strike=RampLab(t,.82,1.01)-RampLab(t,1.08,1.40);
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
        double wind=RampLab(t,.56,.81);
        double across=RampLab(t,.82,1.074);
        double unwind=RampLab(t,1.10,1.46);
        var ready=new FVector(20,14,-10);
        var cocked=Blend(ready,new FVector(24,35,1),wind)+new FVector(0,5,-3)*pull;
        if (ClashFist>0)
        {
            var p=LabRipostePoint(LabClashPoint,38);
            // Bring the elbow across with the shoulder, keeping the wrist
            // behind the knuckles. Unwind low to clear the left-hand grip.
            var fist=new FVector(30,Math.Clamp(p.Y+5,-15,18),Math.Clamp(p.Z-2,-19,12));
            double reach=ClashFist;
            var wrist=Blend(cocked,fist,reach);
            wrist.Z-=4*reach*(1-reach)*(LabClashCombo ? 6 : 2);
            return new LabHand(wrist,.12,0,-1.38+2.40*reach,1,0,0);
        }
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
        if (ClashFist>0)
        {
            double press=LabClashWindow ? Math.Max(0,labCounterDuration*(1-LabCounterFraction)-.08) : 0;
            var point=LabClashPoint+up*(.32*Math.Sin(press*66))+right*(.22*Math.Sin(press*47));
            // Swing the forearm and fist as a unit across the centreline.
            Aim("lowerarm_r","hand_r",ahead-right*.9+up*.34,ClashFist);
            Place("upperarm_r","middle_01_r",point,38,ClashFist);
        }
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
