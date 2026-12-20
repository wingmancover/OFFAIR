using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Times in game seconds. The baked knee sequence starts on boot contact.
    private const double GrabAt = .135, GripAt = .28, YankAt = .57, ShoveAt = .92, TurnEnd = 1.14;
    private const double BootAt = TurnEnd+.39, KneelAt = BootAt+.38, CoreAt = BootAt+.99;
    private const double TorqueOne = CoreAt+.34, TorqueTwo = CoreAt+.78;
    private const double PullAt = CoreAt+1.045, KnifeOutAt = PullAt+.09, CollapseAt = KnifeOutAt+.16;
    private const double StabSeconds = CollapseAt+.81;
    private bool labStabbing;
    private UStaticMeshComponent? labHeldBlade;
    private TStrongObjectPtr<UMaterialInterface>? labInsertionFinish;
    private UMaterialInstanceDynamic? labInsertion;
    private FVector labBladeTipInPalm, labBladeAxisInPalm;

    private static double Beat(double t,double start,double peak,double end) =>
        RampLab(t,start,peak)-RampLab(t,peak,end);

    private static double ShoulderPull(double t) => RampLab(t,.39,YankAt)-RampLab(t,.695,ShoveAt);
    private static double ShoulderPush(double t) => Beat(t,.69,ShoveAt,TurnEnd);
    private static double CrossBodyReach(double t) => 1-RampLab(t,.39,ShoveAt+.02);
    private static double BladeDrive(double t) => RampLab(t,CoreAt-.185,CoreAt)-RampLab(t,KnifeOutAt,KnifeOutAt+.14);
    // Distance in mesh-local cm. Keep the intersection fixed while the actual
    // blade travels through the panel and the hand closes on the guard.
    private static double Insertion(double t) => 8.8*(RampLab(t,CoreAt,CoreAt+.086)-RampLab(t,PullAt,KnifeOutAt));
    // Opposing twists, each with a short stop under load before unwinding.
    private static double BladeTorque(double t) =>
        RampLab(t,CoreAt+.18,TorqueOne)-RampLab(t,TorqueOne+.10,CoreAt+.575)
        -RampLab(t,CoreAt+.61,TorqueTwo)+RampLab(t,TorqueTwo+.11,PullAt);

    private void BeginLabRiposte(FVector direction)
    {
        ClearLabFight();
        labBlockButton.ConsumeHold();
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
        labStabbing = false;
    }

    private FVector LabFuseFace => MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(0,-5.85,0));

    private void AdvanceLabKneeEntry(double previous,double t)
    {
        bool Crossed(double mark) => previous<mark && t>=mark;
        var mesh = labManny!;
        // Both standing executions start from the same staggered pose.
        if (t<GrabAt)
            mesh.SetPosition((float)(.17*(1-RampLab(t,0,GrabAt))),false);
        if (Crossed(GrabAt) || Crossed(BootAt))
        {
            var clip = t<BootAt ? "AS_LabLeftShoulderTurn" : "AS_LabKneeBuckle";
            mesh.PlayAnimation(StaticLoadObject<UAnimSequence>($"/Game/OFFAIR/MotionLab/{clip}.{clip}"),false);
            mesh.Stop();
        }
        if (t>=GrabAt && previous<CollapseAt)
        {
            // The hand first takes up the slack, then drives the grabbed shoulder
            // across the body. Let the feet finish the turn after the shove.
            if (previous<TurnEnd)
            {
                double pull = ShoulderPull(t), shove = ShoulderPush(t);
                double turn = .07*RampLab(t,.56,.71)+.93*RampLab(t,.725,TurnEnd);
                double start = new FRotator(labTakePose.Rotation).Yaw;
                double sweep = Math.IEEERemainder(MathLibrary.MakeRotFromX(labCutForward).Yaw-90-start,360);
                bool rear = PinFromBehind;
                if (!rear && sweep<0) sweep += 360;
                var root = rear ? InCut(-17*pull+7*shove,3*pull,0) : InCut(-26*pull+10*shove,-14*pull+3*shove,0);
                labSentry!.SetActorLocationAndRotation(root,
                    new FRotator(0,start+sweep*turn,0),false,out _,true);
            }
            // Hold the upright knees through both twists. Re-use the baked
            // shoulder recoil, then play the original slump on extraction.
            double sample = t<BootAt ? Math.Min(t,1.5) : Math.Min(t-BootAt,1.16);
            if (t>CoreAt+.17)
                sample = 1.16-.105*Math.Abs(BladeTorque(t-.04))+.34*RampLab(t,PullAt-.04,CollapseAt);
            mesh.SetPosition((float)sample,false);
        }
        if (Crossed(GripAt) && labBlockCue?.Value is { } grab) UGameplayStatics.SpawnSound2D(grab,.55f,.77f);
        if (Crossed(YankAt-.06) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.44f,.73f);
        if (Crossed(ShoveAt-.08) && labJabAir?.Value is { } shoveAir) UGameplayStatics.SpawnSound2D(shoveAir,.68f,.78f);
        if (Crossed(BootAt-.21) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.51f,.84f);
        if (Crossed(BootAt))
        {
            bodyMotion?.Impulse(.87);
            if (labBlockCue?.Value is { } crack) UGameplayStatics.SpawnSound2D(crack,.95f,.69f);
            if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.52f,1.16f);
        }
        if (Crossed(KneelAt) && MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.79f,.76f);
    }

    private void AdvanceLabRiposte(double previous,double t)
    {
        bool Crossed(double mark) => previous<mark && t>=mark;
        if (previous<KnifeOutAt && t>=CoreAt)
            labInsertion?.SetScalarParameterValue("InsertionCm",(float)Insertion(t));
        AdvanceLabKneeEntry(previous,t);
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
        double kick = RampLab(t,TurnEnd-.09,BootAt-.08)-RampLab(t,BootAt+.05,KneelAt+.06);
        double stomp = Beat(t,BootAt-.125,BootAt,BootAt+.17);
        double kneel = RampLab(t,BootAt,KneelAt);
        double floorHit = Beat(t,KneelAt-.10,KneelAt,KneelAt+.19);
        double wind = Beat(t,KneelAt+.01,CoreAt-.185,CoreAt+.04);
        double shock = Beat(t,CoreAt,CoreAt+.04,CoreAt+.185);
        double pull = Beat(t,PullAt,KnifeOutAt+.07,CollapseAt+.19);
        double fall = RampLab(t,KnifeOutAt+.05,CollapseAt+.56);
        // Keep a high, continuous sight line. Let the head fall through the
        // frame. The thrust comes from the shoulders without a zoom or dive.
        double step = RampLab(t,TurnEnd-.12,BootAt+.17);
        double height = Math.Max(167,labCutEye.Z-labCutOrigin.Z);
        var close = InCut(-87-9*yank+7*shove+26*step-4*pull,
            -8-3*yank+4*shove+12*kick-5*step-4*wind+1.5*shock,height);
        var point = InCut(56*fall-10*yank,-7*yank+6*shove+9*kick+3*wind,
            142-72*kick-(60*kneel+67*fall)*(1-kick));
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -5*yank+5*shove+2*kick-5*stomp+2*floorHit-4*wind+3*shock+4*pull+1.8*BladeTorque(t);
        aim.Pitch += 1.8*wind-2.5*shock-2*stomp-1.2*floorHit+2*pull;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var parent = bodyEye!.AttachParent;
        var origin = MathLibrary.TransformLocation(parent.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        double move = RampLab(t,GrabAt,.335)-RampLab(t,CollapseAt+.35,StabSeconds);
        offset = labCutEye+(close-labCutEye)*move-origin;
        bodyEye.FieldOfView = (float)(95-4*weight);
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

    // The view mesh normally renders in front of the world. Put only the gripping
    // arm at the depth of the shell so the shoulder can occlude the curled fingers.
    // The next pose copy restores the chain, including on interruption.
    private void SeatLabGrip(double weight,bool handle=false)
    {
        if (weight<=0) return;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        var arms = movingArms!;
        var lens = bodyEye!;
        var eye = lens.GetSocketLocation(default);
        var view = controller!.ControlRotation;
        var ahead = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        var up = MathLibrary.GetUpVector(view);
        double scale = lens.EnableFirstPersonScale ? lens.FirstPersonScale : 1;
        if (scale<.01) return;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        var cap = labManny!.GetSocketLocation("upperarm_l");
        double across = RearExtraction || PinFromBehind ? 0 : CrossBodyReach(labTakeTime);
        // Lead with the open fingers. Settle the heel of the palm on the cap
        // before the shoulder is pulled, then brace against its nearer slope.
        double land = RearExtraction ? RearClamp : RampLab(labTakeTime,GripAt-.045,.39);
        double seat = RearExtraction ? 1 : RampLab(labTakeTime,ShoveAt-.1,TurnEnd);
        var point = cap+up*(9.7+3.2*(1-land)-.45*seat)
            -ahead*(5.6+1.7*seat)+right*(1.2*across-.65*seat);
        if (KneelingExtraction)
            point = PinContact(handle ? 1 : -1,point);
        else if (GroundExtraction)
            point = GroundContact(handle ? 1 : -1);
        else if (handle)
        {
            // Follow the rotating handle, keeping the heel of the hand outside the housing.
            point = RearHandle()+labPlate!.GetSocketTransform(default).Rotation.RotateVector(new FVector(-4.35,.4,1.5));
        }
        else if (RearExtraction)
            point += labCutForward*3.5+labCutRight*1.1+up*.8;
        FName upperBone = handle ? "upperarm_r" : "upperarm_l";
        FName lowerBone = handle ? "lowerarm_r" : "lowerarm_l";
        FName handBone = handle ? "hand_r" : "hand_l";
        FName knuckle = handle ? "middle_01_r" : "middle_01_l";
        double depth = FVector.Dot(point-eye,ahead)/scale;
        var grip = eye+view.ToQuaternion.RotateVector(LabRipostePoint(point,depth));
        var pivot = Joint(knuckle);
        // Extend the forearm along local X toward the contact while
        // keeping the elbow away from the lens and the hand at character scale.
        var upper = arms.GetBoneScaleByName(upperBone,space);
        var lower = arms.GetBoneScaleByName(lowerBone,space);
        var hand = arms.GetBoneScaleByName(handBone,space);
        double thickness = 1.09/scale;
        double length = Math.Max(thickness,depth/Math.Max(20,FVector.Dot(pivot-eye,ahead)));
        arms.SetBoneScaleByName(upperBone,upper*(1+(thickness-1)*weight),space);
        var stretch = new FVector(lower.X*length,lower.Y*thickness,lower.Z*thickness);
        arms.SetBoneScaleByName(lowerBone,lower+(stretch-lower)*weight,space);
        arms.SetBoneScaleByName(handBone,hand*(1+(1.05/scale-1)*weight),space);
        var target = pivot+(grip-pivot)*weight;
        arms.SetBoneLocationByName(upperBone,Joint(upperBone)+(target-Joint(knuckle)),space);
    }

    // Only the owner's skinned leg moves. The world capsule stays behind the
    // sentry. The next pose copy removes the offset, including on interruption.
    private void PoseLabStomp()
    {
        var mesh = movingArms;
        double t = labTakeTime;
        bool brace = RearExtraction || GroundExtraction;
        if (mesh is null || !posingArms || !LabBlueKick && (GroundExtraction ? GroundBoot<=0 :
            RearExtraction ? t<=.53 || t>=1.97 : t<=TurnEnd || t>=KneelAt+.07)) return;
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
        if (LabBlueKick)
        {
            raise=LabKickWeight;
            extend=RampLab(labStrikeAge,.06,.19)-RampLab(labStrikeAge,.24,.41);
        }
        else if (GroundExtraction)
        {
            raise = GroundBoot;
            extend = GroundBoot;
        }
        else if (RearExtraction)
        {
            raise = RampLab(t,.53,.86)-RampLab(t,1.61,1.97);
            extend = RampLab(t,.74,BraceAt)-RampLab(t,TearAt+.085,1.82);
        }
        var hip = Joint("thigh_r");
        var foot = Joint("foot_r");
        var knee = Joint("calf_r");
        double upper = (hip-knee).Length(), lower = (knee-foot).Length();
        if (upper<1 || lower<1) return;
        var view = controller!.ControlRotation;
        var toe = FVector.Normalize(Joint("ball_r")-foot);
        var original = new FQuat(mesh.GetBoneRotationByName("foot_r",space));
        var drive=LabBlueKick ? MathLibrary.GetRightVector(labSentry!.ActorRotation)*-1 : labCutForward;
        var right=LabBlueKick ? FVector.Cross(new FVector(0,0,1),drive) : labCutRight;
        var load = hip+right*22+drive*39+new FVector(0,0,10);
        FVector planted, boot;
        if (LabBlueKick)
        {
            boot=FVector.Normalize(drive-right*.52+new FVector(0,0,.18));
            var point=labStrikeAge<.19 ? LabJointPoint : labSparkOrigin;
            planted=bodyEye!.GetSocketLocation(default)+view.ToQuaternion.RotateVector(LabRipostePoint(point,90))-boot*11;
        }
        else if (brace)
        {
            load += new FVector(0,0,19);
            var targets = GroundExtraction ? GroundBootTargets() : RearBootTargets();
            planted = targets.Ankle;
            var shoe = targets.Ball-planted;
            boot = FVector.Normalize(shoe);
            // Match the rendered depth, not just the screen position. Scale
            // the whole leg uniformly so both the shin and boot stay attached.
            double ratio = shoe.Length()/Math.Max(1,(Joint("ball_r")-foot).Length());
            double factor = 1+(ratio-1)*extend;
            mesh.SetBoneScaleByName("thigh_r",mesh.GetBoneScaleByName("thigh_r",space)*factor,space);
            upper *= factor;
            lower *= factor;
        }
        else
        {
            // Aim behind the actual knee and drive the sole down with the buckle.
            var joint = labManny!.GetSocketLocation("calf_r")-labCutForward*5;
            var target = LabRipostePoint(joint,110);
            boot = FVector.Normalize(labCutForward-labCutRight*.21+new FVector(0,0,.12));
            planted = bodyEye!.GetSocketLocation(default)+view.ToQuaternion.RotateVector(target)-boot*10;
        }
        var ankle = load+(planted-load)*extend;
        var reach = foot+(ankle-foot)*raise-hip;
        var axis = FVector.Normalize(reach);
        double length = Math.Clamp(reach.Length(),Math.Abs(upper-lower)+.1,upper+lower-.2);
        if (brace && reach.Length()>length)
            mesh.SetBoneLocationByName("thigh_r",hip+axis*(reach.Length()-length),space);
        double along = (upper*upper-lower*lower+length*length)/(2*length);
        var pole = GroundExtraction ? labCutRight*.32-labCutForward*1.12-new FVector(0,0,.35)
            : brace ? labCutRight+new FVector(0,0,.35)
            : drive+right*(.49-.2*extend)+new FVector(0,0,1);
        var bend = FVector.Normalize(pole-axis*FVector.Dot(pole,axis));
        var thigh = axis*along+bend*Math.Sqrt(Math.Max(0,upper*upper-along*along));
        Aim("thigh_r","calf_r",thigh);
        Aim("calf_r","foot_r",axis*length-thigh);
        if (brace)
        {
            // Lock roll as well as the toe direction. The sole faces into the
            // chassis even when the crouched player's initial heading is oblique.
            var rest = MathLibrary.MakeRotFromXZ(toe,new FVector(0,0,1)).ToQuaternion;
            var press = MathLibrary.MakeRotFromXZ(boot,GroundExtraction ? new FVector(0,0,1) : -labCutForward).ToQuaternion;
            var rotation = FQuat.Slerp(original,press*FQuat.Inverse(rest)*original,raise);
            mesh.SetBoneRotationByName("foot_r",new FRotator(rotation),space);
        }
        else Aim("foot_r","ball_r",toe*(1-raise)+boot*raise);
    }

    private LabHand PoseLabRiposte(LabHand pose,int side)
    {
        double t = labTakeTime;
        if (side<0)
        {
            // Reach across to the sentry's left shoulder, pull it back toward the
            // player's left elbow, then keep the palm on that cap until extraction.
            double reach = RampLab(t,0,GripAt)-RampLab(t,KnifeOutAt+.015,CollapseAt+.145);
            if (reach<=0) return pose;
            double squeeze = RampLab(t,GripAt-.025,.39);
            double yank = ShoulderPull(t), shove = ShoulderPush(t);
            double across = PinFromBehind ? 0 : CrossBodyReach(t);
            var shoulder = labManny!.GetSocketLocation("upperarm_l");
            var contact = shoulder-labCutForward*3+new FVector(0,0,6);
            double depth = 45-15*yank+2*shove+3*across;
            var target = LabRipostePoint(contact,depth);
            var hand = new FVector(depth-8+2*across,Math.Clamp(4+2*yank+across-target.Y,-12,28),
                Math.Clamp(target.Z+1.5*across,-18,36));
            var wrist = pose.Wrist+(new FVector(18,11,-5)-pose.Wrist)*(1-RampLab(t,0,GrabAt));
            double grip = squeeze*reach*(.05+.035*yank+.035*Math.Abs(BladeTorque(t)));
            return pose with { Wrist=wrist+(hand-wrist)*reach, Gesture=reach-grip, Brace=reach,
                Open=pose.Open*(1-reach)+reach*(1-squeeze+.12*across), Fist=grip };
        }

        // Keep the knife low until the left hand has pinned the shoulder.
        // The right elbow winds back past the screen edge and then drives in.
        double tuck = RampLab(t,0,.32)-RampLab(t,KneelAt-.24,KneelAt+.07);
        double wind = Beat(t,KneelAt-.04,CoreAt-.185,CoreAt+.04);
        double drive = BladeDrive(t);
        double push = RampLab(t,CoreAt,CoreAt+.06)-RampLab(t,PullAt-.04,KnifeOutAt);
        double free = RampLab(t,KnifeOutAt+.14,CollapseAt+.39);
        var wristStart = new FVector(24,13,-7)+new FVector(2,21,-14)*tuck;
        var ready = wristStart+(new FVector(16,30,-14)-wristStart)*wind;
        var palm = FQuat.Slerp(new FRotator(18,-28,16).ToQuaternion,BladeRestPalm,tuck);
        palm = FQuat.Slerp(palm,new FRotator(-23,-38,7).ToQuaternion,wind);
        if (drive>0)
        {
            // Push through the impact plane with the original forward grip.
            var strike = new FRotator(-23-6*push,-34+5*push,11).ToQuaternion;
            // Roll around the bayonet's longitudinal axis, not the forearm.
            strike *= FQuat.CreateFromAxisAngle(labBladeAxisInPalm,BladeTorque(t)*.635-.28*push);
            var entry = labBladeTipInPalm-labBladeAxisInPalm*(labInsertion is null ? 0 : 1.14*Insertion(t));
            var contact = LabRipostePoint(LabFuseFace,51+5*push)-strike.RotateVector(entry);
            ready += (contact-ready)*drive;
            ready += new FVector(-2,1,5)*(4*drive*(1-drive));
            palm = FQuat.Slerp(palm,strike,drive);
        }
        return pose with { Wrist=ready+(BladeRestWrist-ready)*free, Token=1, Open=0, Fist=0,
            PistolPalm=FQuat.Slerp(palm,BladeRestPalm,free) };
    }
}
