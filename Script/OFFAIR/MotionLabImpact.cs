using UnrealSharp;
using UnrealSharp.Attributes;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

// Apply only to the rendered POV. Input, aiming, traces and the next frame start unmodified.
[UClass]
public partial class ULabImpactCamera : UCameraModifier
{
    internal FRotator Kick, Framing, Rush;
    public override void BlueprintModifyCamera(float deltaTime, FVector viewLocation, FRotator viewRotation,
        float fov, out FVector newViewLocation, out FRotator newViewRotation, out float newFov)
    {
        newViewLocation = viewLocation;
        newViewRotation = new FRotator(viewRotation.Pitch+Kick.Pitch+Framing.Pitch+Rush.Pitch,
            viewRotation.Yaw+Kick.Yaw+Framing.Yaw+Rush.Yaw,viewRotation.Roll+Kick.Roll+Framing.Roll+Rush.Roll);
        newFov = fov;
    }
}

public partial class ARegionLoopDirector
{
    private ULabImpactCamera? labImpactCamera;

    private TStrongObjectPtr<USoundBase>? labJabCue, labJabAir, labJabCrack, labUpperCue, labBlockCue;
    private TStrongObjectPtr<USoundBase>? labStepCue, labServoCue, labLoadCue, labHeartCue;
    private enum LabImpact { None, Jab, Straight, Cross, Hook, Swing, PowerCross, Drive, Upper, Slam, Hurt, Break, Rebound, Clash }
    private LabImpact labImpact;
    private double labImpactAge, labImpactLength;
    private int labImpactSide;

    private void LoadLabContacts()
    {
        TStrongObjectPtr<USoundBase> Cue(string name) => new(
            StaticLoadObject<USoundBase>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        LoadLabReactions();
        LoadFinishClips();
        labJabCue = Cue("S_LabJab");
        labJabAir = Cue("S_LabJabAir");
        labJabCrack = Cue("S_LabJabCrack");
        labUpperCue = Cue("S_LabUppercut");
        labBlockCue = Cue("S_LabBlock");
        labStepCue = Cue("S_LabGuardSlip");
        labServoCue = Cue("S_LabGuardServo");
        labLoadCue = Cue("S_LabGuardLoad");
        labHeartCue = Cue("S_LabHeartbeat");
    }


    // Facing the sentry, its right fist arrives from screen left. Positive roll leans right.
    private void StartLabImpact(LabImpact hit,int side)
    {
        labImpact = hit;
        labImpactSide = side;
        labImpactAge = 0;
        var (duration,cue,volume,pitch) = hit switch
        {
            LabImpact.Jab   => (.17,labJabCue,.73f,.87f),
            LabImpact.Straight => (.132,labJabCue,.79f,1.01f),
            LabImpact.Cross => (.185,labUpperCue,.85f,.94f),
            LabImpact.Hook => (.215,labUpperCue,.94f,.84f),
            LabImpact.Swing => (.22,labUpperCue,.95f,.80f),
            LabImpact.PowerCross => (.275,labUpperCue,.98f,.74f),
            LabImpact.Drive => (.21,labUpperCue,.75f,.94f),
            LabImpact.Upper => (.26,labUpperCue,1f,.91f),
            LabImpact.Slam  => (.235,labUpperCue,1f,.79f),
            LabImpact.Break => (GuardStunTime,labUpperCue,1.12f,.65f),
            LabImpact.Clash => (.30,labUpperCue,1.08f,.66f),
            LabImpact.Rebound => (.16,labBlockCue,.9f,.80f),
            _               => (.34,labJabCue,.94f,.72f)
        };
        labImpactLength = duration;
        if (cue?.Value is { } sound)
            UGameplayStatics.SpawnSound2D(sound,volume,pitch+side*.025f);
        if ((hit is LabImpact.Break or LabImpact.Slam or LabImpact.Clash or LabImpact.PowerCross) && labJabCrack?.Value is { } snap)
            UGameplayStatics.SpawnSound2D(snap,.92f,.79f);
        if ((hit is LabImpact.Jab or LabImpact.Straight or LabImpact.Cross or LabImpact.Hook or LabImpact.Swing) && labJabCrack?.Value is { } crack)
            UGameplayStatics.SpawnSound2D(crack,.65f,1.04f-side*.035f);
        EnsureLabImpactCamera();
    }

    private void EnsureLabImpactCamera()
    {
        if (labImpactCamera is null || !SystemLibrary.IsValid(labImpactCamera))
            labImpactCamera = controller!.PlayerCameraManager.AddNewCameraModifier<ULabImpactCamera>() as ULabImpactCamera;
    }

    private void ClearLabImpact()
    {
        labImpact = LabImpact.None;
        labImpactAge = labImpactLength = labImpactSide = 0;
        if (labImpactCamera is not null && SystemLibrary.IsValid(labImpactCamera))
        {
            labImpactCamera.Kick = default;
            if (Alive(controller) && Alive(controller!.PlayerCameraManager))
                controller.PlayerCameraManager.RemoveCameraModifier(labImpactCamera);
        }
        labImpactCamera = null;
    }

    private FVector LabBrokenWrist(int side)
    {
        if (!LabDazed) return default;
        double t=GuardStunTime-labGuardStun;
        double catchHit=RampLab(t,0,.045)-RampLab(t,.045,.12);
        double open=RampLab(t,.035,.146)-RampLab(t,.20,.50);
        double fall=RampLab(t,.08,.25)-RampLab(t,.28,.51);
        double force=side==-labImpactSide ? 1 : .79;
        return new FVector(-3*catchHit+2*open,12*open-2*catchHit,3*catchHit-11*fall)*force;
    }

    private void ApplyLabImpact(ref FVector offset)
    {
        double t = labImpactAge/labImpactLength;
        // Fast compression followed by one smaller rebound. Avoid continuous camera noise.
        double pulse = (.36+.64*RampLab(t,0,.17))*(1-RampLab(t,.26,.68));
        double recoil = pulse-.18*(RampLab(t,.51,.72)-RampLab(t,.72,1));
        var (pitch,yaw,roll,back,side,zoom) = labImpact switch
        {
            LabImpact.Jab   => (.62, .52, 1.05, 2.1, .57, 1.5),
            LabImpact.Straight => (.48, .17, .30, 1.9, .24, .95),
            LabImpact.Cross => (.98, .55, .94, 2.65, .68, 1.7),
            LabImpact.Hook => (1.68, 1.02, 1.25, 2.1, .86, 1.75),
            LabImpact.Swing => (.52, 2.1, 2.16, 2.5, 1.64, 1.8),
            LabImpact.PowerCross => (1.92, .72, 1.27, 4.7, 1.06, 3.25),
            LabImpact.Drive => (2.3, .88, 2.2, 3.7, .87, 2.95),
            LabImpact.Upper => (3.20, .62, 2.05, 3.4, .85, 4.6),
            LabImpact.Slam  => (-3.1, -1.15, -2.8, 3.65, -.85, 4.3),
            LabImpact.Break => (7.8, 4.4, 8.6, 8.4, 5.5, -6.0),
            LabImpact.Clash => (3.6, -1.8, -3.6, 6.6, -1.9, -5.2),
            LabImpact.Rebound => (1.35, -1.1, -1.85, 2.8, -1.25, -.8),
            _               => (4.15, 3.1, 6.25, 5.2, 4.4, -4.2)
        };
        var view = controller!.ControlRotation;
        if (labImpact==LabImpact.Break)
        {
            // Initial snap, weight settling, then one small recovery overshoot.
            recoil=.39+.61*RampLab(t,0,.085)-.18*RampLab(t,.085,.18)
                +.10*RampLab(t,.18,.235)-1.04*RampLab(t,.25,.73)+.12*RampLab(t,.73,1);
            offset.Z-=5*(RampLab(t,.03,.32)-RampLab(t,.32,.89));
        }
        // Pitch responds on contact. Forward momentum wins before the arm
        // compresses and the small axial return begins, even during local stop.
        if (labImpact is LabImpact.Straight or LabImpact.Cross or LabImpact.Hook
            or LabImpact.Swing or LabImpact.PowerCross or LabImpact.Drive)
            back*=RampLab(t,.17,.39);
        double lean = labImpactSide*recoil;
        offset += MathLibrary.GetRightVector(view)*(lean*side)-MathLibrary.GetForwardVector(view)*(back*recoil);
        if (LabMeleeEquipped) bodyEye!.FieldOfView -= (float)(zoom*recoil);
        if (labImpactCamera is not null && SystemLibrary.IsValid(labImpactCamera))
            labImpactCamera.Kick = new FRotator(pitch*recoil,yaw*lean,roll*lean);
    }

}
