using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Seconds on the crouched F timeline. The two front finishers use their own clocks.
    private const double ExecuteSeconds = 4.5, BraceAt = .97, TearAt = 1.40, ThrowAt = 3.82;
    private bool RearExtraction => ExecutingSentry && !labPinning && !labStabbing;
    private double RearClamp => RampLab(labTakeTime,.26,.43)-RampLab(labTakeTime,TearAt,TearAt+.18);
    private double RearLoad => RampLab(labTakeTime,BraceAt,TearAt-.11)-RampLab(labTakeTime,TearAt-.11,TearAt+.06);

    private void AdvanceRearExtraction(double previous,double t)
    {
        bool Crossed(double at) => previous<at && t>=at;
        void Cue(int index,float volume,float pitch)
        {
            if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[index],volume,pitch);
        }
        if (Crossed(.62) && CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.45f,.8f);
        if (Crossed(BraceAt)) Cue(4,.45f,.72f);
        // Load the chassis about the soles. Release the tilt into the first step.
        if (t>=BraceAt && previous<TearAt+.24)
        {
            double lean = RampLab(t,BraceAt,TearAt+.02)-RampLab(t,TearAt+.02,TearAt+.24);
            var tilt = new FRotator(0,0,3.8*lean);
            labSentry!.SetActorLocationAndRotation(labCutOrigin,
                new FRotator(labTakePose.Rotation*tilt.ToQuaternion),false,out _,true);
        }
        if (Crossed(TearAt))
        {
            DetachLabCore();
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/OFFAIR/MotionLab/AS_LabStagger.AS_LabStagger"),false);
            labManny.Stop();
        }
        double age = t-TearAt;
        if (age>=0 && !labSentryDown)
        {
            labManny!.SetPosition((float)Math.Min(age,.94),false);
            if (Crossed(TearAt+.32)) Cue(0,.51f,.91f);
            if (Crossed(TearAt+.68)) Cue(1,.58f,.78f);
            if (age>=.94) DropLabSentry(labCutForward);
        }
        if (Crossed(ThrowAt-.08)) Cue(5,.46f,1.13f);
        if (Crossed(ThrowAt+.57) && CardDropSound is not null)
            UGameplayStatics.PlaySound2D(CardDropSound,.4f,.71f);
        if (t<ExecuteSeconds) return;
        LabMessage("Sentry offline");
        EndLabTakedown();
    }

    private void ApplyRearView(ref FVector offset)
    {
        double t = labTakeTime;
        double weight = RampLab(t,0,.40)-RampLab(t,3.96,ExecuteSeconds);
        double lift = RampLab(t,.55,BraceAt)-RampLab(t,TearAt+.05,1.88);
        double push = RampLab(t,1.22,1.56);
        double snap = Beat(t,1.33,1.51,1.84);
        // Follow the first landing before the chassis leaves the near foreground.
        double track = .78*RampLab(t,1.43,1.82)+.22*RampLab(t,1.82,2.47);
        double wide = RampLab(t,1.44,1.72)-RampLab(t,1.95,2.47);
        double inspect = RampLab(t,2.52,3.06)-RampLab(t,3.62,4.06);
        double toss = Beat(t,3.55,3.88,4.17);
        var close = InCut(-73+6*RearLoad-24*push-5*snap,-5-6*lift+4*push+5*toss,
            149-4*RearLoad+5*snap-6*push);
        var point = InCut(108*track,3*lift+8*snap,137-12*lift-72*track-7*wide);
        var look = InCut(-49,8,109);
        point += (look-point)*inspect;
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -4*lift-2*RearLoad+6*snap+2*inspect-4*toss;
        aim.Pitch += 2.6*snap-2*Beat(t,2.27,2.42,2.59)+3*toss;
        aim.Yaw += 7*toss;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var lens = bodyEye!;
        offset = labCutEye+(close-labCutEye)*weight
            -MathLibrary.TransformLocation(lens.AttachParent.GetSocketTransform(lens.AttachSocketName),originalEye);
        lens.FieldOfView = (float)(95-7*weight-3*RearLoad+6*snap+9*wide-6*inspect);
        if (t>=TearAt) CarryRearCore(t);
    }

    // The same panel stays in the hand. Its flight is in the saved cut frame,
    // independent of camera recovery and of how far behind the guard F was pressed.
    private void CarryRearCore(double t)
    {
        double pull = RampLab(t,TearAt,1.64);
        double recover = RampLab(t,1.64,1.98);
        double lift = RampLab(t,2.55,3.08);
        double turn = RampLab(t,3.04,3.48);
        double dip = Beat(t,3.4,3.61,ThrowAt);
        double flick = Math.Pow(RampLab(t,3.57,ThrowAt),1.6);
        double flight = Math.Max(0,t-ThrowAt);
        var held = InCut(-61+14*recover-4*lift-23*flick-315*flight,
            36-6*recover-23*lift+3*turn+41*flick+84*flight,
            Math.Max(12,103-11*recover+19*lift-7*dip+28*flick+60*flight-490*flight*flight));
        var center = labCutFlash+(held-labCutFlash)*pull;
        var tilt = new FRotator(27-16*recover+10*lift-20*turn+58*flick+490*flight,
            MathLibrary.MakeRotFromX(labCutForward).Yaw-90+16-9*lift+37*flick+210*flight,
            -12+10*recover+32*lift-12*turn-51*flick-340*flight);
        var rotation = FQuat.Slerp(labCoreMount!.GetSocketTransform(default).Rotation,tilt.ToQuaternion,pull);
        labPlate!.SetWorldTransform(new FTransform(rotation,center),false,out _,true);
        PoseLabLeads((t-TearAt)/1.65);
        for (int i=0;i<labFuseBars.Count;i++)
            labFuseBars[i].SetVisibility(i>=labFuseBars.Count-CoreLamps && t<3.06+.13*i);
    }

    private LabHand PoseRearHands(LabHand pose,int side)
    {
        double t = labTakeTime;
        if (side<0)
        {
            double press = RampLab(t,.02,.39);
            double free = RampLab(t,TearAt,TearAt+.37);
            double reach = press-RampLab(t,1.73,2.11);
            var cap = LabRipostePoint(labManny!.GetSocketLocation("upperarm_l"),44);
            var wrist = new FVector(36-13*free,Math.Clamp(6-cap.Y,8,24)+7*free,
                Math.Clamp(cap.Z+4,-10,20)-13*free);
            return pose with { Wrist=pose.Wrist+(wrist-pose.Wrist)*reach, Gesture=reach, Brace=reach,
                Open=pose.Open*(1-reach)+reach*(1-RearClamp), Fist=0, Token=0 };
        }
        double approach = RampLab(t,.15,.58);
        double depart = RampLab(t,ThrowAt,4.28);
        double hold = approach-depart;
        double loose = RampLab(t,ThrowAt-.055,ThrowAt+.075);
        double grip = RampLab(t,.49,.65)*(1-loose);
        double swing = RampLab(t,3.56,ThrowAt+.08);
        var target = LabRipostePoint(RearHandle(),42);
        var right = new FVector(35-16*swing,Math.Clamp(target.Y+6,7,36),
            Math.Clamp(target.Z-1,-26,21));
        right += (new FVector(12,39,13)-right)*swing;
        return pose with { Wrist=pose.Wrist+(right-pose.Wrist)*hold, Gesture=hold-.54*grip,
            Open=pose.Open*(1-hold)+hold*(1-grip), Token=.46*grip, Fist=.54*grip, Brace=0 };
    }

    // Resolve two points on the moving lower back. The boot's toe joint sits
    // closer to its sole than the ankle does. Keep this separate from knee strikes.
    private (FVector Ankle,FVector Ball) RearBootTargets()
    {
        var lens = bodyEye!;
        var eye = lens.GetSocketLocation(default);
        var view = controller!.ControlRotation;
        double scale = lens.EnableFirstPersonScale ? Math.Max(.01,lens.FirstPersonScale) : 1;
        var spine = labManny!.GetSocketLocation("spine_03");
        var line = spine+labCutRight*(1.5-FVector.Dot(spine-labCutOrigin,labCutRight));
        FVector Place(double below,double shell,double sole)
        {
            var end = line-new FVector(0,0,below);
            var contact = end-labCutForward*shell;
            if (SystemLibrary.LineTraceByChannel(end-labCutForward*38,end,ETraceTypeQuery.TraceTypeQuery1,
                false,labDiscIgnore,EDrawDebugTrace.None,out var hit,true) && hit.Actor==labSentry)
                contact = (FVector)hit.ImpactPoint;
            // Once the guard has stepped out of reach, let the heel fall away.
            double separation = Math.Max(0,FVector.Dot(contact-labCutOrigin,labCutForward)-(5-below*.35));
            var joint = contact-labCutForward*(sole+separation);
            double depth = FVector.Dot(joint-eye,MathLibrary.GetForwardVector(view))/scale;
            return eye+view.ToQuaternion.RotateVector(LabRipostePoint(joint,depth));
        }
        return (Place(17.5,16,6.8),Place(2,13,3.2));
    }

    private FVector RearHandle() =>
        MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(-6.6,-7,0));
}
