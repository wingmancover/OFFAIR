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
    private bool labDodgeMoving, labDodgeReturning, forwardSlip, kneelEntry;
    private LabOpponent? dodgeSource;
    private bool blindSlip, bufferedCounter;
    private double CounterDuration => blindSlip ? .64 : CounterWindow;
    private FVector dodgeOrigin, dodgePath;
    private SlipMotion slipMotion;
    private int slipSide;
    private double slipAge=1, counterLeft, slowLeft;
    // Counter timing is independent of the optional slow-motion cue.
    private enum SlipFinish { None, Chain, Clash }
    private SlipFinish slipFinish;
    private bool perfectSlip => slipFinish!=SlipFinish.None;
    // Decide once at contact, even if the focus effect ends before the input.
    private bool slipExecution;
    private string PerfectPrompt => slipExecution ? "[E]  Finish" : "PERFECT    [LMB]  Heavy counter";
    private const double CounterWindow=.44;
    internal float LabPerfectCounter => perfectSlip && !slipExecution ? (float)(counterLeft/CounterDuration) : 0;
    private bool ClosingForFinish => (perfectSlip || kneelEntry) && labDodgeReturning;
    private FRotator entryLook;
    private float normalSpeed, slipSpeed;
    private double SlipWeight => RampLab(slipAge,0,.085)-RampLab(slipAge,.20,SlipLength);

    private const double FocusSeconds=.85, PerfectSlipLead=.16, BlindSlipLead=.22;
    private bool BlindAttack => Math.Abs(GuardBearing(opponent))>80;
    private double TellLead => opponent.BlindStart || BlindAttack ? BlindSlipLead : PerfectSlipLead;
    private UAudioComponent? labHeartbeat;
    internal float LabFocusFraction => (float)(slowLeft/FocusSeconds);
    private double RushDrive => RampLab(slipAge,0,.057)-RampLab(slipAge,.105,.32);
    internal float LabRush => labDodgeReturning ? 0 : (float)RushDrive;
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
        ClearRushCamera();
        labDodgeReturning=kneelEntry=forwardSlip=false;
        dodgeSource=slippedPartner=null;
        blindSlip=bufferedCounter=false;
        slipExecution=false;
        slipFinish=SlipFinish.None;
        entryLook=default;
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
        double before=slipAge;
        slipAge=Math.Min(1,slipAge+dt);
        if (before<DodgeTravel && slipAge>=DodgeTravel && !labDodgeReturning && MovementCues.Count==6)
        {
            bodyMotion?.Impulse(.37);
            UGameplayStatics.PlaySound2D(MovementCues[4],.31f,1.15f);
        }
        if (before<SlipLength && slipAge>=SlipLength)
        {
            dodgeSource=null;
            ClearRushCamera();
        }
        counterLeft=Math.Max(0,counterLeft-dt);
        if (counterLeft<=0 && !labDodgeReturning)
        {
            slipFinish=SlipFinish.None;
            slipExecution=false;
            if (dodgeSource is null) blindSlip=bufferedCounter=false;
        }
        if (labDodgeMoving) AdvanceDodgeTravel(dt);
    }

    private void BeginLabSlip(double dt)
    {
        var intent=LabMoveIntent();
        if (intent.Length()<.01) intent=new FVector(-1,0,0);
        ClearLabSlip();
        var pawn=player!;
        dodgeOrigin=pawn.ActorLocation;
        var yaw=new FRotator(0,controller!.ControlRotation.Yaw,0);
        dodgeCooldown=DodgeCooldown;
        var travel=yaw.ToQuaternion.RotateVector(intent)*DodgeRange;
        // One committed attacker at a time. The player may be watching or
        // locked onto a different guard. Do not rotate the view on input.
        using var source=new GuardVisit(this,attackTurn>=0 ? attackTurn : opponent.Slot);
        bool incoming=WindingUp;
        dodgeSource=incoming ? opponent : null;
        blindSlip=incoming && (opponent.BlindStart || BlindAttack);
        // A neutral retreat can otherwise pass through the attacker behind us.
        // Stop on the near side, leaving room for the turn back into the counter.
        if (blindSlip)
        {
            var offset=GuardOffset(opponent);
            double lane=FVector.Dot(offset,travel)/DodgeRange;
            double miss=FVector.Dot(offset,offset)-lane*lane;
            if (lane>0 && miss<68*68)
            {
                double limit=lane-Math.Sqrt(68*68-miss);
                if (limit>=18) travel*=Math.Min(1,limit/DodgeRange);
                else travel=FVector.Normalize(FVector.Cross(new FVector(0,0,1),offset))*DodgeRange;
            }
        }
        StartDodgeTravel(travel,DodgeTravel);
        // The enemy can make contact later in this same tick. Sweep the first
        // 13 cm now, never through cover. Subsequent ticks only move the remainder.
        double portion=13/Math.Max(13,travel.Length());
        double startTime=DodgeTravel*(1-Math.Sqrt(1-portion));
        if (incoming && PunchContact-opponent.PunchTime<=dt+startTime)
            AdvanceDodgeTravel(startTime);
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
        ResetFistString();
        labStrikeSide=0;
        labReadyTime=0;
        bodyMotion?.Impulse(.54);
        if (labStepCue?.Value is { } step) UGameplayStatics.SpawnSound2D(step,.58f,.89f);
        if (labJabAir?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.46f,1.14f);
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
        // A finish accelerates from the dodge, then brakes on the heel.
        var delta=dodgePath*(ClosingForFinish ? SmoothLab(after)-SmoothLab(before) :
            (after-before)*(2-before-after));
        int count=Math.Max(1,(int)Math.Ceiling(delta.Length()/12));
        var rise=new FVector(0,0,1);
        for (int i=0;i<count;i++)
        {
            var next=pawn.ActorLocation+delta/count;
            var floor=next-rise*pawn.CapsuleComponent.ScaledCapsuleHalfHeight;
            if (!SystemLibrary.LineTraceByChannel(floor+rise*12,floor-rise*13,ETraceTypeQuery.TraceTypeQuery1,
                false,opponent.SightIgnore,EDrawDebugTrace.None,out var deck,true) || deck.ImpactNormal.Z<.7)
            {
                if (ClosingForFinish) ClearLabSlip(); else StopDodgeTravel();
                return;
            }
            pawn.SetActorLocation(next,true,out var hit,false);
            if (hit.BlockingHit)
            {
                if (ClosingForFinish) ClearLabSlip(); else StopDodgeTravel();
                return;
            }
        }
        if (after>=1) StopDodgeTravel();
    }

    // A physical dodge can already have left the hit volume. Test the threatened
    // start point against this same swing and require real travel, even at a wall.
    private bool DodgedLabPunch()
    {
        if (opponent!=dodgeSource || slipAge>=SlipWindow || labDodgeReturning) return false;
        var origin=dodgeOrigin-labSentry!.ActorLocation;
        var moved=player!.ActorLocation-dodgeOrigin;
        if (origin.Z is <=35 or >=145 || Math.Abs(moved.Z)>18) return false;
        origin.Z=moved.Z=0;
        return moved.Length()>=12 && origin.Length()<StrikeReach && InGuardArc(origin)
            && ClearLabSight(labSentry.ActorLocation+new FVector(0,0,146),dodgeOrigin);
    }

    private void StartFinishEntry(bool kneeling=false)
    {
        var guard=labSentry!;
        var face=MathLibrary.GetRightVector(guard.ActorRotation);
        var offset=player!.ActorLocation-guard.ActorLocation;
        offset.Z=0;
        kneelEntry=kneeling;
        // Approach a stationary target from the near side. Crossing through
        // his capsule to reach an authored front mark is never allowed.
        var path=kneeling
            ? FVector.Normalize(offset)*(opponent.FaultCounter==SlipFinish.Clash ? 114 : 106)-offset
            : face*(slipFinish==SlipFinish.Clash ? 114 : 102)-offset;
        // A forward dodge may have already put the player at arm's length.
        if (slipFinish==SlipFinish.Chain && offset.Length()<=106 &&
            FVector.Dot(face,offset)>=offset.Length()*.985) path=default;
        RestoreSlipSpeed();
        ClearRushCamera();
        ResetLockGesture();
        counterLeft=0;
        entryLook=controller!.ControlRotation;
        labDodgeReturning=true;
        lockTurnLeft=0;
        previousLock=null;
        StartDodgeTravel(path,kneeling ? Math.Clamp(.085+path.Length()*.00055,.11,.21)
            : Math.Clamp(.073+path.Length()*.00042,.075,.145));
    }

    private void FaceFinishTarget()
    {
        var aim=MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),
            kneelEntry ? LockChest : labSentry!.ActorLocation+new FVector(0,0,slipFinish==SlipFinish.Clash ? 146 : 155));
        double weight=SmoothLab(dodgeTravelAge/dodgeDuration);
        controller!.ControlRotation=new FRotator(
            entryLook.Pitch+Math.IEEERemainder(aim.Pitch-entryLook.Pitch,360)*weight,
            entryLook.Yaw+Math.IEEERemainder(aim.Yaw-entryLook.Yaw,360)*weight,0);
    }

    private void StartDodgeReturn()
    {
        RestoreSlipSpeed();
        counterLeft=0;
        ClearRushCamera();
        labDodgeReturning=true;
        var path=dodgeOrigin-player!.ActorLocation;
        path.Z=0;
        if (path.Length()>DodgeRange+32) { ClearLabSlip(); return; }
        // A long strike can land beyond grab range. Finish the return with a
        // short swept step, still subject to floor, cover and the final reach check.
        var gap=labSentry!.ActorLocation-dodgeOrigin;
        gap.Z=0;
        if (gap.Length()>FinishReach)
            path+=FVector.Normalize(gap)*Math.Min(gap.Length()-132,StrikeReach-132);
        StartDodgeTravel(path,Math.Clamp(path.Length()/780,.065,.21));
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

    private void ClearRushCamera()
    {
        if (labImpactCamera is null || !SystemLibrary.IsValid(labImpactCamera)) return;
        labImpactCamera.Rush=default;
        if (labImpact==LabImpact.None && !LabClashActive) ClearLabImpact();
    }

    private void ApplySlipView(ref FVector offset)
    {
        if (ClosingForFinish)
        {
            double step=Math.Sin(Math.PI*dodgeTravelAge/dodgeDuration);
            offset.Z-=2.6*step;
            bodyEye!.FieldOfView+=(float)(2.8*step);
            return;
        }
        if (labDodgeReturning || slipAge<=0 || slipAge>=SlipLength) return;
        double snap=LabPerfectCounter;
        // Plant the foot and spring back at normal world speed.
        double catchBeat=Math.Pow(snap,8);
        bodyEye!.FieldOfView-=(float)(6*catchBeat);
        offset.X+=3.6*catchBeat;
        double drive=RushDrive;
        double brake=RampLab(slipAge,.14,.235)-RampLab(slipAge,.235,SlipLength);
        double catchUp=drive-.42*brake;
        double dip=forwardSlip ? 13 : slipMotion==SlipMotion.Duck ? 11 : 8;
        // Hold the eye behind the push, then catch the weight on the planted foot.
        offset-=dodgePath*(.098*drive*(1-dodgeTravelAge/dodgeDuration)-.022*brake);
        offset.Z-=dip*SlipWeight+2.8*brake;
        bodyEye!.FieldOfView+=(float)((forwardSlip ? 12 : 10)*drive-2.6*brake);
        EnsureLabImpactCamera();
        if (labImpactCamera is not null)
            labImpactCamera.Rush=new FRotator((forwardSlip ? -2.6 : slipSide==0 ? 2.1 : -1.1)*catchUp,
                -1.3*slipSide*catchUp,4.3*slipSide*catchUp);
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
        if (stage.LabRushRay is not { } ray) return;
        float counter=stage.LabPerfectCounter;
        if (counter>0)
        {
            float snap=MathF.Pow(counter,12);
            // A brief warm rim at contact. Keep the centre and attacker's silhouette clear.
            if (stage.LabEdge is { } rim)
                DrawTexture(rim,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,.55f,.15f,.72f*snap));
            Box(0,0,viewW,viewH,new FLinearColor(1,.91f,.69f,.10f*snap));
        }
        if (power<=0) return;
        if (stage.LabEdge is { } edge)
            DrawTexture(edge,0,0,CanvasWidth,CanvasHeight,0,0,1,1,new FLinearColor(1,1,1,.38f*power));

        // Broad soft tails and narrower streaks share a heading. Side lanes slide
        // across the top/bottom edges instead of radiating from the reticle.
        int side=stage.LabRushSide;
        bool retreat=side==0 && !stage.LabRushForward;
        float t=stage.LabRushPhase;
        for (int i=0;i<48;i++)
        {
            float phase=(t*1.64f+i*.618034f)%1;
            float lane=(i*19%31)/30f;
            float dx,dy,x,y;
            if (side==0)
            {
                float a=i*2.39996f;
                dx=MathF.Cos(a); dy=MathF.Sin(a);
                float r=(.64f+.52f*(retreat ? 1-phase : phase))/Math.Max(Math.Abs(dx),Math.Abs(dy));
                x=.5f+.5f*dx*r;
                y=.5f+.5f*dy*r;
                if (retreat) { dx=-dx; dy=-dy; }
            }
            else
            {
                float band=(i%2==0 ? 1 : -1)*(.25f+.26f*lane);
                x=.5f-side*(phase-.5f)*1.40f;
                y=.5f+band*(1+.12f*(phase-.5f));
                dx=-side; dy=band*.16f;
            }
            float degrees=MathF.Atan2(dy*CanvasHeight,dx*CanvasWidth)*180/MathF.PI;
            float len=CanvasWidth*(.12f+.24f*lane)*(.53f+.47f*power);
            float h=CanvasHeight*(.022f+.027f*lane);
            float alpha=power*MathF.Sin(phase*MathF.PI)*(.55f+.38f*lane);
            void Trail(float length,float height,float opacity,bool mist)
            {
                var ink=focus>0 ? new FLinearColor(1,.62f,.23f,opacity)
                    : counter>0 ? new FLinearColor(1,.83f,.59f,opacity*.42f)
                    : mist ? new FLinearColor(.13f,.56f,.77f,opacity) : new FLinearColor(.72f,.97f,1,opacity);
                DrawTexture(ray,x*CanvasWidth-length*.5f,y*CanvasHeight-height*.5f,length,height,
                    0,0,1,1,ink,EBlendMode.BLEND_Translucent,1,false,degrees,new FVector2D(.5,.5));
            }
            if (i%3==0) Trail(len*1.33f,h*4.1f,alpha*.34f,true);
            Trail(len,h,alpha,false);
        }
    }
}
