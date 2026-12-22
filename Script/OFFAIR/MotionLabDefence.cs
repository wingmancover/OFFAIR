using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum SlipMotion { Side, Duck, Lean, Recoil, Pivot }
    private const double SlipWindow=.245, SlipLength=.39, DodgeTravel=.215, DodgeRange=125, DodgeCooldown=.68;
    private double dodgeCooldown, dodgeTravelAge, dodgeDuration;
    private bool labDodgeMoving, labDodgeReturning, dodgeThreat;
    private FVector dodgeOrigin, dodgePath;
    private SlipMotion slipMotion;
    private int slipSide;
    private double slipAge=1, counterLeft, slowLeft;
    private float normalSpeed, slipSpeed;
    private double SlipWeight => RampLab(slipAge,0,.085)-RampLab(slipAge,.20,SlipLength);

    private void RestoreSlipSpeed()
    {
        if (slowLeft<=0) return;
        if (Math.Abs(UGameplayStatics.GlobalTimeDilation-slipSpeed)<.0001f)
            UGameplayStatics.SetGlobalTimeDilation(normalSpeed);
        slowLeft=0;
    }

    private void ClearLabSlip()
    {
        StopDodgeTravel();
        labDodgeReturning=dodgeThreat=false;
        RestoreSlipSpeed();
        counterLeft=0;
        slipAge=1;
    }

    private void TickLabSlip(double dt)
    {
        if (slowLeft>0)
        {
            double real=dt*normalSpeed/Math.Max(.001,slipSpeed);
            if (real>=slowLeft) RestoreSlipSpeed();
            else slowLeft-=real;
        }
        slipAge=Math.Min(1,slipAge+dt);
        counterLeft=Math.Max(0,counterLeft-dt);
        if (labDodgeMoving) AdvanceDodgeTravel(dt);
    }

    private bool CanDodgeDirection() =>
        !controller!.IsInputKeyDown(new UnrealSharp.InputCore.FKey("W")) && LabMoveIntent().X<=0;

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
        bool back=slipSide==0;
        bool lead=side==(back ? -1 : slipSide);
        double sweep=RampLab(slipAge,.06,.27);
        var wrist=!lead ? new FVector(16,26,-33)
            : back ? new FVector(36-6*sweep,10+10*sweep,-9-5*sweep)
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
        double dip=slipMotion==SlipMotion.Duck ? 10 : 5;
        var view=new FRotator(0,controller!.ControlRotation.Yaw,0);
        var lag=labDodgeMoving ? -dodgePath*(.055*(1-dodgeTravelAge/dodgeDuration)) : default;
        offset+=(lag+view.ToQuaternion.RotateVector(new FVector(-2,-3*slipSide,-dip)))*weight;
        bodyEye!.FieldOfView+=(float)(3.6*weight);
    }

    private void PlayLabRecoil(string clip,double duration)
    {
        labFlinch=labFlinchDuration=duration;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Death/{clip}.{clip}"),false);
        labManny.Stop();
        labManny.SetPosition(0,false);
    }
}
