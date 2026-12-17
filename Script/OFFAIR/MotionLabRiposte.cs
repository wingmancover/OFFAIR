using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Times in game seconds. The baked knee sequence starts on boot contact.
    private const double StabSeconds = 3.38, GrabAt = .135, TurnEnd = .68, BootAt = 1.07;
    private const double KneelAt = 1.45, CoreAt = 2.06, KnifeOutAt = 2.41, CollapseAt = 2.57;
    private bool labStabbing, labCaughtRight;
    private FVector labBladeTipInPalm;

    private void BeginLabRiposte(FVector direction)
    {
        ClearLabFight();
        labBlockButton.ConsumeHold();
        labCaughtRight = labPunchSide>0;
        labStabbing = true;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        BeginLabExecution(labSentry!,direction);
    }

    private void EndLabRiposte(bool resetting)
    {
        labBlockButton.ConsumeHold();
        labWaitForAimUp = labAimButton.Held;
        if (!resetting && Alive(labSentry))
        {
            if (labTakeTime<CoreAt) CancelLabPin();
            else if (!labSentryDown)
            {
                // If interrupted after contact, returning the knife also cuts power.
                if (labTakeTime<KnifeOutAt) BreakLabFuse();
                DropLabSentry(labCutForward);
            }
        }
        labStabbing = labCaughtRight = false;
    }

    private FVector LabFuseFace => MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(0,-5.4,0));

    private void AdvanceLabRiposte(double previous,double t)
    {
        bool Crossed(double mark) => previous<mark && t>=mark;
        var mesh = labManny!;
        // Let the blocked fist recoil before pushing the lens past it.
        if (t<GrabAt)
        {
            double release = RampLab(t,-.022,GrabAt);
            mesh.SetPosition((float)(labCaughtRight ? .405+.095*release : .5+.42*release),false);
        }
        if (Crossed(GrabAt))
        {
            mesh.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/OFFAIR/MotionLab/AS_LabKneeBuckle.AS_LabKneeBuckle"),false);
            mesh.Stop();
            if (labBlockCue?.Value is { } catchArm) UGameplayStatics.SpawnSound2D(catchArm,.45f,.87f);
        }
        if (t>=GrabAt && previous<CollapseAt)
        {
            // Pivot the opponent away, then keep the root fixed as its knees fold.
            if (previous<TurnEnd)
            {
                double turn = RampLab(t,.165,TurnEnd);
                double drag = Math.Sin(Math.PI*turn);
                double start = new FRotator(labTakePose.Rotation).Yaw;
                double sweep = Math.IEEERemainder(MathLibrary.MakeRotFromX(labCutForward).Yaw-90-start,360);
                if (sweep>0) sweep -= 360;
                labSentry!.SetActorLocationAndRotation(InCut(-10*drag,-9*drag,0),
                    new FRotator(0,start+sweep*turn,0),false,out _,true);
            }
            mesh.SetPosition((float)Math.Clamp(t-BootAt,0,CollapseAt-BootAt),false);
        }
        if (Crossed(.86) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.51f,.84f);
        if (Crossed(BootAt))
        {
            bodyMotion?.Impulse(.87);
            if (labBlockCue?.Value is { } crack) UGameplayStatics.SpawnSound2D(crack,.95f,.69f);
            if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.52f,1.16f);
        }
        if (Crossed(KneelAt) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.79f,.76f);
        if (Crossed(1.88) && labJabAir?.Value is { } swish) UGameplayStatics.SpawnSound2D(swish,.85f,.84f);
        if (Crossed(CoreAt))
        {
            labCoreHit!.CollisionEnabled = ECollisionEnabled.NoCollision;
            StartLabSparks(LabFuseFace,labCutForward);
            bodyMotion?.Impulse(1.15);
            if (labUpperCue?.Value is { } strike) UGameplayStatics.SpawnSound2D(strike,.97f,.89f);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.6f,1.43f);
        }
        if (Crossed(KnifeOutAt))
        {
            BreakLabFuse();
            StartLabSparks(LabFuseFace,labCutForward);
            if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.59f,1.19f);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.54f,.68f);
        }
        if (Crossed(CollapseAt)) DropLabSentry(labCutForward);
        if (t<StabSeconds) return;
        LabMessage("Sentry offline");
        EndLabTakedown();
    }

    private void ApplyLabRiposteView(double t,ref FVector offset)
    {
        double weight = RampLab(t,0,.27)-RampLab(t,2.92,StabSeconds);
        double turn = RampLab(t,.14,.4)-RampLab(t,.4,TurnEnd);
        double low = RampLab(t,.62,.95)-RampLab(t,1.21,1.57);
        double stomp = RampLab(t,.945,BootAt)-RampLab(t,BootAt,1.24);
        double kneel = RampLab(t,BootAt,KneelAt);
        double floorHit = RampLab(t,1.35,KneelAt)-RampLab(t,KneelAt,1.64);
        double load = RampLab(t,1.54,1.88)-RampLab(t,1.88,CoreAt);
        double drive = RampLab(t,1.88,CoreAt)-RampLab(t,2.31,2.49);
        double shock = RampLab(t,CoreAt,2.105)-RampLab(t,2.105,2.25);
        double pull = RampLab(t,2.31,2.49)-RampLab(t,2.49,2.72);
        double fall = RampLab(t,2.46,3.13);
        // Leave both knees in frame for the landing before driving back in.
        double wide = RampLab(t,1.105,1.495)-RampLab(t,1.625,1.946);
        var close = InCut(-87+7*turn+8*stomp+13*drive-5*load-11*pull-21*wide,
            -6-12*turn+11*low+4*drive-32*wide,151-13*low-8*stomp-36*kneel-7*floorHit-6*drive+5*pull-12*wide);
        var point = InCut(46*fall,-5*turn+11*low,139-78*low-(49*kneel+37*wide)*(1-low)-65*fall);
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -8*turn+4*low-7*stomp+4*floorHit-4*load+3*drive-6*shock+5*pull;
        aim.Pitch += 2.6*shock-3*stomp-2*floorHit+2*pull;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var parent = bodyEye!.AttachParent;
        var origin = MathLibrary.TransformLocation(parent.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        double move = RampLab(t,GrabAt,.335)-RampLab(t,2.92,StabSeconds);
        offset = labCutEye+(close-labCutEye)*move-origin;
        bodyEye.FieldOfView = (float)(95-weight*(9-6*low+5*kneel+5*drive-5*shock-4*pull-18*wide));
    }

    // Match the projected socket through the world camera and first-person lens.
    private FVector LabRipostePoint(FVector world,double depth)
    {
        var view = controller!.ControlRotation;
        var ray = world-bodyEye!.GetSocketLocation(default);
        double z = Math.Max(12,FVector.Dot(ray,MathLibrary.GetForwardVector(view)));
        double scale = depth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
            / (z*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
        return new FVector(depth,FVector.Dot(ray,MathLibrary.GetRightVector(view))*scale,
            FVector.Dot(ray,MathLibrary.GetUpVector(view))*scale);
    }

    // Only the owner's skinned leg moves. The world capsule stays behind the
    // sentry. The next pose copy removes the offset, including on interruption.
    private void PoseLabStomp()
    {
        var mesh = movingArms;
        double t = labTakeTime;
        if (mesh is null || !posingArms || t<=.68 || t>=1.52) return;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => mesh.GetBoneLocationByName(bone,space);
        void Aim(FName bone,FName end,FVector direction)
        {
            var from = FVector.Normalize(Joint(end)-Joint(bone));
            var to = FVector.Normalize(direction);
            var turn = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (turn.Length()<.0001) return;
            var rotation = new FQuat(mesh.GetBoneRotationByName(bone,space));
            mesh.SetBoneRotationByName(bone,new FRotator(FQuat.Normalize(turn)*rotation),space);
        }

        double raise = RampLab(t,.68,.94)-RampLab(t,1.19,1.52);
        double extend = RampLab(t,.92,BootAt);
        var hip = Joint("thigh_r");
        var foot = Joint("foot_r");
        var knee = Joint("calf_r");
        double upper = (hip-knee).Length(), lower = (knee-foot).Length();
        if (upper<1 || lower<1) return;
        var view = controller!.ControlRotation;
        // calf_r is the actual knee joint. Aim just behind it and drive the sole
        // down with the first part of the buckle rather than sweeping across both legs.
        var joint = labManny!.GetSocketLocation("calf_r")-labCutForward*5;
        var target = LabRipostePoint(joint,110);
        var boot = FVector.Normalize(labCutForward-labCutRight*.21+new FVector(0,0,.12));
        var planted = bodyEye!.GetSocketLocation(default)+view.ToQuaternion.RotateVector(target)-boot*10;
        var load = hip+labCutRight*22+labCutForward*39+new FVector(0,0,10);
        var ankle = load+(planted-load)*extend;
        var reach = foot+(ankle-foot)*raise-hip;
        var axis = FVector.Normalize(reach);
        double length = Math.Clamp(reach.Length(),Math.Abs(upper-lower)+.1,upper+lower-.2);
        double along = (upper*upper-lower*lower+length*length)/(2*length);
        var pole = labCutForward+labCutRight*(.49-.2*extend)+new FVector(0,0,1);
        var bend = FVector.Normalize(pole-axis*FVector.Dot(pole,axis));
        var thigh = axis*along+bend*Math.Sqrt(Math.Max(0,upper*upper-along*along));
        var toe = FVector.Normalize(Joint("ball_r")-foot);
        Aim("thigh_r","calf_r",thigh);
        Aim("calf_r","foot_r",axis*length-thigh);
        Aim("foot_r","ball_r",toe*(1-raise)+boot*raise);
    }

    private LabHand PoseLabRiposte(LabHand pose,int side)
    {
        double t = labTakeTime;
        if (side<0)
        {
            // Snag the near shoulder, release for the kick, brace it again for the thrust.
            double turn = RampLab(t,0,GrabAt)-RampLab(t,.515,.72);
            double brace = RampLab(t,1.6,1.884)-RampLab(t,2.33,2.57);
            double reach = turn+brace;
            if (reach<=0) return pose;
            double sweep = Math.Sin(Math.PI*RampLab(t,.165,.62));
            var catchPoint = InCut(-9-9*sweep,-17+10*sweep,149-7*sweep);
            var back = labManny!.GetSocketLocation("spine_05")-labCutRight*16-labCutForward*5+new FVector(0,0,8);
            var target = LabRipostePoint(turn>0 ? catchPoint : back,39);
            var hand = new FVector(32,Math.Clamp(5-target.Y,6,26),Math.Clamp(target.Z+1,-16,6));
            var wrist = pose.Wrist+(new FVector(18,11,-5)-pose.Wrist)*(1-RampLab(t,0,GrabAt));
            return pose with { Wrist=wrist+(hand-wrist)*reach, Gesture=.78*reach, Brace=.94*reach,
                Open=pose.Open*(1-reach)+reach*(.86-.55*turn-.12*brace), Fist=0 };
        }

        double tuck = RampLab(t,0,.27)-RampLab(t,1.35,1.63);
        double wind = RampLab(t,1.52,1.86)-RampLab(t,2.45,2.73);
        double drive = RampLab(t,1.89,CoreAt)-RampLab(t,2.335,2.5);
        double push = RampLab(t,CoreAt,2.12)-RampLab(t,2.285,2.43);
        double free = RampLab(t,2.49,2.96);
        var wristStart = new FVector(24,13,-7)+new FVector(0,17,-15)*tuck;
        var ready = wristStart+(new FVector(21,21,-9)-wristStart)*wind;
        var palm = FQuat.Slerp(new FRotator(18,-28,16).ToQuaternion,BladeRestPalm,tuck);
        palm = FQuat.Slerp(palm,new FRotator(-17,-33,9).ToQuaternion,wind);
        if (drive>0)
        {
            // No change to the forward grip. Drive from the elbow, with the point
            // pinned to the actual face of the module through its recoil.
            var strike = new FRotator(-23-6*push,-34+5*push,11).ToQuaternion;
            var contact = LabRipostePoint(LabFuseFace,55+9*push)-strike.RotateVector(labBladeTipInPalm);
            ready += (contact-ready)*drive;
            palm = FQuat.Slerp(palm,strike,drive);
        }
        return pose with { Wrist=ready+(BladeRestWrist-ready)*free, Token=1, Open=0, Fist=0,
            PistolPalm=FQuat.Slerp(palm,BladeRestPalm,free) };
    }
}
