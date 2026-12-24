using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const float LabSignalRange = 2900;
    private UStaticMeshComponent? labSignalTip;
    private float labReturnUp;
    private TStrongObjectPtr<UTexture2D>? labSignalBand;
    internal UTexture2D? LabSignalBand => labSignalBand?.Value;

    // A narrow alpha profile keeps the arc translucent even on opaque HUD line renderers.
    private static UTexture2D MakeSignalBand()
    {
        const int n=32;
        var pixels=new byte[18+n*n*4];
        pixels[2]=2; pixels[12]=pixels[14]=n; pixels[16]=32; pixels[17]=40;
        for(int row=0;row<n;row++)
        {
            double v=(row+.5)/n*2-1;
            var alpha=(byte)(255*(.78*Math.Exp(-92*v*v)+.22*Math.Exp(-4*v*v)));
            for(int col=0;col<n;col++)
            {
                int index=18+4*(row*n+col);
                pixels[index]=pixels[index+1]=pixels[index+2]=255;
                pixels[index+3]=alpha;
            }
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }

    // Require a fresh Q after switching views, even if the throw key is still held.
    private bool LabReturnPressed(float delta, bool pressed)
    {
        bool exit = pressed && labReturnUp >= .05f;
        labReturnUp = labTerminal ? 0 : labReturnUp+delta;
        return exit;
    }

    internal bool LabScanning { get; private set; }
    internal bool LabSignalLocked { get; private set; }
    internal float LabSignalPhase => labTime * 1.24f % 1;
    private bool LabCameraAvailable => Alive(TutorialCamera) && Alive(TutorialCameraTarget)
        && !TutorialCameraTarget.ActorHiddenInGame;

    private const double LabRecoveryRange = 220, LabRecoveryTime = .55, LabLinkTap = .30;
    private enum PocketUse { None, Link, Recover }
    private PocketUse labPocketUse;
    private double labPocketHeld;
    internal float LabRecoverFraction => labPocketUse==PocketUse.Recover
        ? (float)Math.Clamp(labPocketHeld/LabRecoveryTime,0,1) : 0;

    private void CancelLabPuckUse()
    {
        labPocketUse = PocketUse.None;
        labPocketHeld = 0;
    }

    // The deployed shell has no collision. Intersect a 14 x 14 x 7.6 cm
    // ellipsoid in sight space so the usable area shrinks with distance.
    private bool AimAtLabPuck(float range)
    {
        if (!LabPuckLive) return false;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        var normal = MathLibrary.GetForwardVector(labPuck!.ActorRotation);
        var offset = labPuck.ActorLocation+normal*3.7-eye;
        if (offset.Length()>range) return false;
        FVector Stretch(FVector v) => v+normal*(FVector.Dot(v,normal)*(7/3.8-1));
        var to = Stretch(offset);
        var ray = MathLibrary.GetForwardVector(view);
        var axis = Stretch(ray);
        double depth = FVector.Dot(to,axis)/FVector.Dot(axis,axis);
        if (depth<=0 || (to-axis*depth).Length()>7) return false;
        return !SystemLibrary.LineTraceByChannel(eye,eye+ray*depth,ETraceTypeQuery.TraceTypeQuery1,
            false,new List<AActor>{player!,this},EDrawDebugTrace.None,out _,true);
    }

    // Both the press and release (or the entire recovery hold) need the same target.
    private bool UseLabPuck(bool pressed,float delta,bool near)
    {
        PromptText = near ? "[E]  Hack pocket cam    /    Hold to recover" : "[E]  Hack pocket cam";
        if (pressed)
        {
            labPocketHeld = 0;
            labPocketUse = near ? PocketUse.Recover : PocketUse.Link;
        }
        if (labPocketUse==PocketUse.None) return false;
        if (labPocketUse==PocketUse.Recover && !near) { CancelLabPuckUse(); return false; }
        if (!interactHeld)
        {
            bool tap = labPocketHeld<=LabLinkTap;
            CancelLabPuckUse();
            return tap;
        }
        labPocketHeld += delta;
        if (labPocketUse==PocketUse.Recover && labPocketHeld>=LabRecoveryTime)
        {
            RemoveLabPuck();
            labRaise = 0;
            PromptText = "";
            LabMessage("Pocket cam recovered   /   1 of 1");
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.42f,1.2f);
        }
        return false;
    }

    private void CancelLabSignal()
    {
        CancelLabPuckUse();
        LabPuckScan = LabScanning = LabSignalLocked = false;
    }

    // Both lenses use E. If their acquisition cones overlap, follow the reticle.
    private bool TickLabSignal(bool pressed,float delta)
    {
        if (!LabLinked || labCasting)
        {
            CancelLabSignal();
            return false;
        }
        bool pocket = AimAtLabPuck(float.MaxValue);
        bool overhead = LabCameraAvailable && AimAt(TutorialCameraTarget,float.MaxValue,.988);
        if (!pocket && !overhead)
        {
            CancelLabSignal();
            return false;
        }
        if (!LabScanning)
        {
            labInspect = labToastTime = 0;
            LabToast = "";
        }
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (pocket && overhead)
        {
            labPuck!.GetActorBounds(false,out var device,out _,false);
            TutorialCameraTarget.GetActorBounds(false,out var fixedLens,out _,false);
            var forward = MathLibrary.GetForwardVector(view);
            pocket = FVector.Dot(forward,FVector.Normalize(device-eye)) >= FVector.Dot(forward,FVector.Normalize(fixedLens-eye));
        }
        LabPuckScan = pocket;
        LabScanning = true;
        var target = pocket ? labPuck! : TutorialCameraTarget;
        target.GetActorBounds(false,out var lens,out _,false);
        double distance = (lens-eye).Length();
        LabSignalLocked = distance <= LabSignalRange;
        if (!pocket || !LabSignalLocked) CancelLabPuckUse();
        if (!LabSignalLocked) PromptText = "Out of range   /   Move closer";
        else if (!pocket) PromptText = "[E]  Hack camera";
        if (LabSignalLocked && (pocket ? UseLabPuck(pressed,delta,distance<=LabRecoveryRange) : pressed))
            EnterLabFeed(pocket);
        return true;
    }

    private void EnterLabFeed(bool pocket)
    {
        CancelLabSignal();
        labFocus = labReturnUp = 0;
        LabPanelInSight = false;
        if (bodyMotion is not null && bodyEye is not null)
        {
            labRaise = 1;
            SwingArms(bodyMotion,MathLibrary.GetRightVector(controller!.ControlRotation));
        }
        EnterTutorialRemote(pocket ? labPuckCamera! : TutorialCamera,false);
        if (RemoteActive && !pocket)
        {
            ShowLabHousing(false);
            CameraLearned = true;
        }
    }

    // The tip is rendered with a dedicated FOV. The lens belongs to the normal scene.
    internal bool LabSignalEndpoints(out FVector tip, out FVector lens, out FVector rim)
    {
        tip = lens = rim = default;
        if (!LabSignalLocked || labRaise < .55f || !(LabPuckScan ? LabPuckLive : LabCameraAvailable) || bodyEye is null || labSignalTip is null
            || !SystemLibrary.IsValid(labSignalTip)) return false;
        bodyEye.GetCameraView(0,out var camera);
        tip = UGameplayStatics.TransformWorldToFirstPerson(camera,labSignalTip.GetSocketLocation(default),false);
        (LabPuckScan ? labPuck! : TutorialCameraTarget).GetActorBounds(false,out lens,out var half,false);
        rim = lens + MathLibrary.GetUpVector(controller!.ControlRotation)*half.Z;
        return true;
    }
}

public partial class ARegionHUD
{
    private void DrawLabSignal(ARegionLoopDirector stage)
    {
        if (stage.LabSignalBand is not { } band || !stage.LabSignalEndpoints(out var tip,out var lens,out var rim)) return;
        var a = Project(tip,true);
        var b = Project(lens,true);
        var edge = Project(rim,true);
        float ax=(float)a.X/unit, ay=(float)a.Y/unit, x=(float)b.X/unit, y=(float)b.Y/unit;
        float radius=Math.Clamp((float)Math.Abs(b.Y-edge.Y)/unit*2.06f+10,49,115);
        float phase=stage.LabSignalPhase;
        float pulse=.5f-.5f*MathF.Cos(phase*MathF.Tau);
        var signal=new FLinearColor(.12f,1,.88f,1);
        var core=new FLinearColor(.76f,1,.96f,1);

        // Screen-space arc from the antenna to the actual lens. Keep its bow under the header.
        float lift=Math.Clamp((x-ax)*.235f,48,Math.Max(48,Math.Min(165,Math.Min(y,ay)-126)));
        (float x,float y) Arc(float t) =>
            (ax+(x-ax)*t,ay+(y-ay)*t-4*lift*t*(1-t));
        const int steps=48;
        var last=Arc(0);
        for(int i=1;i<=steps;i++)
        {
            float t=i/(float)steps;
            var next=Arc(t);
            float flash=Math.Clamp(1-Math.Abs(t-phase)*10,0,1);
            var ink=new FLinearColor(.26f+.54f*flash,1,.95f,.69f+.31f*flash);
            float dx=next.x-last.x,dy=next.y-last.y;
            float length=MathF.Sqrt(dx*dx+dy*dy)*unit+.35f, height=(22+flash*9)*unit;
            DrawTexture(band,(last.x+next.x)*.5f*unit-length*.5f,(last.y+next.y)*.5f*unit-height*.5f,
                length,height,.25f,0,.5f,1,ink,EBlendMode.BLEND_Translucent,1,false,
                MathF.Atan2(dy,dx)*180/MathF.PI,new FVector2D(.5,.5));
            last=next;
        }
        var spark=Arc(phase);
        Dot(spark.x,spark.y,4.5f,core);
        Dot(ax,ay,9,new FLinearColor(.13f,1,.87f,.28f));
        Dot(ax,ay,4.5f,core);

        // A translucent target wash with four broken brackets, sized to the projected device.
        Dot(x,y,radius,new FLinearColor(.02f,.98f,.8f,.09f+.04f*pulse));
        for(int i=0;i<64;i++)
        {
            float start=i*MathF.Tau/64, end=(i+1)*MathF.Tau/64;
            float r=radius+2*pulse;
            bool accent=i%16 is >=4 and <12;
            Stroke(x+r*MathF.Cos(start),y+r*MathF.Sin(start),x+r*MathF.Cos(end),y+r*MathF.Sin(end),
                accent ? signal : new FLinearColor(.22f,1,.88f,.25f),accent ? 4 : 1.5f);
        }
        Dot(x,y,5,shadow);
        Dot(x,y,3,core);
        float bx=x+radius+39, by=y-38;
        Stroke(x+radius,y,bx,y-28,signal,2);
        bool recover=stage.LabPuckScan && stage.PromptText.Contains("recover");
        float width=recover ? 294 : 154;
        Box(bx,by-26,width,74,new FLinearColor(.003f,.025f,.031f,.88f));
        Box(bx,by-26,4,74,signal);
        Label(stage.LabPuckScan ? "POCKET CAM" : "CAM  01",bx+17,by-6,18,signal);
        Guide("E","Link",bx+17,by+24,25);
        if (recover)
        {
            ActionBadge("E",bx+137,by+21,amber,stage.LabRecoverFraction,24);
            Label("Hold to recover",bx+164,by+21,17,white);
        }
        if (stage.LabRecoverFraction>0)
        {
            Box(bx,by+46,width,6,shadow);
            Box(bx,by+46,width*stage.LabRecoverFraction,6,signal);
        }
    }
}
