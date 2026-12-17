using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Keep movement collision separate from the animated weapon hit boxes.
    private UCapsuleComponent? labSentryBody;
    private ASkeletalMeshActor? labSentry;
    private FVector labSentryPost;
    private (UMaterialInterface Dark, UMaterialInterface Trim, UMaterialInterface Metal) labFuseMaterials;
    private USkeletalMeshComponent? labManny;
    private USceneComponent? labPlate;
    private UPointLightComponent? labFlash;
    private readonly List<UStaticMeshComponent> labFuseBars = new();
    private readonly List<UStaticMeshComponent> labSparks = new();
    private bool labSentryDown;
    private const double SentryDelay = 5;
    private double labReturnTime;
    internal int LabSentryCountdown => labSentryDown ? (int)Math.Ceiling(labReturnTime) : -1;
    private double labPunchTime, labFlinch;
    private bool labFollowUp;
    private int labJabHits;
    internal bool ExecutingSentry => labTakeTarget is not null && labTakeTarget == labSentry;
    private const double ExecuteSeconds = 1.55, StrikeAt = .435, ReleaseAt = .555;
    internal float LabCutWeight => (float)(RampLab(LabTakePhase,0,.17)-RampLab(LabTakePhase,.83,1));

    private FVector labCutEye, labCutOrigin, labCutForward, labCutRight, labCutFlash;
    private FRotator labCutView;
    private FVector InCut(double x,double y,double z) =>
        labCutOrigin + labCutForward*x + labCutRight*y + new FVector(0,0,z);

    private void TickLabRespawn(float delta)
    {
        if (!labSentryDown) return;
        labReturnTime = Math.Max(0,labReturnTime-delta);
        if (labReturnTime>0 || ExecutingSentry) return;
        var offset = player!.ActorLocation-labSentryPost;
        offset.Z = 0;
        if (offset.Length()<105) return;

        // Leave the player's one blade on the flat training mat, clear of the new capsule.
        if (!LabDiscReady && Alive(LabDisc) && LabDisc.AttachParentActor==labSentry)
        {
            var spot = LabDisc.ActorLocation-labSentryPost;
            spot.Z = 0;
            double distance = spot.Length();
            if (distance<1) spot = new FVector(0,1,0);
            spot = FVector.Normalize(spot)*Math.Clamp(distance,105,175);
            ReleaseLabDisc();
            LabDisc.SetActorLocationAndRotation(labSentryPost+spot+new FVector(0,0,4),
                new FRotator(-80,0,0),false,out _,true);
        }
        ResetLabSentry(respawning:true);
    }

    private void ResetLabSentry(bool respawning = false)
    {
        if (Alive(labSentry)) labSentry!.DestroyActor();
        labPunchSide = 0;
        labSentryDown = labFollowUp = false;
        labReturnTime = 0;
        if (!respawning) labNextJab = 1;
        labJabHits = 0;
        labFlinch = 0;
        labPunchTime = respawning ? -.65 : 0;
        labSparks.Clear();
        labFuseBars.Clear();
        var guard = SpawnActor<ASkeletalMeshActor>(new TSubclassOf<ASkeletalMeshActor>(),
            new FTransform(new FRotator(0,-90,0),labSentryPost),
            spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
        labSentry = guard;
        var mesh = guard.GetComponentsByClass<USkeletalMeshComponent>().First();
        labManny = mesh;
        mesh.Mobility = EComponentMobility.Movable;
        mesh.SetSkinnedAssetAndUpdate(StaticLoadObject<USkeletalMesh>(
            "/Game/Characters/Mannequins/Meshes/SKM_Manny_Simple.SKM_Manny_Simple"),true);
        mesh.SetCollisionProfileName("BlockAllDynamic",true);
        // A swinging wrist must not move the pawn before the timed impact.
        mesh.SetCollisionResponseToChannel(ECollisionChannel.ECC_Pawn,ECollisionResponse.ECR_Ignore);
        labSentryBody = guard.AddComponentByClass<UCapsuleComponent>(true,FTransform.Identity,c =>
        {
            c.SetCapsuleSize(36,88,false);
            c.CollisionEnabled = ECollisionEnabled.QueryOnly;
            c.CollisionResponseToAllChannels = ECollisionResponse.ECR_Ignore;
            c.SetCollisionResponseToChannel(ECollisionChannel.ECC_Pawn,ECollisionResponse.ECR_Block);
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        labSentryBody.AttachToComponent(mesh,default,snap,snap,snap,false);
        labSentryBody.SetRelativeLocation(new FVector(0,0,88),false,out _,true);
        IdleLabSentry();
        BuildLabFuse(guard);
    }

    private void IdleLabSentry() => labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
        "/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle.MM_Idle"),true);

    // Use only the initial lateral recoil. The rifle hit reactions are additive and
    // cannot be played directly on this single-animation unarmed mesh.
    private void HitLabSentry(FVector forward,FVector across)
    {
        if (++labJabHits>=3)
        {
            DropLabSentry(forward+across*.38);
            LabMessage("Sentry offline");
            return;
        }
        labFuseBars[labJabHits-1].SetVisibility(false);
        AttachLabPlate();
        labPunchSide = 0;
        labPunchTime = -.15;
        labFlinch = .31;
        labFollowUp = false;
        bool right = FVector.Dot(across,MathLibrary.GetForwardVector(labSentry!.ActorRotation))<0;
        var clip = right ? "MM_Death_Left_01" : "MM_Death_Right_01";
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Death/{clip}.{clip}"),false);
        labManny.Stop();
    }

    private void StartLabPunch(int side)
    {
        labPunchSide = side;
        labParryArmed = false;
        labPunchTime = 0;
        AttachLabPlate();
        var clip = side>0 ? "MM_Attack_01" : "MM_Attack_02";
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Unarmed/Attack/{clip}.{clip}"),false);
        labManny.Stop();
    }

    private void TickLabSentry(double delta,bool exposed,bool facing,bool guardPressed,FVector toBody)
    {
        if (labFlinch>0)
        {
            labFlinch = Math.Max(0,labFlinch-delta);
            double elapsed = .31-labFlinch;
            labManny!.SetPosition((float)(.148*(RampLab(elapsed,0,.071)-RampLab(elapsed,.13,.31))),false);
            if (labFlinch<=0) IdleLabSentry();
            return;
        }
        if (labPunchSide==0)
        {
            labPunchTime = Math.Min(0,labPunchTime+delta);
            if (!exposed || labPunchTime<0) return;
            labFollowUp = false;
            StartLabPunch(Random.Shared.Next(2)==0 ? 1 : -1);
            if (!facing) LabMessage("Sentry   /   Dodge",.54f);
        }

        double previous = labPunchTime;
        // A parried arm recoils in place. Never start the opposite hand during the offer.
        labPunchTime = LabPerfect ? Math.Min(PunchContact+.12,labPunchTime+delta*.15)
            : labPunchTime+delta;
        double t = labPunchTime;
        bool right = labPunchSide>0;
        double pull = RampLab(t,0,PunchContact-ParryLead);
        double swing = RampLab(t,PunchContact-ParryLead,PunchContact);
        double recovery = RampLab(t,PunchContact,right ? .90 : 1.04);
        // Skip the previous right-hand follow-through when a left punch opens the pair.
        double start = !right && !labFollowUp ? .16 : 0;
        double sample = right ? .26*pull+.145*swing+.095*recovery
            : start+(.30-start)*pull+.20*swing+.42*recovery;
        labManny!.SetPosition((float)sample,false);
        if (previous<PunchContact)
        {
            if (guardPressed && facing && exposed && t>=PunchContact-ParryLead) labParryArmed = true;
            if (t>=PunchContact)
            {
                if (exposed)
                {
                    bool block = facing && (labBlockButton.Held || labParryArmed);
                    if (block)
                    {
                        labBlockBeat = .22;
                        if (labParryArmed) ParryLabPunch();
                    }
                    else player!.LaunchCharacter(FVector.Normalize(toBody)*470,true,false);
                    bodyMotion?.Impulse(block ? .42 : .88);
                    StartLabImpact(!block ? LabImpact.Hurt : LabPerfect ? LabImpact.Parry : LabImpact.Block,labPunchSide);
                }
                labParryArmed = false;
            }
        }
        if (t<(right ? .90 : 1.04)) return;
        if (!labFollowUp && exposed)
        {
            labFollowUp = true;
            StartLabPunch(-labPunchSide);
            return;
        }
        IdleLabSentry();
        labPunchSide = 0;
        labPunchTime = -(.43+.32*Random.Shared.NextDouble());
    }

    private void BuildLabFuse(ASkeletalMeshActor guard)
    {
        var (dark,trim,metal) = labFuseMaterials;
        UStaticMeshComponent Part(USceneComponent parent,FVector center,FVector size,UMaterialInterface ink)
        {
            var part = guard.AddComponentByClass<UStaticMeshComponent>(true,FTransform.Identity, item =>
            {
                item.Mobility = EComponentMobility.Movable;
                item.CollisionEnabled = ECollisionEnabled.NoCollision;
                item.CastShadow = false;
                item.DisallowNanite = true;
                item.SetStaticMesh(FeedbackShape);
                item.SetMaterial(0,ink);
            });
            const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
            part.AttachToComponent(parent,default,snap,snap,snap,false);
            part.SetRelativeTransform(new FTransform(new FRotator(),center,size*.01),false,out _,true);
            return part;
        }

        // Manny faces local +Y. Keep the three bright strips visible above the belt.
        var panel = guard.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        panel.AttachToComponent(guard.RootComponent,default,snap,snap,snap,false);
        labPlate = panel;
        panel.SetRelativeLocation(new FVector(0,-14,134),false,out _,true);
        Part(panel,default,new(17,7,24),dark);
        Part(panel,new(0,-3.8,0),new(12,1,19),trim);
        Part(panel,new(0,-4.5,0),new(11,1,17),dark);
        labFuseBars.Add(Part(panel,new(0,-5.3,0),new(7,1,2.5),PlayerTracerMaterial));
        foreach (int s in new[]{-1,1})
        {
            labFuseBars.Add(Part(panel,new(0,-5.3,s*4.3),new(7,1,2.5),PlayerTracerMaterial));
            Part(panel,new(s*8.4,0,0),new(1.3,5,17),trim);
            Part(panel,new(s*9,1,0),new(3,5,12),dark);
            for (int r=-1; r<=1; r++)
                Part(panel,new(s*7.2,-3.7,r*1.8),new(1.6,.6,.5),metal);
            foreach (int end in new[]{-1,1})
            {
                Part(panel,new(s*5,-2,11*end),new(5,5,2.2),dark);
                Part(panel,new(s*5,-4.6,11*end),new(.85,.3,.85),metal);
            }
        }
        labFlash = guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
        {
            c.Mobility = EComponentMobility.Movable;
            c.CastShadows = false;
            c.IntensityUnits = ELightUnits.Candelas;
            c.AttenuationRadius = 125;
            c.SetLightColor(new FLinearColor(.25f,.88f,1,1),false);
            c.Intensity = 0;
        });
        for (int i=0;i<21;i++)
        {
            var spark = Part(guard.RootComponent,default,FVector.One,i%3==0 ? PlayerTracerMaterial : GuardTracerMaterial);
            spark.SetVisibility(false);
            labSparks.Add(spark);
        }
    }

    private bool TryLabExecution()
    {
        if (labSentryDown || !Alive(labSentry) || LabThrowing || LabInFlight || labClimbing || LabSliding) return false;
        var guard = labSentry!;
        var dir = MathLibrary.GetRightVector(guard.ActorRotation);
        var local = player!.ActorLocation-guard.ActorLocation;
        if (Math.Abs(local.Z-80)>60) return false;
        local.Z = 0;
        double distance = local.Length();
        if (distance<1 || distance>155) return false;
        controller!.GetPlayerViewPoint(out var eye,out var look);
        var aim = MathLibrary.GetForwardVector(look);
        var point = guard.ActorLocation + new FVector(0,0,Math.Clamp(eye.Z+aim.Z*distance,85,161));
        if (FVector.Dot(FVector.Normalize(point-eye),aim)<.9) return false;
        if (SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true) && hit.Actor!=guard) return false;
        bool behind = FVector.Dot(local,dir) <= -.68*distance;
        bool ready = labLow && player.IsCrouched && !player.CharacterMovement.IsFalling();
        PromptText = !behind ? "Sentry   /   Get behind" : !ready ? "[CTRL]  Sneak behind sentry" : "[F]  Execute sentry";
        if (!behind || !ready || !LabPress("F")) return false;

        if (labPunchTime>0 || labFlinch>0) IdleLabSentry();
        labFlinch = 0;
        labPunchSide = 0;
        labPunchTime = 0;
        labCutOrigin = guard.ActorLocation;
        labCutForward = dir;
        labCutRight = FVector.Cross(new FVector(0,0,1),dir);
        labCutView = controller.ControlRotation;
        labCutEye = bodyEye!.GetSocketLocation(default);
        BeginLabTakedown(guard);
        return true;
    }

    private void AttachLabPlate()
    {
        const EAttachmentRule keep = EAttachmentRule.KeepWorld;
        labPlate!.AttachToComponent(labManny!,"spine_04",keep,keep,keep,false);
    }

    private void BreakLabFuse()
    {
        foreach (var bar in labFuseBars) bar.SetVisibility(false);
        AttachLabPlate();
    }

    private void DropLabSentry(FVector forward,bool uppercut = false)
    {
        if (labSentryDown || !Alive(labSentry)) return;
        labSentryDown = true;
        labReturnTime = SentryDelay;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        if (!ExecutingSentry) BreakLabFuse();
        var mesh = labManny!;
        mesh.SetCollisionProfileName("Ragdoll",true);
        mesh.SimulatePhysics = true;
        mesh.WakeAllRigidBodies();
        mesh.SetAllPhysicsAngularVelocityInDegrees(new FVector(),false);
        mesh.SetAllPhysicsLinearVelocity(uppercut ? forward*127+new FVector(0,0,495)
            : forward*78+new FVector(0,0,-95),false);
        mesh.AddImpulse(uppercut ? forward*135+new FVector(0,0,305)
            : forward*160+new FVector(0,0,-60),"spine_05",true);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.38f,.78f);
    }

    private void AdvanceLabExecution(double previous,double t)
    {
        if (previous < StrikeAt && t >= StrikeAt)
        {
            labCutFlash = labFuseBars[0].GetSocketLocation(default);
            BreakLabFuse();
            labFlash!.SetWorldLocation(labCutFlash-labCutForward*10,false,out _,true);
            labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
                "/Game/Characters/Mannequins/Anims/Death/MM_Death_Back_01.MM_Death_Back_01"),false);
            labManny.Stop();
            bodyMotion?.Impulse(.74);
            if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.68f,.84f);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.62f,1.42f);
        }
        if (t >= StrikeAt && !labSentryDown)
        {
            // Hold the contact beat, then hand the forward stumble to the physics asset.
            double fall = RampLab(t,StrikeAt+.025,ReleaseAt);
            labManny!.SetPosition((float)(.21*fall),false);
            if (t >= ReleaseAt) DropLabSentry(labCutForward+labCutRight*.29);
        }
        if (t >= StrikeAt && (previous-StrikeAt)*ExecuteSeconds<.30)
            PoseLabSparks((t-StrikeAt)*ExecuteSeconds);
        if (previous < .88 && t >= .88 && MovementCues.Count==6)
            UGameplayStatics.PlaySound2D(MovementCues[4],.44f,.73f);
        if (t<1) return;
        LabMessage("Sentry offline");
        EndLabTakedown();
    }

    private void PoseLabSparks(double age)
    {
        labFlash!.Intensity = (float)(7*(1-RampLab(age,0,.115)));
        for (int i=0;i<labSparks.Count;i++)
        {
            var spark = labSparks[i];
            double life = .15+.035*(i%5);
            spark.SetVisibility(age<life);
            if (age>=life) continue;
            double a = i*2.4;
            double speed = .43 + .19*(i%5);
            var v = labCutRight*(Math.Sin(a)*188) + new FVector(0,0,80+Math.Cos(a)*162) - labCutForward*45;
            var tip = labCutFlash + v*(age*speed) - new FVector(0,0,430*age*age);
            var rotation = MathLibrary.MakeRotFromX(v-new FVector(0,0,860*age));
            spark.SetWorldTransform(new FTransform(rotation,tip,new FVector((.03+.017*(i%4))*(1-age/life),.0019,.0019)),false,out _,true);
        }
    }

    private void ApplyLabExecutionView(ref FVector offset)
    {
        double t = LabTakePhase;
        double approach = RampLab(t,0,.30);
        double weight = approach-RampLab(t,.70,1);
        double wind = RampLab(t,.22,.39)-RampLab(t,.39,StrikeAt);
        double punch = RampLab(t,.36,StrikeAt)-RampLab(t,StrikeAt+.04,.64);
        double recoil = RampLab(t,StrikeAt,.475)-RampLab(t,.475,.57);
        double fall = RampLab(t,.60,.90);

        var close = InCut(-78-6*wind+9*punch-5*recoil,-11+15*punch,146+5*wind-9*punch-21*fall);
        var eye = labCutEye + (close-labCutEye)*weight;
        var point = InCut(75*fall,6*fall,141-76*fall);
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -3-3*wind+9*punch;
        aim.Pitch += 2.4*recoil;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var parent = bodyEye!.AttachParent;
        var origin = MathLibrary.TransformLocation(parent.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset = eye-origin;
        bodyEye.FieldOfView = (float)(95-16*weight+6*recoil);
    }

    private LabHand PoseLabExecution(LabHand pose,int side)
    {
        double t = LabTakePhase;
        bool left = side<0;
        double reach = left ? RampLab(t,.065,.295) : RampLab(t,.15,.37);
        double contact = RampLab(t,.345,StrikeAt);
        double pull = RampLab(t,.475,.69);
        double blend = reach*(1-RampLab(t,left ? .57 : .68,.92));

        // Project the shoulder and the fuse through the two camera FOVs. Wrist targets
        // stay in the view model's reach while the world contact point fills the frame.
        var look = controller!.ControlRotation;
        var to = (left ? InCut(0,-19,149) : InCut(-19,0,134))-bodyEye!.GetSocketLocation(default);
        double depth = Math.Max(20,FVector.Dot(to,MathLibrary.GetForwardVector(look)));
        double scale = 40*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
            / (depth*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
        double y = side*FVector.Dot(to,MathLibrary.GetRightVector(look))*scale;
        double z = FVector.Dot(to,MathLibrary.GetUpVector(look))*scale;
        var target = new FVector(35,Math.Clamp(y+(left ? 5 : 4),4,20),Math.Clamp(z-(left ? 1 : 3),-14,7));
        if (left)
            target += new FVector(-12,16,-14)*pull;
        else
        {
            var cock = new FVector(27,18,-4);
            target = cock+(target-cock)*contact + new FVector(-13,18,-10)*pull;
        }
        double close = left ? .43*contact : .98;
        return pose with {
            Wrist=pose.Wrist+(target-pose.Wrist)*blend,
            Open=pose.Open*(1-blend)+(left ? .97*(1-contact) : 0)*blend,
            Fist=pose.Fist*(1-blend)+(left ? 0 : close)*blend,
            Token=pose.Token*(1-blend)+(left ? close : 0)*blend,
            Brace=pose.Brace*(1-blend)+(left ? .93 : .22)*blend,
            Gesture=blend
        };
    }
}
