using UnrealSharp;
using UnrealSharp.Attributes;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Per-session knowledge and one-shot staging are independent of the physical inventory.
    private const int InspectPass=1, InspectPanel=2, InspectDisplays=3;
    private USceneComponent? recallGrip, recallPass;
    private UPointLightComponent? passFill;
    private ACameraActor? insert;
    private float shotTime;
    private bool displaysPending;
    private FRotator returnLook;
    private FVector shotOrigin, shotFocus;

    private static T RecallAsset<T>(string name) where T : UObject
    {
        // Isolated cook directory. Missing cosmetics must not stop input or progression.
        try { return StaticLoadObject<T>($"/Game/OFFAIR/Region/Recall/{name}.{name}"); }
        catch (InvalidOperationException e) { System.Diagnostics.Debug.WriteLine(e.Message); return null!; }
    }

    private void InitializeRecall()
    {
        OnAirCue=RecallAsset<USoundBase>("S_OnAir");
        InnerCue=RecallAsset<USoundBase>("S_Inner");
        DrawCue=RecallAsset<USoundBase>("S_PassDraw");
        RelayCue=RecallAsset<USoundBase>("S_Relay");
        GripMesh=RecallAsset<UStaticMesh>("SM_F_Grip_Glove");
    }

    private void PlaySpeaker(int speaker)
    {
        if(speaker==1 && OnAirCue is not null)
        { UGameplayStatics.PlaySound2D(OnAirCue,.32f); HostCueCount++; }
        else if(speaker==2 && InnerCue is not null)
        { UGameplayStatics.PlaySound2D(InnerCue,.26f); InnerCueCount++; }
    }

    private UStaticMeshComponent GripPart(UCameraComponent camera,UStaticMesh mesh)
    {
        var part=player!.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CollisionEnabled=ECollisionEnabled.NoCollision;
            c.CastShadow=false;
            c.DisallowNanite=true;
            c.SetStaticMesh(mesh);
        });
        part.AttachToComponent(camera,default,EAttachmentRule.SnapToTarget,
            EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,false);
        return part;
    }

    private void StartInspection()
    {
        var eye=player!.GetComponentsByClass<UCameraComponent>().FirstOrDefault();
        if(eye is null || GripMesh is null || AccessCard is not AStaticMeshActor badge || badge.StaticMeshComponent.StaticMesh is null)
        {
            PassRevealed=true;
            Say(RepeatThought());
            return;
        }
        GuideShot=InspectPass;
        shotTime=0;
        returnLook=controller!.ControlRotation;
        LockInput(true);
        recallGrip=GripPart(eye,GripMesh);
        // Inspect the same credential, without the fluorescent pickup rim or a second world pickup.
        recallPass=GripPart(eye,badge.StaticMeshComponent.StaticMesh);
        // The dropped version has a bright rim. Use a short-range soft fill here so the
        // printed face can be read even with the player facing the lit Lab entrance.
        passFill=player.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility=EComponentMobility.Movable;
            c.CastShadows=false;
            c.IntensityUnits=ELightUnits.Candelas;
            c.SpecularScale=.17f;
            c.SourceRadius=5;
            c.AttenuationRadius=66;
            c.SetLightColor(new FLinearColor(.82f,.93f,1,1),false);
            c.Intensity=0;
        });
        passFill.AttachToComponent(eye,default,EAttachmentRule.SnapToTarget,
            EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,false);
        passFill.SetRelativeTransform(new FTransform(new FRotator(),new FVector(5,-9,9)),false,out _,true);
        PosePass(0);
    }

    private static double Ease(double t)
    {
        t=Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }

    private void PosePass(double t)
    {
        double up=Ease((t-.34)/.86), down=Ease((t-3.28)/.65);
        double lift=up-down;
        double turn=Ease((t-.54)/.92)-down;
        double settle=Math.Sin(Math.PI*up);
        controller!.GetViewportSize(out int width,out int height);
        double wide=height>0 ? Math.Clamp(width/(height*1.78),1,1.6) : 1;
        var position=new FVector((21+10*lift+2*settle)*wide,-13+12*lift+1.6*settle,
            -31+(31.7+.22*Math.Sin(4*t))*lift+2.7*settle);
        var angle=new FRotator(-37+38*turn,27-22*turn+1.9*Math.Sin(t*3),-38+31*turn+2*Math.Sin(t*2.6));
        var palm=position+MathLibrary.GetUpVector(angle)*1.65;
        if(passFill is not null) passFill.Intensity=(float)(.92*wide*wide*lift);
        recallGrip!.SetRelativeTransform(new FTransform(angle,palm),false,out _,true);
        recallPass!.SetRelativeTransform(new FTransform(angle,position,new FVector(.235,.235,.235)),false,out _,true);
    }

    private void RemoveGrip()
    {
        if(passFill is not null && SystemLibrary.IsValid(passFill)) passFill.DestroyComponent(player!);
        passFill=null;
        if(recallPass is not null && SystemLibrary.IsValid(recallPass)) recallPass.DestroyComponent(player!);
        if(recallGrip is not null && SystemLibrary.IsValid(recallGrip)) recallGrip.DestroyComponent(player!);
        recallGrip=recallPass=null;
    }

    private bool VisibleFrom(FVector eye,FVector target,AActor subject)
    {
        // Some pawn meshes ignore visibility traces. Keep the shot clear of the body as well.
        var ray=target-eye;
        var body=player!.ActorLocation;
        double t=Math.Clamp(FVector.Dot(body-eye,ray)/Math.Max(1,FVector.Dot(ray,ray)),0,1);
        var gap=body-(eye+ray*t);
        if(Math.Abs(gap.Z)<105 && gap.X*gap.X+gap.Y*gap.Y<55*55) return false;
        return !SystemLibrary.LineTraceByChannel(eye,target,ETraceTypeQuery.TraceTypeQuery1,
            false,new List<AActor>{player!,subject},EDrawDebugTrace.None,out var hit,true)
            || (hit.ImpactPoint-target).Length()<15;
    }

    // Stage the cut on the audience side of the displays. Never interpolate from a
    // possibly obstructed player or travel through cover to reach the chosen view.
    private bool SelectView(int shot)
    {
        if(shot==InspectPanel)
        {
            if(!Alive(SecurityPanel)) return false;
            var p=SecurityPanel.ActorLocation;
            shotFocus=p;
            foreach(double side in new double[]{-125,0,185})
            {
                shotOrigin=p+new FVector(side,872,-43);
                if(VisibleFrom(shotOrigin,p+new FVector(0,30,0),SecurityPanel)) return true;
            }
            return false;
        }
        if(!Alive(TestWeapon) || !Alive(AlternativeWeapon)) return false;
        var a=TestWeapon.ActorLocation;
        var b=AlternativeWeapon.ActorLocation;
        var axis=(a-b)/(Math.Max(1,(a-b).Length()));
        var normal=new FVector(-axis.Y,axis.X,0);
        shotFocus=(a+b)*.5-new FVector(0,0,40);
        if(FVector.Dot(StartA.ActorLocation-shotFocus,normal)<0) normal=normal*(-1);
        double distance=Math.Max(450,(a-b).Length()*.88);
        foreach(double rise in new double[]{165,305,485,665})
        {
            shotOrigin=shotFocus+normal*distance+new FVector(0,0,rise);
            if(ClearDisplay(a,TestWeapon) && ClearDisplay(b,AlternativeWeapon)) return true;
        }
        return false;

        bool ClearDisplay(FVector point,AActor prop) =>
            VisibleFrom(shotOrigin,point,prop) &&
            VisibleFrom(shotOrigin,point+normal*85-new FVector(0,0,91),prop);
    }

    private bool ShowInsert(int shot)
    {
        if(!SelectView(shot)) return false;
        var rotation=MathLibrary.FindLookAtRotation(shotOrigin,shotFocus);
        insert=SpawnActor<ACameraActor>(new TSubclassOf<ACameraActor>(),new FTransform(rotation,shotOrigin),
            spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
        if(!Alive(insert)) return false;
        insert.CameraComponent.ConstrainAspectRatio=false;
        insert.CameraComponent.FieldOfView=shot==InspectPanel ? 69 : 79;
        GuideShot=shot;
        shotTime=0;
        LockInput(true);
        controller!.SetViewTargetWithBlend(insert);
        return true;
    }

    private void StartDisplays()
    {
        returnLook=controller!.ControlRotation;
        ClearDialogue();
        if(!ShowInsert(InspectDisplays)) Notice("Both stands are safe. Choose either pistol.");
        Say("Both stands are safe. I can take either one.");
    }

    private void TickGuide(float delta)
    {
        float last=shotTime;
        shotTime+=Math.Min(delta,.1f);
        if(GuideShot==InspectPass)
        {
            if(recallPass is null || recallGrip is null || !SystemLibrary.IsValid(recallPass) || !SystemLibrary.IsValid(recallGrip))
            { EndGuide();return; }
            PosePass(shotTime);
            if(last<.36f && shotTime>=.36f && DrawCue is not null)
            { UGameplayStatics.PlaySound2D(DrawCue,.59f); DrawCueCount++; }
            if(!PassRevealed && shotTime>=1.58f)
            {
                PassRevealed=true;
                Say("Wait, I still have the access card.",subtitleSeconds:2.25f);
            }
            if(shotTime<3.98f) return;
            RemoveGrip();
            Say("Could I use a camera to shut off security?",subtitleSeconds:2.9f);
            if(!ShowInsert(InspectPanel)) EndGuide();
            return;
        }
        if(!Alive(insert) || (GuideShot==InspectPanel ? !Alive(SecurityPanel) : !Alive(TestWeapon) || !Alive(AlternativeWeapon)))
        { EndGuide();return; }
        float duration=GuideShot==InspectPanel ? 2.5f : 2.65f;
        if(shotTime>=duration) { EndGuide();return; }
        insert!.CameraComponent.FieldOfView=(float)((GuideShot==InspectPanel ? 69 : 79)-4*Ease(shotTime/duration));
    }

    private void EndGuide()
    {
        if(GuideShot==0) return;
        GuideShot=0;
        RemoveGrip();
        if(Alive(controller) && Alive(player))
        {
            controller!.ControlRotation=returnLook;
            controller.SetViewTargetWithBlend(player!);
            LockInput(false);
        }
        if(Alive(insert)) insert!.DestroyActor();
        insert=null;
    }
}
