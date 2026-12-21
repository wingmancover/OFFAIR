using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum SlipMotion { Side, Duck, Lean, Recoil, Pivot }
    private const double SlipWindow=.245, SlipLength=.39;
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
    }

    private void BeginLabSlip()
    {
        bool incoming=labPunchSide!=0 && labPunchTime<PunchContact;
        slipSide=incoming ? labPunchSide : slipSide>0 ? -1 : 1;
        slipMotion=!incoming ? SlipMotion.Side : CurrentBeat.Move switch
        {
            GuardMove.Hook or GuardMove.Whip or GuardMove.Fan or GuardMove.Elbow => SlipMotion.Duck,
            GuardMove.Lift or GuardMove.Reel => SlipMotion.Lean,
            GuardMove.PlantedHeel or GuardMove.FrontKick or GuardMove.Wheel or GuardMove.Knee => SlipMotion.Recoil,
            GuardMove.Hammer or GuardMove.Press => SlipMotion.Pivot,
            _=>SlipMotion.Side
        };
        ClearLabSlip();
        slipAge=0;
        labStrikeSide=0;
        labReadyTime=.21;
        if (labJabAir?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.23f,1.27f);
    }

    // View and arm motion only. No dash, teleport, or immunity to unrelated damage.
    private void ApplySlipView(ref FVector offset)
    {
        double weight=SlipWeight;
        if (weight<=0) return;
        var shift=slipMotion switch
        {
            SlipMotion.Duck=>new FVector(3,8,-22),
            SlipMotion.Lean=>new FVector(-16,3,3),
            SlipMotion.Recoil=>new FVector(-18,6,-6),
            SlipMotion.Pivot=>new FVector(-4,22,-10),
            _=>new FVector(2,16,-6)
        };
        shift.Y*=slipSide;
        var view=new FRotator(0,controller!.ControlRotation.Yaw,0);
        offset+=view.ToQuaternion.RotateVector(shift)*weight;
        bodyEye!.FieldOfView+=(float)(2.8*weight);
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
