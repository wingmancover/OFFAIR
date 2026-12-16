using UnrealSharp;
using UnrealSharp.Attributes;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private sealed record ShotTrail(AStaticMeshActor Mesh, FVector Origin, bool FromPlayer);
    private readonly Dictionary<AActor,ShotTrail> flyingTrails = new();
    private readonly List<AStaticMeshActor> fadingEffects = new();
    private float outlineAge;

    private static USkeletalMeshComponent? FirstPersonModel(AActor? item) =>
        Alive(item) ? item!.GetComponentsByClass<USkeletalMeshComponent>().FirstOrDefault(
            c => c.FirstPersonPrimitiveType==EFirstPersonPrimitiveType.FirstPerson) : null;

    private static bool Mount(USceneComponent part, USkeletalMeshComponent parent, FName socket) =>
        part.AttachToComponent(parent,socket,EAttachmentRule.SnapToTarget,
            EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,false);

    private AActor EquipPresentedWeapon(int choice)
    {
        var item=EquipTutorialWeapon(player!,choice);
        var model=FirstPersonModel(item);
        var display=(choice==1 ? TestWeapon : AlternativeWeapon) as AStaticMeshActor;
        if (model is null || !Alive(display) || !display!.ActorHasTag("OA_DISPLAY_SHELL")) return item;
        // Cosmetic only. The animated prop remains the source of the pose and sockets.
        var source=display.StaticMeshComponent;
        var shell=item.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CollisionEnabled=ECollisionEnabled.NoCollision;
            c.CastShadow=false;
            c.DisallowNanite=true;
            // Match the first-person rig's view mask. External cameras already
            // render the separate world representation attached to the body.
            c.OnlyOwnerSee=true;
            c.VisibleInRayTracing=false;
            c.FirstPersonPrimitiveType=EFirstPersonPrimitiveType.FirstPerson;
            c.SetStaticMesh(source.StaticMesh);
            c.SetMaterial(0,source.GetMaterial(0));
        });
        if (source.StaticMesh is not null && Mount(shell,model,default))
        {
            // Keep the rig updating even though only its cosmetic child is rendered.
            model.VisibilityBasedAnimTickOption=EVisibilityBasedAnimTickOption.AlwaysTickPoseAndRefreshBones;
            model.SetVisibility(false, false);
        }
        else shell.SetVisibility(false);
        return item;
    }

    private void FlashAtSocket()
    {
        var mesh=FirstPersonModel(heldWeapon);
        if (mesh is null || !mesh.DoesSocketExist("Muzzle")) return;
        var flash=CreateEffect(mesh.GetSocketLocation("Muzzle"),PlayerTracerMaterial);
        flash.StaticMeshComponent.FirstPersonPrimitiveType=EFirstPersonPrimitiveType.FirstPerson;
        if (!Mount(flash.StaticMeshComponent,mesh,"Muzzle")) { flash.DestroyActor(); return; }
        flash.SetActorRelativeTransform(new FTransform(new FRotator(),new FVector(12,0,0),
            new FVector(.26,.016,.016)),false,out _,true);
        ExpireEffect(flash,.042f);
    }

    private void UpdateCameraOutline(float delta)
    {
        if (!Alive(TrainingOutlineVolume)) return;
        bool visible = HasAccessCard && !CameraLessonNarrated && !CameraLearned && Transition==0 && !RemoteActive;
        if (CameraOutlineVisible!=visible)
        {
            foreach (var part in TrainingCameraParts)
                if (Alive(part))
                    foreach (var mesh in part.GetComponentsByClass<UStaticMeshComponent>())
                        mesh.RenderCustomDepthPass=visible;
            CameraOutlineVisible=visible;
            outlineAge=0;
        }
        outlineAge+=delta;
        float weight=visible ? .84f+.16f*MathF.Max(0,1-outlineAge/.65f) : 0;
        if (TrainingOutlineVolume.BlendWeight!=weight) TrainingOutlineVolume.BlendWeight=weight;
    }

    private AStaticMeshActor CreateEffect(FVector point, UMaterialInterface material)
    {
        var actor=SpawnActor<AStaticMeshActor>(new TSubclassOf<AStaticMeshActor>(),new FTransform(new FRotator(),point),
            spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
        var mesh=actor.StaticMeshComponent;
        mesh.Mobility=EComponentMobility.Movable;
        mesh.DisallowNanite=true;
        mesh.CollisionEnabled=ECollisionEnabled.NoCollision;
        actor.ActorEnableCollision=false;
        mesh.CastShadow=false;
        mesh.SetStaticMesh(FeedbackShape);
        mesh.SetMaterial(0,material);
        return actor;
    }

    private void BeginShotFeedback(AActor projectile,AActor shooter)
    {
        if (FeedbackShape is null || PlayerTracerMaterial is null || GuardTracerMaterial is null) return;
        projectile.ActorHiddenInGame=true;
        bool fromPlayer=shooter==player;
        if (fromPlayer) FlashAtSocket();
        var effect=CreateEffect(projectile.ActorLocation,fromPlayer ? PlayerTracerMaterial : GuardTracerMaterial);
        effect.ActorHiddenInGame=true;
        flyingTrails.Add(projectile,new ShotTrail(effect,projectile.ActorLocation,fromPlayer));
    }

    private static void PositionTrail(ShotTrail trail,FVector head)
    {
        var direction=head-trail.Origin;
        double distance=direction.Length();
        if (distance<2) return;
        // The moving streak lives entirely in world space. Never leave a full-length
        // beam fixed at the old camera position after the player strafes away.
        double length=trail.FromPlayer ? Math.Min(distance*.72,440) : Math.Min(distance,290);
        var tail=head-direction*(length/distance);
        double width=trail.FromPlayer ? 2.4 : 3.5;
        trail.Mesh.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(tail,head),(tail+head)*.5,
            new FVector(length/100,width/100,width/100)),false,out _,true);
        trail.Mesh.ActorHiddenInGame=false;
    }

    private void ExpireEffect(AStaticMeshActor effect,float seconds)
    {
        effect.LifeSpan=seconds;
        fadingEffects.Add(effect);
    }

    private void TickShotFeedback(float delta)
    {
        HitMarkerTime=Math.Max(0,HitMarkerTime-delta);
        fadingEffects.RemoveAll(a=>!Alive(a));
        if (flyingTrails.Count==0) return;
        foreach (var pair in flyingTrails)
        {
            if (Alive(pair.Key)) PositionTrail(pair.Value,pair.Key.ActorLocation);
            else
            {
                ExpireEffect(pair.Value.Mesh,pair.Value.FromPlayer ? .025f : .12f);
                // .NET supports removal of the current dictionary entry during enumeration.
                flyingTrails.Remove(pair.Key);
            }
        }
    }

    private void FinishShotFeedback(AActor projectile,AActor other,FHitResult hit)
    {
        if (!flyingTrails.Remove(projectile,out var trail)) return;
        var contact=(FVector)hit.ImpactPoint;
        PositionTrail(trail,contact);
        ExpireEffect(trail.Mesh,trail.FromPlayer ? .025f : .13f);
        if (!trail.FromPlayer || !Alive(other) || guards.Contains(other) || PuzzleTiles.Contains(other)) return;
        var normal=(FVector)hit.ImpactNormal;
        var spark=CreateEffect(contact+normal*2,PlayerTracerMaterial);
        spark.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(contact,contact+normal),
            contact+normal*3,new FVector(.075,.045,.045)),false,out _,true);
        ExpireEffect(spark,.13f);
    }

    private void ShowConfirmedHit(AActor damagedActor,float damage,UDamageType damageType,AController instigatedBy,AActor damageCauser)
    {
        if (damage<=0 || Transition!=0 || !guards.Contains(damagedActor) || countedDeaths.Contains(damagedActor)) return;
        if (damageCauser!=player && (!Alive(damageCauser) || damageCauser.Instigator!=player) && instigatedBy!=controller) return;
        HitMarkerTime=.23f;
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.48f);
        if (FeedbackShape is null || GuardTracerMaterial is null) return;
        var point=Alive(damageCauser) && damageCauser.Instigator==player ? damageCauser.ActorLocation : damagedActor.ActorLocation;
        var toPlayer=player!.ActorLocation-point;
        point+=toPlayer*(5/Math.Max(1,toPlayer.Length()));
        var right=MathLibrary.GetRightVector(controller!.ControlRotation);
        foreach (var side in new[]{-1,1})
        {
            var tip=point+right*(side*12)+new FVector(0,0,9);
            var flash=CreateEffect(point,GuardTracerMaterial);
            flash.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(point,tip),(point+tip)*.5,
                new FVector(.17,.032,.032)),false,out _,true);
            ExpireEffect(flash,.16f);
        }
    }

    private void ClearShotFeedback()
    {
        foreach (var trail in flyingTrails.Values) if (Alive(trail.Mesh)) trail.Mesh.DestroyActor();
        foreach (var effect in fadingEffects) if (Alive(effect)) effect.DestroyActor();
        fadingEffects.Clear(); flyingTrails.Clear(); HitMarkerTime=0;
    }
}
