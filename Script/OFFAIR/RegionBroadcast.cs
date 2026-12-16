using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const float OpeningAt=7.3f, CutToCrowd=10.3f, WideAgain=14.6f, ClosedAt=16.8f, ShowEnd=19.6f;
    private AStaticMeshActor? shell;
    private UMaterialInterface? closedSky;
    private UMaterialInstanceDynamic? shutters, beamPower;
    private UInstancedStaticMeshComponent? gallery;
    private USpotLightComponent? searchLight;
    private UStaticMeshComponent? shaft;
    private UAudioComponent? cheering;
    private FVector roofCenter;
    private float originalFov;
    private static readonly FVector StageAxis=new(.925,.38,0);

    private void LoadBroadcast()
    {
        AnalogSignal=RecallAsset<UMaterialInterface>("M_F_Retuned");
        TuningCue=RecallAsset<USoundBase>("S_Tuning");
        GalleryCue=RecallAsset<USoundBase>("S_Gallery");
        RevealSurface=RecallAsset<UMaterialInterface>("M_F_Shutters");
        AudienceBay=RecallAsset<UStaticMesh>("SM_F_Upper_Gallery");
        LightShaft=RecallAsset<UStaticMesh>("SM_F_Sweep_Shaft");
    }

    private void PrepareBroadcast()
    {
        if(VistaCamera is not ACameraActor camera || RevealSurface is null || AudienceBay is null) return;
        originalFov=camera.CameraComponent.FieldOfView;
        // Existing level authoring marks the resized dome and ribs as one set.
        // Only the shell spans the full dome in all three dimensions.
        UGameplayStatics.GetAllActorsWithTag("OFFAIR_DOME_HALF_AREA",out var parts);
        foreach(var actor in parts)
        {
            if(actor is not AStaticMeshActor section) continue;
            section.GetActorBounds(false,out var center,out var radii,false);
            if(Math.Abs(radii.X-55154)>100 || Math.Abs(radii.Y-55154)>100 || Math.Abs(radii.Z-26000)>100) continue;
            shell=section;
            roofCenter=new FVector(center.X,center.Y,0);
            break;
        }
        if(!Alive(shell)) return;
        var surface=shell!.StaticMeshComponent;
        closedSky=surface.GetMaterial(0);
        if(closedSky is null) return;
        shutters=surface.CreateDynamicMaterialInstance(0,RevealSurface);
        if(shutters is null) return;
        gallery=AddComponentByClass<UInstancedStaticMeshComponent>(true,FTransform.Identity,c=>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CollisionEnabled=ECollisionEnabled.NoCollision;
            c.CastShadow=false;
            c.DisallowNanite=true;
            // Unlit silhouettes outside the shell only contribute to the direct view.
            c.VisibleInRayTracing=false;
            c.AffectDynamicIndirectLighting=false;
            c.AffectDistanceFieldLighting=false;
            c.SetVisibility(false);
            c.SetStaticMesh(AudienceBay);
        });
        // One mesh section and a single instance buffer. All spectators move in the vertex shader.
        var bays=new FTransform[96];
        for(int i=0;i<bays.Length;i++)
            bays[i]=new FTransform(new FRotator(0,i*3.75,0),roofCenter);
        gallery.AddInstances(bays,false,true,false);
        searchLight=AddComponentByClass<USpotLightComponent>(true,FTransform.Identity,c=>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CastShadows=false;
            c.IntensityUnits=ELightUnits.Candelas;
            c.AttenuationRadius=12000;
            c.OuterConeAngle=4;
            c.InnerConeAngle=2.7f;
            c.SetLightColor(new FLinearColor(1,.81f,.58f,1),false);
            c.Intensity=0;
        });
        if(LightShaft is not null)
        {
            shaft=AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,c=>
            {
                c.Mobility=EComponentMobility.Movable;
                c.CollisionEnabled=ECollisionEnabled.NoCollision;
                c.CastShadow=false;
                c.DisallowNanite=true;
                c.VisibleInRayTracing=false;
                c.AffectDynamicIndirectLighting=false;
                c.AffectDistanceFieldLighting=false;
                c.SetStaticMesh(LightShaft);
            });
            beamPower=shaft.CreateDynamicMaterialInstance(0);
            shaft.SetVisibility(false);
        }
    }

    private void StopBroadcast()
    {
        if(cheering is not null && SystemLibrary.IsValid(cheering)) cheering.FadeOut(.18f,0);
        cheering=null;
        if(Alive(shell) && closedSky is not null && shutters is not null)
            shell!.StaticMeshComponent.SetMaterial(0,closedSky);
        if(Alive(VistaCamera) && VistaCamera is ACameraActor cam && originalFov>0)
            cam.CameraComponent.FieldOfView=originalFov;
        foreach(var c in new USceneComponent?[]{gallery,shaft,searchLight})
            if(c is not null && SystemLibrary.IsValid(c)) c.DestroyComponent(this);
        gallery=null;shaft=null;searchLight=null;
        shell=null;closedSky=null;shutters=beamPower=null;
        GalleryOpen=0;
        AudiencePhase=0;
    }

    private void SweepLight(float now)
    {
        if(searchLight is null || !SystemLibrary.IsValid(searchLight)) return;
        double sweep=Ease((now-15.95)/2.18);
        var target=player!.ActorLocation-new FVector(0,0,90);
        var lamp=target+new FVector(2150,-1350,6800);
        var beamEnd=target+new FVector(3650,1380,0)*(1-sweep);
        var angle=MathLibrary.FindLookAtRotation(lamp,beamEnd);
        float intensity=(float)(Ease((now-16.33)/.67)-Ease((now-19.06)/.54));
        searchLight.SetWorldLocationAndRotation(lamp,angle,false,out _,true);
        searchLight.Intensity=620000*intensity;
        if(shaft is null || !SystemLibrary.IsValid(shaft) || beamPower is null) return;
        shaft.SetVisibility(intensity>0);
        double length=(beamEnd-lamp).Length()/100;
        shaft.SetWorldTransform(new FTransform(angle,lamp,new FVector(length,length,length)),false,out _,true);
        beamPower.SetScalarParameterValue("Power",intensity*1.75f);
    }

    private void AudienceShot(float last,float now)
    {
        if(shutters is null || !Alive(shell) || gallery is null || !SystemLibrary.IsValid(gallery)
           || VistaCamera is not ACameraActor camera)
        {
            if(now>=7) ReturnFromVista(false);
            return;
        }
        if(last<=5 && GalleryCue is not null)
        {
            cheering=UGameplayStatics.SpawnSound2D(GalleryCue,.032f);
            if(cheering is not null) cheering.LowPassFilterEnabled=true;
        }
        if(last<5.94f && now>=5.94f) Host("Ladies and gentlemen...",subtitleSeconds:2.2f);
        if(last<9.35f && now>=9.35f) Host("Please welcome our newest contestant!",subtitleSeconds:2.8f);
        if(last<17.86f && now>=17.86f) Host("Now, let's begin.",subtitleSeconds:1.66f);
        float opening=(float)(Ease((now-OpeningAt)/(CutToCrowd-OpeningAt))-Ease((now-WideAgain)/(ClosedAt-WideAgain)));
        if(opening!=GalleryOpen)
        {
            if((opening>0)!=(GalleryOpen>0)) gallery.SetVisibility(opening>0);
            GalleryOpen=opening;
            shutters.SetScalarParameterValue("Reveal",opening);
        }
        if(cheering is not null && SystemLibrary.IsValid(cheering))
        {
            cheering.LowPassFilterFrequency=470+GalleryOpen*9500;
            cheering.VolumeMultiplier=(float)((.046+GalleryOpen*(.32+.26*Ease((now-10)/1.3)))*(1-Ease((now-16.85)/.97)));
        }
        double tilt=Ease((now-5)/2.55);
        var wide=roofCenter-StageAxis*13100+new FVector(0,0,13900);
        var bank=roofCenter+StageAxis*47000+new FVector(0,0,16200);
        if(now<CutToCrowd)
        {
            AudiencePhase=now<OpeningAt ? 1 : 2;
            var at=VistaEnd.ActorLocation+(wide-VistaEnd.ActorLocation)*tilt;
            var focus=VistaFocus.ActorLocation+(bank-VistaFocus.ActorLocation)*tilt;
            Frame(at,focus,originalFov+(59-originalFov)*tilt-13*GalleryOpen);
        }
        else if(now<WideAgain)
        {
            AudiencePhase=3;
            // Track along a gallery between the dome's structural meridians.
            double f=Ease((now-CutToCrowd)/(WideAgain-CutToCrowd));
            double a=.17+f*.055;
            var radial=new FVector(Math.Cos(a),Math.Sin(a),0);
            var tangent=new FVector(-radial.Y,radial.X,0);
            var at=roofCenter+radial*(40800+3200*f)+new FVector(0,0,14500+760*f);
            Frame(at,roofCenter+radial*47000+tangent*(1700-900*f)+new FVector(0,0,15880),65-12*f);
        }
        else if(now<ClosedAt)
        {
            AudiencePhase=4;
            Frame(wide,bank,57+11*(1-GalleryOpen));
        }
        else
        {
            AudiencePhase=5;
            double f=Ease((now-ClosedAt)/(ShowEnd-ClosedAt));
            var body=player!.ActorLocation;
            Frame(body+new FVector(1290-580*f,-580+260*f,740-450*f),body+new FVector(80*(1-f),0,36),58);
        }
        if(now>=15.95f) SweepLight(now);
        if(now>=ShowEnd) ReturnFromVista(false);

        void Frame(FVector at,FVector focus,double fov)
        {
            camera.CameraComponent.FieldOfView=(float)fov;
            camera.SetActorLocationAndRotation(at,MathLibrary.FindLookAtRotation(at,focus),false,out _,true);
        }
    }
}
