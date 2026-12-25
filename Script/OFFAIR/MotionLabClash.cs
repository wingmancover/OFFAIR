using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private TStrongObjectPtr<UAnimSequence>? labClashClip;
    // AS_LabClashSnap starts the upward hit at 88 and holds the folded pose at 92.
    private const double ClashKickHit=28.0/60, ClashSnap=32.0/60, ClashFall=78.0/60, ClashEnd=1.76;
    private FVector clashContact;
    private const double ClashBootDepth=.86;
    private bool clashFinish;
    private const double ClashLead=.37, ClashPress=.24;
    // Hold the right fists together before chambering the kick.
    private double ClashTime => clashFinish ? labStrikeAge-Math.Clamp(labStrikeAge,0,ClashPress) : labStrikeAge;
    private double ClashDraw => clashFinish ? RampLab(labStrikeAge,-ClashLead,-.15)-RampLab(labStrikeAge,-.15,0) : 0;
    private double ClashPush => clashFinish ? RampLab(labStrikeAge,.025,.19)-RampLab(labStrikeAge,.19,.39) : 0;
    private FRotator clashLook, clashFacing;
    private double clashStartFrame, clashSpacing;
    private double ClashFist => clashFinish
        ? RampLab(ClashTime,-.15,0)-RampLab(ClashTime,.025,.17) : 0;
    private FVector ClashPoint => labManny!.GetSocketLocation("middle_01_r");
    private bool LabClashActive => clashFinish;
    private FVector ClashAxis => MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private double ClashLeg => clashFinish
        ? RampLab(ClashTime,.06,.29)-RampLab(ClashTime,.61,.81) : 0;
    // Midpoint of the actual hip joints, offset to the lower front of the kit.
    private FVector ClashKickPoint => (labManny!.GetSocketLocation("thigh_l")+
        labManny.GetSocketLocation("thigh_r"))*.5+ClashAxis*4-new FVector(0,0,3);
    internal FVector LabKickTarget => clashContact;
    internal float LabKickWind => clashFinish && labImpact==LabImpact.Upper
        ? (float)(1-RampLab(labImpactAge,.055,.205)) : 0;
    private double ClashStretch => RampLab(ClashTime,.32,ClashSnap)-RampLab(ClashTime,.56,.765);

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

    // A rendered-only dip keeps the boot and hips in view. Do not rewrite control rotation,
    // hard-lock aim, or use this offset when testing reach and line of sight.
    private void FrameLabClash()
    {
        if (!clashFinish)
        {
            ClearClashView();
            return;
        }
        EnsureLabImpactCamera();
        double t=ClashTime;
        // Keep the landing in frame through the handoff to physics.
        double down=RampLab(t,.025,.265)-.39*RampLab(t,ClashKickHit,.572)
            +.45*RampLab(t,.79,1.38)-1.06*RampLab(t,1.52,ClashEnd);
        double turn=.85*ClashDraw-.42*ClashPush;
        if (labImpactCamera is not null)
            labImpactCamera.Framing=new FRotator(-34*down+3*ClashStretch,3*turn-2*ClashStretch,
                -4*ClashLeg+3*turn-3*ClashStretch);
    }

    private void ClearClashView()
    {
        if (labImpactCamera is null || !SystemLibrary.IsValid(labImpactCamera)) return;
        labImpactCamera.Framing=default;
        if (labImpact==LabImpact.None) ClearLabImpact();
    }

    private void CancelLabClash()
    {
        if (!clashFinish) return;
        ClearClashView();
        clashFinish=false;
        clashContact=default;
        if (Alive(controller))
        {
            controller!.IgnoreLookInput=false;
            controller.IgnoreMoveInput=false;
            controller.ControlRotation=clashLook;
        }
        labCounterStrike=false;
        labStrikeSide=0;
        if (!Alive(labSentry) || labSentryDown || ExecutingSentry) return;
        IdleLabSentry();
        Tactic(Duel.Recover,.28);
    }

    // The approach has placed the player on the original attacker's fist line.
    private void BeginClashFinish()
    {
        var guard=labSentry!;
        var pawn=player!;
        clashStartFrame=HammerAttack && opponent.PunchSide!=0 ? opponent.DriveContactFrame : 26;
        clashSpacing=Math.Clamp(114-GuardOffset(opponent).Length(),-21,35);
        ClearLabSlip();
        ClearDuel();
        ResetFistString();
        clashLook=controller!.ControlRotation;
        clashFacing=guard.ActorRotation;
        controller.IgnoreLookInput=true;
        controller.IgnoreMoveInput=true;
        pawn.CharacterMovement.StopMovementImmediately();
        pawn.StopJumping();
        opponent.PunchSide=0;
        opponent.Flinch=opponent.PunchTime=0;
        StopHammerWarning();
        labStrikeAge=-ClashLead;
        labStrikeSide=1;
        labGuard=1;
        clashFinish=labCounterStrike=true;
        labManny!.PlayAnimation(labClashClip!.Value!,false);
        labManny.Stop();
        labManny.SetPosition((float)(clashStartFrame/60),false);
        if (labJabAir?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.82f,.82f);
    }

    private void AdvanceClashFinish(double delta)
    {
        double from=ClashTime;
        labStrikeAge+=delta;
        double t=ClashTime;
        if (labSentryDown)
        {
            if (t>=ClashEnd) CancelLabClash();
            return;
        }
        var guard=labSentry!;
        // Clamp to the authored contact pose even if this tick straddles it.
        // Subtract the overshoot so a slower frame doesn't add extra stop.
        if (from<ClashSnap && t>=ClashSnap)
        {
            contactStop=Math.Max(0,.118-(t-ClashSnap));
            labStrikeAge=ClashPress+ClashSnap;
            t=ClashSnap;
        }
        double enter=RampLab(t,-ClashLead,-.035);
        double yaw=MathLibrary.MakeRotFromX(-GuardOffset(opponent)).Yaw-90;
        guard.SetActorRotation(new FRotator(0,clashFacing.Yaw+
            Math.IEEERemainder(yaw-clashFacing.Yaw,360)*enter,0),false);
        double Travel(double age) => -clashSpacing*RampLab(age,-ClashLead,-.02)+12*RampLab(age,.04,.26)-33*RampLab(age,ClashKickHit,ClashKickHit+.40);
        ShiftClashGuard(Travel(t)-Travel(from));
        if (from<-.09 && t>=-.09) StartPunchSleeve(.42f,.90f);
        var aim=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),
            guard.ActorLocation+new FVector(0,0,146));
        controller!.ControlRotation=new FRotator(
            clashLook.Pitch+Math.IEEERemainder(aim.Pitch-clashLook.Pitch,360)*enter,
            clashLook.Yaw+Math.IEEERemainder(aim.Yaw-clashLook.Yaw,360)*enter,0);
        // Frame 36 and frame 60 have the same knuckle and wrist positions.
        double load=clashStartFrame+(26-clashStartFrame)*RampLab(t,-ClashLead,-.15);
        double drive=load+(36-load)*RampLab(t,-.15,0);
        labManny!.SetPosition((float)(t<0 ? drive/60 : 1+t),false);
        if (from<0 && t>=0)
        {
            contactStop=.155;
            StartLabImpact(LabImpact.Clash,1);
            StartLabSparks(ClashPoint,-ClashAxis);
            bodyMotion?.Impulse(1.24);
        }
        if (from<.335 && t>=.335) StartPunchSleeve(.55f,.78f);
        if (from<ClashKickHit && t>=ClashKickHit)
        {
            StartLabImpact(LabImpact.Upper,1);
            bodyMotion?.Impulse(1.26);
        }
        if (from<ClashSnap && t>=ClashSnap) StartLabSparks(ClashKickPoint,new FVector(0,0,1));
        if (t>=ClashFall) DropLabSentry(-ClashAxis);
    }

    private void ApplyLabClashView(ref FVector offset,FVector forward,FVector right)
    {
        double t=ClashTime;
        double thrust=RampLab(t,.30,ClashKickHit)-RampLab(t,.54,.78);
        double open=RampLab(t,ClashKickHit,.64)-RampLab(t,1.36,ClashEnd);
        offset+=forward*(-5*ClashDraw+4*ClashPush-7*ClashLeg+5*thrust-8*open-6*ClashStretch)-right*(6*ClashLeg);
        offset.Z+=-4*ClashLeg-4*thrust;
        bodyEye!.FieldOfView-=(float)(12*(RampLab(t,-ClashLead,-.035)-RampLab(t,0,.32))
            +3*ClashPush+3*thrust-8*open-7*ClashStretch);
    }

    private LabHand PoseLabClash(int side)
    {
        double t=ClashTime;
        double brace=Math.Max(ClashLeg,RampLab(t,.52,.73)-RampLab(t,1.44,ClashEnd));
        if (side<0)
            return new LabHand(new FVector(21+3*brace,14+8*brace+14*ClashStretch,-11-7*brace-6*ClashStretch),.12,0,-1.38,1,0,0);
        double swing=RampLab(t,.17,ClashKickHit)-RampLab(t,.59,.88);
        var cocked=new FVector(20,14,-10)+new FVector(-3,5,-3)*ClashDraw
            +new FVector(-2,12,-6)*brace+new FVector(-4,4,-5)*swing;
        if (ClashFist>0)
        {
            var p=LabRipostePoint(ClashPoint,43);
            var fist=new FVector(30,Math.Clamp(p.Y+5,-15,18),Math.Clamp(p.Z-2,-19,12));
            double reach=ClashFist;
            var wrist=cocked+(fist-cocked)*reach;
            wrist.Z-=4*reach*(1-reach)*(t>0 ? 6 : 2);
            return new LabHand(wrist,.12,0,-1.38+2.40*reach,1,0,0);
        }
        return new LabHand(cocked,0,0,-1.38,1,0,0);
    }

    // Project the contact points through the owner mesh's separate lens.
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
        double t=ClashTime;
        if (ClashFist>0)
        {
            Aim("lowerarm_r","hand_r",ahead-right*(.82-.16*ClashPush)+up*(.32+.07*ClashPush),ClashFist);
            Aim("hand_r","middle_01_r",Joint("hand_r")-Joint("lowerarm_r"),ClashFist);
            Place("upperarm_r","middle_01_r",ClashPoint,43,ClashFist);
        }
        if (ClashLeg<=0) return;

        // Send the boot under the guard while it is still low. Keep the
        // knee down and out of the sightline as the shin swings up.
        double approach=RampLab(t,.08,.30);
        double lift=RampLab(t,.21,.365);
        double phase=Math.Clamp((t-.30)/(ClashKickHit-.30),0,1);
        double snap=phase*phase;
        double follow=RampLab(t,ClashKickHit,ClashSnap);
        double back=RampLab(t,ClashSnap,.75);
        var vertical=new FVector(0,0,1);
        var front=-ClashAxis;
        var lateral=FVector.Cross(vertical,front);
        var line=FVector.Normalize(front-lateral*(.28+.07*snap-.07*back));
        var hinge=FVector.Cross(vertical,line);
        FVector Segment(double degrees)
        {
            double a=degrees*(Math.PI/180);
            return line*Math.Sin(a)-vertical*Math.Cos(a);
        }
        double thigh=19+36*approach+14*lift+12*snap+7*follow-58*back;
        double calf=-9+39*approach+13*lift+27*snap+13*follow-78*back;
        double ankle=44-10*lift-10*snap-8*follow+23*back;
        MatSegment(arms,"thigh_r","calf_r",Segment(thigh),hinge);
        MatSegment(arms,"calf_r","foot_r",Segment(calf),hinge);
        MatSegment(arms,"foot_r","ball_r",Segment(calf+ankle),hinge);

        // The rendered camera looks down during the kick. Anchor the boot
        // along the eye-to-contact ray instead of reprojecting through the
        // level aiming camera, which made the toe appear at the stomach.
        // Track just the first four frames of lift. Release at the pose hold,
        // so the instep cannot follow the rest of the hop or the fall.
        if (t<=ClashSnap) clashContact=ClashKickPoint;
        // The boot points slightly inwards. Its inside edge meets the
        // midline just ahead of the ball, so keep the joint 1.4 cm out.
        var contact=clashContact+lateral*(1.4*snap*(1-back));
        var ball=contact-front*(55*(1-approach)+5*(1-lift)+52*back)
            +lateral*(14*(1-approach)+3*(1-snap)+15*back)
            +vertical*(-59+6*lift+53*snap-73*back);
        var shift=eye+(ball-eye)*ClashBootDepth-Joint("ball_r");
        arms.SetBoneLocationByName("thigh_r",Joint("thigh_r")+shift,space);
    }
}
