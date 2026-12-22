using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum SlipMotion { Side, Duck, Lean, Recoil, Pivot }
    private const double SlipWindow=.245, SlipLength=.39, DodgeTravel=.215, DodgeRange=125, DodgeCooldown=.68;
    private double dodgeCooldown, dodgeTravelAge, dodgeDuration;
    private bool labDodgeMoving, labDodgeReturning, dodgeThreat, forwardSlip;
    private FVector dodgeOrigin, dodgePath;
    private SlipMotion slipMotion;
    private int slipSide;
    private double slipAge=1, counterLeft, slowLeft;
    // The contact verdict survives the slow-motion effect and the step back into range.
    private bool perfectSlip;
    private float normalSpeed, slipSpeed;
    private double SlipWeight => RampLab(slipAge,0,.085)-RampLab(slipAge,.20,SlipLength);

    private const double FocusSeconds=.85, PerfectSlipLead=.16;
    private UAudioComponent? labHeartbeat;
    internal float LabFocusFraction => (float)(slowLeft/FocusSeconds);
    internal float LabRush => labDodgeReturning ? 0 : (float)SlipWeight;
    internal float LabRushPhase => (float)Math.Min(1,slipAge/SlipLength);
    internal int LabRushSide => slipSide;
    internal bool LabRushForward => forwardSlip;


    // Preserve the player's camera values, including any pre-existing blend and overrides.
    private UCameraComponent? labFocusLens;
    private FPostProcessSettings labOriginalGrade;
    private float labOriginalBlend;

    private void BeginDodgeFocus()
    {
        normalSpeed=UGameplayStatics.GlobalTimeDilation;
        UGameplayStatics.SetGlobalTimeDilation(normalSpeed*.20f);
        slipSpeed=UGameplayStatics.GlobalTimeDilation;
        slowLeft=FocusSeconds;
        var lens = bodyEye!;
        labFocusLens = lens;
        labOriginalBlend = lens.PostProcessBlendWeight;
        var grade = labOriginalGrade = lens.PostProcessSettings;
        grade.Override_ColorSaturation = grade.Override_ColorContrast = grade.Override_ColorGain = true;
        grade.ColorSaturation = new(1,1,1,.21);
        grade.ColorContrast = new(1,1,1,1.16);
        grade.ColorGain = new(1.29,.91,.57,1);
        grade.Override_VignetteIntensity = grade.Override_FilmGrainIntensity = true;
        grade.VignetteIntensity = .78f;
        grade.FilmGrainIntensity = .36f;
        grade.Override_BloomIntensity = true;
        grade.BloomIntensity = .86f;
        lens.PostProcessSettings = grade;
        lens.PostProcessBlendWeight = 1;
        if (CameraEnterSound is not null) UGameplayStatics.PlaySound2D(CameraEnterSound,.39f,.64f);
        if (labHeartCue?.Value is { } heartbeat)
            labHeartbeat = UGameplayStatics.SpawnSound2D(heartbeat,.92f);
    }

    private void EndDodgeFocus()
    {
        if (labHeartbeat is not null && SystemLibrary.IsValid(labHeartbeat))
            labHeartbeat.FadeOut(.055f,0);
        labHeartbeat = null;
        if (labFocusLens is not null && SystemLibrary.IsValid(labFocusLens))
        {
            labFocusLens.PostProcessSettings = labOriginalGrade;
            labFocusLens.PostProcessBlendWeight = labOriginalBlend;
        }
        labFocusLens = null;
        labOriginalGrade = default;
    }

    private void RestoreSlipSpeed()
    {
        if (slowLeft<=0) return;
        if (Math.Abs(UGameplayStatics.GlobalTimeDilation-slipSpeed)<.0001f)
            UGameplayStatics.SetGlobalTimeDilation(normalSpeed);
        slowLeft=0;
        EndDodgeFocus();
    }

    private void ClearLabSlip()
    {
        StopDodgeTravel();
        labDodgeReturning=dodgeThreat=forwardSlip=perfectSlip=false;
        RestoreSlipSpeed();
        counterLeft=0;
        slipAge=1;
    }

    private void TickLabSlip(double dt)
    {
        if (slowLeft>0)
        {
            double real=dt/Math.Max(.001,UGameplayStatics.GlobalTimeDilation);
            if (real>=slowLeft) RestoreSlipSpeed();
            else slowLeft-=real;
        }
        slipAge=Math.Min(1,slipAge+dt);
        counterLeft=Math.Max(0,counterLeft-dt);
        if (counterLeft<=0 && !labDodgeReturning) perfectSlip=false;
        if (labDodgeMoving) AdvanceDodgeTravel(dt);
    }

    private void BeginLabSlip()
    {
        var intent=LabMoveIntent();
        if (intent.Length()<.01) intent=new FVector(-1,0,0);
        ClearLabSlip();
        var pawn=player!;
        dodgeOrigin=pawn.ActorLocation;
        var yaw=new FRotator(0,controller!.ControlRotation.Yaw,0);
        dodgeCooldown=DodgeCooldown;
        StartDodgeTravel(yaw.ToQuaternion.RotateVector(intent)*DodgeRange,DodgeTravel);
        bool incoming=labPunchSide!=0 && labPunchTime<PunchContact;
        dodgeThreat=incoming && LabGuardAggressive && DodgeFacesSentry();
        forwardSlip=intent.X>.1;
        slipSide=Math.Abs(intent.Y)>.1 ? Math.Sign(intent.Y) : 0;
        slipMotion=!incoming ? SlipMotion.Side : CurrentBeat.Move switch
        {
            GuardMove.Hook or GuardMove.Whip or GuardMove.Fan or GuardMove.Elbow => SlipMotion.Duck,
            GuardMove.Lift or GuardMove.Reel => SlipMotion.Lean,
            GuardMove.PlantedHeel or GuardMove.FrontKick or GuardMove.Wheel or GuardMove.Knee => SlipMotion.Recoil,
            GuardMove.Hammer or GuardMove.Press => SlipMotion.Pivot,
            _=>SlipMotion.Side
        };
        slipAge=0;
        labStrikeSide=0;
        labReadyTime=0;
        if (labStepCue?.Value is { } step) UGameplayStatics.SpawnSound2D(step,.37f,1.04f);
        if (labJabAir?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.23f,1.27f);
    }

    private bool DodgeFacesSentry()
    {
        var offset=dodgeOrigin-labSentry!.ActorLocation;
        offset.Z=0;
        return LookingAtLabAttack(offset);
    }

    // Commit to the original world heading even when the hard lock rotates the camera.
    private void StartDodgeTravel(FVector path,double duration)
    {
        if (!labDodgeMoving) controller!.IgnoreMoveInput=true;
        labDodgeMoving=true;
        player!.CharacterMovement.StopMovementImmediately();
        dodgePath=path;
        dodgeTravelAge=0;
        dodgeDuration=duration;
    }

    private void StopDodgeTravel()
    {
        if (!labDodgeMoving) return;
        labDodgeMoving=false;
        if (Alive(controller)) controller!.IgnoreMoveInput=false;
    }

    private void AdvanceDodgeTravel(double dt)
    {
        var pawn=player!;
        if (pawn.CharacterMovement.IsFalling()) { ClearLabSlip(); return; }
        double before=dodgeTravelAge/dodgeDuration;
        dodgeTravelAge=Math.Min(dodgeDuration,dodgeTravelAge+dt);
        double after=dodgeTravelAge/dodgeDuration;
        // Front-load the push and ease to a stop. Substeps also check the deck on long frames.
        var delta=dodgePath*((after-before)*(2-before-after));
        int count=Math.Max(1,(int)Math.Ceiling(delta.Length()/12));
        var rise=new FVector(0,0,1);
        for (int i=0;i<count;i++)
        {
            var next=pawn.ActorLocation+delta/count;
            var floor=next-rise*pawn.CapsuleComponent.ScaledCapsuleHalfHeight;
            if (!SystemLibrary.LineTraceByChannel(floor+rise*12,floor-rise*13,ETraceTypeQuery.TraceTypeQuery1,
                false,labSightIgnore,EDrawDebugTrace.None,out var deck,true) || deck.ImpactNormal.Z<.7)
            {
                StopDodgeTravel();
                return;
            }
            pawn.SetActorLocation(next,true,out var hit,false);
            if (hit.BlockingHit) { StopDodgeTravel(); return; }
        }
        if (after>=1) StopDodgeTravel();
    }

    // A physical dodge can already have left the hit volume. Test the threatened
    // start point against this same swing and require real travel, even at a wall.
    private bool DodgedLabPunch()
    {
        if (!dodgeThreat || slipAge>=SlipWindow || labDodgeReturning) return false;
        var origin=dodgeOrigin-labSentry!.ActorLocation;
        var moved=player!.ActorLocation-dodgeOrigin;
        if (origin.Z is <=35 or >=145 || Math.Abs(moved.Z)>18) return false;
        origin.Z=moved.Z=0;
        return moved.Length()>=12 && origin.Length()<StrikeReach && InGuardArc(origin)
            && ClearLabSight(labSentry.ActorLocation+new FVector(0,0,146),dodgeOrigin);
    }

    private void StartDodgeReturn()
    {
        RestoreSlipSpeed();
        counterLeft=0;
        labDodgeReturning=true;
        var path=dodgeOrigin-player!.ActorLocation;
        path.Z=0;
        if (path.Length()>DodgeRange+32) { ClearLabSlip(); return; }
        StartDodgeTravel(path,Math.Clamp(path.Length()/780,.065,.18));
    }

    // Swing low across the push, then trail outwards as the feet catch up.
    // Returning into a counter blends straight from the sweep into the strike.
    private double DodgeSwing => slipAge>=SlipLength || labStrikeSide!=0 ? 0 :
        SlipWeight*(labDodgeReturning ? 1-RampLab(dodgeTravelAge,0,dodgeDuration) : 1);

    private LabHand PoseDodgeArm(LabHand pose,int side)
    {
        double swing=DodgeSwing;
        bool straight=slipSide==0;
        bool lead=side==(straight ? -1 : slipSide);
        double sweep=RampLab(slipAge,.06,.27);
        var wrist=!lead ? new FVector(16,26,-33)
            : straight && forwardSlip ? new FVector(39-8*sweep,12+7*sweep,-12-6*sweep)
            : straight ? new FVector(36-6*sweep,10+10*sweep,-9-5*sweep)
            : new FVector(33-5*sweep,14+9*sweep,-10-4*sweep);
        return pose with
        {
            Wrist=pose.Wrist+(wrist-pose.Wrist)*swing,
            Fist=pose.Fist*(1-swing), Open=pose.Open+(.76-pose.Open)*swing,
            Pitch=pose.Pitch+(-.045-pose.Pitch)*swing,
            Brace=pose.Brace+(.68-.23*sweep-pose.Brace)*swing,
            Gesture=.36*swing
        };
    }

    private void ApplySlipView(ref FVector offset)
    {
        double weight=SlipWeight;
        if (weight<=0) return;
        // The capsule supplies the displacement. The head trails the push and dips.
        double dip=forwardSlip ? 12 : slipMotion==SlipMotion.Duck ? 10 : 5;
        var view=new FRotator(0,controller!.ControlRotation.Yaw,0);
        var lag=labDodgeMoving ? -dodgePath*(.082*(1-dodgeTravelAge/dodgeDuration)) : default;
        offset+=(lag+view.ToQuaternion.RotateVector(new FVector(-2,-3*slipSide,-dip)))*weight;
        bodyEye!.FieldOfView+=(float)(6.5*weight);
    }

    private void PlayLabRecoil(string clip,double duration)
    {
        labFlinch=labFlinchDuration=duration;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Death/{clip}.{clip}"),false);
        labManny.Stop();
        labManny.SetPosition(0,false);
    }

    private TStrongObjectPtr<UTexture2D>? labRushRay;
    internal UTexture2D? LabRushRay => labRushRay?.Value;

    // One tapered, soft alpha mask for all streaks. HUD lines render opaque on this path.
    private static UTexture2D MakeRushRay()
    {
        const int width=128, height=32;
        var pixels=new byte[18+width*height*4];
        pixels[2]=2; pixels[12]=width; pixels[14]=height; pixels[16]=32; pixels[17]=40;
        for (int x=0;x<width;x++)
        {
            double u=(x+.5)/width;
            double fade=RampLab(u,0,.76)*(1-RampLab(u,.76,1));
            for (int y=0;y<height;y++)
            {
                double v=(2*(y+.5)/height-1)/(.45+.55*fade);
                int p=18+4*(y*width+x);
                pixels[p]=pixels[p+1]=pixels[p+2]=255;
                pixels[p+3]=(byte)(255*fade*(.77*Math.Exp(-56*v*v)+.23*Math.Exp(-5*v*v)));
            }
        }
        return RenderingLibrary.ImportBufferAsTexture2D(pixels);
    }
}


public partial class ARegionHUD
{
    private void DrawDodgeRush(ARegionLoopDirector stage)
    {
        float focus=stage.LabFocusFraction;
        float power=stage.LabRush;
        if (focus>0)
        {
            float flash=MathF.Pow(focus,12);
            Box(0,0,viewW,viewH,new FLinearColor(1,.49f,.15f,.05f*focus+.22f*flash));
        }
        if (power<=0 || stage.LabRushRay is not { } ray) return;
        if (stage.LabEdge is { } edge)
            DrawTexture(edge,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,1,1,.38f*power));

        // Stable lanes sweep opposite a sidestep. On retreat they converge at the edges
        // of the sight picture, leaving the opponent and the aiming point clear.
        int side=stage.LabRushSide;
        bool retreat=side==0 && !stage.LabRushForward;
        float t=stage.LabRushPhase;
        for (int i=0;i<56;i++)
        {
            float angle=i*2.39996f;
            float dx=MathF.Cos(angle),dy=MathF.Sin(angle);
            float edgeScale=1/Math.Max(Math.Abs(dx),Math.Abs(dy));
            float lane=(i*19%31)/30f;
            float phase=(t*1.32f+i*.618034f)%1;
            float distance=.69f+.5f*(retreat ? 1-phase : phase);
            float x=CanvasWidth*(.5f+.5f*dx*edgeScale*distance);
            float y=CanvasHeight*(.5f+.5f*dy*edgeScale*distance);
            float tilt=side==0 ? MathF.Atan2(dy*CanvasHeight,dx*CanvasWidth)+(retreat ? MathF.PI : 0)
                : MathF.Atan2(dy*.23f,-side);
            float length=(155+lane*345)*unit*(.55f+.45f*power);
            float height=(9+lane*23)*unit;
            float strength=power*MathF.Sin(phase*MathF.PI)*(.35f+.52f*lane);
            if (side!=0) strength*=.73f-.26f*side*dx;
            var ink=focus>0 ? new FLinearColor(1,.71f,.36f,strength)
                : new FLinearColor(.63f,.92f,1,strength);
            DrawTexture(ray,x-length*.5f,y-height*.5f,length,height,0,0,1,1,ink,
                EBlendMode.BLEND_Translucent,1,false,tilt*180/MathF.PI,new FVector2D(.5,.5));
        }
    }
}
