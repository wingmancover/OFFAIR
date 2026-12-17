using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Fixed launch in camera space, acceleration in world space. Traces only shorten the arc.
    private const double BladeGravity = 4600, BladeLifetime = 2.25, BladeStep = 1.0/80;
    internal const int LabPreviewCapacity = 1 + (int)(BladeLifetime / BladeStep);
    private readonly record struct LabArc(FVector Start, FVector Velocity)
    {
        internal FVector Point(double t) => Start + Velocity*t - new FVector(0,0,.5*BladeGravity*t*t);
        internal FVector Tangent(double t) => Velocity - new FVector(0,0,BladeGravity*t);
    }

    private LabArc labFlight;
    private double labFlightTime;
    private readonly List<AActor> labDiscIgnore = new();
    private AStaticMeshActor? labDiscShell;
    private readonly AStaticMeshActor[] labDiscTrail = new AStaticMeshActor[3];
    internal bool LabInFlight { get; private set; }

    private readonly record struct LabPanel(AActor Actor, FVector Center, FVector Half);
    private readonly List<LabPanel> labPanels = new();

    private TStrongObjectPtr<UTexture2D>? labArcSheet;
    internal UTexture2D? LabArcSheet => labArcSheet?.Value;

    // Two grayscale alpha masks: soft-edged contact ring and a continuous strip with a faded start.
    private static UTexture2D MakeLabArcSheet()
    {
        const int n=96;
        var pixels=new byte[18+2*n*n*4];
        pixels[2]=2; pixels[12]=2*n; pixels[14]=n; pixels[16]=32; pixels[17]=40;
        for (int row=0; row<n; row++)
        for (int col=0; col<2*n; col++)
        {
            double x=col+.5-n*.5, y=row+.5-n*.5;
            bool ring=col<n;
            double edge=ring ? Math.Abs(Math.Sqrt(x*x+y*y)-29) : Math.Abs(y)*.13;
            double core=1-RampLab(edge,2,3.4);
            double fade=ring ? 1 : RampLab(col-n,1,24);
            int i=18+4*(row*2*n+col);
            pixels[i]=pixels[i+1]=pixels[i+2]=(byte)(48+165*core);
            pixels[i+3]=(byte)((ring ? 188 : 160)*fade*(.52+.48*core)*(1-RampLab(edge,3.7,5.8)));
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }

    private void PrepareLabFlight()
    {
        labArcSheet = new TStrongObjectPtr<UTexture2D>(MakeLabArcSheet());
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

    private bool TraceLabArc(FVector start, FVector end, out FVector point, out FVector normal, out AActor? surface, out FName bone)
    {
        bool found = SystemLibrary.LineTraceByChannel(start,end,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true);
        double limit = found ? hit.Time : 1;
        surface = found ? hit.Actor : null;
        bone = found ? hit.BoneName : default;
        normal = found ? (FVector)hit.ImpactNormal : default;
        var delta = end-start;
        foreach (var panel in labPanels)
        {
            if (!ClipPanel(panel,start,delta,ref limit,ref normal)) continue;
            surface = panel.Actor;
            bone = default;
            found = true;
        }
        point = start + delta*limit;
        return found;
    }

    private void AdvanceLabDisc(float delta)
    {
        if (!LabInFlight) return;
        double next = Math.Min(BladeLifetime,labFlightTime+delta);
        var start = LabDisc.ActorLocation;
        while (labFlightTime < next)
        {
            labFlightTime = Math.Min(next,labFlightTime+BladeStep);
            var point = labFlight.Point(labFlightTime);
            if (PinIfBlocked(start,point,point-start)) return;
            start = point;
        }
        var tangent = labFlight.Tangent(next);
        LabDisc.SetActorLocationAndRotation(start,MathLibrary.MakeRotFromX(tangent),false,out _,true);
        if (labFlightTime >= BladeLifetime || LabDisc.ActorLocation.Z < -220)
        {
            // Lost beyond the stage without a hit. Leave a manual pickup at the release point.
            StopLabDisc();
            LabDisc.SetActorLocation(labFlight.Start,false,out _,true);
            return;
        }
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
        var up = MathLibrary.GetUpVector(view);
        return new(eye + forward*30 + right*8 - up*5, forward*4600 - right*39 + up*490);
    }

    // Preview only. Never attach, hit a target or change the flight already in progress.
    internal int PreviewLabArc(Span<FVector> points, out bool contact, out float opacity)
    {
        contact = false;
        opacity = labFocus;
        if (LabTool != 2 || labFocus <= 0 || LabThrowing || LabControls || !Alive(controller) || !LabWantsFocus)
            return 0;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var arc = AimLabArc(eye,view);
        if (TraceLabArc(eye,arc.Start,out var blocked,out _,out _,out _))
        {
            points[0] = blocked;
            contact = true;
            return 1;
        }

        points[0] = arc.Start;
        var forward = MathLibrary.GetForwardVector(view);
        int count = 1;
        for (int i=1; i<LabPreviewCapacity; i++)
        {
            var next = arc.Point(i*BladeStep);
            contact = TraceLabArc(points[count-1],next,out var end,out _,out _,out _);
            // A steep throw can fall back behind the eye. Never project that segment onto the HUD.
            if (FVector.Dot(end-eye,forward)<10) { contact = false; break; }
            points[count++] = end;
            if (contact || end.Z < -220) break;
        }
        return count;
    }

    private void StopLabDisc()
    {
        LabInFlight = false;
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

    private bool PinIfBlocked(FVector start, FVector end, FVector tangent)
    {
        if (!TraceLabArc(start,end,out var point,out var normal,out var surface,out var bone)) return false;
        StopLabDisc();
        // Cant the silhouette along the surface so it stays readable from the release viewpoint.
        var lateral = FVector.Cross(normal,new FVector(0,0,1));
        if (lateral.Length()<.1) lateral = FVector.Cross(normal,FVector.Normalize(tangent));
        var axis = FVector.Normalize(tangent)*.62 - normal*.38 + lateral*.48;
        LabDisc.SetActorLocationAndRotation(point,MathLibrary.MakeRotFromX(axis),false,out _,true);
        if (surface is not null && Alive(surface))
        {
            const EAttachmentRule keep = EAttachmentRule.KeepWorld;
            if (surface == labSentry && !labSentryDown)
            {
                LabDisc.RootComponent.AttachToComponent(labManny!,bone,keep,keep,keep,false);
                LabTag(surface);
                return true;
            }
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

public partial class ARegionHUD
{
    private bool DrawLabTrajectory(ARegionLoopDirector stage)
    {
        if (stage.LabTool != 2 || stage.LabArcSheet is not { } sheet) return false;
        Span<FVector> points = stackalloc FVector[ARegionLoopDirector.LabPreviewCapacity];
        int count = stage.PreviewLabArc(points,out var hit,out var alpha);
        if (count == 0) return false;

        var ink = new FLinearColor(1,1,1,alpha);
        var last = Project(points[0],true);
        for (int i=1; i<count; i++)
        {
            var p = Project(points[i],true);
            float dx=(float)(p.X-last.X), dy=(float)(p.Y-last.Y);
            float length=MathF.Sqrt(dx*dx+dy*dy);
            if (length<unit && i<count-1) continue;
            if (p.X<0 || p.Y<0 || p.X>CanvasWidth || p.Y>CanvasHeight) return true;
            float height=unit*13;
            DrawTexture(sheet,(float)(p.X+last.X)*.5f-length*.5f,(float)(p.Y+last.Y)*.5f-height*.5f,
                length+.25f,height,i==1 ? .505f : .65f,0,i==1 ? .4f : .25f,1,
                ink,EBlendMode.BLEND_Translucent,1,false,MathF.Atan2(dy,dx)*180/MathF.PI,new FVector2D(.5,.5));
            last=p;
        }
        if (hit)
            DrawTexture(sheet,(float)last.X-24*unit,(float)last.Y-24*unit,48*unit,48*unit,0,0,.5f,1,ink);
        return true;
    }
}
