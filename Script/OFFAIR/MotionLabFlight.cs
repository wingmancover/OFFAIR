using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double CameraGravity = 980, CameraStep = 1.0/80;
    private readonly record struct LabArc(FVector Start, FVector Velocity)
    {
        internal FVector Point(double t) => Start + Velocity*t - new FVector(0,0,.5*CameraGravity*t*t);
        internal FVector Tangent(double t) => Velocity - new FVector(0,0,CameraGravity*t);
    }

    private readonly List<AActor> labDiscIgnore = new();

    private readonly record struct LabPanel(AActor Actor, FVector Center, FVector Half);
    private readonly List<LabPanel> labPanels = new();

    private void PrepareLabCameraTrace()
    {
        labDiscIgnore.Add(player!);
        if (Alive(LabDisc)) labDiscIgnore.Add(LabDisc);

        // The stage has visible cladding in front of its collision walls. Cache only authored,
        // axis-aligned static boxes. No collision or visibility-channel changes for other gameplay.
        UGameplayStatics.GetAllActorsWithTag("OA_3C_AUTHORED",out var authored);
        foreach (var actor in authored)
        {
            // Match legacy placards in existing copies of the lab without resaving the map.
            if (actor is ATextRenderActor sign && sign.TextRender.Text.ToString()=="Q    /    CAMERA")
                sign.TextRender.Text = new FText("E    /    CAMERA");
            if (actor is ATextRenderActor low && low.TextRender.Text.ToString()=="CTRL    /    LOW PASS")
                low.TextRender.Text = new FText("C    /    LOW PASS");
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

}