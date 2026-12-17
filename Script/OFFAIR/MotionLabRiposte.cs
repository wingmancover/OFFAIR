using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Times in game seconds. The baked knee sequence starts on boot contact.
    private const double GrabAt = .135, GripAt = .25, YankAt = .425, ShoveAt = .65, TurnEnd = .90;
    private const double BootAt = TurnEnd+.39, KneelAt = BootAt+.38, CoreAt = BootAt+.99;
    private const double TorqueOne = CoreAt+.285, TorqueTwo = CoreAt+.615;
    private const double PullAt = CoreAt+.8, KnifeOutAt = PullAt+.1, CollapseAt = KnifeOutAt+.16;
    private const double StabSeconds = CollapseAt+.81;
    private bool labStabbing, labCaughtRight;
    private UStaticMeshComponent? labHeldBlade;
    private TStrongObjectPtr<UMaterialInterface>? labInsertionFinish;
    private UMaterialInstanceDynamic? labInsertion;
    private FVector labBladeTipInPalm, labBladeAxisInPalm;

    private static double Beat(double t,double start,double peak,double end) =>
        RampLab(t,start,peak)-RampLab(t,peak,end);

    private static double ShoulderPull(double t) => Beat(t,GripAt,YankAt,ShoveAt);
    private static double ShoulderPush(double t) => Beat(t,YankAt,ShoveAt,TurnEnd);
    private static double BladeDrive(double t) => RampLab(t,CoreAt-.16,CoreAt)-RampLab(t,KnifeOutAt,KnifeOutAt+.14);
    // Distance in mesh-local cm. Keep the intersection fixed while the actual
    // blade travels through the panel and the hand closes on the guard.
    private static double Insertion(double t) => 8.8*(RampLab(t,CoreAt,CoreAt+.086)-RampLab(t,PullAt,KnifeOutAt));
    // Opposing twists, each with a short stop under load before unwinding.
    private static double BladeTorque(double t) =>
        RampLab(t,CoreAt+.13,TorqueOne)-RampLab(t,TorqueOne+.055,CoreAt+.465)
        -RampLab(t,CoreAt+.465,TorqueTwo)+RampLab(t,TorqueTwo+.055,PullAt);

    private void BeginLabRiposte(FVector direction)
    {
        ClearLabFight();
        labBlockButton.ConsumeHold();
        labCaughtRight = labPunchSide>0;
        labStabbing = true;
        if (labInsertionFinish?.Value is { } finish)
            labInsertion = labHeldBlade!.CreateDynamicMaterialInstance(0,finish);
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
        if (labHeldBlade is { } blade && SystemLibrary.IsValid(blade))
            blade.SetMaterial(0,blade.StaticMesh.GetMaterial(0));
        labInsertion = null;
        labStabbing = labCaughtRight = false;
    }

    private FVector LabFuseFace => MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(0,-5.85,0));

    private void AdvanceLabRiposte(double previous,double t)
    {
        bool Crossed(double mark) => previous<mark && t>=mark;
        var mesh = labManny!;
        if (previous<KnifeOutAt && t>=CoreAt)
            labInsertion?.SetScalarParameterValue("InsertionCm",(float)Insertion(t));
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
        }
        if (t>=GrabAt && previous<CollapseAt)
        {
            // The hand first takes up the slack, then drives the grabbed shoulder
            // across the body. Let the feet finish the turn after the shove.
            if (previous<TurnEnd)
            {
                double pull = ShoulderPull(t), shove = ShoulderPush(t);
                double turn = .14*RampLab(t,GripAt,YankAt)+.86*RampLab(t,YankAt,TurnEnd);
                double start = new FRotator(labTakePose.Rotation).Yaw;
                double sweep = Math.IEEERemainder(MathLibrary.MakeRotFromX(labCutForward).Yaw-90-start,360);
                if (sweep>0) sweep -= 360;
                labSentry!.SetActorLocationAndRotation(InCut(-23*pull+7*shove,-10*pull+5*shove,0),
                    new FRotator(0,start+sweep*turn,0),false,out _,true);
            }
            // Hold the upright knees through both twists. Re-use the baked
            // shoulder recoil, then play the original slump on extraction.
            double sample = Math.Clamp(t-BootAt,0,1.16);
            if (t>CoreAt+.17)
                sample = 1.16-.105*Math.Abs(BladeTorque(t-.04))+.34*RampLab(t,PullAt-.04,CollapseAt);
            mesh.SetPosition((float)sample,false);
        }
        if (Crossed(GripAt) && labBlockCue?.Value is { } grab) UGameplayStatics.SpawnSound2D(grab,.55f,.77f);
        if (Crossed(ShoveAt-.08) && labJabAir?.Value is { } shoveAir) UGameplayStatics.SpawnSound2D(shoveAir,.68f,.78f);
        if (Crossed(BootAt-.21) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.51f,.84f);
        if (Crossed(BootAt))
        {
            bodyMotion?.Impulse(.87);
            if (labBlockCue?.Value is { } crack) UGameplayStatics.SpawnSound2D(crack,.95f,.69f);
            if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.52f,1.16f);
        }
        if (Crossed(KneelAt) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.79f,.76f);
        if (Crossed(CoreAt-.18) && labJabAir?.Value is { } swish) UGameplayStatics.SpawnSound2D(swish,.85f,.84f);
        if (Crossed(CoreAt))
        {
            labCoreHit!.CollisionEnabled = ECollisionEnabled.NoCollision;
            // An impact scar belongs to this sentry and disappears on respawn.
            SentryPart(labPlate!,new(0,-5.85,0),new(4.8,.46,3.6),labFuseMaterials.Dark,labShellShape);
            StartLabSparks(LabFuseFace,labCutForward);
            bodyMotion?.Impulse(1.15);
            if (labUpperCue?.Value is { } strike) UGameplayStatics.SpawnSound2D(strike,.97f,.89f);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.6f,1.43f);
        }
        if (Crossed(TorqueOne) || Crossed(TorqueTwo))
        {
            bool last = Crossed(TorqueTwo);
            bodyMotion?.Impulse(last ? .65 : .45);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,last ? .59f : .43f,last ? .76f : .96f);
            if (last) StartLabSparks(LabFuseFace,labCutForward);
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
        double weight = RampLab(t,0,.27)-RampLab(t,CollapseAt+.35,StabSeconds);
        double yank = ShoulderPull(t), shove = ShoulderPush(t);
        double low = RampLab(t,TurnEnd-.06,BootAt-.12)-RampLab(t,BootAt+.14,KneelAt+.12);
        double stomp = Beat(t,BootAt-.125,BootAt,BootAt+.17);
        double kneel = RampLab(t,BootAt,KneelAt);
        double floorHit = Beat(t,KneelAt-.10,KneelAt,KneelAt+.19);
        double load = Beat(t,CoreAt-.51,CoreAt-.16,CoreAt);
        double drive = BladeDrive(t), torque = BladeTorque(t);
        double shock = Beat(t,CoreAt,CoreAt+.045,CoreAt+.19);
        double pull = Beat(t,PullAt,PullAt+.18,PullAt+.41);
        double fall = RampLab(t,KnifeOutAt+.05,CollapseAt+.56);
        // Stay at eye level. The player follows the knees with their gaze,
        // then lunges horizontally over the shoulder instead of kneeling too.
        double wide = RampLab(t,BootAt+.035,KneelAt+.045)-RampLab(t,KneelAt+.175,CoreAt-.13);
        var close = InCut(-87-6*yank+12*shove+8*stomp+25*drive-9*load-13*pull-21*wide,
            -6-6*yank+7*shove+11*low+4*drive-29*wide+2*torque,167-3*stomp-2*shock);
        var point = InCut(46*fall-13*yank,-8*yank+6*shove+11*low,139-78*low-(49*kneel+37*wide)*(1-low)-65*fall);
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -7*yank+6*shove+4*low-7*stomp+4*floorHit-4*load+3*drive-6*shock+5*pull+3*torque;
        aim.Pitch += 2.6*shock-3*stomp-2*floorHit+2*pull;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var parent = bodyEye!.AttachParent;
        var origin = MathLibrary.TransformLocation(parent.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        double move = RampLab(t,GrabAt,.335)-RampLab(t,CollapseAt+.35,StabSeconds);
        offset = labCutEye+(close-labCutEye)*move-origin;
        bodyEye.FieldOfView = (float)(95-weight*(9-6*low+5*kneel+15*drive-5*shock-4*pull-18*wide));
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
        if (mesh is null || !posingArms || t<=TurnEnd || t>=KneelAt+.07) return;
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

        double raise = RampLab(t,TurnEnd,BootAt-.13)-RampLab(t,BootAt+.12,KneelAt+.07);
        double extend = RampLab(t,BootAt-.15,BootAt);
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
            double catchArm = RampLab(t,0,GripAt-.035)-RampLab(t,ShoveAt-.03,TurnEnd);
            double brace = RampLab(t,KneelAt+.10,CoreAt-.14)-RampLab(t,KnifeOutAt-.02,CollapseAt);
            double reach = catchArm+brace;
            if (reach<=0) return pose;
            double closed = RampLab(t,GripAt-.07,GripAt+.025)-RampLab(t,ShoveAt-.07,ShoveAt+.065);
            double yank = ShoulderPull(t), shove = ShoulderPush(t);
            // The opponent's right shoulder starts on screen left and crosses
            // the midline as we pull. Let the actual socket lead the hand.
            var shoulder = labManny!.GetSocketLocation(catchArm>0 ? "upperarm_r" : "upperarm_l");
            var contact = shoulder-labCutForward*4+new FVector(0,0,5);
            double depth = 40-11*yank+3*shove-3*brace;
            var target = LabRipostePoint(contact,depth);
            var hand = new FVector(depth-7,Math.Clamp(5.4+yank-2.4*brace-target.Y,-4,28),Math.Clamp(target.Z-1.8*closed,-18,8));
            var wrist = pose.Wrist+(new FVector(18,11,-5)-pose.Wrist)*(1-RampLab(t,0,GrabAt));
            double squeeze = .30*closed+.14*brace;
            return pose with { Wrist=wrist+(hand-wrist)*reach, Gesture=reach-squeeze, Brace=.95*reach,
                Open=pose.Open*(1-reach)+reach*(1-.81*closed-.64*brace), Fist=squeeze };
        }

        double tuck = RampLab(t,0,.27)-RampLab(t,KneelAt-.1,KneelAt+.18);
        double wind = RampLab(t,KneelAt+.07,CoreAt-.18)-RampLab(t,KnifeOutAt+.04,CollapseAt+.16);
        double drive = BladeDrive(t);
        double push = RampLab(t,CoreAt,CoreAt+.06)-RampLab(t,PullAt-.04,KnifeOutAt);
        double free = RampLab(t,KnifeOutAt+.14,CollapseAt+.39);
        var wristStart = new FVector(24,13,-7)+new FVector(0,17,-15)*tuck;
        var ready = wristStart+(new FVector(20,24,-8)-wristStart)*wind;
        var palm = FQuat.Slerp(new FRotator(18,-28,16).ToQuaternion,BladeRestPalm,tuck);
        palm = FQuat.Slerp(palm,new FRotator(-17,-33,9).ToQuaternion,wind);
        if (drive>0)
        {
            // Push through the impact plane with the original forward grip.
            var strike = new FRotator(-23-6*push,-34+5*push,11).ToQuaternion;
            // Roll around the bayonet's longitudinal axis, not the forearm.
            strike *= FQuat.CreateFromAxisAngle(labBladeAxisInPalm,BladeTorque(t)*.58-.23*push);
            var entry = labBladeTipInPalm-labBladeAxisInPalm*(labInsertion is null ? 0 : 1.14*Insertion(t));
            var contact = LabRipostePoint(LabFuseFace,54+4*push)-strike.RotateVector(entry);
            ready += (contact-ready)*drive;
            palm = FQuat.Slerp(palm,strike,drive);
        }
        return pose with { Wrist=ready+(BladeRestWrist-ready)*free, Token=1, Open=0, Fist=0,
            PistolPalm=FQuat.Slerp(palm,BladeRestPalm,free) };
    }
}
