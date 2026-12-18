using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // AS_LabUppercutRoll holds at GroundRest until a fresh E. The hips lag the
    // shoulder roll. Only the sentry moves during the knockback.
    private const double GroundRest = .8, GroundRecovery = .90, GroundTravel = 28;
    private const double FirstTug = 2.12, FirstStop = 2.22, FirstReset = 2.37;
    private const double SecondTug = 2.74, SecondStop = 2.93, SecondReset = 3.07, GroundTear = 3.63;
    private const double GroundThrow = GroundTear+1.39, GroundSeconds = GroundThrow+.59;
    private bool GroundExtraction => labPinning && labStunLift;
    private FVector GroundForward => -MathLibrary.GetRightVector(labSentry!.ActorRotation);
    private double GroundBoot => RampLab(labTakeTime,1.49,1.83)-RampLab(labTakeTime,GroundTear+.11,GroundTear+.40);

    // Time the existing back flex to each pull. Pause the shoulders under load,
    // then let them drop before the next grip. The hips stay on the mat.
    private static (double First,double Second,double Final) GroundEffort(double t) => (
        RampLab(t,1.92,FirstTug)-RampLab(t,FirstStop,FirstReset),
        RampLab(t,2.48,SecondTug)-RampLab(t,SecondStop,SecondReset),
        .3*RampLab(t,3.19,3.44)+.7*RampLab(t,3.46,GroundTear));

    private static double GroundBackSample(double t)
    {
        if (t<1.89) return GroundRest+t;
        var (first,second,final) = GroundEffort(t);
        // AS_LabUppercutRoll contains three distinct shoulder flexes after the roll.
        if (t<FirstReset) return t<FirstStop ? 2.69+.24*first : 3.06-.13*first;
        if (t<SecondReset) return t<SecondStop ? 3.14+.25*second : 3.54-.15*second;
        return 3.62+.33*final;
    }

    private static FTransform GroundLever(double t)
    {
        var (first,second,final) = GroundEffort(t);
        // Plate-local -Y is the face normal. Pry one rail higher than the
        // other, reversing leverage on the second attempt. The cables stay taut.
        double rock = first-second;
        var shift = new FVector(6*rock,-8.5*first-13*second-16*final,-1.2*first-3*second-5*final);
        var tilt = FQuat.CreateFromAxisAngle(new FVector(0,0,1),-.36*first+.42*second)
            *FQuat.CreateFromAxisAngle(new FVector(1,0,0),-.15*first-.26*second-.32*final);
        return new FTransform(tilt,shift);
    }

    private void GroundImpact(double strength,float pitch)
    {
        bodyMotion?.Impulse(strength);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.66f,pitch);
    }

    private void AdvanceGroundExtraction(double previous,double t)
    {
        bool Crossed(double at) => previous<at && t>=at;
        if (previous<GroundTear)
            labManny!.SetPosition((float)GroundBackSample(t),false);
        if (Crossed(.48) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.34f,.84f);
        if (Crossed(1.24)) GroundImpact(.78,.67f);
        if (Crossed(1.67) && CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.50f,.82f);
        if (Crossed(1.83)) GroundImpact(.58,.86f);
        if (previous<GroundTear && t>=1.89)
        {
            var lever = GroundLever(t);
            labPlate!.SetRelativeTransform(lever,false,out _,true);
            // The socket and the cables stay attached through both failed pulls.
            PoseLabLeads(lever.Location.Length()>1 ? 0 : 1);
        }
        if ((Crossed(FirstTug) || Crossed(SecondTug)) && CardDropSound is not null)
            UGameplayStatics.PlaySound2D(CardDropSound,.49f,t>=SecondTug ? .65f : .87f);
        if ((Crossed(FirstReset) || Crossed(SecondReset)) && GuardHitSound is not null)
            UGameplayStatics.PlaySound2D(GuardHitSound,.42f,.84f);
        if (Crossed(3.30) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.47f,.67f);
        if (Crossed(GroundTear)) DetachLabCore();
        if (Crossed(GroundTear+.18)) DropLabSentry(labCutForward);
        FinishCoreThrow(previous,t);
    }

    private void FinishCoreThrow(double previous,double t)
    {
        bool Crossed(double at) => previous<at && t>=at;
        if (Crossed(GroundThrow-.08) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.51f,1.17f);
        if (Crossed(GroundThrow+.55) && CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.44f,.68f);
        if (t<GroundSeconds) return;
        LabMessage("Sentry offline");
        EndLabTakedown();
    }

    private void ApplyGroundView(ref FVector offset)
    {
        double t = labTakeTime;
        double age = t-GroundTear;
        double weight = RampLab(t,0,.53)-RampLab(t,GroundThrow+.12,GroundSeconds);
        double roll = RampLab(t,.45,1.24);
        double pull = Math.Sin(roll*Math.PI);
        double slam = Beat(t,1.12,1.25,1.47);
        double stamp = Beat(t,1.70,1.83,1.92);
        // Hold one sight line over the left shoulder until the latch breaks.
        // Moving back with the hands here would cancel their travel on screen.
        double brace = RampLab(t,1.10,1.82)-RampLab(age,.09,.63);
        double snap = Beat(age,.065,.21,.48);
        double stand = .52*RampLab(age,.075,.30)+.48*RampLab(age,.30,.68);
        double inspect = RampLab(age,.28,.74)-RampLab(age,1.14,1.53);
        double toss = Beat(age,1.14,1.39,1.66);
        var close = InCut(8+7*roll-11*brace-8*snap-15*stand,
            -18+5*roll-8*pull-5*brace+6*toss,101+8*pull-8*slam-3*stamp-12*brace+8*snap+51*stand);
        var point = InCut(61+3*roll-5*stamp+6*brace,-15*roll+6*pull,22+10*pull+7*roll+10*brace+17*stand);
        point += (InCut(48,-12,119)-point)*inspect;
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -6*pull+4*slam+3*snap-4*toss;
        aim.Pitch += 3*snap+8*toss;
        aim.Yaw += 12*toss;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var lens = bodyEye!;
        offset = labCutEye+(close-labCutEye)*weight
            -MathLibrary.TransformLocation(lens.AttachParent.GetSocketTransform(lens.AttachSocketName),originalEye);
        lens.FieldOfView = (float)(95-6*weight+4*snap-6*inspect);
        if (t>=GroundTear) CarryExtractedCore(age);
    }

    private void CarryExtractedCore(double t)
    {
        double lift = RampLab(t,0,.165);
        double breakFree = Beat(t,0,.16,.44);
        double settle = RampLab(t,.24,.52);
        double look = RampLab(t,.46,.76);
        double tilt = RampLab(t,.77,1.06);
        double wind = Beat(t,1.03,1.21,1.39);
        double throwArm = Math.Pow(RampLab(t,1.16,1.39),1.5);
        double flight = Math.Max(0,t-1.39);
        var point = InCut(46+6*settle-4*look-24*throwArm-300*flight,
            -15-10*breakFree+3*look+7*wind+45*throwArm+135*flight,
            Math.Max(10,81-5*breakFree+3*settle+35*look-9*wind+29*throwArm+42*flight-490*flight*flight));
        if (KneelingExtraction)
        {
            // A high, close recoil at release. The arms then extend back out
            // for inspection before the right hand flings the panel away.
            point += -labCutForward*(58+27*breakFree)+labCutRight*(6+13*breakFree)
                +new FVector(0,0,16*(1-RampLab(flight,0,.59))+28*breakFree);
        }
        var center = labCutFlash+(point-labCutFlash)*lift;
        var baseRotation = MathLibrary.MakeRotFromXZ(-labCutRight,labCutForward).ToQuaternion;
        var rotation = FQuat.CreateFromAxisAngle(labCutForward,-.08+.21*tilt+1.1*throwArm+8*flight)
            *FQuat.CreateFromAxisAngle(labCutRight,-.57-.45*look+.26*tilt-1.25*throwArm-10*flight)
            *baseRotation;
        if (lift<1) rotation = FQuat.Slerp(labCoreMount!.GetSocketTransform(default).Rotation*GroundLever(GroundTear).Rotation,rotation,lift);
        labPlate!.SetWorldTransform(new FTransform(rotation,center),false,out _,true);
        PoseLabLeads(t/1.6);
        for (int i=0;i<labFuseBars.Count;i++)
            labFuseBars[i].SetVisibility((!KneelingExtraction || i>=labSentryHits) && t<.81+.12*i);
    }

    private static double CoreRelease(int side,double t) =>
        RampLab(t,side<0 ? GroundTear+1 : GroundThrow-.05,side<0 ? GroundTear+1.24 : GroundThrow+.13);

    private double GroundGrip(int side) =>
        RampLab(labTakeTime,side<0 ? .19 : .24,.46)-CoreRelease(side,labTakeTime);

    private FVector CoreRail(int side) =>
        MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(-11.5*side,-3.8,.5));

    private FVector GroundContact(int side)
    {
        double t = labTakeTime;
        var edge = CoreRail(side);
        if (t>=1.68) return edge;
        // Catch the leading shoulder and the hip on the same flank. Hand over
        // to the exposed rails only after the weight tips past the other side.
        var cap = labManny!.GetSocketLocation(side<0 ? "upperarm_l" : "thigh_l");
        double turn = RampLab(t,.48,1.19);
        var contact = cap+labCutRight*((1-2*turn)*4)+new FVector(0,0,6.3);
        if (side>0) contact += labCutForward*14+labCutRight*4;
        double slide = RampLab(t,side<0 ? .84 : 1.04,side<0 ? 1.54 : 1.68);
        return contact+(edge-contact)*slide+new FVector(0,0,10*Math.Sin(slide*Math.PI));
    }

    private LabHand PoseGroundHands(LabHand pose,int side,double t)
    {
        double release = RampLab(t-GroundThrow,side<0 ? -.38 : -.07,side<0 ? -.12 : .10);
        double reach = RampLab(t,.03,.42)-RampLab(t-GroundThrow,side<0 ? -.34 : .03,side<0 ? .08 : .50);
        double clamp = (RampLab(t,.33,.51)-RampLab(t,.96,1.36)+RampLab(t,1.39,1.68))*(1-release);
        double grip = RampLab(t,1.39,1.68)*(1-release);
        var point = LabRipostePoint(KneelingExtraction ? CoreRail(side) : GroundContact(side),42);
        var wrist = new FVector(35,Math.Clamp(point.Y*side+5,2,35),Math.Clamp(point.Z-3,-23,18));
        // Draw the elbows out and back around the planted knuckles. The opposing
        // hand catches the plate while the leading wrist changes its leverage.
        var (first,second,final) = GroundEffort(t);
        double draw = first*(.69-.27*side)+second*(.92+.27*side)
            +final*(1-RampLab(t,GroundTear+.14,GroundTear+.48));
        wrist += new FVector(-8,1,2)*draw;
        wrist += (new FVector(20,32,side<0 ? -18 : 11)-wrist)*release;
        return pose with { Wrist=pose.Wrist+(wrist-pose.Wrist)*reach, Gesture=reach-.52*grip,
            Open=pose.Open*(1-reach)+reach*(1-clamp), Token=.48*grip, Fist=.52*grip,
            Brace=reach*(1-grip) };
    }

    private (FVector Ankle,FVector Ball) GroundBootTargets()
    {
        bodyEye!.GetCameraView(0,out var camera);
        var hip = labManny!.GetSocketLocation("pelvis");
        FVector Place(double along,double across,double sole)
        {
            var end = hip+labCutForward*along+labCutRight*across;
            var top = end+new FVector(0,0,13);
            if (SystemLibrary.LineTraceByChannel(end+new FVector(0,0,42),end,ETraceTypeQuery.TraceTypeQuery1,
                false,labDiscIgnore,EDrawDebugTrace.None,out var hit,true) && hit.Actor==labSentry)
                top = (FVector)hit.ImpactPoint;
            return UGameplayStatics.TransformFirstPersonToWorld(camera,top+new FVector(0,0,sole),false);
        }
        return (Place(-4,8,6.8),Place(11,3,3.2));
    }
}
