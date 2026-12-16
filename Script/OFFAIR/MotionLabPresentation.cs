using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private USceneComponent? labReaderView, labRangeView, labTokenView;
    private float labInspect, labRaise, labEquip, labTime;
    private bool labAtCamera;

    private void BuildLabProps(UCameraComponent lens)
    {
        var ball = ((AStaticMeshActor)LabDrones[0]).StaticMeshComponent.StaticMesh;
        var dark = ((AStaticMeshActor)LabReceiver).StaticMeshComponent.GetMaterial(0);
        var ivory = ((AStaticMeshActor)LabDrones[0]).StaticMeshComponent.GetMaterial(0);
        var amber = ((AStaticMeshActor)LabRelay).StaticMeshComponent.GetMaterial(0);
        var mint = PlayerTracerMaterial;
        var red = GuardTracerMaterial;

        USceneComponent HandAnchor()
        {
            var anchor = player!.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
            anchor.AttachToComponent(lens,default,EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,
                EAttachmentRule.SnapToTarget,false);
            return anchor;
        }
        void Detail(AActor owner, FVector center, FVector size, UMaterialInterface material,
            bool round = false, USceneComponent? anchor = null, double pitch = 0)
        {
            bool firstPerson = anchor is not null;
            var mesh = owner.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity, part =>
            {
                part.Mobility = EComponentMobility.Movable;
                part.CollisionEnabled = ECollisionEnabled.NoCollision;
                part.CastShadow = false;
                part.DisallowNanite = true;
                part.SetStaticMesh(round ? ball : FeedbackShape);
                part.SetMaterial(0,material);
                if (!firstPerson) return;
                part.OnlyOwnerSee = true;
                part.VisibleInRayTracing = false;
                part.FirstPersonPrimitiveType = EFirstPersonPrimitiveType.FirstPerson;
            });
            mesh.AttachToComponent(anchor ?? owner.RootComponent,default,EAttachmentRule.SnapToTarget,
                EAttachmentRule.SnapToTarget,EAttachmentRule.SnapToTarget,false);
            var rotation = new FRotator(pitch,0,0);
            if (firstPerson)
                mesh.SetRelativeTransform(new FTransform(rotation,center,size * .01),false,out _,true);
            else
                mesh.SetWorldTransform(new FTransform(rotation,owner.ActorLocation + center,size * .01),false,out _,true);
        }

        foreach (var bot in LabDrones)
        {
            Detail(bot,new(-26,0,0),new(48,76,67),dark,true);
            Detail(bot,new(-41,0,0),new(24,48,48),red,true);
            Detail(bot,new(-48,0,0),new(16,35,35),dark,true);
            Detail(bot,new(-54,0,0),new(8,19,19),amber,true);
            Detail(bot,new(-57,3,3),new(4,6,6),ivory,true);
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
            Part(new(0,-3.4,9.25),new(1.1,1.1,.6),amber);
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
        Detail(LabDisc,new(0,0,4),new(28,10,3),dark);
        Detail(LabDisc,new(0,0,6),new(15,6,2),mint);
        labReaderView = HandAnchor();
        Receiver(player!,labReaderView,.85);
        labRangeView = HandAnchor();
        labTokenView = HandAnchor();
        void View(USceneComponent anchor,FVector center,FVector size,UMaterialInterface color,bool round=false) =>
            Detail(player!,center,size,color,round,anchor);
        View(labRangeView,new(4,0,0),new(15,8,8),ivory);
        View(labRangeView,new(3,0,-.7),new(17,8.6,4),dark);
        View(labRangeView,new(-3,0,.1),new(2,8.3,7.9),dark);
        View(labRangeView,new(-4.1,0,1),new(.5,5.6,2.4),amber);
        View(labRangeView,new(4,0,4.1),new(13,3,.5),dark);
        View(labRangeView,new(4,0,4.5),new(8,.6,.42),mint);
        View(labTokenView,new(1,0,1),new(17,2,4),dark);
        View(labTokenView,new(2,0,3),new(15,2.2,.55),mint);
        View(labTokenView,new(-3,0,1),new(1.1,2.6,5),amber);
        HideLabProps();
    }

    private void HideLabProps()
    {
        labInspect = labRaise = labEquip = 0;
        labAtCamera = false;
        labReaderView?.SetVisibility(false,true);
        labRangeView?.SetVisibility(false,true);
        labTokenView?.SetVisibility(false,true);
    }

    private void PoseLabProps(float delta)
    {
        if (RemoteActive || labReaderView is null) { HideLabProps(); return; }
        labTime += delta;
        labInspect = Math.Max(0,labInspect - delta);
        bool showReader = LabLinked && (labInspect > 0 || labAtCamera) && !labClimbing;
        labRaise = Math.Clamp(labRaise + (showReader ? 1 : -1)*delta*5,0,1);
        bool showTool = labRaise <= .01 && !labClimbing && !LabSliding &&
            ((LabTool == 2 && LabDiscReady) || (LabTool == 3 && HasGun));
        labEquip = Math.Clamp(labEquip + (showTool ? 1 : -1)*delta*6,0,1);
        double breath = Math.Sin(labTime*2.3)*.12;
        double kick = Math.Sin(labAction/.28*Math.PI);
        double swing = bodyMotion?.Swing ?? 0;
        labReaderView.SetVisibility(labRaise > .01,true);
        labRangeView!.SetVisibility(LabTool==3 && labEquip > .01,true);
        labTokenView!.SetVisibility(LabTool==2 && labEquip > .01 && LabDiscReady,true);
        static FTransform ViewPose(FRotator angle,FVector location) =>
            new(angle,location*1.8,new FVector(1.8,1.8,1.8));
        labReaderView.SetRelativeTransform(ViewPose(new FRotator(-13,17,-9),
            new FVector(39,-14+swing,-11.6+breath-19*(1-labRaise))),false,out _,true);
        var right = new FVector(39-3*kick,14-7*labFocus+swing,-13+breath+1.6*labFocus+1.2*kick-18*(1-labEquip));
        labRangeView.SetRelativeTransform(ViewPose(new FRotator(5+6*kick,-9,1),right),false,out _,true);
        labTokenView.SetRelativeTransform(ViewPose(new FRotator(35,-15,15),right),false,out _,true);
    }

    private double LabPoseWeight => Math.Max(Math.Max(labRaise,labEquip),labClimbing ? 1 : Math.Sin(labAction/.28*Math.PI));
    private FVector LabWrist(FVector wrist, FVector eye, FVector forward, FVector outside, FVector up, int side)
    {
        if (labClimbing)
        {
            double stretch = Math.Sin(Math.PI * labClimbTime / labClimbLength);
            return eye + forward * (29+8*stretch) + outside*16 - up*(27-15*stretch);
        }
        double hold = side < 0 ? labRaise : labEquip;
        if (hold > 0)
        {
            double shift = side > 0 ? labFocus * 9 : 0;
            var grip = eye + forward*31 + outside*(18-shift) - up*(15-shift*.15);
            return wrist + (grip-wrist)*hold;
        }
        double action = Math.Sin(labAction/.28*Math.PI);
        return wrist + (eye+forward*41+outside*8-up*7-wrist)*(side < 0 ? action : 0);
    }
}
