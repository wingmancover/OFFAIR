using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private USceneComponent? labReaderView, labRangeView, labTokenView;
    private float labInspect, labRaise, labEquip, labTime;
    private readonly Dictionary<AActor,UStaticMeshComponent> labBackLights = new();

    private TStrongObjectPtr<UTexture2D>? labEdge;
    internal UTexture2D? LabEdge => labEdge?.Value;
    internal float LabShade => RemoteActive || bodyMotion is null ? 0 : .55f*(float)SmoothLab(labBlend);

    // A small, bilinearly filtered alpha mask. Generate it once for the test stage only.
    private static UTexture2D MakeLabEdge()
    {
        const int size = 128, header = 18;
        var tga = new byte[header + size*size*4];
        tga[2] = 2; // uncompressed BGRA
        tga[12] = tga[14] = size;
        tga[16] = 32;
        tga[17] = 8;
        for (int row=0; row<size; row++)
        for (int col=0; col<size; col++)
        {
            double x = 2.0*col/(size-1)-1, y = 2.0*row/(size-1)-1;
            double radius = Math.Sqrt(x*x*x*x + y*y*y*y);
            tga[header + (row*size+col)*4 + 3] = (byte)Math.Round(255*RampLab(radius,.30,1.36));
        }
        return RenderingLibrary.ImportBufferAsTexture2D(tga);
    }

    private void BuildLabProps(UCameraComponent lens)
    {
        labEdge = new TStrongObjectPtr<UTexture2D>(MakeLabEdge());
        labSignalBand = new TStrongObjectPtr<UTexture2D>(MakeSignalBand());
        labClashRay = new TStrongObjectPtr<UTexture2D>(MakeClashRay());
        labWheelSheet = new TStrongObjectPtr<UTexture2D>(MakeLabWheel());
        var ball = ((AStaticMeshActor)LabDrones[0]).StaticMeshComponent.StaticMesh;
        var dark = ((AStaticMeshActor)LabReceiver).StaticMeshComponent.GetMaterial(0);
        var ivory = ((AStaticMeshActor)LabDrones[0]).StaticMeshComponent.GetMaterial(0);
        var amber = ((AStaticMeshActor)LabRelay).StaticMeshComponent.GetMaterial(0);
        labFuseMaterials = (dark,amber,ivory);
        labShellShape = ball;
        var mint = PlayerTracerMaterial;
        var red = GuardTracerMaterial;

        USceneComponent HandAnchor(string socket)
        {
            var anchor = player!.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
            USceneComponent parent = movingArms is not null ? movingArms : lens;
            anchor.AttachToComponent(parent,new FName(socket),
                EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,
                EAttachmentRule.SnapToTarget,false);
            return anchor;
        }
        UStaticMeshComponent Detail(AActor owner, FVector center, FVector size, UMaterialInterface material,
            bool round = false, USceneComponent? anchor = null, double pitch = 0, UStaticMesh? shape = null, double yaw = 0)
        {
            bool firstPerson = anchor is not null;
            var mesh = owner.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity, part =>
            {
                part.Mobility = EComponentMobility.Movable;
                part.CollisionEnabled = ECollisionEnabled.NoCollision;
                part.CastShadow = false;
                part.DisallowNanite = true;
                part.SetStaticMesh(shape ?? (round ? ball : FeedbackShape));
                part.SetMaterial(0,material);
                if (!firstPerson) return;
                part.OnlyOwnerSee = true;
                part.VisibleInRayTracing = false;
                part.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.FirstPerson;
            });
            mesh.AttachToComponent(anchor ?? owner.RootComponent,default,EAttachmentRule.SnapToTarget,
                EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,false);
            var rotation = new FRotator(pitch,yaw,0);
            if (firstPerson)
            {
                var local = new FTransform(rotation,center,size * .01);
                mesh.SetRelativeTransform(local,false,out _,true);
                AddLabWorldDetail(anchor,mesh,local);
            }
            else
            {
                var basis = owner.ActorTransform.Rotation;
                mesh.SetWorldTransform(new FTransform(basis * rotation.ToQuaternion,
                    owner.ActorLocation + basis.RotateVector(center),size * .01),false,out _,true);
            }
            return mesh;
        }

        foreach (var bot in LabDrones)
        {
            Detail(bot,new(-26,0,0),new(48,76,67),dark,true);
            Detail(bot,new(-41,0,0),new(24,48,48),red,true);
            Detail(bot,new(-48,0,0),new(16,35,35),dark,true);
            Detail(bot,new(-54,0,0),new(8,19,19),amber,true);
            Detail(bot,new(-57,3,3),new(4,6,6),ivory,true);
            Detail(bot,new(39,0,0),new(10,37,37),dark,true);
            labBackLights[bot] = Detail(bot,new(44,0,0),new(3,18,6),mint);
            foreach (int side in new[]{-1,1})
            {
                Detail(bot,new(1,side*39,0),new(23,15,47),dark,true);
                Detail(bot,new(1,side*44,0),new(17,10,34),ivory,true);
            }
            Detail(bot,new(0,0,41),new(18,12,14),red,true);
        }
        foreach (var cell in LabCells)
        {
            Detail(cell,new(0,0,16),new(66,56,4),ivory);
            for (int index=-1; index<=1; index++)
            {
                Detail(cell,new(-33,index*13,1),new(4,7,19),mint);
                Detail(cell,new(0,index*13,19),new(47,6,3),mint);
            }
        }

        void Receiver(AActor owner, USceneComponent anchor, double scale)
        {
            void Part(FVector pos,FVector size,UMaterialInterface ink,bool curved=false) =>
                Detail(owner,pos*scale,size*scale,ink,curved,anchor);
            Part(new(0,0,0),new(3.8,10,14),ivory);
            Part(new(-1.95,0,.1),new(.4,9.2,12.9),dark);
            Part(new(-2.2,0,3.2),new(.3,7.9,4.3),mint);
            for (int i=0;i<6;i++)
                Part(new(-2.4,-2.9+i*1.13,2.4),new(.1,.52,1.1+i*.32),dark);
            Part(new(-2.5,1.7,-2.8),new(2.4,3.8,3.8),ivory,true);
            Part(new(-3.4,1.7,-2.8),new(.7,2.45,2.45),amber,true);
            for (int i=0;i<4;i++)
                Part(new(-2.27,-2.2,-1.8-i*.66),new(.36,2.6,.28),ivory);
            Part(new(0,-3.4,8.05),new(1.2,1.2,2.2),dark);
            labSignalTip = Detail(owner,new FVector(0,-3.4,9.25)*scale,new FVector(1.1,1.1,.6)*scale,amber,anchor:anchor);
        }
        Detail(LabReceiver,new(-12,0,0),new(4,60,36),ivory);
        Detail(LabReceiver,new(-14,0,0),new(3,54,32),dark);
        Detail(LabReceiver,new(-16,-8,3),new(3,26,14),mint);
        Detail(LabReceiver,new(-17,15,1),new(8,17,17),ivory,true);
        Detail(LabReceiver,new(-21,15,1),new(3,9,9),amber,true);
        Detail(LabReceiver,new(0,0,20),new(18,48,4),ivory);
        Detail(LabReceiver,new(-2,-15,25),new(12,14,10),dark,true);
        Detail(LabReceiver,new(-6,-16,27),new(5,6,6),mint,true);
        Detail(LabUnlock,new(-23,0,0),new(6,69,25),ivory);
        Detail(LabUnlock,new(-26,0,0),new(4,38,12),amber);
        // Reuse two owner-only OFFAIR cells. No map actors, physics bodies or collectible drops.
        USceneComponent CellModel(UMaterialInterface band)
        {
            var cell = player!.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
            cell.AttachToComponent(lens,default,EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,
                EAttachmentRule.SnapToTarget,false);
            void Panel(FVector pos, FVector size, UMaterialInterface ink) =>
                Detail(player!,pos,size,ink,anchor:cell);
            Panel(default,new(2.8,2.18,8.4),dark);
            Panel(new(0,0,-3.87),new(4.25,3.03,.91),ivory);
            Panel(new(0,0,-4.28),new(4.3,3.08,.24),band);
            Panel(new(0,0,3.81),new(2.84,2.23,.44),ivory);
            Panel(new(-1.42,0,.24),new(.14,1.64,5.42),ivory);
            Panel(new(-1.52,0,.24),new(.12,1.23,4.91),dark);
            for (int i=0;i<3;i++)
                Panel(new(-1.59,0,1.72-1.4*i),new(.08,.88,.77),band);
            foreach (int side in new[]{-1,1})
            {
                Panel(new(.21,1.10*side,0),new(2.05,.12,5.91),ivory);
                Panel(new(.92,1.18*side,0),new(.4,.08,5.91),band);
            }
            cell.SetVisibility(false,true);
            return cell;
        }
        labFallingCell = CellModel(amber);
        labFreshCell = CellModel(mint);
        labPuckPalm = HandAnchor("hand_l");
        BuildLabPuck(player!,labPuckPalm,true);
        labPuckPalm.SetVisibility(false,true);
        labReaderView = HandAnchor("hand_l");
        Receiver(player!,labReaderView,.85);
        labRangeView = HandAnchor("hand_r");
        labTokenView = HandAnchor("hand_r");
        var hush = StaticLoadObject<UStaticMesh>("/Game/OFFAIR/MotionLab/SM_LabHush.SM_LabHush");
        LoadLabContacts();
        LoadLabGuardClips();
        labHeartCue = new TStrongObjectPtr<USoundBase>(
            StaticLoadObject<USoundBase>("/Game/OFFAIR/MotionLab/S_LabHeartbeat.S_LabHeartbeat"));
        labHushCue = new TStrongObjectPtr<USoundBase>(
            StaticLoadObject<USoundBase>("/Game/OFFAIR/MotionLab/S_LabHush.S_LabHush"));
        Detail(LabUnlock,new(-5,-17,28),FVector.One*170,hush.GetMaterial(0),shape:hush,yaw:90);
        Detail(player!,default,FVector.One*100,hush.GetMaterial(0),anchor:labRangeView,shape:hush);
        // Both views use the same tip-pivot asset. The authored cube supplies only the stage reference.
        var signal = StaticLoadObject<UStaticMesh>("/Game/OFFAIR/MotionLab/SM_LabBayonet.SM_LabBayonet");
        var world = ((AStaticMeshActor)LabDisc).StaticMeshComponent;
        world.SetStaticMesh(signal);
        world.SetMaterial(0,signal.GetMaterial(0));
        world.CastShadow = false;
        labHeldBlade = Detail(player!,new(16.5,.50,.07),FVector.One*100,signal.GetMaterial(0),anchor:labTokenView,shape:signal);
        // Only the source material can outlive the pawn. The dynamic instance
        // belongs to its mesh and is released on every exit from the finisher.
        labInsertionFinish = new TStrongObjectPtr<UMaterialInterface>(
            StaticLoadObject<UMaterialInterface>("/Game/OFFAIR/MotionLab/M_LabEmbeddedBlade.M_LabEmbeddedBlade"));
        PrepareLabFlight();
        HideLabProps();
    }

    private void HideLabProps()
    {
        CancelLabThrow();
        ResetLabSwitch();
        labPistolFeedback = labInspect = labRaise = labEquip = 0;
        CancelLabSignal();
        labReaderView?.SetVisibility(false,true);
        labPuckPalm?.SetVisibility(false,true);
        labRangeView?.SetVisibility(false,true);
        labTokenView?.SetVisibility(false,true);
    }

    private void PoseLabProps(float delta)
    {
        if (RemoteActive || labReaderView is null) { HideLabProps(); return; }
        labTime += delta;
        labInspect = Math.Max(0,labInspect - delta);
        bool busy = CarryingLabSentry || labClimbing || labTakeTarget is not null || LabSliding;
        if (LabThrowing && (busy || !LabMeleeEquipped)) CancelLabThrow();
        if (busy) labCasting = false;
        bool free = !busy && !LabThrowing && !LabNeedsBothHands;
        if (LabHoldingCamera) labInspect = 0;
        bool showReader = free && !labCasting && LabLinked && (labInspect > 0 || LabScanning);
        labRaise = !free ? 0 : Math.Clamp(labRaise + (showReader ? 1 : -1)*delta*5,0,1);
        if (!labCasting)
        {
            bool ready = LabHoldingCamera && free && !showReader && labRaise<=.12;
            labPuckRaise = ready ? Math.Min(1,labPuckRaise+delta*7) : 0;
        }
        // The signal key only occupies the left hand.
        if (busy)
        {
            if (LabSwitching) labEquip = 0;
            ResetLabSwitch();
        }
        else TickLabSwitch(delta);
        bool showTool = (!busy || labStepOver || labStabbing) && LabHandHasProp && labHoldTime<.23;
        labEquip = Math.Clamp(labEquip + (showTool ? 1 : -1)*delta*6,0,1);
        if (LabTool != 3 || !showTool) labPistolFeedback = 0;
    }

    // HideLabProps also resets the loadout animation, so never use it to stow gear briefly.
    private void ShowLabHandProps()
    {
        if (RemoteActive || labReaderView is null) return;
        bool draw = movingArms is not null;
        labPuckPalm?.SetVisibility(draw && (labCasting ? labCastTime<PuckRelease : labPuckRaise>.08),true);
        labReaderView.SetVisibility(draw && labRaise>.12,true);
        bool visible = draw && !CarryingLabSentry && labDraw > .08 && labEquip > .12;
        labRangeView!.SetVisibility(labHandTool==3 && HasGun && visible,true);
        labTokenView!.SetVisibility(labHandTool==2 && LabDiscReady && visible && !LabClashActive && !HammerHands,true);
    }

    // Resolve each prop once in its hand socket's local space. The solved mesh owns all motion after that.
    private bool labLeftBound, labRightBound;
    private void BindLabProp(FName hand, int side, FVector forward, FVector inward, FVector across)
    {
        bool left = side < 0;
        if (left ? labLeftBound : labRightBound) return;
        var anchor = left ? labReaderView : labTokenView;
        if (anchor is null || movingArms is null) return;
        var inverse = FQuat.Inverse(new FQuat(movingArms.GetBoneRotationByName(hand,EBoneSpaces.WorldSpace)));
        FVector Local(FVector direction) => inverse.RotateVector(direction);
        var origin = left ? forward*6.5 + inward*4.9 + across*2.1
            : forward*8.1 + inward*3.3 + across*3.1;
        // Bayonet local +X points to the tip. Point the sharpened +Y edge
        // along the knuckles and the toothed spine back toward the wrist.
        var angle = left ? MathLibrary.MakeRotFromXZ(Local(forward),Local(across))
            : MathLibrary.MakeRotFromXZ(Local(across+forward*.34),Local(-inward+forward*.28));
        var grip = new FTransform(angle,Local(origin),left ? FVector.One : new FVector(1.14,1,1));
        anchor.SetRelativeTransform(grip,false,out _,true);
        (left ? labWorldReader : labWorldBlade)?.SetRelativeTransform(grip,false,out _,true);
        if (left)
        {
            labLeftBound = true;
            var cast = MathLibrary.MakeRotFromXZ(Local(inward),Local(across));
            // Seat the back plate against the left palm, below the line of the knuckles.
            var mount = new FTransform(cast,Local(forward*5.92+inward*2.22-across*.36),FVector.One*.695);
            labPuckPalm?.SetRelativeTransform(mount,false,out _,true);
            labWorldPuck?.SetRelativeTransform(mount,false,out _,true);
        }
        else
        {
            var palm = MathLibrary.MakeRotFromXZ(Local(forward),Local(across)).ToQuaternion;
            labBladeAxisInPalm = FQuat.Inverse(palm).RotateVector(angle.ToQuaternion.RotateVector(new FVector(1,0,0)));
            labBladeTipInPalm = FQuat.Inverse(palm).RotateVector(
                Local(origin)+angle.ToQuaternion.RotateVector(new FVector(16.5*1.14,.50,.07)));
            var mount = palm * FQuat.Inverse(LabPistolPalm);
            var seat = palm.RotateVector(LabHushSeat);
            // Center of the front face of SM_LabHush, in its authored local frame.
            labHushLightLocal = seat + mount.RotateVector(new FVector(25.75,0,6.15));
            var gripHush = new FTransform(mount,seat,FVector.One);
            labRangeView!.SetRelativeTransform(gripHush,false,out _,true);
            labWorldHush?.SetRelativeTransform(gripHush,false,out _,true);
            labRightBound = true;
        }
    }

    // Level idle on SK_OA_View, measured in the view frame before the arm solve.
    private static readonly (FQuat Upper, FQuat Lower) LabLeftArmRest =
        (new FRotator(-70.85,-61.84,-1.21).ToQuaternion, new FRotator(-58.90,-8.26,-50.58).ToQuaternion);
    private static readonly (FQuat Upper, FQuat Lower) LabRightArmRest =
        (new FRotator(76.22,-96.06,-169.03).ToQuaternion, new FRotator(60.29,-172.42,118.15).ToQuaternion);

    // Camera-local wrist targets in cm. The two-bone solver still enforces the character's reach.
    private readonly record struct LabHand(FVector Wrist, double Pitch, double Open, double Brace,
        double Fist, double Reader, double Token, double Gesture = 0, FQuat PistolPalm = default);

    private LabHand LabArmPose(FirstPersonMotion motion, int side)
    {
        if (CarryingLabSentry) return PoseLabCarryArm(side);
        var pose = LabBaseArmPose(motion,side);
        if (HammerHands) return PoseHammerArm(side);
        if (LabClashActive) return PoseLabClash(side);
        if (side<0)
        {
            if (labCasting) return PoseLabCast(pose);
            if (labPuckRaise>0)
            {
                double hold = SmoothLab(labPuckRaise);
                var wrist = LabPuckReadyWrist;
                return pose with { Wrist = pose.Wrist+(wrist-pose.Wrist)*hold,
                    Pitch = .16, Brace = .28, Fist = 0, Open = 0, Reader = hold, Gesture = hold };
            }
            if (labRaise>0 && !LabNeedsBothHands) return pose;
        }
        if (labStepOver)
        {
            // Counter the leading left knee with a short right-arm drive, keeping the grip.
            double t = LabCrossPhase;
            double reach = Math.Sin(Math.Tau*t)*side;
            double lift = Math.Sin(Math.PI*t);
            double carry = side>0 && LabHandHasProp ? .5 : 1;
            pose = pose with { Wrist=pose.Wrist+new FVector(7*reach,3*lift,5*reach-2*lift)*carry };
        }
        if (labGuard>0) return PoseLabFight(pose,side);
        return side > 0 ? PoseLabSwitch(pose) : pose;
    }

    private LabHand LabBaseArmPose(FirstPersonMotion motion, int side)
    {
        static FVector Blend(FVector from, FVector to, double amount) => from + (to-from)*amount;
        double low = SmoothLab(labBlend);
        double run = motion.Run * (1-low);
        double walk = RampLab(motion.Drive,0,.55);
        double swing = -side * Math.Sin(motion.Phase - .21);
        double rise = -side * Math.Sin(motion.Phase - .55);
        double breath = .28 * Math.Sin(labTime*2.35 + side*.17);
        var idle = new FVector(24,25,-25+breath);
        var stride = new FVector(28+6*swing,22-2.8*swing,-17.4+4*rise+breath);
        var pump = new FVector(26+7.6*swing,21-4*swing,-16.5+7.2*rise);
        var sneak = new FVector(31+2.6*swing*walk,20+side*1.1-1.3*swing*walk,
            -14.6+side*.45+1.6*rise*walk+breath);
        var wrist = Blend(Blend(Blend(idle,stride,walk),pump,run),sneak,low);
        double pitch = .12 + .07 * rise * walk + run * (.11 + .05*rise) - .15*low;
        double open = .26 + .36*low - .24*run;
        double brace = 0;
        if (LabSliding)
        {
            double slide = Math.Sin(Math.PI*labSlideTime/.58);
            wrist = Blend(wrist,side < 0 ? new(33,16,-9) : new(20,27,-20),slide);
            brace = .75*slide;
        }
        if (side > 0 && labHandTool == 3 && HasGun && labEquip > 0 && !LabSliding && (!labClimbing || labStepOver) && labTakeTarget is null)
            return PoseLabPistol(wrist,pitch,open,run,low,walk,swing,rise,breath);
        double hold = side < 0 ? labRaise : labEquip;
        double reader = side < 0 ? SmoothLab(labRaise) : 0;
        double token = side > 0 && labHandTool == 2 && LabDiscReady ? SmoothLab(labEquip) : 0;
        double action = Math.Sin(labAction/.28*Math.PI);
        if (hold > 0)
        {
            double focus = token > 0 ? SmoothLab(labFocus) : 0;
            var target = reader > 0 ? new FVector(31,20.5,-9.5)
                : token > 0 ? BladeRestWrist
                : new FVector(31,18,-15);
            if (reader + token > 0)
            {
                target += new FVector(.55*swing*walk,-.6*swing*walk,breath+.65*rise*walk)*(1-.76*focus);
                pitch += (.06-pitch)*(reader+token);
            }
            wrist = Blend(wrist,target,SmoothLab(hold));
            open *= 1-hold;
        }
        if (side < 0) wrist = Blend(wrist,new(41,8,-7),action*(1-reader));
        double fist = RampLab(run,.08,.78)*(1-SmoothLab(hold))*(1-action);
        if (labClimbing && !labStepOver)
        {
            // Lead hand reaches first. Arms carry the weight, sweep past the rim and recover.
            double t = LabCrossPhase;
            double delay = side > 0 ? (labVault ? .09 : .05) : 0;
            double press = RampLab(t,.25+delay,.61);
            double release = RampLab(t,.54+delay,.82);
            double reach = RampLab(t,delay,.24+delay) - RampLab(t,.68,.99);
            var palm = new FVector(34,16+side,labVault ? -7 : -3);
            palm = Blend(palm,new(29,18,labVault ? -13 : -12),press);
            palm = Blend(palm,new(20,27,-22),release);
            wrist = Blend(wrist,palm,reach);
            brace = reach;
            fist *= 1-reach;
            open += (.96-open)*reach;
            pitch += (-.04-.15*press-pitch)*reach;
        }
        if (labStabbing) return PoseLabRiposte(new LabHand(wrist,pitch,open,brace,fist,reader,token),side);
        if (ExecutingSentry) return PoseLabExecution(new LabHand(wrist,pitch,open,brace,fist,reader,token),side);
        if (labTakeTarget is not null)
        {
            double t = LabTakePhase;
            double reach = RampLab(t,side < 0 ? .02 : .12,side < 0 ? .31 : .39)
                - RampLab(t,side < 0 ? .68 : .6,.98);
            double press = RampLab(t,.38,.61);
            // Track the projected back panel without changing where the player is looking.
            var toPanel = labBackLights[labTakeTarget].GetSocketLocation(default) - bodyEye!.GetSocketLocation(default);
            var view = controller!.ControlRotation;
            var right = MathLibrary.GetRightVector(view);
            double depth = Math.Max(35,FVector.Dot(toPanel,MathLibrary.GetForwardVector(view)));
            double x = Math.Clamp(32*FVector.Dot(toPanel,right)/depth,-8,8);
            double z = Math.Clamp(32*FVector.Dot(toPanel,MathLibrary.GetUpVector(view))/depth,-8,8);
            var palm = side < 0 ? new FVector(32,13-x,z+1-2*press) : new FVector(32,7+x,z+3-2*press);
            wrist = Blend(wrist,palm,reach);
            pitch += (.09-.2*press-pitch)*reach;
            open += (.9-.54*press-open)*reach;
            brace = (side < 0 ? .18 : .68)*reach;
        }
        var pose = new LabHand(wrist,pitch,open,brace,fist,reader,token);
        if (token>0 && (!labClimbing || labStepOver) && !LabSliding && labTakeTarget is null)
        {
            // Keep the blade tipped forward at rest and tuck it to the outside as aim rises.
            var drawn = new FRotator(14,4,-12).ToQuaternion;
            pose = pose with { PistolPalm=FQuat.Slerp(BladeRestPalm,drawn,SmoothLab(labFocus)) };
        }
        if (side < 0 && LabReloading) return PoseLabReloadLeft(pose);
        bool casting = (labHandTool == 2 || LabThrowing) && (side>0 || labRaise <= .01) && !labClimbing && !LabSliding && labTakeTarget is null;
        return casting && (LabThrowing || (LabDiscReady && labFocus > 0)) ? PoseLabThrow(pose,side) : pose;
    }
}
