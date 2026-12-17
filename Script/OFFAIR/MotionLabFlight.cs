using UnrealSharp;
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
    private AStaticMeshActor? labDiscShell;
    private readonly AStaticMeshActor[] labDiscTrail = new AStaticMeshActor[3];
    internal bool LabInFlight { get; private set; }

    private readonly record struct LabPanel(AActor Actor, FVector Center, FVector Half);
    private readonly List<LabPanel> labPanels = new();

    private TStrongObjectPtr<UTexture2D>? labArcSheet;
    internal UTexture2D? LabArcSheet => labArcSheet?.Value;

    // A fixed sight calibrated to a level throw at the prepared 82-degree horizontal FOV.
    // Draw the line once at 2x resolution. Only the smaller impact dot tracks world geometry.
    private static UTexture2D MakeLabArcSheet()
    {
        const int width=640, height=160, lineWidth=576;
        var pixels=new byte[18+width*height*4];
        pixels[2]=2; pixels[12]=width&255; pixels[13]=width>>8; pixels[14]=height;
        pixels[16]=32; pixels[17]=40;
        void Ink(int x,int y,double distance,double radius,double opacity)
        {
            int i=18+4*(y*width+x);
            double core=1-RampLab(distance,radius-.9,radius+1);
            double shade=1-RampLab(distance,radius,radius+4);
            byte alpha=(byte)(opacity*(.28*shade+.72*core));
            if (alpha<=pixels[i+3]) return;
            pixels[i]=pixels[i+1]=pixels[i+2]=(byte)(30+188*core);
            pixels[i+3]=alpha;
        }

        var arc=AimLabArc(default,default);
        double focal=1600/Math.Tan(41*Math.PI/180);
        (double x,double y) Screen(double time)
        {
            var p=arc.Point(time);
            return (32+focal*p.Y/p.X,24-focal*p.Z/p.X);
        }

        var from=Screen(0);
        for (int i=1;i<=56;i++)
        {
            double t=i*BladeStep;
            var to=Screen(t);
            double dx=to.x-from.x, dy=to.y-from.y;
            int samples=(int)Math.Ceiling(Math.Sqrt(dx*dx+dy*dy)*2);
            for (int j=0;j<samples;j++)
            {
                double u=(double)j/samples, x=from.x+dx*u, y=from.y+dy*u;
                double fade=(1-RampLab(x,270,522))*(1-RampLab(y,65,159));
                for (int row=Math.Max(0,(int)y-7);row<=Math.Min(height-1,(int)y+7);row++)
                for (int col=Math.Max(0,(int)x-7);col<=Math.Min(lineWidth-1,(int)x+7);col++)
                {
                    double a=col+.5-x, b=row+.5-y;
                    Ink(col,row,Math.Sqrt(a*a+b*b),2.3,169*fade);
                }
            }
            from=to;
        }
        for (int row=0;row<64;row++)
        for (int col=0;col<64;col++)
        {
            double x=col-31.5,y=row-31.5;
            Ink(lineWidth+col,row,Math.Sqrt(x*x+y*y),7.5,235);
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
        return new(eye + forward*30 + right*8, forward*4600 - right*39);
    }

    internal float BladeGuideAlpha => LabTool == 2 && labFocus > 0 && !LabThrowing && !LabControls
        && Alive(controller) && LabWantsFocus ? labFocus : 0;

    // Read-only collision prediction. A nearer surface moves the dot, never the sight itself.
    internal bool PredictLabContact(out FVector point)
    {
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var arc = AimLabArc(eye,view);
        if (TraceLabArc(eye,arc.Start,out point,out _,out _,out _)) return true;
        var forward = MathLibrary.GetForwardVector(view);
        var start = arc.Start;
        for (int i=1; i*BladeStep<=BladeLifetime; i++)
        {
            var next = arc.Point(i*BladeStep);
            bool hit = TraceLabArc(start,next,out point,out _,out _,out _);
            if (FVector.Dot(point-eye,forward)<10) return false;
            if (hit) return true;
            if (next.Z < -220) break;
            start = next;
        }
        return false;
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
        float alpha=stage.BladeGuideAlpha;
        if (alpha<=0 || stage.LabArcSheet is not { } sheet) return false;
        var ink=new FLinearColor(1,1,1,alpha);
        float scale=CanvasWidth/3200f;
        DrawTexture(sheet,CanvasWidth*.5f-32*scale,CanvasHeight*.5f-24*scale,576*scale,160*scale,
            0,0,.9f,1,ink);
        if (stage.PredictLabContact(out var contact))
        {
            var p=Project(contact,true);
            DrawTexture(sheet,(float)p.X-16*unit,(float)p.Y-16*unit,32*unit,32*unit,.9f,0,.1f,.4f,ink);
        }
        return true;
    }
}
