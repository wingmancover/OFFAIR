using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The memory is staged after the checkpoint transaction. Never move the
    // pawn to A or let the remembered paper participate in interactions.
    private const float EnterPast=2f, BackAtB=13f, MemoryEnd=17.5f;
    private readonly List<(AStaticMeshActor Original, bool Hidden, UStaticMeshComponent Copy)> paper = new();
    private FVector screenCenter;
    internal bool InMemory => GuideShot==MemoryB;
    internal float MemoryBars => Math.Clamp(Math.Min(shotTime,MemoryEnd-shotTime)/.48f,0,1);
    internal float MemoryShade => shotTime>=EnterPast && shotTime<BackAtB
        ? .04f+.28f*Math.Clamp((11.12f-shotTime)/.85f,0,1) : 0;
    internal float MemoryFlash => (float)Math.Max(Pulse(EnterPast),Pulse(BackAtB));
    private double Pulse(float center) => Ease((shotTime-center+.32)/.32)-Ease((shotTime-center)/.48);

    private void BeginMemory()
    {
        SetRegionFiring(false);
        GMOpen=false;
        if(GripMesh is null || !Alive(Note) || !Alive(CheckpointTerminal) ||
           Note is not AStaticMeshActor || !NoteParts.Contains(Note) || !CreateInsert())
        {
            Notice("Memory B secured.");
            Say("That note... I left it there.");
            return;
        }
        GuideShot=MemoryB;
        shotTime=0;
        returnLook=controller!.ControlRotation;
        LockInput(true);
        screenCenter=CheckpointTerminal.ActorLocation+new FVector(0,-20,14);
        FrameTerminal(0);
        controller.SetViewTargetWithBlend(insert!,.32f);
        if(RecollectCue is not null) UGameplayStatics.PlaySound2D(RecollectCue,.37f);
    }

    private void FrameTerminal(double close)
    {
        var at=screenCenter+new FVector(18*(1-close),-197+91*close,11*(1-close));
        insert!.SetActorLocationAndRotation(at,MathLibrary.FindLookAtRotation(at,screenCenter),false,out _,true);
        insert.CameraComponent.FieldOfView=61;
    }

    private void TakePaper()
    {
        var cam=insert!.CameraComponent;
        recallGrip=GripPart(cam,GripMesh);
        foreach(var actor in NoteParts)
        {
            if(!Alive(actor) || actor is not AStaticMeshActor original) continue;
            var source=original.StaticMeshComponent;
            var copy=GripPart(cam,source.StaticMesh);
            copy.SetMaterial(0,source.GetMaterial(0));
            paper.Add((original,original.ActorHiddenInGame,copy));
            original.ActorHiddenInGame=true;
        }
    }

    private void ReleasePaper()
    {
        foreach(var (original,hidden,copy) in paper)
        {
            if(Alive(original)) original.ActorHiddenInGame=hidden;
            if(SystemLibrary.IsValid(copy)) copy.DestroyComponent(player!);
        }
        paper.Clear();
        RemoveGrip();
    }

    private void PlaceNote(double elapsed)
    {
        var floor=Note.ActorLocation;
        double lookDown=Ease((elapsed-2.42)/2.03);
        double lower=Ease((elapsed-6.02)/2.04);
        double release=Ease((elapsed-7.52)/1.13);
        double crouch=.41*Ease((elapsed-2.65)/1.82)+.59*lower;
        var eye=floor+new FVector(-88+34*crouch,-3,130-49*crouch);
        var center=floor+new FVector(-25*(1-lower),-4*(1-lower),55*(1-lower));
        var look=MathLibrary.FindLookAtRotation(eye,center);
        insert!.SetActorLocationAndRotation(eye,new FRotator(look.Pitch*lookDown,
            look.Yaw*lookDown,-3*(1-lookDown)),false,out _,true);
        insert.CameraComponent.FieldOfView=(float)(83-12*lookDown-5*lower);
        // Tilt paper and ink about one common edge, finishing flush with the
        // original prop. The thumb lets go just before the sheet touches down.
        double pitch=30*(1-lower), yaw=Note.ActorRotation.Yaw;
        var angle=new FRotator(pitch,yaw,0);
        var forward=MathLibrary.GetForwardVector(angle);
        var side=MathLibrary.GetRightVector(angle);
        var up=MathLibrary.GetUpVector(angle);
        var flat=MathLibrary.GetForwardVector(Note.ActorRotation);
        foreach(var (original,_,copy) in paper)
        {
            var offset=original.ActorLocation-floor;
            var position=center+forward*FVector.Dot(offset,flat)+side*FVector.Dot(offset,side)+up*offset.Z;
            copy.SetWorldTransform(new FTransform(angle,position,original.ActorTransform.Scale),false,out _,true);
        }
        var wrist=center-forward*(7+28*release)-side*(15+56*release)+up*(.1+9*release*release);
        recallGrip!.SetWorldTransform(new FTransform(new FRotator(pitch-90,yaw,0),wrist,
            new FVector(1.5,1.5,1.5)),false,out _,true);
    }

    private void TickMemory(float last)
    {
        if(!Alive(insert) || !Alive(Note) || !Alive(CheckpointTerminal) ||
            paper.Any(p=>!Alive(p.Original) || !SystemLibrary.IsValid(p.Copy)))
        { ClearDialogue();EndGuide();Notice("Memory B secured.");return; }
        if(((last<1.73f && shotTime>=1.73f) || (last<12.69f && shotTime>=12.69f)) && TuningCue is not null)
            UGameplayStatics.PlaySound2D(TuningCue,.36f,shotTime<EnterPast ? 1 : .81f);
        if(shotTime<EnterPast) { FrameTerminal(Ease(shotTime/EnterPast));return; }
        if(shotTime<BackAtB)
        {
            if(last<EnterPast)
            {
                TakePaper();
                if(AnalogSignal is not null) insert!.CameraComponent.AddOrUpdateBlendable(AnalogSignal,1);
            }
            if(recallGrip is null || !SystemLibrary.IsValid(recallGrip)) { EndGuide();return; }
            PlaceNote(shotTime-EnterPast);
            if(last<9.79f && shotTime>=9.79f && PaperCue is not null)
                UGameplayStatics.PlaySound2D(PaperCue,.36f);
            if(last<10.99f && shotTime>=10.99f) Host("Welcome to the arena.",subtitleSeconds:1.93f);
            return;
        }
        if(last<BackAtB)
        {
            if(AnalogSignal is not null) insert!.CameraComponent.RemoveBlendable(AnalogSignal);
            ReleasePaper();
            ClearDialogue();
        }
        double elapsed=shotTime-BackAtB;
        if(elapsed<3.35) FrameTerminal(1-Ease(elapsed/3.35));
        if(last<BackAtB+.39f && shotTime>=BackAtB+.39f)
        {
            Say("That note...",subtitleSeconds:1.12f);
            Say("I left it there.",subtitleSeconds:2.08f);
        }
        if(last<BackAtB+3.35f && shotTime>=BackAtB+3.35f)
        {
            if(Alive(VistaStart))
            {
                player!.GetActorEyesViewPoint(out var eye,out _);
                returnLook=MathLibrary.FindLookAtRotation(eye,VistaStart.ActorLocation);
            }
            controller!.ControlRotation=returnLook;
            controller.SetViewTargetWithBlend(player!,1.12f);
        }
        if(shotTime>=MemoryEnd)
        {
            EndGuide();
            Notice("Memory B secured.");
        }
    }
}
