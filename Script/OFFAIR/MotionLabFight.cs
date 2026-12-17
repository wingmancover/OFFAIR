using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double PunchContact = .58, ParryLead = .16, CounterSeconds = .80;
    private const double HookContact = .195, HookLength = .49;
    private const float CounterRate = .20f;
    private bool labGuardHeld, labParryArmed, labAssisting;
    private double labGuard, labBlockBeat, labAssistDelay;
    private FRotator labAssistedView;
    private int labPunchSide, labHookSide;
    private double labHookAge, labCounterEnd;
    private float labNormalRate, labSlowRate;
    private FVector labHookTarget;
    private bool LabPerfect => labSlowRate > 0;
    internal float LabCounterFraction => LabPerfect
        ? (float)Math.Clamp((labCounterEnd-UGameplayStatics.RealTimeSeconds)/CounterSeconds,0,1) : 0;
    private string? LabFightStance => labHookSide!=0 ? (labHookSide>0 ? "R HOOK" : "L HOOK")
        : LabPerfect ? "PERFECT" : labBlockBeat>0 ? "BLOCK" : labGuard>.5 ? "GUARD" : null;

    private void StopLabCounter()
    {
        if (!LabPerfect) return;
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
        labGuard = labBlockBeat = labAssistDelay = labHookAge = 0;
        labHookSide = 0;
    }

    private void ParryLabPunch()
    {
        labNormalRate = UGameplayStatics.GlobalTimeDilation;
        UGameplayStatics.SetGlobalTimeDilation(labNormalRate*CounterRate);
        labSlowRate = UGameplayStatics.GlobalTimeDilation;
        labCounterEnd = UGameplayStatics.RealTimeSeconds+CounterSeconds;
        labGuard = 1;
        if (CardDropSound is not null) UGameplayStatics.PlaySound2D(CardDropSound,.48f,1.34f);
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
        if (!present && (LabPerfect || labHookSide!=0 || labBlockBeat>0)) ClearLabFight();
        var chest = default(FVector);
        var toBody = default(FVector);
        double distance = 0;
        bool front = false;
        if (present && !labSentryDown && !RemoteActive && labTakeTarget is null && !labClimbing && !LabSliding)
        {
            var guard = labSentry!;
            chest = guard.ActorLocation+new FVector(0,0,146);
            toBody = player!.ActorLocation-guard.ActorLocation;
            double height = toBody.Z;
            toBody.Z = 0;
            distance = toBody.Length();
            front = distance>1 && distance<145 && height>35 && height<145
                && FVector.Dot(MathLibrary.GetRightVector(guard.ActorRotation),toBody)>.72*distance
                && !SystemLibrary.LineTraceByChannel(chest,player.ActorLocation,
                    ETraceTypeQuery.TraceTypeQuery1,false,new List<AActor>{guard,player},EDrawDebugTrace.None,out _,true);
        }
        bool exposed = front && distance<125;
        bool facing = hands && front && FaceLabSentry(chest,dt);
        if (!hands || !front) labAssisting = false;
        if (!facing || !exposed) labParryArmed = false;
        if (LabPerfect && (!facing || LabCounterFraction<=0)) StopLabCounter();
        if (labHookSide!=0)
        {
            AdvanceLabHook(delta,facing);
        }
        else if (LabPerfect && usePressed)
        {
            StopLabCounter();
            labHookSide = labPunchSide;
            labHookAge = 0;
            labHookTarget = labManny!.GetSocketLocation("head");
            if (MovementCues.Count==6) UGameplayStatics.PlaySound2D(MovementCues[5],.44f,1.32f);
        }

        bool cover = hands && (labGuardHeld || labParryArmed || LabPerfect || labBlockBeat>0 || labHookSide!=0);
        labGuard = Math.Clamp(labGuard+(cover ? 10 : -6.5)*dt,0,1);
        if (labHookSide!=0) PromptText = "";
        if (!present || labSentryDown || labHookSide!=0) return;
        TickLabSentry(delta,exposed,facing,guardPressed,toBody);
        if (LabPerfect)
            PromptText = labPunchSide>0 ? "[LMB]   Right hook" : "[LMB]   Left hook";
        else if (facing)
            PromptText = !exposed ? "Step closer   /   [RMB]  Guard"
                : labPunchTime is >0 and <PunchContact
                    ? (labPunchSide>0 ? "Right punch" : "Left punch")
                      +(labPunchTime>=PunchContact-ParryLead ? "   /   [RMB]  Parry" : "   /   [RMB]  Guard")
                    : "[RMB]   Guard";
    }

    private void AdvanceLabHook(double delta,bool facing)
    {
        double previous = labHookAge;
        labHookAge += delta;
        if (previous<HookContact)
        {
            if (!facing) { labHookSide = 0; return; }
            labHookTarget = labManny!.GetSocketLocation("head");
            if (labHookAge>=HookContact)
            {
                var view = controller!.ControlRotation;
                var forward = MathLibrary.GetForwardVector(view);
                var across = MathLibrary.GetRightVector(view)*-labHookSide;
                DropLabSentry(forward+across*.45);
                labManny.AddImpulse(across*205+new FVector(0,0,110),"spine_05",true);
                bodyMotion?.Impulse(1);
                LabPulse = .16f;
                labAssisting = false;
                PromptText = "";
                LabMessage("Sentry offline");
            }
        }
        if (labHookAge>=HookLength) labHookSide = 0;
    }

    private void ApplyLabFightView(ref FVector offset)
    {
        double brace = Math.Sin(Math.PI*labBlockBeat/.22);
        var view = controller!.ControlRotation;
        var forward = MathLibrary.GetForwardVector(view);
        offset -= forward*(2.5*brace);
        offset.Z -= 1.3*brace;
        bodyEye!.FieldOfView -= (float)(2*SmoothLab(labGuard)+5*brace);
        if (labHookSide==0) return;
        double t = labHookAge;
        double pivot = RampLab(t,.045,.23)-RampLab(t,.24,HookLength);
        double load = RampLab(t,0,.08)-RampLab(t,.08,.17);
        offset += forward*(8*pivot-2*load)+MathLibrary.GetRightVector(view)*(labHookSide*(2*load-4*pivot));
        offset.Z -= 2*load;
        bodyEye.FieldOfView -= (float)(4*pivot);
    }

    private LabHand PoseLabFight(LabHand pose,int side)
    {
        double amount = SmoothLab(labGuard);
        double beat = Math.Sin(Math.PI*labBlockBeat/.22);
        bool lead = side<0;
        var wrist = new FVector(lead ? 30 : 23,lead ? 14 : 13,(lead ? -10 : -8)+.42*Math.Sin(labTime*3+side*.35));
        double brace = .80;
        if (labPunchSide==-side)
        {
            double deflect = LabPerfect ? 1 : beat;
            wrist += new FVector(4,1,-2)*deflect-new FVector(3,0,1)*beat;
            brace += .12*deflect;
        }
        if (labHookSide==side)
        {
            // Load outwards, turn the knuckles in across the projected jaw, then recoil.
            double t = labHookAge;
            double load = RampLab(t,0,.082);
            double snap = RampLab(t,.07,HookContact);
            double follow = RampLab(t,HookContact,.255);
            double back = RampLab(t,.25,HookLength);
            var look = controller!.ControlRotation;
            var to = labHookTarget-bodyEye!.GetSocketLocation(default);
            double depth = Math.Max(28,FVector.Dot(to,MathLibrary.GetForwardVector(look)));
            double scale = 42*Math.Tan(bodyEye.FirstPersonFieldOfView*Math.PI/360)
                / (depth*Math.Tan(bodyEye.FieldOfView*Math.PI/360));
            double y = Math.Clamp(side*FVector.Dot(to,MathLibrary.GetRightVector(look))*scale+6,-5,18);
            double z = Math.Clamp(FVector.Dot(to,MathLibrary.GetUpVector(look))*scale+2.5,-9,9);
            var cocked = new FVector(19,24,-11);
            var contact = new FVector(31,y,z);
            var arc = cocked+(contact-cocked)*snap+new FVector(6,6,2)*(4*snap*(1-snap));
            arc += new FVector(-6,-10,1.5)*follow;
            wrist += (arc-wrist)*(load-back);
            brace += .16*(snap-back);
        }
        else if (labHookSide!=0)
        {
            double tuck = RampLab(labHookAge,.045,.175)-RampLab(labHookAge,.28,HookLength);
            wrist += new FVector(-2,6,-4)*tuck;
        }
        return pose with {
            Wrist=pose.Wrist+(wrist-pose.Wrist)*amount, Open=pose.Open*(1-amount),
            Brace=pose.Brace+(brace-pose.Brace)*amount, Fist=pose.Fist+(1-pose.Fist)*amount
        };
    }
}
