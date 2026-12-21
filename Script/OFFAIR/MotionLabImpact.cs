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
    internal FRotator Kick, Framing;
    public override void BlueprintModifyCamera(float deltaTime, FVector viewLocation, FRotator viewRotation,
        float fov, out FVector newViewLocation, out FRotator newViewRotation, out float newFov)
    {
        newViewLocation = viewLocation;
        newViewRotation = new FRotator(viewRotation.Pitch+Kick.Pitch+Framing.Pitch,
            viewRotation.Yaw+Kick.Yaw+Framing.Yaw,viewRotation.Roll+Kick.Roll+Framing.Roll);
        newFov = fov;
    }
}

public partial class ARegionLoopDirector
{
    private ULabImpactCamera? labImpactCamera;

    private TStrongObjectPtr<USoundBase>? labJabCue, labJabAir, labJabCrack, labUpperCue, labBlockCue;
    private TStrongObjectPtr<USoundBase>? labClashCue, labStepCue, labServoCue;
    private TStrongObjectPtr<USoundBase>? labChargeCue, labLoadCue, labSnapCue;
    private enum LabImpact { None, Jab, Upper, Cut, Block, Deflect, Parry, Hurt, Break, Rebound }
    private LabImpact labImpact;
    private double labImpactAge, labImpactLength;
    private int labImpactSide;

    private void LoadLabContacts()
    {
        TStrongObjectPtr<USoundBase> Cue(string name) => new(
            StaticLoadObject<USoundBase>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        labJabCue = Cue("S_LabJab");
        labJabAir = Cue("S_LabJabAir");
        labJabCrack = Cue("S_LabJabCrack");
        labUpperCue = Cue("S_LabUppercut");
        labBlockCue = Cue("S_LabBlock");
        labClashCue = Cue("S_LabGuardClash");
        labStepCue = Cue("S_LabGuardSlip");
        labServoCue = Cue("S_LabGuardServo");
        labChargeCue = Cue("S_LabGuardCharge");
        labLoadCue = Cue("S_LabGuardLoad");
        labSnapCue = Cue("S_LabGuardSnap");
    }

    private FVector labClashPoint;
    private bool labHeavyImpact;
    private void CatchLabStrike(bool parry,bool broken)
    {
        // Sample the actual hand or boot after the mesh evaluates the contact pose.
        bool deflect=labContact==GuardContact.Deflected;
        labClashPower=deflect ? .53f : parry ? 1 : broken ? .76f : LabBladeEquipped ? .42f : 0;
        if (parry && labClashCue?.Value is { } ring)
        {
            UGameplayStatics.SpawnSound2D(ring,deflect ? .55f : .82f,
                deflect ? 1.42f+labPunchSide*.065f : LabHeavyDeflect ? .74f : 1.12f+labPunchSide*.035f);
            if (LabHeavyDeflect && labUpperCue?.Value is { } bass)
                UGameplayStatics.SpawnSound2D(bass,.78f,.72f);
        }
        else if ((broken || CurrentBeat.Heavy) && labUpperCue?.Value is { } thump)
            UGameplayStatics.SpawnSound2D(thump,.62f,.71f);
    }

    private void CaptureLabClash()
    {
        if (labImpactAge!=0 || labImpact is not (LabImpact.Block or LabImpact.Deflect or LabImpact.Parry or LabImpact.Break) || labClashPower<=0) return;
        if (!Alive(labSentry) || labManny is null) { labClashPower=0; return; }
        labClashPoint=HammerAttack ? HammerCentre : labManny.GetSocketLocation(CurrentBeat.Socket);
    }

    private float labClashPower;
    internal UTexture2D? LabClashGlow => labPunchGlow?.Value;
    internal float LabClash(out FVector point,out float power)
    {
        point=labClashPoint;
        power=labClashPower;
        if (labImpact is not (LabImpact.Parry or LabImpact.Deflect or LabImpact.Block or LabImpact.Break) || power<=0 || labImpactAge<=0
            || !Alive(controller)) return 0;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (FVector.Dot(point-eye,MathLibrary.GetForwardVector(view))<8) return 0;
        return (float)Math.Clamp(1-labImpactAge/(.08+.11*power),0,1);
    }

    // Facing the sentry, its right fist arrives from screen left. Positive roll leans right.
    private void StartLabImpact(LabImpact hit,int side)
    {
        labHeavyImpact = (CurrentBeat.Heavy && (hit is LabImpact.Block or LabImpact.Hurt))
            || (hit==LabImpact.Parry && LabHeavyDeflect) || (hit==LabImpact.Cut && labCounterStrike);
        labImpact = hit;
        labImpactSide = side;
        labImpactAge = 0;
        var (duration,cue,volume,pitch) = hit switch
        {
            LabImpact.Jab   => (.165,labJabCue,.91f,.92f),
            LabImpact.Upper => (.26,labUpperCue,1f,.91f),
            LabImpact.Cut => (.19,labJabCrack,.87f,1.21f),
            LabImpact.Break => (GuardStunTime,labUpperCue,1.12f,.65f),
            LabImpact.Rebound => (.16,labBlockCue,.9f,.80f),
            LabImpact.Block => (.25,labBlockCue,.80f,.94f),
            LabImpact.Deflect => (.22,labBlockCue,.38f,1.38f),
            LabImpact.Parry => (.48,labBlockCue,.82f,1.18f),
            _               => (.34,labJabCue,.94f,.72f)
        };
        labImpactLength = duration;
        if (cue?.Value is { } sound)
            UGameplayStatics.SpawnSound2D(sound,volume,pitch+side*.025f);
        if (hit==LabImpact.Break && labJabCrack?.Value is { } snap)
            UGameplayStatics.SpawnSound2D(snap,.92f,.79f);
        if (hit==LabImpact.Jab && labJabCrack?.Value is { } crack)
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
        labClashPower = 0;
        labClashPoint = default;
        labImpactAge = labImpactLength = labImpactSide = 0;
        if (labImpactCamera is not null && SystemLibrary.IsValid(labImpactCamera))
        {
            labImpactCamera.Kick = default;
            if (Alive(controller) && Alive(controller!.PlayerCameraManager))
                controller.PlayerCameraManager.RemoveCameraModifier(labImpactCamera);
        }
        labImpactCamera = null;
    }

    // The struck arm and the lens take the blow together. Only perfect guards
    // draw out the compression and release. Both phases use scaled world seconds.
    private double LabParryLoad => RampLab(labImpactAge,0,.105)-RampLab(labImpactAge,.17,.48);
    private double LabGuardLoad => labImpact==LabImpact.Parry
        ? LabParryLoad : labImpact==LabImpact.Deflect ? 0 : Math.Sin(Math.PI*labBlockBeat/.22)*(1+.55*labCompression);

    // Local wrist space is mirrored by the hand solver. Meet the incoming
    // hand, hold for the clash, guide it outside the face, then recover.
    private FVector LabDeflectWrist(int side)
    {
        if (labImpact!=LabImpact.Deflect || side!=-labImpactSide) return default;
        double t=labImpactAge;
        double touch=1-RampLab(t,DeflectHold,.13);
        double sweep=RampLab(t,DeflectHold,.102)-RampLab(t,.102,.22);
        return new FVector(4.6,-4.8,2.1)*touch+new FVector(2.5,6.4,.7)*sweep;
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
        if (labImpact==LabImpact.Parry) recoil = LabParryLoad;
        var (pitch,yaw,roll,back,side,zoom) = labImpact switch
        {
            LabImpact.Jab   => (0.0, .42, 1.35, 3.35, .55, 3.35),
            LabImpact.Upper => (3.20, .62, 2.05, 3.4, .85, 4.6),
            LabImpact.Cut => (-.80, 1.3, 2.2, 2.1, .85, 1.9),
            LabImpact.Break => (7.8, 4.4, 8.6, 8.4, 5.5, -6.0),
            LabImpact.Rebound => (1.35, -1.1, -1.85, 2.8, -1.25, -.8),
            LabImpact.Block => (-1.8, 1.2, 4.15, 1.3, 3.2, .0),
            LabImpact.Deflect => (-.32,.46,1.05,.14,.48,.18),
            LabImpact.Parry => (-1.3, .95, 4.6, 1.4, 3.0, .0),
            _               => (4.15, 3.1, 6.25, 5.2, 4.4, -4.2)
        };
        var view = controller!.ControlRotation;
        if (labHeavyImpact)
        {
            back *= 1.26;
            pitch *= 1.38;
            roll *= 1.14;
        }
        if (labImpact==LabImpact.Break)
        {
            // Initial snap, weight settling, then one small recovery overshoot.
            recoil=.39+.61*RampLab(t,0,.085)-.18*RampLab(t,.085,.18)
                +.10*RampLab(t,.18,.235)-1.04*RampLab(t,.25,.73)+.12*RampLab(t,.73,1);
            offset.Z-=5*(RampLab(t,.03,.32)-RampLab(t,.32,.89));
        }
        if (labImpact==LabImpact.Block) recoil*=1+.36*labCompression;
        double lean = labImpactSide*recoil;
        offset += MathLibrary.GetRightVector(view)*(lean*side)-MathLibrary.GetForwardVector(view)*(back*recoil);
        // Aiming with a blade or HUSH retains the equipment's own zoom curve.
        if (LabFistsEquipped || LabBladeEquipped && labFocus<=0) bodyEye!.FieldOfView -= (float)(zoom*recoil);
        if (labImpactCamera is not null && SystemLibrary.IsValid(labImpactCamera))
            labImpactCamera.Kick = new FRotator(pitch*recoil,yaw*lean,roll*lean);
    }

    // Hold just the rising fist at contact, then catch up before follow-through.
    // Damage, world time, launch and recovery still use the original clock.
    private double LabPunchPoseTime
    {
        get
        {
            if (labImpact!=LabImpact.Upper || !labCounterStrike) return labStrikeAge;
            double elapsed = labStrikeAge-UpperContact;
            return labStrikeAge-Math.Min(.042,elapsed)*(1-RampLab(elapsed,.042,.153));
        }
    }
}
