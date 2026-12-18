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
    internal int LabSentryCountdown => labSentryDown && !LabCarryBusy ? (int)Math.Ceiling(labReturnTime) : -1;
    private double labPunchTime, labFlinch;
    private bool labFollowUp;
    private int labSentryHits;
    private USceneComponent? labCoreMount;
    private UBoxComponent? labCoreHit;
    internal bool ExecutingSentry => labTakeTarget is not null && labTakeTarget == labSentry;
    private readonly List<UStaticMeshComponent> labLeads = new();
    private const double StrikeAt = .45, ReleaseAt = .57;
    internal float LabCutWeight => (float)(RampLab(LabTakePhase,0,.17)-RampLab(LabTakePhase,.83,1));

    private FVector labCutEye, labCutOrigin, labCutForward, labCutRight, labCutFlash;
    private FVector labSparkOrigin, labSparkForward, labSparkRight;
    private double labSparkAge;
    private FRotator labCutView;
    private FVector InCut(double x,double y,double z) =>
        labCutOrigin + labCutForward*x + labCutRight*y + new FVector(0,0,z);

    private void TickLabRespawn(float delta)
    {
        if (!labSentryDown) return;
        if (!Alive(labSentry) || labManny is null || !SystemLibrary.IsValid(labManny))
        {
            FreeLabCarriedKnife();
            ResetLabSentry(respawning:true);
            return;
        }
        if (LabCarryBusy) return;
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
            var rest = labSentryPost+spot;
            if (labMovedSentry && distance>175)
            {
                var from = labManny!.GetSocketLocation("pelvis")+new FVector(0,0,48);
                if (SystemLibrary.LineTraceByChannel(from,from-new FVector(0,0,240),
                    ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{player!,labSentry!,LabDisc},
                    EDrawDebugTrace.None,out var ground,true)) rest = ground.ImpactPoint;
            }
            ReleaseLabDisc();
            LabDisc.SetActorLocationAndRotation(rest+new FVector(0,0,4),
                new FRotator(-80,0,0),false,out _,true);
        }
        ResetLabSentry(respawning:true);
    }

    private void ResetLabSentry(bool respawning = false)
    {
        ClearLabCarry();
        if (Alive(labSentry)) labSentry!.DestroyActor();
        labPunchSide = 0;
        labSentryDown = labFollowUp = false;
        labStunLift = labPinning = labPinQueued = false;
        labStun = LabPinFraction = 0;
        labReturnTime = 0;
        if (!respawning) labNextJab = 1;
        labSentryHits = 0;
        labHeadless = labClosing = false;
        labShellAge = labSparkAge = -1;
        labShell = null;
        labSensor = null;
        labFlinch = 0;
        labPunchTime = respawning ? -.65 : 0;
        labLeads.Clear();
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
    private void HitLabSentry(FVector forward,FVector across,bool melee)
    {
        // A melee hit can expose the last fuse for E, never break it or extend an active stun.
        if (melee && labStun>0) return;
        if (labSentryHits>=2)
        {
            if (melee)
            {
                StunLabSentry(uppercut:false);
                return;
            }
            DropLabSentry(forward+across*.38);
            LabMessage("Sentry offline");
            return;
        }
        labFuseBars[labSentryHits++].SetVisibility(false);
        if (labStun>0) return;
        AttachLabPlate();
        labPunchSide = 0;
        labPunchTime = -.15;
        labClosing = false;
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
        labClosing = false;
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
            if (!facing && labStrikeSide==0) LabMessage("Sentry   /   Dodge",.54f);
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
            => SentryPart(parent,center,size,ink);

        // Manny faces local +Y. Keep the three bright strips visible above the belt.
        var panel = guard.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        labCoreMount = guard.AddComponentByClass<USceneComponent>(true,FTransform.Identity);
        labCoreMount.AttachToComponent(guard.RootComponent,default,snap,snap,snap,false);
        labCoreMount.SetRelativeLocation(new FVector(0,-14,134),false,out _,true);
        Part(labCoreMount,new(0,4,0),new(17,2,22),dark);
        Part(labCoreMount,new(0,2.7,0),new(11,1,16),metal);
        Part(labCoreMount,new(0,2,0),new(9,1,14),dark);
        foreach (int s in new[]{-1,1})
            Part(labCoreMount,new(s*2.6,1.4,0),new(1.3,1,9),trim);
        panel.AttachToComponent(labCoreMount,default,snap,snap,snap,false);
        labPlate = panel;
        labCoreHit = LabSentryBox(panel,new(0,-1.2,0),new(9,4.7,12));
        Part(panel,default,new(17,7,24),dark);
        Part(panel,new(0,-3.8,0),new(12,1,19),trim);
        Part(panel,new(0,-4.5,0),new(11,1,17),dark);
        foreach (int slot in new[]{0,-1,1})
        {
            Part(panel,new(0,-5.05,slot*4.3),new(7.8,.3,3),metal);
            labFuseBars.Add(Part(panel,new(0,-5.3,slot*4.3),new(7,1,2.5),PlayerTracerMaterial));
        }
        foreach (int s in new[]{-1,1})
        {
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
        // An exposed pull bar, clear of the three charge indicators.
        Part(panel,new(-6.6,-7,0),new(2.5,2.6,18),dark);
        foreach (int s in new[]{-1,1})
        {
            Part(panel,new(-6.6,-5.5,s*8.6),new(3.4,6,2.6),trim);
            Part(panel,new(-6.6,-8.6,s*8.6),new(1.1,.4,1.1),metal);
            Part(panel,new(-6.6,-7,s*6.7),new(2.8,2.9,.65),metal);
        }
        for (int i=0;i<3;i++)
        {
            var lead = Part(guard.RootComponent,default,FVector.One,i==1 ? trim : dark);
            lead.SetVisibility(false);
            labLeads.Add(lead);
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
        if (labStun>0 || labSentryDown || !Alive(labSentry) || LabThrowing || LabInFlight || labClimbing || LabSliding) return false;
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
        PromptText = !behind ? "Sentry   /   Get behind" : !ready ? "[CTRL]  Sneak behind sentry" : "[F]  Execute sentry   /   Tear out core";
        if (!behind || !ready || !LabPress("F")) return false;

        BeginLabExecution(guard,dir);
        return true;
    }

    private void BeginLabExecution(ASkeletalMeshActor guard,FVector dir)
    {
        if (!labStabbing && (labPunchTime>0 || labFlinch>0 || labClosing)) IdleLabSentry();
        labClosing = false;
        labFlinch = 0;
        labPunchSide = 0;
        labPunchTime = 0;
        AttachLabPlate();
        labCutOrigin = guard.ActorLocation;
        labCutForward = dir;
        labCutRight = FVector.Cross(new FVector(0,0,1),dir);
        labCutView = controller!.ControlRotation;
        labCutEye = bodyEye!.GetSocketLocation(default);
        BeginLabTakedown(guard);
    }

    private void AttachLabPlate()
    {
        const EAttachmentRule keep = EAttachmentRule.KeepWorld;
        if (labCoreMount!.AttachSocketName.IsNone)
            labCoreMount.AttachToComponent(labManny!,"spine_04",keep,keep,keep,false);
    }

    private void BreakLabFuse()
    {
        foreach (var bar in labFuseBars) bar.SetVisibility(false);
        AttachLabPlate();
    }

    private void DropLabSentry(FVector forward)
    {
        if (labSentryDown || !Alive(labSentry)) return;
        labSentryDown = true;
        labStun = LabPinFraction = 0;
        labPinQueued = false;
        labReturnTime = SentryDelay;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        labCoreHit!.CollisionEnabled = ECollisionEnabled.NoCollision;
        if (labHeadless) labSensor!.CollisionEnabled = ECollisionEnabled.NoCollision;
        if (!ExecutingSentry) BreakLabFuse();
        var mesh = labManny!;
        mesh.SetCollisionProfileName("Ragdoll",true);
        mesh.SimulatePhysics = true;
        mesh.WakeAllRigidBodies();
        mesh.SetAllPhysicsAngularVelocityInDegrees(new FVector(),false);
        // A pinned chassis is already on the mat. Let it settle without a second launch.
        mesh.SetAllPhysicsLinearVelocity(labPinning ? new FVector(0,0,-16)
            : labStabbing ? forward*18+new FVector(0,0,-26)
            : forward*78+new FVector(0,0,-95),false);
        if (!labPinning && !labStabbing) mesh.AddImpulse(forward*160+new FVector(0,0,-60),"spine_05",true);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.38f,.78f);
    }

    private void DetachLabCore()
    {
        labCutFlash = labPlate!.GetSocketLocation(default);
        labCoreHit!.CollisionEnabled = ECollisionEnabled.NoCollision;
        // Keep the actual module under hand control when the spine goes to physics.
        labPlate.SetAbsolute(true,true,true);
        StartLabSparks(labCutFlash,labPinning ? new FVector(0,0,-1) : labCutForward);
        bodyMotion?.Impulse(.95);
        if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.68f,.84f);
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.62f,1.42f);
    }

    private void AdvanceLabExecution(double previous,double t)
    {
        if (previous<StrikeAt) PosePinnedSentry(previous,t);
        const double gripAt = .405;
        if (previous<gripAt && t>=gripAt && CardDropSound is not null)
            UGameplayStatics.PlaySound2D(CardDropSound,.4f,.76f);
        if (previous<StrikeAt && t>=StrikeAt) DetachLabCore();
        if (previous<ReleaseAt && t>=ReleaseAt) DropLabSentry(labCutForward+labCutRight*.29);
        for (int i=0;i<labFuseBars.Count;i++)
        {
            double off = StrikeAt+.07+i*.047;
            if (previous<off && t>=off) labFuseBars[i].SetVisibility(false);
        }
        if (previous<.79 && t>=.79 && MovementCues.Count==6)
            UGameplayStatics.PlaySound2D(MovementCues[5],.36f,1.18f);
        if (previous < .93 && t >= .93 && MovementCues.Count==6)
            UGameplayStatics.PlaySound2D(MovementCues[4],.44f,.73f);
        if (t<1) return;
        LabMessage("Sentry offline");
        EndLabTakedown();
    }

    private void StartLabSparks(FVector origin,FVector forward)
    {
        labSparkOrigin = origin;
        labSparkForward = forward;
        labSparkRight = FVector.Cross(new FVector(0,0,1),forward);
        if (labSparkRight.Length()<.1) labSparkRight = labCutRight;
        labSparkAge = 0;
        labFlash!.SetWorldLocation(origin-forward*10,false,out _,true);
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
            var up = FVector.Cross(labSparkForward,labSparkRight);
            var v = labSparkRight*(Math.Sin(a)*188)+up*(Math.Cos(a)*162)
                +new FVector(0,0,80)-labSparkForward*45;
            var tip = labSparkOrigin + v*(age*speed) - new FVector(0,0,430*age*age);
            var rotation = MathLibrary.MakeRotFromX(v-new FVector(0,0,860*age));
            spark.SetWorldTransform(new FTransform(rotation,tip,new FVector((.03+.017*(i%4))*(1-age/life),.0019,.0019)),false,out _,true);
        }
    }

    private void FinishLabExtraction()
    {
        if (!labSentryDown) DropLabSentry(labCutForward);
        if (labSparkAge>=0) PoseLabSparks(1);
        labSparkAge = -1;
        labPlate!.SetVisibility(false,true);
        foreach (var lead in labLeads) lead.SetVisibility(false);
    }

    private void ApplyLabExecutionView(ref FVector offset)
    {
        double t = LabTakePhase;
        if (labStabbing) { ApplyLabRiposteView(labTakeTime,ref offset); return; }
        if (GroundExtraction) { ApplyGroundView(ref offset); return; }
        if (RearExtraction) { ApplyRearView(ref offset); return; }
        double weight = RampLab(t,0,.25)-RampLab(t,.74,1);
        double strain = RampLab(t,.285,.415)-RampLab(t,.415,StrikeAt);
        double yank = RampLab(t,StrikeAt,.54)-RampLab(t,.54,.71);
        double tilt = RampLab(t,StrikeAt,.51)-RampLab(t,.51,.64);
        double fall = RampLab(t,.56,.91);

        var close = InCut(-77-5*strain-15*yank,-7+4*strain-6*tilt,145-3*strain+4*yank-18*fall);
        var point = InCut(40*fall,5*fall,137-57*fall);
        double slamRoll = 0;
        if (labPinning)
            PinLabView(t,yank,ref weight,ref close,ref point,out slamRoll);
        var eye = labCutEye+(close-labCutEye)*weight;
        var aim = MathLibrary.FindLookAtRotation(close,point);
        aim.Roll = -2+5*strain-7*tilt+3*fall+slamRoll;
        aim.Pitch += 3.7*tilt-2.5*yank;
        controller!.ControlRotation = new FRotator(FQuat.Slerp(labCutView.ToQuaternion,aim.ToQuaternion,weight));
        var parent = bodyEye!.AttachParent;
        var origin = MathLibrary.TransformLocation(parent.GetSocketTransform(bodyEye.AttachSocketName),originalEye);
        offset = eye-origin;
        bodyEye.FieldOfView = (float)(95-15*weight-3*strain+8*tilt);
        if (t>=StrikeAt) PullLabCore(eye,t);
    }

    private void PullLabCore(FVector eye,double t)
    {
        var view = controller!.ControlRotation;
        double rip = RampLab(t,StrikeAt,.555);
        double settle = RampLab(t,.555,.705);
        double fling = RampLab(t,.72,.9);
        var held = eye+MathLibrary.GetForwardVector(view)*(38+9*settle+14*fling)
            +MathLibrary.GetRightVector(view)*(15+2*settle+38*fling)
            +MathLibrary.GetUpVector(view)*(1-4*settle-53*fling*fling);
        var core = labCutFlash+(held-labCutFlash)*rip;
        var turn = new FRotator(17*rip-10*settle-95*fling,
            MathLibrary.MakeRotFromX(labCutForward).Yaw-90+12*rip+27*fling,8*rip-16*settle-69*fling);
        var rotation = turn.ToQuaternion;
        if (labPinning)
        {
            var local = new FRotator(turn.Pitch,-90+12*rip+27*fling,turn.Roll);
            rotation = FQuat.Slerp(labCoreMount!.GetSocketTransform(default).Rotation,
                view.ToQuaternion*local.ToQuaternion,rip);
        }
        labPlate!.SetWorldTransform(new FTransform(rotation,core),false,out _,true);

        PoseLabLeads(t-StrikeAt);
    }

    private void PoseLabLeads(double age)
    {
        // Three leads stretch from the exposed socket and snap in quick succession.
        for (int i=0;i<labLeads.Count;i++)
        {
            var lead = labLeads[i];
            double end = .082+i*.019;
            lead.SetVisibility(age<end);
            if (age>=end) continue;
            var pin = new FVector((i-1)*3.5,2,4-i*5);
            var start = MathLibrary.TransformLocation(labCoreMount!.GetSocketTransform(default),pin);
            var tip = MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),pin);
            var cable = tip-start;
            lead.SetWorldTransform(new FTransform(MathLibrary.MakeRotFromX(cable),(start+tip)*.5,
                new FVector(cable.Length()*.01,.009,.009)),false,out _,true);
        }
    }

    private LabHand PoseLabExecution(LabHand pose,int side)
    {
        if (GroundExtraction) return PoseGroundHands(pose,side);
        if (RearExtraction) return PoseRearHands(pose,side);
        double t = LabTakePhase;
        bool left = side<0;
        double reach = left ? RampLab(t,.045,.25) : RampLab(t,.115,.30);
        double close = RampLab(t,.235,.32);
        double pull = RampLab(t,StrikeAt,.565);
        double release = RampLab(t,.735,.805);
        double blend = reach*(1-RampLab(t,left ? .54 : .79,left ? .755 : .94));

        // Project the brace and the module edge through the two different camera FOVs.
        var look = controller!.ControlRotation;
        var contact = left ? InCut(-3,-19,148)
            : MathLibrary.TransformLocation(labPlate!.GetSocketTransform(default),new FVector(-6.6,-7,0));
        if (labPinning)
            PinLabHands(t,side,ref reach,ref close,ref blend,ref contact);
        var to = contact-bodyEye!.GetSocketLocation(default);
        double depth = Math.Max(20,FVector.Dot(to,MathLibrary.GetForwardVector(look)));
        double reachDepth = left ? 39 : 40-9*pull;
        double scale = reachDepth*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
            / (depth*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
        double y = side*FVector.Dot(to,MathLibrary.GetRightVector(look))*scale;
        double z = FVector.Dot(to,MathLibrary.GetUpVector(look))*scale;
        // Curl across the handle before the yank, then give the thumb clearance on the way out.
        double outside = left ? 5 : 6.3+2.2*pull;
        var target = new FVector(reachDepth-6,Math.Clamp(y+outside,4,32),Math.Clamp(z-(left ? 3 : 1.3),-24,9));
        if (left) target += new FVector(-8,12,-11)*pull;
        double relax = left ? pull : release;
        double grip = (left ? .26 : .98)*close*(1-relax);
        double squeeze = left ? 0 : .42*grip;
        return pose with {
            Wrist=pose.Wrist+(target-pose.Wrist)*blend,
            Open=pose.Open*(1-blend)+(1-close+relax*.85)*blend,
            Fist=pose.Fist*(1-blend)+squeeze*blend,
            Token=pose.Token*(1-blend)+(grip-squeeze)*blend,
            Brace=pose.Brace*(1-blend)+(left ? .93 : .12)*blend,
            Gesture=(1-squeeze)*blend
        };
    }
}
