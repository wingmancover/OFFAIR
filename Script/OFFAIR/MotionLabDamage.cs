using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private UStaticMesh? labShellShape;
    private UStaticMeshComponent? labShell;
    private UBoxComponent? labSensor;
    private bool labHeadless, labClosing;
    private double labShellAge;
    private FVector labShellStart, labShellSpeed;

    // Debris and hit volumes belong to this guard. Destroying it also clears a detached shell.
    private UStaticMeshComponent SentryPart(USceneComponent parent,FVector center,FVector size,
        UMaterialInterface ink,UStaticMesh? shape = null)
    {
        var part = labSentry!.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,item =>
        {
            item.Mobility = EComponentMobility.Movable;
            item.CollisionEnabled = ECollisionEnabled.NoCollision;
            item.CastShadow = false;
            item.DisallowNanite = true;
            item.SetStaticMesh(shape ?? FeedbackShape);
            item.SetMaterial(0,ink);
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        part.AttachToComponent(parent,default,snap,snap,snap,false);
        part.SetRelativeTransform(new FTransform(new FRotator(),center,size*.01),false,out _,true);
        return part;
    }

    private UBoxComponent LabSentryBox(USceneComponent parent,FVector center,FVector extent)
    {
        var box = labSentry!.AddComponentByClass<UBoxComponent>(true,FTransform.Identity,c =>
        {
            c.SetBoxExtent(extent,false);
            c.CollisionEnabled = ECollisionEnabled.QueryOnly;
            c.CollisionResponseToAllChannels = ECollisionResponse.ECR_Ignore;
            c.SetCollisionResponseToChannel(ECollisionChannel.ECC_Visibility,ECollisionResponse.ECR_Block);
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        box.AttachToComponent(parent,default,snap,snap,snap,false);
        box.SetRelativeLocation(center,false,out _,true);
        return box;
    }

    // Only the first blocking hit from behind can take out the core.
    private bool HitsLabCore(FHitResult hit,FVector direction) =>
        hit.Component.Object==labCoreHit && FVector.Dot(direction,MathLibrary.GetRightVector(labSentry!.ActorRotation))>0;

    private void ShootLabSentry(FHitResult hit,FVector forward)
    {
        if (labSentryDown) return;
        LabPulse = .2f;
        var across = MathLibrary.GetRightVector(controller!.ControlRotation);
        if (HitsLabCore(hit,forward))
        {
            StartLabSparks((FVector)hit.ImpactPoint,forward);
            DropLabSentry(forward);
            LabMessage("Core destroyed   /   Sentry offline");
            return;
        }

        var bone = hit.BoneName.ToString();
        if (!labHeadless && (bone.Equals("head",StringComparison.OrdinalIgnoreCase)
            || bone.StartsWith("neck_",StringComparison.OrdinalIgnoreCase)))
            SeverLabHead(forward,across);
        HitLabSentry(forward,across,melee:false);
        if (labSentryDown) return;
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.36f,1.2f);
        LabMessage(labHeadless ? "Head lost   /   Core still active" : "Sentry damaged");
    }

    private void SeverLabHead(FVector forward,FVector across)
    {
        labHeadless = true;
        labShellAge = 0;
        var mesh = labManny!;
        labShellStart = mesh.GetSocketLocation("head")+new FVector(0,0,6);
        labShellSpeed = forward*175+across*94+new FVector(0,0,205);
        StartLabSparks(labShellStart,forward);
        mesh.HideBoneByName("head",EPhysBodyOp.PBO_Term);
        var (dark,trim,metal) = labFuseMaterials;
        // Leave a small, shootable sensor on the neck. The empty space around it is clear.
        labSensor = LabSentryBox(mesh,default,new(4.5,4.5,6));
        labSensor.SetWorldLocation(labShellStart-new FVector(0,0,5),false,out _,true);
        const EAttachmentRule keep = EAttachmentRule.KeepWorld;
        labSensor.AttachToComponent(mesh,"neck_02",keep,keep,keep,false);
        SentryPart(labSensor,default,new(8,8,12),dark);
        SentryPart(labSensor,new(0,0,2),new(9,9,1.2),GuardTracerMaterial);
        SentryPart(labSensor,new(0,0,5),new(6,6,2.5),trim);

        labShell = SentryPart(mesh,default,new(18,21,24),metal,labShellShape);
        labShell.SetAbsolute(true,true,false);
        SentryPart(labShell,new(0,23,0),new(88,62,68),metal,labShellShape);
        SentryPart(labShell,new(0,0,-42),new(65,65,25),dark,labShellShape);
        SentryPart(labShell,new(0,0,-51),new(47,47,17),trim,labShellShape);
    }

    private void TickLabDamage(double delta)
    {
        if (!Alive(labSentry)) return;
        if (labSparkAge>=0)
        {
            PoseLabSparks(labSparkAge);
            labSparkAge = labSparkAge>=.30 ? -1 : labSparkAge+delta;
        }
        if (!labHeadless) return;
        var guard = labSentry!;
        if (labShellAge>=0)
        {
            double t = labShellAge += delta;
            var p = labShellStart+labShellSpeed*t-new FVector(0,0,490*t*t);
            double floor = labSentryPost.Z+10;
            if (p.Z<=floor)
            {
                p.Z = floor;
                labShellAge = -1;
            }
            labShell!.SetWorldLocationAndRotation(p,new FRotator(t*540,t*230,t*345),false,out _,true);
        }
        if (!labSentryDown && labStun<=0 && labFlinch<=0 && labPunchSide==0 && !ExecutingSentry)
            CloseLabDistance(guard,delta);
    }

    private void CloseLabDistance(ASkeletalMeshActor guard,double delta)
    {
        var start = guard.ActorLocation;
        var to = player!.ActorLocation-start;
        double height = to.Z;
        to.Z = 0;
        double distance = to.Length();
        bool walking = false;
        if (!RemoteActive && !LabSettingsOpen && !labClimbing && !LabSliding && labTakeTarget is null
            && distance>1 && distance<680 && height is >35 and <145)
        {
            var heading = to/distance;
            var rotation = guard.ActorRotation;
            double turn = Math.IEEERemainder(MathLibrary.MakeRotFromX(heading).Yaw-90-rotation.Yaw,360);
            rotation.Yaw += Math.Clamp(turn,-340*delta,340*delta);
            var step = heading*Math.Clamp(distance-112,0,155*delta);
            var probe = start+new FVector(0,0,88);
            // Stay on the training mat and stop at cover or inside punching range.
            walking = distance>114 && Math.Abs(turn)<30 && (start+step-labSentryPost).Length()<420
                && !SystemLibrary.CapsuleTraceByChannel(probe,probe+step,36,85,ETraceTypeQuery.TraceTypeQuery1,
                    false,new List<AActor>{guard,player},EDrawDebugTrace.None,out _,true);
            guard.SetActorLocationAndRotation(walking ? start+step : start,rotation,false,out _,true);
        }
        if (walking==labClosing) return;
        labClosing = walking;
        if (walking)
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/Characters/Mannequins/Anims/Unarmed/Walk/MF_Unarmed_Walk_Fwd.MF_Unarmed_Walk_Fwd"),true);
        else IdleLabSentry();
    }
}
