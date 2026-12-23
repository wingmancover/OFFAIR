using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private UStaticMesh? labShellShape;

    private UStaticMeshComponent SentryPart(ASkeletalMeshActor guard,USceneComponent parent,FVector center,FVector size,
        UMaterialInterface ink,UStaticMesh? shape = null)
    {
        var part = guard.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,item =>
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

    private void ShootLabSentry(FHitResult hit,FVector forward)
    {
        if (labSentryDown) return;
        LabPulse = .2f;
        // Honour the first blocking physics body. A raised arm or cover can shield the head.
        if (hit.BoneName.ToString().Equals("head",StringComparison.OrdinalIgnoreCase))
        {
            StartLabSparks((FVector)hit.ImpactPoint,forward);
            DropLabSentry(forward);
            LabMessage("Headshot   /   Sentry offline");
            return;
        }
        HitLabSentry(forward,MathLibrary.GetRightVector(controller!.ControlRotation),melee:false);
        if (labSentryDown) return;
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.36f,1.2f);
        LabMessage("Sentry damaged");
    }

    private void TickLabDamage(LabOpponent target,double delta)
    {
        if (!Alive(target.Actor) || target.SparkAge<0) return;
        PoseLabSparks(target,target.SparkAge);
        target.SparkAge = target.SparkAge>=.30 ? -1 : target.SparkAge+delta;
    }
}
