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
    private double labPunchTime, labFlinch, labFlinchDuration;
    private USceneComponent? labCoreMount;
    private UBoxComponent? labCoreHit;
    internal bool ExecutingSentry => labTakeTarget is not null && labTakeTarget == labSentry;
    private readonly List<UStaticMeshComponent> labLeads = new();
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
        SetLabLock(false);
        StopLabWarning();
        if (Alive(labSentry)) labSentry!.DestroyActor();
        labPunchSide = 0;
        labSentryDown = false;
        labChain = labBeat = labLastChain = 0;
        labContact = GuardContact.Miss;
        labHammerRising = labOnMat = false;
        labStunLift = labPinning = labPinQueued = false;
        labStun = LabPinFraction = 0;
        labReturnTime = 0;
        if (!respawning) labNextJab = 1;
        ResetLabIntegrity();
        labHeadless = labClosing = false;
        labShellAge = labSparkAge = -1;
        labShell = null;
        labSensor = null;
        labFlinch = 0;
        labClashReturning=false;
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
        BuildLabWarning(guard);
        ResetLabPatrol();
    }

    private void IdleLabSentry() => labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
        "/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle.MM_Idle"),true);

    // Include the part of the frame before contact. A late strike can trade damage.
    private bool MaintainsAttack(double at)
    {
        if (labPunchSide==0 || LabPerfect) return false;
        if (labPunchTime>=PunchContact)
            return labBeat+1<chainLimit && labPunch==LabPunch.Blue &&
                labContact is GuardContact.Hit or GuardContact.Block;
        return labPunch!=LabPunch.Plain || at>=PunchContact-ParryLead;
    }

    private void HitLabSentry(FVector forward,FVector across,bool melee,double withinTick=0)
    {
        if (labSentryDown || (melee && labStun>0)) return;
        bool counter=melee && (labCounterStrike || labBlueStrike);
        // A counter must start below the notch to stun. Reaching the melee
        // floor also allows a standing execution without forcing a stun.
        bool finish=melee && labCounterStrike && labFinishEligible;
        labHammerRising=false;
        int damage=!melee ? 34 : labBlueStrike ? LabBreakDamage :
            counter ? LabCounterDamage-2*LightCounterDamage : LabBladeEquipped ? 16 : 12;
        DamageLabSentry(damage,melee);
        if (LabSentryHealth<=0)
        {
            DropLabSentry(forward+across*.38);
            LabMessage("Sentry offline");
            return;
        }
        if (melee && !counter && MaintainsAttack(labPunchTime+withinTick))
        {
            // Preserve the moving joint, telegraph and the queued next beat.
            LabMessage("Armored",.30f);
            return;
        }
        if (melee && labBlueStrike)
        {
            BreakLabGuard(forward);
            return;
        }
        if (finish)
        {
            StunLabSentry(uppercut:!LabBladeEquipped);
            return;
        }
        AlertLabImpact(forward);
        if (labStun>0) return;
        AttachLabPlate();
        labPunchSide = 0;
        labPunchTime = -.15;
        labClosing = false;
        labFlinch = labFlinchDuration = .31;
        GuardWasHit(melee && !counter);
        if (counter)
        {
            labPunchTime=-.55;
            if (AdaptiveGuard) Tactic(Duel.Recover,.45);
        }
        bool right = FVector.Dot(across,MathLibrary.GetForwardVector(labSentry!.ActorRotation))<0;
        var clip = right ? "MM_Death_Left_01" : "MM_Death_Right_01";
        PlayLabRecoil(clip,labFlinchDuration);
    }

    private readonly Dictionary<int,TStrongObjectPtr<UAnimSequence>> labGuardClips = new();

    private TStrongObjectPtr<UAnimSequence>? labWindups, labPlainClip;
    private void LoadLabGuardClips()
    {
        LoadLabSteps();
        labHammerClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabRedHammer.AS_LabRedHammer"));
        labClashClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabBlueClash.AS_LabBlueClash"));
        labPlainClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabFlowProbe_Straight_LeftHook.AS_LabFlowProbe_Straight_LeftHook"));
        labWindups=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabWindups.AS_LabWindups"));
        for (int i=0;i<GuardChains.Length;i++)
        {
            var clip = "AS_LabFlow"+string.Join("_",Array.ConvertAll(GuardChains[i],b=>b.Move.ToString()));
            labGuardClips[i] = new(StaticLoadObject<UAnimSequence>(
                $"/Game/OFFAIR/MotionLab/{clip}.{clip}"));
        }
    }

    private void StartLabPunch()
    {
        var beat = CurrentBeat;
        int side = beat.Side;
        labContact = GuardContact.Miss;
        labClosing = false;
        labPunchSide = side;
        labOnWindup=false;
        if (!AdaptiveGuard) labPunch=RollLabPunch();
        labPunchTime=0;
        if (labPunch==LabPunch.Blue) ChooseLabJoint();
        PlanLabStep();
        if (labPunch!=LabPunch.Plain)
        {
            StartLabCharge();
            var light = labPunchLight!;
            const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
            light.AttachToComponent(labManny!,"spine_04",snap,snap,snap,false);
            light.SetLightColor(labPunch==LabPunch.Blue ? new FLinearColor(.008f,.15f,1,1)
                : new FLinearColor(1,.01f,.003f,1),false);
        }
        labParryArmed = false;
        AttachLabPlate();
        if (labBeat==0)
        {
            var attack=HammerAttack ? labHammerClip : LabClashAttack ? labClashClip : LabPlainAttack ? labPlainClip : labGuardClips[labChain];
            labManny!.PlayAnimation(attack!.Value!,false);
            labManny.Stop();
        }
        // A link stays on the same sequence. Its first key is the outgoing
        // strike's withdrawal, never the neutral stance.
        labManny!.SetPosition(labBeat,false);
        if (beat.Heavy && labServoCue?.Value is { } servo)
            UGameplayStatics.SpawnSound2D(servo,labPunch==LabPunch.Red ? .44f : .55f,
                labPunch==LabPunch.Red ? .74f : beat.Move==GuardMove.PlantedHeel ? 1.18f : .91f);
        else if (LabPlainAttack && labServoCue?.Value is { } prepare)
            UGameplayStatics.SpawnSound2D(prepare,.32f,labBeat==2 ? .84f : 1.1f);
    }

    private void TickLabSentry(double delta,bool exposed,bool facing,bool guardPressed,FVector toBody)
    {
        if (LabClashWindow)
        {
            HoldLabClash();
            return;
        }
        if (labHammerRising) { RiseFromHammer(delta); return; }
        if (labFlinch>0)
        {
            if (labClashReturning)
            {
                ReturnLabClash(delta);
                return;
            }
            if (labFlinchDuration>1 && labBlueArc>.15) return;
            labFlinch = Math.Max(0,labFlinch-delta);
            // Short reactions before a brace still start on the hit frame.
            double phase=1-labFlinch/labFlinchDuration;
            bool joint=labFlinchDuration>1;
            bool knee=joint && labJoint is WeakJoint.KneeL or WeakJoint.KneeR;
            double amount=knee ? .58 : joint ? .235 : .148;
            double pose=RampLab(phase,0,knee ? .36 : .23)-RampLab(phase,joint ? .68 : .42,1);
            labManny!.SetPosition((float)(amount*pose),false);
            if (labFlinch<=0) IdleLabSentry();
            return;
        }
        if (labPunchSide==0)
        {
            labPunchTime = Math.Min(0,labPunchTime+delta);
            if (!CanCommit || labPunchTime<0 || (!exposed && !CanStartLabStep(toBody))) return;
            ChooseLabChain(toBody.Length()>StepReach);
            if (!facing && labStrikeSide==0 && !LookingAtLabAttack(toBody))
                LabMessage("Sentry   /   Face the attack",.54f);
        }

        double previous = labPunchTime;
        labPunchTime = LabPerfect ? Math.Min(PunchContact+.12,labPunchTime+delta*.28)
            : labPunchTime+delta;
        // A correctly timed click reserves the current blow only until the
        // player's strike connects. Movement and obstructions still matter.
        if (labBlueStrike && labStrikeSide!=0 && previous<PunchContact && labStrikeAge<LabStrikeContact)
            labPunchTime=Math.Min(labPunchTime,PunchContact-.001);
        double t = labPunchTime;
        if (previous<PunchContact-ParryLead && t>=PunchContact-ParryLead)
        {
            if (labPunch==LabPunch.Red && labSnapCue?.Value is { } snap)
                UGameplayStatics.SpawnSound2D(snap,.82f);
            if (labJabAir?.Value is { } air)
                UGameplayStatics.SpawnSound2D(air,labPunch==LabPunch.Red ? .84f : CurrentBeat.Heavy ? .66f : .38f,
                    labPunch==LabPunch.Red ? .62f : CurrentBeat.Heavy ? .72f : 1.18f);
        }
        if (previous<PunchContact)
        {
            if (labPunch!=LabPunch.Blue && guardPressed && facing && exposed && t>=PunchContact-LabGuardWindow)
                labParryArmed=true;
            if (t>=PunchContact)
            {
                int attempt = AttemptId;
                ResolveLabPunch(exposed,facing,toBody);
                if (AttemptId!=attempt || labPunchSide==0) return;
            }
        }
        if (!LabPerfect && t>=PunchContact+CurrentBeat.Join && labBeat+1<chainLimit
            && labContact is GuardContact.Block or GuardContact.Hit or GuardContact.Deflected)
        {
            if (exposed)
            {
                labBeat++;
                StartLabPunch();
                return;
            }
            // Range was lost at the join. Play out the complete withdrawal,
            // even if the player steps back in before the end of this beat.
            labContact = GuardContact.Miss;
        }
        PoseLabBeat(delta);
        if (LabPerfect || t<PunchContact+CurrentBeat.Recover) return;
        // Hold the ready frame until the patrol or next exchange takes over.
        labPunchSide = 0;
        if (AdaptiveGuard) EndExchange();
        else labPunchTime = -(.43+.32*Random.Shared.NextDouble()+(CurrentBeat.Heavy ? .22 : 0));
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
        if (!behind && LabGuardAggressive) return false;
        bool ready = labLow && player.IsCrouched && !player.CharacterMovement.IsFalling();
        PromptText = !behind ? "Sentry   /   Get behind" : !ready ? "[CTRL]  Sneak behind sentry" : "[F]  Execute sentry   /   Tear out core";
        if (!behind || !ready || !LabPress("F")) return false;

        BeginLabExecution(guard,dir);
        return true;
    }

    private void BeginLabExecution(ASkeletalMeshActor guard,FVector dir)
    {
        ClearDuel();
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
        ClearDuel();
        labSentryDown = true;
        labClashReturning=false;
        LabSentryHealth = labHealthBeforeHit = 0;
        ResetLabPressure();
        labBlueArc=0;
        LabDetection = 0;
        labHasSight = false;
        LabAlert = "Offline";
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
        // Grounded shells settle in place. A kneeling shell tips forward.
        mesh.SetAllPhysicsLinearVelocity(GroundExtraction ? new FVector(0,0,-16)
            : labStabbing || KneelingExtraction ? forward*18+new FVector(0,0,-26)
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
        StartLabSparks(labCutFlash,GroundExtraction ? new FVector(0,0,-1) : labCutForward);
        bodyMotion?.Impulse(.95);
        if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[4],.68f,.84f);
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.62f,1.42f);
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
        if (GroundExtraction) ApplyGroundView(ref offset);
        else if (RearExtraction) ApplyRearView(ref offset);
        else if (KneelingExtraction && labTakeTime>=KneelAt) ApplyPinView(ref offset);
        else ApplyLabRiposteView(labTakeTime,ref offset);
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
        if (GroundExtraction) return PoseGroundHands(pose,side,labTakeTime);
        if (RearExtraction) return PoseRearHands(pose,side);
        return PosePinHands(pose,side);
    }
}
