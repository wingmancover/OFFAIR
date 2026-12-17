using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Test-stage state only. The normal supply is parked while the practice pool is active.
    private const int LabCellCapacity = 3;
    private const double LabSwapSeconds = 1.36;
    private const double LabDropAt = .245, LabSeatAt = .714;
    private int labSpare, labParked;
    private bool labInfinite, labInfiniteHeld, labReloadHeld;
    private double labSwapTime = -1;
    private USceneComponent? labFallingCell, labFreshCell;
    internal bool LabReloading => labSwapTime >= 0;
    internal double LabSwapPhase => Math.Clamp(labSwapTime / LabSwapSeconds,0,1);
    internal string LabAmmoReadout => $"{Ammo:00} / " + (labInfinite ? "INF" : labSpare.ToString("00"));
    internal bool LabInfinite => labInfinite;
    private bool LabSupply => labInfinite || labSpare > 0;

    private void CancelLabReload()
    {
        labSwapTime = -1;
        labFallingCell?.SetVisibility(false,true);
        labFreshCell?.SetVisibility(false,true);
    }

    private void ResetLabSupply()
    {
        CancelLabReload();
        labInfinite = false;
        labParked = labSpare = Ammo = 0;
    }

    private void ToggleLabSupply()
    {
        CancelLabReload();
        if (labInfinite) Ammo = labParked;
        else { labParked = Ammo; Ammo = 0; }
        labInfinite = !labInfinite;
        LabMessage(labInfinite ? "TEST   /   Infinite reserve ON" : "TEST   /   Floor supply restored");
    }

    // No delayed delegates. An interrupted swap leaves both counters untouched.
    private void TickLabReload(float delta, bool manual, bool selecting)
    {
        if (selecting || LabSwitching || LabTool != 3 || !HasGun || RemoteActive || labClimbing || LabSliding
            || labTakeTarget is not null || LabScanning || labRaise > .01 || labInspect > 0)
        {
            if (LabReloading) CancelLabReload();
            return;
        }
        if (!LabReloading)
        {
            if (!manual && (Ammo != 0 || labRecharge > 0 || labEquip < .95)) return;
            if (Ammo >= LabCellCapacity) return;
            if (!LabSupply)
            {
                if (manual) LabMessage("No reserve   /   [I] Infinite ammo");
                return;
            }
            labAction = labPistolFeedback = 0;
            labSwapTime = 0;
            return;
        }
        double before = LabSwapPhase;
        labSwapTime += delta;
        double t = LabSwapPhase;
        if (before < LabDropAt && t >= LabDropAt && CardDropSound is not null)
            UGameplayStatics.PlaySound2D(CardDropSound,.32f,1.34f);
        if (before < LabSeatAt && t >= LabSeatAt)
        {
            if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.46f,.86f);
            bodyMotion?.Impulse(.14);
        }
        if (t < 1) return;
        int missing = LabCellCapacity - Ammo;
        int add = labInfinite ? missing : Math.Min(missing,labSpare);
        if (!labInfinite) labSpare -= add;
        Ammo += add;
        CancelLabReload();
    }

    // All three animation tracks use the same camera-local frame, including during locomotion.
    private static (FVector center, FQuat rotation) LabSwapFrame(double t)
    {
        double lift = RampLab(t,.19,.25)-RampLab(t,.25,.35);
        double bump = RampLab(t,.67,LabSeatAt)-RampLab(t,LabSeatAt,.82);
        double sway = RampLab(t,.27,.49)-RampLab(t,.49,.72);
        var center = new FVector(37.5-.8*lift,8.5-.6*bump+.82*sway,-1.85+.7*lift+.65*bump-.55*sway);
        var rotation = new FRotator(6+4*lift+2*bump-2*sway,-29-3*lift+4*sway,51+6*lift-3*bump-2*sway);
        return (center,rotation.ToQuaternion);
    }

    private void BlendLabSwap(ref FVector origin, ref FQuat facing)
    {
        double t = LabSwapPhase;
        var pose = LabSwapFrame(t);
        double mix = RampLab(t,0,.22)-RampLab(t,.79,1);
        origin += (pose.center-origin)*mix;
        facing = FQuat.Slerp(facing,pose.rotation,mix);
    }

    private static double LabFeed(double t) => 1-RampLab(t,.57,LabSeatAt);

    private static (FVector center, FQuat rotation) LabCellFrame(double t, bool falling)
    {
        var pose = LabSwapFrame(falling ? LabDropAt : t);
        var center = pose.center + pose.rotation.RotateVector(new FVector(-1.2,0,-2.7));
        if (falling)
        {
            // A short view-only tumble. Gravity takes over as the old cell clears the silhouette.
            double s = (t-LabDropAt)*LabSwapSeconds;
            var drift = pose.rotation.RotateVector(new FVector(0,0,-45*s));
            var turn = new FRotator(190*s,-310*s,245*s);
            return (center+drift+new FVector(3*s,-16*s,-165*s*s),turn.ToQuaternion*pose.rotation);
        }
        double feed = LabFeed(t);
        double arc = 1-RampLab(t,.37,.605);
        var approach = pose.rotation.RotateVector(new FVector(0,0,-10.5*feed));
        var swing = new FRotator(-12*arc,22*arc,-40*arc);
        return (center+approach+new FVector(-3*arc,-10*arc,-8*arc+1.35*RampLab(feed,.76,1)),swing.ToQuaternion*pose.rotation);
    }

    private LabHand PoseLabReloadLeft(LabHand pose)
    {
        double t = LabSwapPhase;
        double reach = RampLab(t,.27,.46)-RampLab(t,.76,.97);
        var cell = LabCellFrame(t,false);
        double release = RampLab(t,.675,.79);
        var target = cell.center + new FVector(-7.1,-9.65-5*release,-5.7-5.2*release);
        var wrist = new FVector(target.X,-target.Y,target.Z);
        return pose with {
            Wrist = pose.Wrist+(wrist-pose.Wrist)*reach,
            Pitch = pose.Pitch+(.39-pose.Pitch)*reach,
            Brace = .04*reach, Gesture = .22*reach,
            Open = pose.Open+(.93*release-pose.Open)*reach,
            Fist = pose.Fist*(1-reach)+.61*reach*(1-release), Reader = reach*(1-release)*.36
        };
    }

    private void PoseLabCells()
    {
        if (!LabReloading) return;
        double t = LabSwapPhase;
        void Move(USceneComponent part, bool falling, bool visible)
        {
            part.SetVisibility(visible,true);
            if (!visible) return;
            var cell = LabCellFrame(t,falling);
            // The sandbox pawn scales its camera parent. Keep these props at hand-mesh scale.
            var eye = bodyEye!.GetSocketTransform(default);
            // The baked grip is solid. Clip the incoming section at its edge, keeping the base fixed.
            double exposed = falling ? 1 : Math.Clamp((.65+10.5*LabFeed(t))/8.6,0,1);
            var center = cell.center-cell.rotation.RotateVector(new FVector(0,0,4.3*(1-exposed)));
            var point = bodyEye.GetSocketLocation(default)+eye.Rotation.RotateVector(center);
            part.SetWorldTransform(new FTransform(eye.Rotation*cell.rotation,point,new FVector(1,1,exposed)),
                false,out _,true);
        }
        Move(labFallingCell!,true,t>=LabDropAt && t<.47);
        Move(labFreshCell!,false,t>=.37 && t<LabSeatAt);
    }
}
