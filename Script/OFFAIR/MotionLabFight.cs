using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double PunchContact = .58, ParryLead = .16, CounterSeconds = 1.60;
    private const double JabContact = .145, JabLength = .362, UpperContact = .235, UpperLength = .72;
    private int labNextJab = 1;
    private bool labUppercut;

    // UE can report both mouse buttons up for a single sample as one is released.
    // Require two up samples before the other held button can produce another edge.
    private struct FightButton
    {
        private int remaining;
        public bool Held => remaining>0;

        public bool Sample(bool down,bool pressed)
        {
            bool fresh = !Held && pressed;
            if (down || fresh) remaining = 2;
            else if (Held) remaining--;
            return fresh;
        }
    }
    private FightButton labBlockButton, labJabButton;
    private const float CounterRate = .50f;
    private TStrongObjectPtr<USoundBase>? labHeartCue;
    private UAudioComponent? labHeartbeat;
    private bool labGuardHeld, labParryArmed, labAssisting;
    private double labGuard, labBlockBeat, labAssistDelay;
    private FRotator labAssistedView;
    private int labPunchSide, labStrikeSide;
    private double labStrikeAge, labCounterEnd;
    private float labNormalRate, labSlowRate;
    private double labUpperLane;
    private bool LabPerfect => labSlowRate > 0;
    internal float LabCounterFraction => LabPerfect
        ? (float)Math.Clamp((labCounterEnd-UGameplayStatics.RealTimeSeconds)/CounterSeconds,0,1) : 0;
    private string? LabFightStance => labStrikeSide!=0
        ? labUppercut ? (labStrikeSide>0 ? "R UPPER" : "L UPPER") : (labStrikeSide>0 ? "R JAB" : "L JAB")
        : LabPerfect ? "PERFECT" : labBlockBeat>0 ? "BLOCK" : labGuard>.5 ? "GUARD" : null;

    private void StopLabCounter()
    {
        if (!LabPerfect) return;
        EndLabFocus();
        // Another time effect may already have taken ownership of the world rate.
        if (Math.Abs(UGameplayStatics.GlobalTimeDilation-labSlowRate)<.0001f)
            UGameplayStatics.SetGlobalTimeDilation(labNormalRate);
        labNormalRate = labSlowRate = 0;
        labCounterEnd = 0;
    }

    public override void EndPlay(EEndPlayReason endPlayReason)
    {
        if (MotionLab) StopLabCounter();
        base.EndPlay(endPlayReason);
    }

    private void ClearLabFight()
    {
        StopLabCounter();
        labParryArmed = labAssisting = false;
        labGuard = labBlockBeat = labAssistDelay = labStrikeAge = 0;
        labStrikeSide = 0;
        labUppercut = false;
    }

    private void ParryLabPunch()
    {
        labNormalRate = UGameplayStatics.GlobalTimeDilation;
        UGameplayStatics.SetGlobalTimeDilation(labNormalRate*CounterRate);
        labSlowRate = UGameplayStatics.GlobalTimeDilation;
        labCounterEnd = UGameplayStatics.RealTimeSeconds+CounterSeconds;
        labGuard = 1;
        BeginLabFocus();
    }

    // Preserve the player's camera values, including any pre-existing blend and overrides.
    private UCameraComponent? labParryLens;
    private FPostProcessSettings labOriginalGrade;
    private float labOriginalBlend;

    private void BeginLabFocus()
    {
        var lens = bodyEye!;
        labParryLens = lens;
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
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.32f,1.28f);
        if (labHeartCue?.Value is { } heartbeat)
            labHeartbeat = UGameplayStatics.SpawnSound2D(heartbeat,.92f);
    }

    private void EndLabFocus()
    {
        if (labHeartbeat is not null && SystemLibrary.IsValid(labHeartbeat))
            labHeartbeat.FadeOut(.055f,0);
        labHeartbeat = null;
        if (labParryLens is not null && SystemLibrary.IsValid(labParryLens))
        {
            labParryLens.PostProcessSettings = labOriginalGrade;
            labParryLens.PostProcessBlendWeight = labOriginalBlend;
        }
        labParryLens = null;
        labOriginalGrade = default;
    }

    // Follow upper chest with a small, rate-limited correction. Never lock look or move input.
    private bool FaceLabSentry(FVector point, double dt)
    {
        var view = controller!.ControlRotation;
        var aim = MathLibrary.FindLookAtRotation(bodyEye!.GetSocketLocation(default),point);
        static double Angle(double value) => Math.IEEERemainder(value,360);
        double yaw = Angle(aim.Yaw-view.Yaw), pitch = Angle(aim.Pitch-view.Pitch);
        double error = Math.Sqrt(yaw*yaw+pitch*pitch);
        if (labAssisting)
        {
            double turn = Math.Max(Math.Abs(Angle(view.Yaw-labAssistedView.Yaw)),
                                   Math.Abs(Angle(view.Pitch-labAssistedView.Pitch)));
            if (error>36 || turn>Math.Clamp(235*dt,4,14))
            {
                labAssisting = false;
                labAssistDelay = .32;
            }
        }
        if (!labAssisting && error<22 && labAssistDelay<=0) labAssisting = true;
        if (labAssisting)
        {
            double gain = (1-Math.Exp(-2.6*dt))*(1-RampLab(error,21,36));
            view.Yaw += Math.Clamp(yaw*gain,-20*dt,20*dt);
            view.Pitch += Math.Clamp(pitch*gain*.6,-11*dt,11*dt);
            controller.ControlRotation = labAssistedView = view;
        }
        return error<=36 && labAssistDelay<=0;
    }

    private void TickLabFight(double delta, bool guardPressed, bool usePressed, bool selecting)
    {
        guardPressed = labBlockButton.Sample(labGuardHeld,guardPressed);
        usePressed = labJabButton.Sample(labUseHeld,usePressed);
        bool hands = LabTool==1 && !LabSwitching && !LabControls && !selecting && !LabScanning
            && labRaise<.1 && labInspect<=0 && labAction<=0 && !RemoteActive && !labClimbing
            && !LabSliding && labTakeTarget is null && bodyEye is not null;
        if (!hands) ClearLabFight();
        if (ExecutingSentry) return;

        // The counter window uses real time. Do not accept a click made before contact,
        // even if the punch crosses the impact frame in this tick.
        double dt = LabPerfect ? delta/labSlowRate : delta;
        labBlockBeat = Math.Max(0,labBlockBeat-dt);
        labAssistDelay = Math.Max(0,labAssistDelay-dt);
        bool present = Alive(labSentry) && !labSentry!.ActorHiddenInGame;
        if (!present && (LabPerfect || labStrikeSide!=0 || labBlockBeat>0)) ClearLabFight();
        bool reachable = false;
        bool front = false;
        var chest = default(FVector);
        var toBody = default(FVector);
        double distance = 0;
        if (present && !labSentryDown && !RemoteActive && labTakeTarget is null && !labClimbing && !LabSliding)
        {
            var guard = labSentry!;
            chest = guard.ActorLocation+new FVector(0,0,146);
            toBody = player!.ActorLocation-guard.ActorLocation;
            double height = toBody.Z;
            toBody.Z = 0;
            distance = toBody.Length();
            reachable = distance>1 && distance<145 && height>35 && height<145
                && !SystemLibrary.LineTraceByChannel(chest,player.ActorLocation,
                    ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{guard,player},EDrawDebugTrace.None,out _,true);
            front = reachable && FVector.Dot(MathLibrary.GetRightVector(guard.ActorRotation),toBody)>.72*distance;
        }
        bool exposed = front && distance<125;
        bool facing = hands && front && FaceLabSentry(chest,dt);
        if (!hands || !front) labAssisting = false;
        if (!facing || !exposed) labParryArmed = false;
        bool lostCounter = LabPerfect && (!facing || LabCounterFraction<=0);
        if (lostCounter) StopLabCounter();
        if (labStrikeSide!=0)
        {
            // A committed jab leaves the player open. Its recovery can be cut short to guard.
            if (!labUppercut && guardPressed && labStrikeAge>=JabContact) labStrikeSide = 0;
            else AdvanceLabStrike(delta,facing,reachable && distance<125);
        }
        else if (hands && usePressed && !lostCounter)
        {
            labUppercut = LabPerfect;
            labStrikeSide = labUppercut ? labPunchSide : labNextJab;
            if (!labUppercut) labNextJab = -labNextJab;
            StopLabCounter();
            labParryArmed = false;
            labStrikeAge = 0;
            if (labUppercut)
            {
                // Set the lane on commitment. The fist keeps rising as the target flies away.
                var view = controller!.ControlRotation;
                var jaw = labManny!.GetSocketLocation("head")-bodyEye!.GetSocketLocation(default);
                double depth = Math.Max(28,FVector.Dot(jaw,MathLibrary.GetForwardVector(view)));
                double across = FVector.Dot(jaw,MathLibrary.GetRightVector(view));
                labUpperLane = Math.Clamp(4+labStrikeSide*across*30/depth,1,10);
            }
            if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.51f,labUppercut ? .77f : 1.18f);
        }

        bool striking = labStrikeSide!=0;
        bool cover = hands && (labBlockButton.Held || labParryArmed || LabPerfect || labBlockBeat>0 || striking);
        labGuard = Math.Clamp(labGuard+(cover ? 10 : -6.5)*dt,0,1);
        if (striking) PromptText = "";
        if (!present || labSentryDown || (striking && labUppercut)) return;
        TickLabSentry(delta,exposed,facing && !striking,guardPressed,toBody);
        if (striking) return;
        if (LabPerfect)
            PromptText = labPunchSide>0 ? "[LMB]   Right uppercut" : "[LMB]   Left uppercut";
        else if (facing)
            PromptText = !exposed ? "Step closer   /   [RMB]  Guard"
                : labPunchTime is >0 and <PunchContact
                    ? (labPunchSide>0 ? "Right punch" : "Left punch")
                      +(labPunchTime>=PunchContact-ParryLead ? "   /   [RMB]  Parry" : "   /   [RMB]  Guard")
                    : "[LMB]   Jab       [RMB]   Guard";
    }

    private void AdvanceLabStrike(double delta,bool facing,bool reachable)
    {
        double previous = labStrikeAge;
        labStrikeAge += delta;
        double contact = labUppercut ? UpperContact : JabContact;
        if (previous<contact)
        {
            if (labUppercut && !facing) { labStrikeSide = 0; return; }
            if (labStrikeAge>=contact)
            {
                var view = controller!.ControlRotation;
                var forward = MathLibrary.GetForwardVector(view);
                var across = MathLibrary.GetRightVector(view)*-labStrikeSide;
                bool landed = labUppercut || (reachable && CanLandLabJab(forward));
                if (landed)
                {
                    if (labUppercut)
                    {
                        var plane = MathLibrary.GetForwardVector(new FRotator(0,view.Yaw,0));
                        DropLabSentry(plane+across*.10,true);
                        // Let character movement handle the ascent, ceiling collision and landing.
                        if (!player!.CharacterMovement.IsFalling() && !player.IsCrouched)
                            player.LaunchCharacter(new FVector(0,0,295),false,true);
                        labAssisting = false;
                        LabMessage("Sentry offline");
                    }
                    else HitLabSentry(forward,across);
                    if (MovementCues.Count==6)
                        UGameplayStatics.PlaySound2D(MovementCues[4],labUppercut ? .94f : .48f,labUppercut ? .60f : 1.08f);
                    bodyMotion?.Impulse(labUppercut ? 1.25 : .48);
                    LabPulse = labUppercut ? .18f : .095f;
                }
            }
        }
        if (labStrikeAge>=(labUppercut ? UpperLength : JabLength)) labStrikeSide = 0;
    }

    private bool CanLandLabJab(FVector forward)
    {
        var eye = bodyEye!.GetSocketLocation(default);
        var point = labSentry!.ActorLocation+new FVector(0,0,Math.Clamp(eye.Z+forward.Z*95,92,155));
        if (FVector.Dot(FVector.Normalize(point-eye),forward)<.88) return false;
        return !SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true) || hit.Actor==labSentry;
    }

    private void ApplyLabFightView(ref FVector offset)
    {
        double brace = Math.Sin(Math.PI*labBlockBeat/.22);
        var view = controller!.ControlRotation;
        var forward = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        offset -= forward*(2.5*brace);
        offset.Z -= 1.3*brace;
        bodyEye!.FieldOfView -= (float)(2*SmoothLab(labGuard)+4*brace);
        if (LabPerfect)
        {
            double focus = RampLab(1-LabCounterFraction,0,.07);
            bodyEye.FieldOfView -= (float)(12*focus);
            offset += forward*(3*focus);
        }
        if (labStrikeSide==0) return;
        double t = labStrikeAge;
        if (!labUppercut)
        {
            double reach = RampLab(t,.018,JabContact)-RampLab(t,JabContact+.025,JabLength);
            offset += (forward*4-right*labStrikeSide)*reach;
            bodyEye.FieldOfView -= (float)(1.5*reach);
            return;
        }

        double dip = RampLab(t,0,.12)-RampLab(t,.14,UpperContact);
        double drive = RampLab(t,.128,UpperContact)-RampLab(t,.31,.53);
        double lift = RampLab(t,UpperContact+.025,.34)-RampLab(t,.39,.57);
        offset += forward*(10*drive-3*dip)+right*(labStrikeSide*(4*dip-3*drive));
        offset.Z += -13*dip+4*drive+5*lift;
        bodyEye.FieldOfView += (float)(-12*(1-RampLab(t,.09,UpperContact))+6*lift);
    }

    private LabHand PoseLabFight(LabHand pose,int side)
    {
        double amount = SmoothLab(labGuard);
        double beat = Math.Sin(Math.PI*labBlockBeat/.22);
        // Place the fists either side of the temples. Tuck the elbow pole under each wrist.
        var wrist = new FVector(18,10.6,-4.08+.22*Math.Sin(labTime*3+side*.35));
        double brace = -1.68;
        if (labPunchSide==-side)
            // The camera already kicks back. Absorb inward and down, clear of the near plane.
            wrist += new FVector(.6,-1.3,-2.1)*beat;
        if (labStrikeSide==side)
        {
            double t = labStrikeAge;
            if (labUppercut)
            {
                // Deep load, vertical drive, a brief catch under the jaw, then follow through.
                double load = RampLab(t,0,.115);
                double drive = RampLab(t,.133,UpperContact);
                double rise = RampLab(t,UpperContact+.034,.36);
                double settle = RampLab(t,.42,UpperLength);
                var low = new FVector(21,18,-24);
                var jaw = new FVector(30,labUpperLane,-5.4);
                var high = new FVector(22,12,6);
                var path = low+(jaw-low)*drive+(high-jaw)*rise;
                wrist += (path-wrist)*(load-settle);
                brace += (.88-.17*drive-.63*rise)*(load-settle);
            }
            else
            {
                // Punch down the same lane on extension and return. Roll the knuckles over at reach.
                double jab = RampLab(t,.022,JabContact)-RampLab(t,JabContact+.025,JabLength);
                wrist += (new FVector(42,2.2,1.6)-wrist)*jab;
                brace += 2.82*jab;
            }
        }
        else if (labStrikeSide!=0)
        {
            double tuck = labUppercut ? RampLab(labStrikeAge,.015,.15)-RampLab(labStrikeAge,.4,UpperLength)
                : RampLab(labStrikeAge,0,.10)-RampLab(labStrikeAge,.19,JabLength);
            wrist += (labUppercut ? new FVector(3,10,-9) : new FVector(.8,2.6,.5))*tuck;
        }
        return pose with {
            Wrist=pose.Wrist+(wrist-pose.Wrist)*amount, Open=pose.Open*(1-amount),
            Brace=pose.Brace+(brace-pose.Brace)*amount, Fist=pose.Fist+(1-pose.Fist)*amount
        };
    }
}
