using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Side belongs to the sentry. Each motion has its own preparation and
    // recovery, but every committed strike uses the same final response window.
    private enum GuardMove { Jab, Cross, Lift, Hammer, PlantedHeel, Reel, Brush, Whip, Press,
        Fan, Hook, Split, Thrust, Elbow, Knee, FrontKick, Wheel }
    private readonly record struct GuardBeat(GuardMove Move, double Contact, double Recover)
    {
        internal int Side => Move is GuardMove.Jab or GuardMove.Lift or GuardMove.Brush or GuardMove.Whip
            or GuardMove.Split or GuardMove.Thrust or GuardMove.Elbow ? -1 : 1;
        internal bool Heavy => Move is GuardMove.Hammer or GuardMove.PlantedHeel or GuardMove.Press
            or GuardMove.Knee or GuardMove.Wheel or GuardMove.FrontKick;
        internal string Socket => Move switch
        {
            GuardMove.PlantedHeel or GuardMove.FrontKick or GuardMove.Wheel => "foot_r",
            GuardMove.Knee => "calf_r",
            GuardMove.Elbow => "lowerarm_l",
            _ => Side>0 ? "hand_r" : "hand_l"
        };
        // The old withdrawal continues under the next warning. At the join,
        // frame 42 of the old strike and frame 0 of the new strike are identical.
        internal double Join => Heavy ? .16 : .125;
    }

    private static readonly GuardBeat[][] GuardChains =
    {
        new GuardBeat[] { new(GuardMove.Lift,.58,.46), new(GuardMove.Cross,.58,.32) },
        new GuardBeat[] { new(GuardMove.Cross,.58,.32), new(GuardMove.Lift,.58,.46) },
        new GuardBeat[] { new(GuardMove.Jab,.43,.19), new(GuardMove.Cross,.48,.36) },
        new GuardBeat[] { new(GuardMove.Jab,.46,.18), new(GuardMove.Cross,.43,.22), new(GuardMove.Lift,.62,.44) },
        new GuardBeat[] { new(GuardMove.Jab,.49,.24), new(GuardMove.Hammer,.94,.57) },
        new GuardBeat[] { new(GuardMove.Lift,.54,.29), new(GuardMove.PlantedHeel,.76,.56) },
        new GuardBeat[] { new(GuardMove.Hammer,.88,.59) },
        new GuardBeat[] { new(GuardMove.Reel,.54,.24), new(GuardMove.Brush,.48,.22), new(GuardMove.Press,.82,.54) },
        new GuardBeat[] { new(GuardMove.Whip,.49,.23), new(GuardMove.Reel,.57,.27), new(GuardMove.PlantedHeel,.76,.56) },
        new GuardBeat[] { new(GuardMove.Whip,.58,.27), new(GuardMove.Press,.71,.48) },
        new GuardBeat[] { new(GuardMove.Fan,.52,.25), new(GuardMove.Elbow,.55,.30), new(GuardMove.Knee,.68,.48) },
        new GuardBeat[] { new(GuardMove.Jab,.46,.20), new(GuardMove.Hook,.47,.24), new(GuardMove.Split,.66,.37), new(GuardMove.FrontKick,.79,.59) },
        new GuardBeat[] { new(GuardMove.Whip,.56,.24), new(GuardMove.Fan,.46,.22), new(GuardMove.Wheel,.82,.57) },
        new GuardBeat[] { new(GuardMove.Reel,.53,.23), new(GuardMove.Thrust,.48,.25), new(GuardMove.Hook,.51,.24), new(GuardMove.Press,.86,.58) },
        new GuardBeat[] { new(GuardMove.Hook,.55,.28), new(GuardMove.Brush,.48,.23), new(GuardMove.Knee,.63,.40), new(GuardMove.Split,.71,.45) },
        new GuardBeat[] { new(GuardMove.Fan,.49,.23), new(GuardMove.Thrust,.48,.20), new(GuardMove.PlantedHeel,.77,.60) },
        new GuardBeat[] { new(GuardMove.Jab,.45,.23), new(GuardMove.Cross,.47,.26), new(GuardMove.Elbow,.52,.26), new(GuardMove.Wheel,.80,.57) },
        new GuardBeat[] { new(GuardMove.Whip,.54,.20), new(GuardMove.FrontKick,.67,.52) }
    };

    private enum GuardContact { Miss, Hit, Block, Broken, Parried }
    private GuardContact labContact;
    private int labChain, labBeat, labLastChain;
    private GuardBeat CurrentBeat => GuardChains[labChain][labBeat];
    private double PunchContact => labPunch==LabPunch.Blue ? Math.Max(.75,CurrentBeat.Contact) : CurrentBeat.Contact;
    private bool LabOpening => labPunchSide!=0 && labPunchTime>=PunchContact
        && !LabPerfect && (labBeat+1>=chainLimit || labContact==GuardContact.Miss);

    private void ChooseLabChain(bool step)
    {
        int chain=AdaptiveGuard ? PickDuelChain(step) : LabAttackDrill;
        labLastChain=chain;
        labChain=chain==1 ? Random.Shared.Next(2) : chain;
        chainLimit=GuardChains[labChain].Length;
        if (AdaptiveGuard)
        {
            if (replyAfterGuard) chainLimit=Math.Min(chainLimit,chain==2 ? 1 : 2);
            else if (jabProbe || answering) chainLimit=1;
            pressureFinish=false;
            Tactic(Duel.Attack);
            guardPose=null;
        }
        labBeat=0;
        StartLabPunch();
    }

    // Metres on the engagement line are spent as real footwork. The short
    // contact test is separate, so leaving the lane can still make a fist miss.
    private const double StepReach=165, HeavyStepReach=205, StrikeReach=132;
    private double labStepDistance, labStepTaken;

    private bool CanStartLabStep(FVector offset)
    {
        bool longStep=AdaptiveGuard ? pressureFinish : LabAttackDrill==6;
        double gap=offset.Length();
        double height=player!.ActorLocation.Z-labSentry!.ActorLocation.Z;
        return LabGuardAggressive && gap>=StrikeReach && gap<=(longStep ? HeavyStepReach : StepReach)
            && height>35 && height<145
            && FVector.Dot(offset,MathLibrary.GetRightVector(labSentry.ActorRotation))>gap*.965
            && ClearLabSight(labSentry.ActorLocation+new FVector(0,0,136),player.ActorLocation);
    }

    private void PlanLabStep()
    {
        var delta=player!.ActorLocation-labSentry!.ActorLocation;
        delta.Z=0;
        var axis=MathLibrary.GetRightVector(labSentry.ActorRotation);
        double lane=FVector.Dot(delta,axis);
        // Do not re-acquire a retreating player between links in one chain.
        labStepDistance=labBeat==0 && lane>119 && lane>delta.Length()*.96
            ? Math.Clamp(lane-112,0,(CurrentBeat.Move==GuardMove.Hammer ? HeavyStepReach : StepReach)-112)
            : 0;
        labStepTaken=0;
    }

    private void AdvanceLabStep(double delta)
    {
        if (labPunchSide==0 || labStepTaken>=labStepDistance || LabPerfect || labStun>0) return;
        if (!LabGuardAggressive) { labStepDistance=0; return; }
        var guard=labSentry!;
        var start=guard.ActorLocation;
        var axis=MathLibrary.GetRightVector(guard.ActorRotation);
        double lane=FVector.Dot(player!.ActorLocation-start,axis);
        double phase=RampLab(labPunchTime+delta,PunchContact*.14,PunchContact-.105);
        double travel=Math.Min(labStepDistance*phase-labStepTaken,lane-103);
        if (travel<=0) return;
        var next=start+axis*travel;
        if (!CanStepLabGuard(start,next) || AdaptiveGuard && (next-labSentryPost).Length()>PostRadius)
        {
            labStepDistance=0;
            return;
        }
        RememberLabStep(start);
        guard.SetActorLocation(next,false,out _,false);
        labStepTaken+=travel;
    }

    // The colour reads first. The last 160 ms are for timed guards. Blue accepts aim throughout the wind-up.
    private double LabTellLead => labPunch==LabPunch.Plain ? 0 : CurrentBeat.Heavy ? .16 : .115;

    private void PoseLabBeat(double delta)
    {
        double t=labPunchTime, hit=PunchContact;
        double sample;
        if (t<hit-ParryLead)
        {
            // On a follow-up, frames 0..6 are still the preceding strike's
            // withdrawal. On an opener the guard holds its stance.
            double lead=LabTellLead;
            double carry=labBeat>0 && lead>0 ? .10 : 0;
            sample=t<lead ? carry*t/lead : carry+(.45-carry)*RampLab(t,lead,hit-ParryLead);
        }
        else if (t<hit)
        {
            // The component evaluates the pose after the director. Queue the
            // contact key one frame ahead so sockets and the hit agree.
            double arrive=hit-Math.Min(delta,.03);
            double release=RampLab(t,hit-ParryLead,arrive);
            sample=.45+.15*(labPunch==LabPunch.Red ? release*release : release);
        }
        else
        {
            double age=t-hit;
            double hold=labContact switch
            {
                GuardContact.Broken => .092,
                GuardContact.Parried => .027,
                GuardContact.Block or GuardContact.Broken => CurrentBeat.Heavy ? .065 : .045,
                _ => 0
            };
            double join=CurrentBeat.Join;
            if (labContact==GuardContact.Parried)
                sample=.60-.145*RampLab(age,hold,.12);
            else if (age<=join)
                sample=.60+.10*RampLab(age,hold,join);
            else
                sample=.70+.30*RampLab(age,join,CurrentBeat.Recover);
        }
        // Each one-second slot has a full recovery for whiffs and finishers.
        // A successful link jumps over that tail, staying on the same player.
        labManny!.SetPosition((float)(labBeat+Math.Min(.96,sample)),false);
    }
}
