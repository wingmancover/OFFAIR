using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double BladeGravity = 980, BladeLifetime = 2.25, BladeStep = 1.0/80;
    private readonly record struct LabArc(FVector Start, FVector Velocity)
    {
        internal FVector Point(double t) => Start + Velocity*t - new FVector(0,0,.5*BladeGravity*t*t);
        internal FVector Tangent(double t) => Velocity - new FVector(0,0,BladeGravity*t);
    }

    private LabArc labFlight;
    private double labFlightTime;
    private readonly List<AActor> labDiscIgnore = new();
    // The blade mesh pivots at its tip. Only the rebound traces its centre of mass.
    private const double BladeHalfLength = 13.7;
    private List<AActor>? labBounceIgnore;
    private FRotator labBounceRotation;
    private AStaticMeshActor? labDiscShell;
    private readonly AStaticMeshActor[] labDiscTrail = new AStaticMeshActor[3];
    internal bool LabInFlight { get; private set; }

    private readonly record struct LabPanel(AActor Actor, FVector Center, FVector Half);
    private readonly List<LabPanel> labPanels = new();

    private void PrepareLabFlight()
    {
        for (int i=0; i<labDiscTrail.Length; i++)
        {
            labDiscTrail[i] = CreateEffect(LabDisc.ActorLocation,PlayerTracerMaterial);
            labDiscTrail[i].ActorHiddenInGame = true;
        }
        labDiscIgnore.Add(player!);
        labDiscIgnore.Add(LabDisc);

        // The stage has visible cladding in front of its collision walls. Cache only authored,
        // axis-aligned static boxes. No collision or visibility-channel changes for other gameplay.
        UGameplayStatics.GetAllActorsWithTag("OA_3C_AUTHORED",out var authored);
        foreach (var actor in authored)
        {
            // Match the legacy placard in existing copies of the lab without resaving the map.
            if (actor is ATextRenderActor sign && sign.TextRender.Text.ToString()=="Q    /    CAMERA")
                sign.TextRender.Text = new FText("E    /    CAMERA");
            CacheLabHousing(actor);
            if (actor is not AStaticMeshActor panel || panel.ActorEnableCollision
                || panel.StaticMeshComponent.StaticMesh != FeedbackShape
                || panel.StaticMeshComponent.Mobility != EComponentMobility.Static) continue;
            var rotation = panel.ActorRotation;
            if (Math.Abs(rotation.Yaw)+Math.Abs(rotation.Pitch)+Math.Abs(rotation.Roll)>.01) continue;
            panel.GetActorBounds(false,out var center,out var half);
            if (half.Z >= 4 && half.X >= 2 && half.Y >= 2)
                labPanels.Add(new(panel,center,half));
        }
    }

    // Clip to the first entry face of a decorative box before the nearest physics hit.
    private static bool ClipPanel(LabPanel panel, FVector start, FVector delta, ref double limit, ref FVector normal)
    {
        double enter = 0, exit = limit;
        FVector face = default;
        bool Slab(double origin, double motion, double half, FVector axis)
        {
            if (Math.Abs(motion)<1e-8) return Math.Abs(origin)<=half;
            double a = (-half-origin)/motion, b = (half-origin)/motion;
            if (a>b) (a,b) = (b,a);
            if (a>enter)
            {
                enter = a;
                face = axis*(-Math.Sign(motion));
            }
            exit = Math.Min(exit,b);
            return enter<=exit;
        }
        var local = start-panel.Center;
        if (!Slab(local.X,delta.X,panel.Half.X,new(1,0,0)) ||
            !Slab(local.Y,delta.Y,panel.Half.Y,new(0,1,0)) ||
            !Slab(local.Z,delta.Z,panel.Half.Z,new(0,0,1)) || enter<=0) return false;
        limit = enter;
        normal = face;
        return true;
    }

    private bool TraceLabArc(FVector start, FVector end, out FVector point, out FVector normal, out AActor? surface, out bool core)
    {
        bool found = SystemLibrary.LineTraceByChannel(start,end,ETraceTypeQuery.TraceTypeQuery1,false,
            labBounceIgnore ?? labDiscIgnore,EDrawDebugTrace.None,out var hit,true);
        double limit = found ? hit.Time : 1;
        surface = found ? hit.Actor : null;
        core = found && surface!=null && surface==labSentry && HitsLabCore(hit,end-start);
        normal = found ? (FVector)hit.ImpactNormal : default;
        var delta = end-start;
        foreach (var panel in labPanels)
        {
            if (!ClipPanel(panel,start,delta,ref limit,ref normal)) continue;
            surface = panel.Actor;
            core = false;
            found = true;
        }
        point = start + delta*limit;
        return found;
    }

    private void AdvanceLabDisc(float delta)
    {
        if (!LabInFlight) return;
        double next = Math.Min(BladeLifetime,labFlightTime+delta);
        var start = labFlight.Point(labFlightTime);
        while (labFlightTime < next)
        {
            labFlightTime = Math.Min(next,labFlightTime+BladeStep);
            var point = labFlight.Point(labFlightTime);
            if (PinIfBlocked(start,point,point-start)) return;
            start = point;
        }
        if (labFlightTime >= BladeLifetime || start.Z < -220)
        {
            // Lost beyond the stage without a hit. Leave a manual pickup at the release point.
            StopLabDisc();
            LabDisc.SetActorLocation(labFlight.Start,false,out _,true);
            return;
        }
        if (labBounceIgnore is not null)
        {
            var spin = labBounceRotation;
            spin.Pitch += next*940;
            spin.Roll += next*415;
            var tip = start+MathLibrary.GetForwardVector(spin)*BladeHalfLength;
            LabDisc.SetActorLocationAndRotation(tip,spin,false,out _,true);
            return;
        }
        LabDisc.SetActorLocationAndRotation(start,MathLibrary.MakeRotFromX(labFlight.Tangent(next)),false,out _,true);
        // A short world-space ribbon, tapered towards the previous arc samples.
        for (int i=0; i<labDiscTrail.Length; i++)
        {
            double t = Math.Max(0,next-(i+1)*.009);
            var end = labFlight.Point(t);
            var streak = labDiscTrail[i];
            double width = .023 - i*.008;
            streak.ActorHiddenInGame = (start-end).Length()<1 || t<.011;
            if (!streak.ActorHiddenInGame)
                streak.SetActorTransform(new FTransform(MathLibrary.FindLookAtRotation(start,end),(start+end)*.5,
                    new FVector((end-start).Length()*.01,width,width)),false,out _,true);
            start = end;
        }
    }

    private static LabArc AimLabArc(FVector eye, FRotator view)
    {
        var forward = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        return new(eye + forward*30 + right*8, forward*4600 - right*39);
    }

    private void StopLabDisc()
    {
        LabInFlight = false;
        labBounceIgnore = null;
        labFlightTime = 0;
        foreach (var streak in labDiscTrail) streak.ActorHiddenInGame = true;
    }

    private void LaunchLabDisc(FVector eye, FRotator view)
    {
        LabDiscReady = false;
        labFlightTime = 0;
        LabInFlight = true;
        labFlight = AimLabArc(eye,view);
        LabDisc.SetActorTransform(new FTransform(MathLibrary.MakeRotFromX(labFlight.Velocity),
            labFlight.Start,FVector.One*1.2),false,out _,true);
        LabDisc.ActorHiddenInGame = false;
        if (MovementCues.Count == 6) UGameplayStatics.PlaySound2D(MovementCues[5],.4f,1.3f);
        // A prop released right beside a wall must not start on its far side.
        PinIfBlocked(eye,labFlight.Start,MathLibrary.GetForwardVector(view));
    }

    private void DeflectLabDisc(FVector point,FVector normal,FVector incoming)
    {
        // Shed most of the speed on armour. Bias the reflection out and across the
        // chassis so even a head-on impact gives a visible tumble clear of the feet.
        var reflected = incoming-normal*(2*FVector.Dot(incoming,normal));
        // Work in the thrower's view plane so the blade clears the silhouette.
        var outward = new FVector(-incoming.X,-incoming.Y,0);
        if (outward.Length()<.01) outward = MathLibrary.GetRightVector(labSentry!.ActorRotation);
        outward = FVector.Normalize(outward);
        var side = FVector.Cross(new FVector(0,0,1),outward);
        double skew = FVector.Dot(reflected,side);
        var velocity = outward*136+side*(Math.CopySign(139,skew)+skew*40);
        velocity.Z = 162+reflected.Z*40;
        labBounceIgnore = new(labDiscIgnore) { labSentry! };
        labBounceRotation = MathLibrary.MakeRotFromX(incoming);
        labFlight = new(point-incoming*BladeHalfLength,velocity);
        labFlightTime = 0;
        LabDisc.SetActorLocationAndRotation(point,labBounceRotation,false,out _,true);
        foreach (var streak in labDiscTrail) streak.ActorHiddenInGame = true;
        StartLabSparks(point,incoming);
        if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.42f,1.65f);
        LabMessage("Deflected   /   Recover blade");
    }

    private bool PinIfBlocked(FVector start, FVector end, FVector tangent)
    {
        if (!TraceLabArc(start,end,out var point,out var normal,out var surface,out var core)) return false;
        if (labBounceIgnore is not null)
        {
            // A glancing wall or ceiling hit takes out the remaining lateral speed.
            // Trace the fall as well, without ever bouncing back into a damage path.
            var velocity = labFlight.Velocity;
            if (normal.Z<.55 && (velocity.X!=0 || velocity.Y!=0))
            {
                var drop = new FVector(0,0,Math.Min(-60,labFlight.Tangent(labFlightTime).Z));
                labBounceRotation = LabDisc.ActorRotation;
                labFlight = new(point+normal*(BladeHalfLength+1),drop);
                labFlightTime = 0;
                return true;
            }
            // A spent blade can no longer score a hit. Rest it broadside on the mat.
            var flat = MathLibrary.MakeRotFromX(velocity);
            flat.Pitch = 0;
            flat.Yaw += 72;
            var tip = point+normal*2+MathLibrary.GetForwardVector(flat)*BladeHalfLength;
            StopLabDisc();
            LabDisc.SetActorLocationAndRotation(tip,flat,false,out _,true);
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.28f,1.28f);
            return true;
        }
        const EAttachmentRule keep = EAttachmentRule.KeepWorld;
        if (surface is not null && surface==labSentry && !labSentryDown)
        {
            var incoming = FVector.Normalize(tangent);
            if (!core)
            {
                AlertLabImpact(incoming);
                DeflectLabDisc(point,normal,incoming);
                return true;
            }
            StopLabDisc();
            // Embed the tip inside the actual panel before the spine goes to physics.
            var entry = FVector.Normalize(incoming-normal*.45+FVector.Cross(normal,new FVector(0,0,1))*.32);
            LabDisc.SetActorLocationAndRotation(point+entry*5,MathLibrary.MakeRotFromX(entry),false,out _,true);
            LabDisc.RootComponent.AttachToComponent(labPlate!,default,keep,keep,keep,false);
            LabPulse = .2f;
            StartLabSparks(point,incoming);
            DropLabSentry(incoming);
            LabMessage("Core pierced   /   Sentry offline");
            return true;
        }
        StopLabDisc();
        // Cant the silhouette along the surface so it stays readable from the release viewpoint.
        var lateral = FVector.Cross(normal,new FVector(0,0,1));
        if (lateral.Length()<.1) lateral = FVector.Cross(normal,FVector.Normalize(tangent));
        var axis = FVector.Normalize(tangent)*.62 - normal*.38 + lateral*.48;
        LabDisc.SetActorLocationAndRotation(point,MathLibrary.MakeRotFromX(axis),false,out _,true);
        if (surface is not null && Alive(surface))
        {
            LabDisc.AttachToActor(surface,default,keep,keep,keep,false);
            if (surface is AStaticMeshActor bot && LabDrones.Contains(bot))
            {
                // A dark, non-interactive shell supports the pinned prop after the active drone disappears.
                labDiscShell = CreateEffect(bot.ActorLocation,((AStaticMeshActor)LabReceiver).StaticMeshComponent.GetMaterial(0));
                labDiscShell.StaticMeshComponent.SetStaticMesh(bot.StaticMeshComponent.StaticMesh);
                labDiscShell.SetActorTransform(bot.ActorTransform,false,out _,true);
                labDiscShell.AttachToActor(bot,default,keep,keep,keep,false);
                LabTag(bot);
            }
        }
        return true;
    }

    private void ReleaseLabDisc()
    {
        const EDetachmentRule keep = EDetachmentRule.KeepWorld;
        LabDisc.DetachFromActor(keep,keep,keep);
        if (Alive(labDiscShell)) labDiscShell!.DestroyActor();
        labDiscShell = null;
        StopLabDisc();
    }
}
