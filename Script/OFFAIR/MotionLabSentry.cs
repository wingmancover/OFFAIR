using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Keep movement collision separate from the animated weapon hit boxes.
    private (UMaterialInterface Dark, UMaterialInterface Trim, UMaterialInterface Metal) labFuseMaterials;
    private const double SentryDelay = 5;
    internal int LabSentryCountdown => labSentryDown && !LabCarryBusy ? (int)Math.Ceiling(opponent.ReturnTime) : -1;
    internal bool ExecutingSentry => labTakeTarget is not null && labTakeTarget == labSentry;
    internal float LabCutWeight
    {
        get
        {
            double phase=clashFinish ? (labStrikeAge+ClashLead)/(ClashLead+ClashPress+ClashEnd) :
                labHammerCombo ? HammerTime/HammerEnd : LabTakePhase;
            return (float)(RampLab(phase,0,.17)-RampLab(phase,.83,1));
        }
    }

    private void TickLabRespawn(float delta)
    {
        if (!labSentryDown) return;
        if (!Alive(labSentry) || labManny is null || !SystemLibrary.IsValid(labManny))
        {
            ResetLabSentry(respawning:true);
            return;
        }
        if (Focused && (LabCarryBusy || pendingFall is not null || labHammerCombo || LabClashActive)) return;
        opponent.ReturnTime = Math.Max(0,opponent.ReturnTime-delta);
        if (opponent.ReturnTime>0 || ExecutingSentry) return;
        var offset = player!.ActorLocation-labSentryPost;
        offset.Z = 0;
        if (offset.Length()<105 || Crowded(labSentryPost)) return;
        ResetLabSentry(respawning:true);
    }

    private void ResetLabSentry(bool respawning = false)
    {
        if (Focused)
        {
            ClearLabCarry();
            SetLabLock(false);
            ClearLabSlip();
            pendingFall=null;
            if (windingFist || powerFist) labStrikeSide=0;
            ResetFistString();
        }
        StopHammerWarning();
        if (Alive(labSentry)) labSentry!.DestroyActor();
        opponent.PunchSide = 0;
        opponent.Down = false;
        opponent.Chain = opponent.Beat = opponent.LastChain = 0;
        opponent.Contact = GuardContact.Miss;
        opponent.HammerRising = false;
        opponent.DriveContactFrame = 0;
        opponent.ReturnTime = 0;
        opponent.FaultAge=0;
        ResetLabIntegrity();
        opponent.Closing = false;
        opponent.PalmTravel=default;
        opponent.SparkAge = -1;
        opponent.Flinch = 0;
        opponent.PunchTime = respawning ? -.65 : 0;
        opponent.Sparks.Clear();
        SpawnLabMannequin(opponent,LabArena ? GuardSpawnPoints[opponent.Slot].ActorRotation : new FRotator(0,-90,0));
        IdleLabSentry();
        BuildHammerWarning(labSentry!);
        ResetLabPatrol();
    }

    private void SpawnLabMannequin(LabOpponent target,FRotator rotation)
    {
        var guard = SpawnActor<ASkeletalMeshActor>(new TSubclassOf<ASkeletalMeshActor>(),
            new FTransform(rotation,target.Post),
            spawnMethod:ESpawnActorCollisionHandlingMethod.AlwaysSpawn,owner:this);
        target.Actor = guard;
        var mesh = guard.GetComponentsByClass<USkeletalMeshComponent>().First();
        target.Mesh = mesh;
        mesh.Mobility = EComponentMobility.Movable;
        mesh.SetSkinnedAssetAndUpdate(StaticLoadObject<USkeletalMesh>(
            "/Game/Characters/Mannequins/Meshes/SKM_Manny_Simple.SKM_Manny_Simple"),true);
        mesh.SetCollisionProfileName("BlockAllDynamic",true);
        // A swinging wrist must not move the pawn before the timed impact.
        mesh.SetCollisionResponseToChannel(ECollisionChannel.ECC_Pawn,ECollisionResponse.ECR_Ignore);
        target.Capsule = guard.AddComponentByClass<UCapsuleComponent>(true,FTransform.Identity,c =>
        {
            c.SetCapsuleSize(36,88,false);
            c.CollisionEnabled = ECollisionEnabled.QueryOnly;
            c.CollisionResponseToAllChannels = ECollisionResponse.ECR_Ignore;
            c.SetCollisionResponseToChannel(ECollisionChannel.ECC_Pawn,ECollisionResponse.ECR_Block);
        });
        const EAttachmentRule snap = EAttachmentRule.SnapToTarget;
        target.Capsule.AttachToComponent(mesh,default,snap,snap,snap,false);
        target.Capsule.SetRelativeLocation(new FVector(0,0,88),false,out _,true);
        BuildLabSparks(target,guard);
    }

    private void IdleLabSentry() => labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
        "/Game/Characters/Mannequins/Anims/Unarmed/MM_Idle.MM_Idle"),true);

    private void HitLabSentry(FVector forward,FVector across,bool melee,bool brokeGuard=false)
    {
        if (labSentryDown) return;
        bool counter=melee && labCounterStrike;
        opponent.HammerRising=false;
        bool alreadyDizzy=LabWeak;
        DamageLabSentry(melee ? StrikePower : 34,melee);
        if (opponent.Health<=0)
        {
            DropLabSentry(forward+across*.38,hold:melee);
            if (!melee) LabMessage("Sentry offline");
            return;
        }
        // Apply damage, but keep a live red attack moving through contact.
        if (HammerWinding)
        {
            StartLabSparks(LabLockPoint-forward*10,forward);
            return;
        }
        // Include the join between two punches and the sentry's quick reply.
        bool interrupt=opponent.PunchSide!=0;
        opponent.Contact=GuardContact.Miss;
        opponent.ChainLimit=0;
        AlertLabImpact(forward);
        opponent.StepTaken=opponent.StepDistance=0;
        opponent.PunchSide = 0;
        opponent.PunchTime = -.15;
        opponent.Closing = false;
        if (alreadyDizzy)
        {
            if (opponent.FaultAge>0) opponent.Flinch=opponent.FlinchDuration=.21;
            return;
        }
        opponent.Flinch = opponent.FlinchDuration = .31;
        bool power=melee && powerFist;
        GuardWasHit(melee && !counter && !power);
        var reaction=!melee ? LabReaction.Body
            : SlapStrike ? LabReaction.SlapStep
            : brokeGuard ? LabReaction.Open
            : counter || power ? LabReaction.Heavy
            : FormStrike ? BoxingReaction
            : FVector.Dot(across,MathLibrary.GetForwardVector(labSentry!.ActorRotation))<0
                ? LabReaction.Left : LabReaction.Right;
        if (power)
        {
            // A heavy opens a short opportunity for a fast follow-up, without chaining guard breaks.
            opponent.PunchTime=-.22;
        }
        if (counter)
        {
            opponent.PunchTime=-.55;
            if (AdaptiveGuard) Tactic(Duel.Recover,.45);
        }
        double duration=reaction switch
        {
            // Guard windows depend on the beat, not the randomly drawn pose.
            _ when melee && HoldingGuard=>.13,
            _ when melee && FormStrike && fistBeat==2=>.48,
            LabReaction.SlapStep=>brokeGuard ? .56 : counter ? .46 : .39,
            LabReaction.SnapDrive=>.43,
            LabReaction.Open=>.56, LabReaction.Slam=>.38, LabReaction.Heavy=>counter ? .46 : power ? .39 : .34,
            _=>interrupt ? .28 : opponent.FlinchDuration
        };
        ReactLab(reaction,duration);
        if (reaction==LabReaction.SlapStep)
        {
            // The catch step is baked relative to +Y, the guard's facing axis.
            // Match its supporting foot even when contact came at an angle.
            var facing=labSentry!.ActorRotation;
            opponent.PalmTravel=-MathLibrary.GetForwardVector(facing)*16-MathLibrary.GetRightVector(facing)*18;
        }
        else if (reaction==LabReaction.SnapDrive)
        {
            // Keep the travel on the struck guard even if the player changes targets.
            var away=labSentry!.ActorLocation-player!.ActorLocation;
            away.Z=0;
            if (away.Length()>1) opponent.PalmTravel=FVector.Normalize(away)*60;
        }
    }

    private void AdvancePalmStumble(double from,double to)
    {
        if (opponent.PalmTravel.Length()<1) return;
        var guard=labSentry!;
        var here=guard.ActorLocation;
        var shift=opponent.PalmTravel*(RampLab(to,0,.82)-RampLab(from,0,.82));
        // Sweep every short section, including during long frames. A blocked
        // step loses the unused travel immediately, never releasing it later.
        int slices=(int)Math.Ceiling(shift.Length()/5);
        for (int i=0;i<slices;i++)
        {
            var next=here+shift/slices;
            if (!CanStepLabGuard(here,next) || (AdaptiveGuard && (next-labSentryPost).Length()>PostRadius))
            {
                opponent.PalmTravel=default;
                break;
            }
            guard.SetActorLocation(next,false,out _,false);
            here=next;
        }
        // Scuff only on a real catch step. No foot sound on the fixed bag or at a blocked edge.
        if (from<.50 && to>=.50 && opponent.PalmTravel.Length()>1)
            PlayBoxSound(LabFoley.Skid,.47f,.92f);
        if (to>=.82) opponent.PalmTravel=default;
    }

    private readonly Dictionary<int,TStrongObjectPtr<UAnimSequence>> labGuardClips = new();

    private TStrongObjectPtr<UAnimSequence>? labPlainClip, labStandingJabClip, labCrouchedJabClip, labDriveClip;
    private void LoadLabGuardClips()
    {
        LoadLabSteps();
        labCrouchedJabClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabCrouchedJab.AS_LabCrouchedJab"));
        labStandingJabClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabStandingJab.AS_LabStandingJab"));
        labDriveClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabBlueClash.AS_LabBlueClash"));
        labClashClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabClashLift.AS_LabClashLift"));
        labPlainClip=new(StaticLoadObject<UAnimSequence>(
            "/Game/OFFAIR/MotionLab/AS_LabBoxingProbe_Straight_LeftHook.AS_LabBoxingProbe_Straight_LeftHook"));
        for (int i=0;i<GuardChains.Length;i++)
        {
            var prefix=GuardChains[i][0].Move==GuardMove.Jab ? "AS_LabBoxing" : "AS_LabFlow";
            var clip=prefix+string.Join("_",Array.ConvertAll(GuardChains[i],b=>b.Move.ToString()));
            labGuardClips[i] = new(StaticLoadObject<UAnimSequence>(
                $"/Game/OFFAIR/MotionLab/{clip}.{clip}"));
        }
    }

    private void StartLabPunch()
    {
        var beat = CurrentBeat;
        int side = beat.Side;
        opponent.Contact = GuardContact.Miss;
        opponent.Closing = false;
        opponent.BlindStart=BlindAttack;
        opponent.PunchSide = side;
        opponent.PunchTime=0;
        PlanLabStep();
        if (opponent.Beat==0)
        {
            // Sample the height once. Ducking after the wind-up won't snap the arm to a new pose.
            var jab=labBlend switch { <.2 => labStandingJabClip, >.7 => labCrouchedJabClip, _ => labPlainClip };
            var attack=HammerAttack ? labDriveClip : LabPlainAttack ? jab : labGuardClips[opponent.Chain];
            labManny!.PlayAnimation(attack!.Value!,false);
            labManny.Stop();
        }
        // A link stays on the same sequence. Its first key is the outgoing
        // strike's withdrawal, never the neutral stance.
        labManny!.SetPosition(opponent.Beat,false);
        if (HammerAttack)
        {
            opponent.DriveContactFrame=0;
            StartHammerWarning();
        }
        else if (beat.Heavy && labStepCue?.Value is { } step)
            UGameplayStatics.SpawnSound2D(step,.46f,beat.Move==GuardMove.PlantedHeel ? 1.18f : .91f);
        else if (LabPlainAttack && labStepCue?.Value is { } prepare)
            UGameplayStatics.SpawnSound2D(prepare,.32f,opponent.Beat==2 ? .84f : 1.1f);
    }

    private void TickLabSentry(double delta,bool exposed,bool facing,FVector toBody)
    {
        if (opponent.HammerRising) { RiseFromHammer(delta); return; }
        if (LabWeak && opponent.FaultAge>0) { TickLabFault(delta); return; }
        if (opponent.Flinch>0)
        {
            double lastPhase=1-opponent.Flinch/opponent.FlinchDuration;
            opponent.Flinch = Math.Max(0,opponent.Flinch-delta);
            double phase=1-opponent.Flinch/opponent.FlinchDuration;
            AdvancePalmStumble(lastPhase,phase);
            labManny!.SetPosition((float)(.11+.89*phase),false);
            // The last reaction key is combat-ready. Patrol idle is taller and
            // would lift the chin between the third punch and the finishing cross.
            if (opponent.Flinch<=0 && !LabWeak && !LabGuardAggressive) IdleLabSentry();
            return;
        }
        if (LabWeak && opponent.PunchSide==0) { TickLabFault(delta); return; }
        if (opponent.PunchSide==0)
        {
            opponent.PunchTime = Math.Min(0,opponent.PunchTime+delta);
            if (squad.Count>1 && opponent.Slot!=attackTurn) return;
            if (!CanCommit || opponent.PunchTime<0 || (!exposed && !CanStartLabStep(toBody))) return;
            ChooseLabChain();
        }

        double previous = opponent.PunchTime;
        opponent.PunchTime+=delta;
        double t = opponent.PunchTime;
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
                if (AttemptId!=attempt || opponent.PunchSide==0) return;
            }
        }
        if (t>=PunchContact+CurrentBeat.Join && opponent.Beat+1<opponent.ChainLimit && opponent.Contact==GuardContact.Hit)
        {
            if (exposed)
            {
                opponent.Beat++;
                StartLabPunch();
                return;
            }
            // Range was lost at the join. Play out the complete withdrawal,
            // even if the player steps back in before the end of this beat.
            opponent.Contact = GuardContact.Miss;
        }
        PoseLabBeat(delta);
        if (t<PunchContact+CurrentBeat.Recover) return;
        // Hold the ready frame until the patrol or next exchange takes over.
        opponent.PunchSide = 0;
        if (AdaptiveGuard) EndExchange();
        else opponent.PunchTime = -(.43+.32*Random.Shared.NextDouble()+(CurrentBeat.Heavy ? .22 : 0));
    }

    private void BuildLabSparks(LabOpponent target,ASkeletalMeshActor guard)
    {
        UStaticMeshComponent Part(USceneComponent parent,FVector center,FVector size,UMaterialInterface ink)
            => SentryPart(guard,parent,center,size,ink);

        target.Flash = guard.AddComponentByClass<UPointLightComponent>(true,FTransform.Identity,c =>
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
            target.Sparks.Add(spark);
        }
    }

    private bool TryLabExecution()
    {
        if (labSentryDown || !Alive(labSentry) || labClimbing || LabSliding || opponent.HammerRising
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
        if (Focused && LabFinishing) RecordFinish();
        opponent.InFault=false;
        opponent.Down = true;
        opponent.HammerRising=false;
        opponent.PunchSide=0;
        opponent.Flinch=0;
        if (Focused) ClearLabSlip();
        StopHammerWarning();
        opponent.Health = opponent.HealthBeforeHit = 0;
        opponent.Detection = 0;
        opponent.HasSight = false;
        opponent.Alert = "Offline";
        opponent.ReturnTime = SentryDelay;
        opponent.Capsule!.CollisionEnabled = ECollisionEnabled.NoCollision;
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
        if (InchFinish) LaunchInchStrike(mesh,forward);
        else if (StandingChain) LaunchChainHook(mesh,forward);
        else if (labHammerCombo && HammerTime>=HammerKick) LaunchMatKick(mesh,forward);
        else if (clashFinish)
        {
            // Already landed and folding. Carry the existing sideways fall
            // into physics rather than launching the pelvis a second time.
            var lean=FVector.Normalize(FVector.Cross(new FVector(0,0,1),forward));
            mesh.SetAllPhysicsLinearVelocity(lean*51+new FVector(0,0,-100),false);
            mesh.AddImpulse(lean*91-forward*26+new FVector(0,0,-82),"spine_05",true);
        }
        else
        {
            mesh.SetAllPhysicsLinearVelocity(forward*78+new FVector(0,0,-95),false);
            mesh.AddImpulse(forward*160+new FVector(0,0,-60),"spine_05",true);
        }
    }

    private void StartLabSparks(FVector origin,FVector forward) => StartLabSparks(opponent,origin,forward);

    private static void StartLabSparks(LabOpponent target,FVector origin,FVector forward,double spread=0)
    {
        target.SparkOrigin = origin;
        target.SparkSpread = spread;
        target.SparkForward = forward;
        target.SparkRight = FVector.Cross(new FVector(0,0,1),forward);
        if (target.SparkRight.Length()<.1) target.SparkRight = new FVector(0,1,0);
        target.SparkAge = 0;
        target.Flash!.SetWorldLocation(origin-forward*10,false,out _,true);
    }

    private static void PoseLabSparks(LabOpponent target,double age)
    {
        target.Flash!.Intensity = (float)((target.SparkSpread>0 ? 1.7 : 7)*(1-RampLab(age,0,.115)));
        for (int i=0;i<target.Sparks.Count;i++)
        {
            var spark = target.Sparks[i];
            double life = .15+.035*(i%5);
            spark.SetVisibility(age<life);
            if (age>=life) continue;
            double a = i*2.4;
            double speed = .43 + .19*(i%5);
            var up = FVector.Cross(target.SparkForward,target.SparkRight);
            var v = target.SparkRight*(Math.Sin(a)*188)+up*(Math.Cos(a)*162)
                +new FVector(0,0,80)-target.SparkForward*45;
            // Split the existing pool between the two contact points.
            double edge=target.SparkSpread*(i%2==0 ? -1 : 1);
            if (edge!=0) v+=target.SparkRight*(Math.Sign(edge)*155);
            var tip = target.SparkOrigin + target.SparkRight*edge + v*(age*speed) - new FVector(0,0,430*age*age);
            var rotation = MathLibrary.MakeRotFromX(v-new FVector(0,0,860*age));
            spark.SetWorldTransform(new FTransform(rotation,tip,new FVector((.03+.017*(i%4))*(1-age/life),.0019,.0019)),false,out _,true);
        }
    }
}
