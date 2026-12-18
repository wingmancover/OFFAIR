using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double PuckRelease = .20, PuckRecovery = .46;
    private USceneComponent? labPuckPalm;
    private AStaticMeshActor? labPuck;
    private AActor? labMount;
    private ACameraActor? labPuckCamera;
    private double labCastTime, labAirTime;
    private LabArc labPuckArc;
    private bool labCasting, labAirborne;
    internal bool LabPuckLive => Alive(labPuckCamera) && Alive(labPuck) && Alive(labMount);
    internal bool LabPuckRemote => RemoteActive && labPuckCamera is not null && remoteTarget==labPuckCamera;
    internal bool LabPuckScan { get; private set; }
    internal bool LabPuckOut => labAirborne || LabPuckLive;
    internal string LabPuckAction => labAirborne ? "In flight" : LabPuckLive ? "Out of range" : "Throw cam";
    private double labPuckRaise;
    private bool LabHoldingCamera => LabLinked && !LabPuckOut &&
        (LabAbilities && LabWheelSlot!=0 ? LabWheelSlot==2 : LabCameraEquipped);
    private bool LabLeftOccupied => labCasting || LabHoldingCamera || LabScanning || labInspect>0 || labRaise>.12;
    private bool LabNeedsBothHands => labHighGuard>.05 || LabPerfect || labCounterStrike && labStrikeSide!=0
        || LabReloading || labStrikeSide<0 && LabFistsEquipped;

    // Shell + recessed optical stack, in centimetres. Local +X is the surface normal.
    private void BuildLabPuck(AActor owner,USceneComponent anchor,bool first)
    {
        var (dark,trim,ivory) = labFuseMaterials;
        void Part(FVector offset,FVector size,UMaterialInterface ink,bool round=true)
        {
            var part = owner.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,c =>
            {
                c.Mobility = EComponentMobility.Movable;
                c.CollisionEnabled = ECollisionEnabled.NoCollision;
                c.CastShadow = !first;
                c.DisallowNanite = true;
                c.SetStaticMesh(round ? labShellShape! : FeedbackShape);
                c.SetMaterial(0,ink);
                if (!first) return;
                c.OnlyOwnerSee = true;
                c.VisibleInRayTracing = false;
                c.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.FirstPerson;
            });
            const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
            part.AttachToComponent(anchor,default,snap,snap,snap,false);
            var local = new FTransform(new FRotator(),offset,size*.01);
            part.SetRelativeTransform(local,false,out _,true);
            if (first) AddLabWorldDetail(anchor,part,local);
        }
        Part(new(1.1,0,0),new(2.4,14,14),dark);
        Part(new(2.05,0,0),new(2.6,13.9,13.9),trim);
        Part(new(2.9,0,0),new(4.1,13.5,13.5),ivory);
        Part(new(4,0,0),new(4.6,11.3,11.3),dark);
        Part(new(5.8,0,0),new(1.54,7.2,7.2),PlayerTracerMaterial);
        Part(new(6.2,0,0),new(1.6,5.8,5.8),dark);
        Part(new(6.88,0,0),new(1.1,3.3,3.3),PlayerTracerMaterial);
        Part(new(7.35,-.47,.52),new(.34,.76,.76),ivory);
        for(int sign=-1;sign<=1;sign+=2)
        {
            Part(new(2.8,sign*6.32,0),new(3.4,1.1,3.1),dark,false);
            Part(new(3.1,sign*6.9,0),new(1.75,.22,1.4),trim,false);
        }
    }

    private void RemoveLabPuck()
    {
        if (LabPuckRemote) ExitRemote(false);
        if (Alive(labPuckCamera)) labPuckCamera!.DestroyActor();
        if (Alive(labPuck)) labPuck!.DestroyActor();
        labPuckCamera = null;
        labPuck = null;
        labMount = null;
        labAirborne = false;
        labAirTime = 0;
        if (LabPuckScan || labPocketUse==PocketUse.Radio) CancelLabSignal();
    }

    private void ResetLabPuck()
    {
        labCasting = LabCameraEquipped = false;
        labCastTime = labPuckRaise = 0;
        CancelLabPuckUse();
        if (labPuckPalm is not null && SystemLibrary.IsValid(labPuckPalm))
            labPuckPalm.SetVisibility(false,true);
        RemoveLabPuck();
    }

    private void BeginLabCast()
    {
        if (!LabLinked) { LabMessage("Collect the earpiece + signal key"); return; }
        if (LabPuckOut)
        {
            if (LabPuckLive) LabMessage("One camera   /   Hold E nearby to recover");
            return;
        }
        if (labCasting || LabThrowing || LabNeedsBothHands || LabControls || labHoldTime>0) return;
        CancelLabSignal();
        labInspect = labRaise = labToastTime = 0;
        LabToast = "";
        labCastTime = 0;
        labCasting = true;
    }

    // Palm-local directions at the three joints, from palm to fingertip. The thumb
    // opposes the fingers across the bezel. Leave the optical centre uncovered.
    private static readonly (FVector Base,FVector Middle,FVector Tip)[] PocketGrip =
    {
        (new(.56,.83,-.02), new(-.57,.82,-.07), new(-.99,.10,-.09)), // index
        (new(.54,.84,-.03), new(-.54,.84,-.03), new(-.99,.16,-.05)),
        (new(.62,.79,.02),  new(-.44,.90,.07),  new(-.95,.29,.13)),
        (new(.63,.77,-.10), new(-.47,.88,.05),  new(-.92,.25,.29)), // little finger
        (new(-.32,.78,.54), new(.73,.66,-.19),  new(.75,-.33,-.57))  // thumb
    };

    private FVector LabPuckReadyWrist => new(30,18.8,-7.3+.28*Math.Sin(labTime*2.35));

    private void SeatLabPuckGrip()
    {
        if (!posingArms || movingArms is null || labPuckPalm is null || !labPuckPalm.IsVisible()) return;
        var arms = movingArms;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        FVector At(FName bone) => arms.GetBoneLocationByName(bone,space);
        var forward = FVector.Normalize(At("middle_01_l")-At("hand_l"));
        var inward = FVector.Normalize(FVector.Cross(At("index_01_l")-At("pinky_01_l"),forward));
        var across = FVector.Cross(forward,inward);
        double grip = labCasting ? 1-RampLab(labCastTime,.16,PuckRelease) : 1;
        void Aim(FName bone,FVector from,FVector axis)
        {
            var to = FVector.Normalize(forward*axis.X + inward*axis.Y + across*axis.Z);
            from = FVector.Normalize(from);
            var turn = new FQuat(FVector.Cross(from,to),1+FVector.Dot(from,to));
            if (turn.Length()<.0001) return;
            var rotation = new FQuat(arms.GetBoneRotationByName(bone,space));
            var offset = FQuat.Slerp(FQuat.Identity,FQuat.Normalize(turn),grip);
            arms.SetBoneRotationByName(bone,new FRotator(offset*rotation),space);
        }
        void Wrap(int index,FName root,FName mid,FName end)
        {
            var angles = PocketGrip[index];
            Aim(root,At(mid)-At(root),angles.Base);
            Aim(mid,At(end)-At(mid),angles.Middle);
            var terminal = new FQuat(arms.GetBoneRotationByName(end,space));
            Aim(end,terminal.RotateVector(new FVector(1,0,0)),angles.Tip);
        }
        for (int i=0;i<leftDigits.Count;i++)
        {
            var (root,mid,end) = leftDigits[i];
            Wrap(i,root,mid,end);
        }
        Wrap(4,"thumb_01_l","thumb_02_l","thumb_03_l");
    }

    // A left-hand underarm toss leaves the current weapon in the right hand.
    private LabHand PoseLabCast(LabHand pose)
    {
        var t = labCastTime;
        double draw = Math.Max(labPuckRaise,RampLab(t,0,.095)), throwOut = RampLab(t,.092,.235);
        double open = RampLab(t,.166,.235), finish = RampLab(t,.25,PuckRecovery);
        var windup = new FVector(26,19,-8);
        var wrist = windup+(LabPuckReadyWrist-windup)*labPuckRaise*(1-RampLab(t,0,.092))
            +new FVector(16,-12,5)*throwOut;
        return pose with {
            Wrist = pose.Wrist+(wrist-pose.Wrist)*(draw-finish),
            Pitch = .16-.25*throwOut+.19*finish, Brace = .28*(1-finish),
            Reader = draw*(1-open), Fist = 0, Open = .94*open*(1-finish), Gesture = draw-finish
        };
    }

    private void AdvanceLabPuck(float delta,bool interrupt)
    {
        if (labPuck is not null && (!Alive(labPuck) || (!labAirborne &&
            (!LabPuckLive || labMount!.ActorHiddenInGame || labPuck.ActorHiddenInGame
                || labPuck.AttachParentActor!=labMount || labPuckCamera!.AttachParentActor!=labPuck))))
        {
            RemoveLabPuck();
            LabMessage("Pocket cam   /   signal lost");
            return;
        }
        double step = delta;
        if (interrupt) labCasting = false;
        if (labCasting)
        {
            double before = labCastTime;
            labCastTime += delta;
            if (before<PuckRelease && labCastTime>=PuckRelease)
            {
                labPuckRaise = 0;
                controller!.GetPlayerViewPoint(out var eye,out var view);
                var forward = MathLibrary.GetForwardVector(view);
                var side = MathLibrary.GetRightVector(view);
                var start = eye+forward*34-side*7-new FVector(0,0,5);
                labPuck = SpawnActor<AStaticMeshActor>(new TSubclassOf<AStaticMeshActor>(),
                    new FTransform(view,start),spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
                if (!Alive(labPuck)) { labCasting = false; return; }
                labPuck.StaticMeshComponent.Mobility = EComponentMobility.Movable;
                labPuck.ActorEnableCollision = false;
                BuildLabPuck(labPuck,labPuck.RootComponent,false);
                labPuckArc = new LabArc(start,forward*2950+side*22+new FVector(0,0,108));
                labAirborne = true;
                step = labCastTime-PuckRelease;
                bodyMotion?.Impulse(.20);
                if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.34f,1.15f);
                StickLabPuck(eye,start);
            }
            if (labCastTime>=PuckRecovery) labCasting = false;
        }
        if (!labAirborne) return;
        double next = Math.Min(6.5,labAirTime+step);
        var p = labPuckArc.Point(labAirTime);
        while (labAirTime<next)
        {
            labAirTime = Math.Min(next,labAirTime+BladeStep);
            var end = labPuckArc.Point(labAirTime);
            if (StickLabPuck(p,end)) return;
            p = end;
        }
        if (p.Z < -220 || next>=6.5)
        {
            RemoveLabPuck();
            LabMessage("Pocket cam   /   out of bounds");
            return;
        }
        var spin = MathLibrary.MakeRotFromX(labPuckArc.Tangent(next));
        spin.Pitch += next*730;
        labPuck!.SetActorLocationAndRotation(p,spin,false,out _,true);
    }

    // Sweep the first segment from the eye too, so a close throw cannot skip a thin wall.
    private bool StickLabPuck(FVector from,FVector to)
    {
        bool blocked = SystemLibrary.LineTraceByChannel(from,to,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true);
        AActor? host = blocked ? hit.Actor : null;
        USceneComponent? surface = blocked ? hit.Component.Object : null;
        double limit = blocked ? hit.Time : 1;
        var normal = blocked ? (FVector)hit.ImpactNormal : default;
        var motion = to-from;
        foreach (var panel in labPanels)
        {
            if (!Alive(panel.Actor) || panel.Actor.ActorHiddenInGame
                || !ClipPanel(panel,from,motion,ref limit,ref normal)) continue;
            host = panel.Actor;
            surface = host.RootComponent;
        }
        if (host is null && !blocked) return false;
        if (!Alive(host) || surface is null || normal.Length()<.5)
        {
            RemoveLabPuck();
            LabMessage("Pocket cam   /   no surface");
            return true;
        }
        var spot = from+motion*limit;
        labPuck!.SetActorLocationAndRotation(spot,MathLibrary.MakeRotFromX(normal),false,out _,true);
        const EAttachmentRule keep = EAttachmentRule.KeepWorld;
        if (!labPuck.RootComponent.AttachToComponent(surface,blocked && surface==hit.Component.Object ? hit.BoneName : default,
            keep,keep,keep,false))
        {
            RemoveLabPuck();
            LabMessage("Pocket cam   /   mount failed");
            return true;
        }
        labMount = host;
        labAirborne = false;
        controller!.GetPlayerViewPoint(out var eye,out _);
        var lens = spot+normal*10;
        var facing = MathLibrary.MakeRotFromX(FVector.Normalize(eye-lens)+normal*.22);
        labPuckCamera = SpawnActor<ACameraActor>(new TSubclassOf<ACameraActor>(),new FTransform(facing,lens),
            spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
        if (!Alive(labPuckCamera)) { RemoveLabPuck(); return true; }
        labPuckCamera.CameraComponent.ConstrainAspectRatio = false;
        labPuckCamera.CameraComponent.FieldOfView = 97;
        labPuckCamera.AttachToActor(labPuck,default,keep,keep,keep,false);
        if (CardDropSound is not null) UGameplayStatics.PlaySoundAtLocation(CardDropSound,spot,default,.55f,1.42f,0,null,null,null,null);
        LabMessage("Pocket cam online   /   Tap E to link",1.45f);
        return true;
    }

    private void PanLabPuck(double dx,double dy)
    {
        var cam = labPuckCamera!;
        var look = cam.ActorRotation;
        look.Yaw += dx*.1575;
        look.Pitch = Math.Clamp(Math.IEEERemainder(look.Pitch,360)+dy*.1575,-87,87);
        look.Roll = 0;
        var dir = MathLibrary.GetForwardVector(look);
        var outward = MathLibrary.GetForwardVector(labPuck!.ActorRotation);
        // Keep the optical axis in front of its mounting plane, including on sloped surfaces.
        double dot = FVector.Dot(dir,outward);
        if (dot<.075)
        {
            var tangent = dir-outward*dot;
            if (tangent.Length()<.001) return;
            look = MathLibrary.MakeRotFromX(FVector.Normalize(tangent)+outward*.08);
        }
        cam.SetActorRotation(look,true);
    }
}
