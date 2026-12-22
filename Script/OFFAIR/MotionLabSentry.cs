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
    private UPointLightComponent? labFlash;
    private readonly List<UStaticMeshComponent> labSparks = new();
    private bool labSentryDown;
    private const double SentryDelay = 5;
    private double labReturnTime;
    internal int LabSentryCountdown => labSentryDown && !LabCarryBusy ? (int)Math.Ceiling(labReturnTime) : -1;
    private double labPunchTime, labFlinch, labFlinchDuration;
    internal bool ExecutingSentry => labTakeTarget is not null && labTakeTarget == labSentry;
    internal float LabCutWeight
    {
        get
        {
            double phase=labHammerCombo ? HammerTime/HammerEnd : LabTakePhase;
            return (float)(RampLab(phase,0,.17)-RampLab(phase,.83,1));
        }
    }

    private FVector labSparkOrigin, labSparkForward, labSparkRight;
    private double labSparkAge;
    private void TickLabRespawn(float delta)
    {
        if (!labSentryDown) return;
        if (!Alive(labSentry) || labManny is null || !SystemLibrary.IsValid(labManny))
        {
            ResetLabSentry(respawning:true);
            return;
        }
        if (LabCarryBusy || pendingFall is not null) return;
        labReturnTime = Math.Max(0,labReturnTime-delta);
        if (labReturnTime>0 || ExecutingSentry) return;
        var offset = player!.ActorLocation-labSentryPost;
        offset.Z = 0;
        if (offset.Length()<105) return;
        ResetLabSentry(respawning:true);
    }

    private void ResetLabSentry(bool respawning = false)
    {
        ClearLabCarry();
        SetLabLock(false);
        ClearLabSlip();
        StopHammerWarning();
        if (Alive(labSentry)) labSentry!.DestroyActor();
        labPunchSide = 0;
        labSentryDown = false;
        labChain = labBeat = labLastChain = 0;
        labContact = GuardContact.Miss;
        labHammerRising = false;
        labReturnTime = 0;
        pendingFall=null;
        faultAge=0;
        // Resetting only the charge clock would turn a held fist into an unrequested jab.
        if (windingFist || powerFist) labStrikeSide=0;
        ResetFistString();
        ResetLabIntegrity();
        labClosing = false;
        labSparkAge = -1;
        labFlinch = 0;
        labPunchTime = respawning ? -.65 : 0;
        labSparks.Clear();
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
        BuildLabSparks(guard);
        BuildHammerWarning(guard);
        ResetLabPatrol();
    }

    private void IdleLabSentry() => labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
        "/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle.MM_Idle"),true);

    private void HitLabSentry(FVector forward,FVector across,bool melee,bool brokeGuard=false)
    {
        if (labSentryDown) return;
        bool counter=melee && labCounterStrike;
        labHammerRising=false;
        DamageLabSentry(melee ? StrikePower : 34);
        if (LabSentryHealth<=0)
        {
            DropLabSentry(forward+across*.38,hold:melee);
            LabMessage("Sentry offline");
            return;
        }
        // Only a live red tell grants armour. Lethal shots have already resolved.
        if (HammerWinding)
        {
            StartLabSparks(LabLockPoint-forward*10,forward);
            return;
        }
        // Include the join between two punches and the sentry's quick reply.
        bool interrupt=labPunchSide!=0;
        labContact=GuardContact.Miss;
        chainLimit=0;
        AlertLabImpact(forward);
        labStepTaken=labStepDistance=0;
        labPunchSide = 0;
        labPunchTime = -.15;
        labClosing = false;
        // Once the guard has folded, recoil within that pose. A standing
        // hit clip here would pop the guard and the locked view back up.
        if (faultAge>0)
        {
            labFlinch=labFlinchDuration=.21;
            return;
        }
        labFlinch = labFlinchDuration = .31;
        bool power=melee && powerFist;
        GuardWasHit(melee && !counter && !power);
        var reaction=!melee ? LabReaction.Body : LabAirStrike ? LabReaction.Slam
            : brokeGuard ? LabReaction.Open
            : counter || power || fistBeat==3 ? LabReaction.Heavy : BodyHook ? LabReaction.Body
            : FVector.Dot(across,MathLibrary.GetForwardVector(labSentry!.ActorRotation))<0
                ? LabReaction.Left : LabReaction.Right;
        if (power)
        {
            // A heavy opens a short opportunity for a fast follow-up, without chaining guard breaks.
            labPunchTime=-.22;
            if (brokeGuard) LabMessage("Guard broken",.42f);
        }
        if (counter)
        {
            labPunchTime=-.55;
            if (AdaptiveGuard) Tactic(Duel.Recover,.45);
        }
        double duration=reaction switch
        {
            LabReaction.Open=>.56, LabReaction.Slam=>.38, LabReaction.Heavy=>counter ? .46 : power ? .39 : .34,
            _=>interrupt ? .28 : labFlinchDuration
        };
        ReactLab(reaction,duration);
    }

    private readonly Dictionary<int,TStrongObjectPtr<UAnimSequence>> labGuardClips = new();

    private TStrongObjectPtr<UAnimSequence>? labPlainClip;
    private void LoadLabGuardClips()
    {
        LoadLabSteps();
        labHammerClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabRedHammer.AS_LabRedHammer"));
        labClashClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabBlueClash.AS_LabBlueClash"));
        labPlainClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabFlowProbe_Straight_LeftHook.AS_LabFlowProbe_Straight_LeftHook"));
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
        labPunchTime=0;
        PlanLabStep();
        if (labBeat==0)
        {
            var attack=HammerAttack ? labHammerClip : LabPlainAttack ? labPlainClip : labGuardClips[labChain];
            labManny!.PlayAnimation(attack!.Value!,false);
            labManny.Stop();
        }
        // A link stays on the same sequence. Its first key is the outgoing
        // strike's withdrawal, never the neutral stance.
        labManny!.SetPosition(labBeat,false);
        if (HammerAttack) StartHammerWarning();
        else if (beat.Heavy && labServoCue?.Value is { } servo)
            UGameplayStatics.SpawnSound2D(servo,.46f,beat.Move==GuardMove.PlantedHeel ? 1.18f : .91f);
        else if (LabPlainAttack && labServoCue?.Value is { } prepare)
            UGameplayStatics.SpawnSound2D(prepare,.32f,labBeat==2 ? .84f : 1.1f);
    }

    private void TickLabSentry(double delta,bool exposed,bool facing,FVector toBody)
    {
        if (labHammerRising) { RiseFromHammer(delta); return; }
        if (labFlinch>0)
        {
            labFlinch = Math.Max(0,labFlinch-delta);
            double phase=1-labFlinch/labFlinchDuration;
            double cursor=faultAge>0
                ? Math.Min(faultAge,.5)*(1-.48*Math.Sin(phase*Math.PI))
                : .11+.89*phase;
            labManny!.SetPosition((float)cursor,false);
            if (labFlinch<=0 && !LabWeak) IdleLabSentry();
            return;
        }
        if (LabWeak && labPunchSide==0) { TickLabFault(delta); return; }
        if (labPunchSide==0)
        {
            labPunchTime = Math.Min(0,labPunchTime+delta);
            if (!CanCommit || labPunchTime<0 || (!exposed && !CanStartLabStep(toBody))) return;
            ChooseLabChain();
            if (!facing && labStrikeSide==0 && !LookingAtLabAttack(toBody))
                LabMessage("Sentry   /   Face the attack",.54f);
        }

        double previous = labPunchTime;
        labPunchTime+=delta;
        double t = labPunchTime;
        if (previous<PunchContact-DriveLead && t>=PunchContact-DriveLead)
        {
            if (labJabAir?.Value is { } air)
                UGameplayStatics.SpawnSound2D(air,CurrentBeat.Heavy ? .74f : .38f,CurrentBeat.Heavy ? .72f : 1.18f);
        }
        if (previous<PunchContact)
        {
            if (t>=PunchContact)
            {
                int attempt = AttemptId;
                ResolveLabPunch(exposed,toBody);
                if (AttemptId!=attempt || labPunchSide==0) return;
            }
        }
        if (t>=PunchContact+CurrentBeat.Join && labBeat+1<chainLimit && labContact==GuardContact.Hit)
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
        if (t<PunchContact+CurrentBeat.Recover) return;
        // Hold the ready frame until the patrol or next exchange takes over.
        labPunchSide = 0;
        if (AdaptiveGuard) EndExchange();
        else labPunchTime = -(.43+.32*Random.Shared.NextDouble()+(CurrentBeat.Heavy ? .22 : 0));
    }

    private void BuildLabSparks(ASkeletalMeshActor guard)
    {
        UStaticMeshComponent Part(USceneComponent parent,FVector center,FVector size,UMaterialInterface ink)
            => SentryPart(parent,center,size,ink);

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
        if (labSentryDown || !Alive(labSentry) || labClimbing || LabSliding || labHammerRising
            || labStrikeSide!=0 || LabReloading || LabSwitching || LabControls) return false;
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
        PromptText = !behind ? "Sentry   /   Get behind" : !ready ? "[C]  Sneak behind sentry" : "[F]  Silent takedown";
        if (!behind || !ready || !LabPress("F")) return false;

        BeginLabFinish(true);
        return true;
    }

    private void DropLabSentry(FVector forward,bool hold=false)
    {
        if (labSentryDown || !Alive(labSentry)) return;
        ClearDuel();
        labSentryDown = true;
        labHammerRising=false;
        labPunchSide=0;
        labFlinch=0;
        ClearLabSlip();
        SetLabLock(false);
        LabSentryHealth = labHealthBeforeHit = 0;
        LabDetection = 0;
        labHasSight = false;
        LabAlert = "Offline";
        labReturnTime = SentryDelay;
        labSentryBody!.CollisionEnabled = ECollisionEnabled.NoCollision;
        if (hold && contactStop>0) pendingFall=forward;
        else ReleaseLabBody(forward);
    }

    private void ReleaseLabBody(FVector forward)
    {
        var mesh = labManny!;
        mesh.SetCollisionProfileName("Ragdoll",true);
        mesh.SimulatePhysics = true;
        mesh.WakeAllRigidBodies();
        mesh.SetAllPhysicsAngularVelocityInDegrees(new FVector(),false);
        mesh.SetAllPhysicsLinearVelocity(forward*78+new FVector(0,0,-95),false);
        mesh.AddImpulse(forward*160+new FVector(0,0,-60),"spine_05",true);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.38f,.78f);
    }

    private void StartLabSparks(FVector origin,FVector forward)
    {
        labSparkOrigin = origin;
        labSparkForward = forward;
        labSparkRight = FVector.Cross(new FVector(0,0,1),forward);
        if (labSparkRight.Length()<.1) labSparkRight = new FVector(0,1,0);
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
}
