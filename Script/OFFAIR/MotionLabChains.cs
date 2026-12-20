using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Side belongs to the sentry. Each motion has its own preparation and
    // recovery, but every committed strike uses the same final response window.
    private enum GuardMove { Jab, Cross, Lift, Hammer, PlantedHeel, Reel, Brush, Whip, Press }
    private readonly record struct GuardBeat(GuardMove Move, double Contact, double Recover)
    {
        internal int Side => Move is GuardMove.Jab or GuardMove.Lift or GuardMove.Brush or GuardMove.Whip ? -1 : 1;
        internal bool Heavy => Move is GuardMove.Hammer or GuardMove.PlantedHeel or GuardMove.Press;
        internal string Socket => Move==GuardMove.PlantedHeel ? "foot_r" : Side>0 ? "hand_r" : "hand_l";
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
        new GuardBeat[] { new(GuardMove.Whip,.58,.27), new(GuardMove.Press,.71,.48) }
    };

    private enum GuardContact { Miss, Hit, Block, Broken, Parried, Evaded }
    private GuardContact labContact;
    private int labChain, labBeat, labLastChain, labBlocks;
    private GuardBeat CurrentBeat => GuardChains[labChain][labBeat];
    private double PunchContact => CurrentBeat.Contact;
    private bool LabOpening => labPunchSide!=0 && labPunchTime>=PunchContact
        && !LabPerfect && (labBeat+1==GuardChains[labChain].Length || labContact==GuardContact.Miss);

    private void ChooseLabChain(bool step)
    {
        int chain=LabAttackDrill;
        if (chain<1 || chain>=GuardChains.Length)
        {
            // A retreat opens a lane for a committed step. Repeated guards
            // invite a delayed finish. Never repeat the last full pattern.
            if (step) chain=6;
            else if (labBlocks>=2) chain=labLastChain switch { 4 => 9, 9 => 5, _ => 4 };
            // Open in the captured style and come back to it after any
            // traditional combination. Drill 6 stays reserved for a gap.
            else if (labLastChain<=6) chain=Random.Shared.Next(7,GuardChains.Length);
            else chain=Random.Shared.Next(1,6);
        }
        labLastChain=chain;
        labChain=chain==1 ? Random.Shared.Next(2) : chain;
        labBeat=labBlocks=0;
        StartLabPunch();
    }

    private bool CanStartLabStep(FVector offset)
    {
        if (LabAttackDrill!=6 && (LabAttackDrill!=0 || labLastChain is 0 or 6)) return false;
        double gap=offset.Length();
        double height=player!.ActorLocation.Z-labSentry!.ActorLocation.Z;
        return LabGuardAggressive && gap>=125 && gap<=184 && height>35 && height<145
            && FVector.Dot(offset,MathLibrary.GetRightVector(labSentry.ActorRotation))>gap*.965;
    }

    // No homing. Move along the committed line, then plant before the cue.
    private void StepLabHeavy(double delta)
    {
        if (labPunchSide==0 || CurrentBeat.Move!=GuardMove.Hammer || !LabGuardAggressive
            || labPunchTime>=PunchContact-ParryLead || labPunchTime<.22 || LabPerfect || labStun>0) return;
        var guard=labSentry!;
        var start=guard.ActorLocation;
        var axis=MathLibrary.GetRightVector(guard.ActorRotation);
        var offset=player!.ActorLocation-start;
        offset.Z=0;
        double lane=FVector.Dot(offset,axis);
        if (lane<=104 || lane<offset.Length()*.94) return;
        double drive=RampLab(labPunchTime,.22,.33)*(1-RampLab(labPunchTime,PunchContact-.28,PunchContact-ParryLead));
        var next=start+axis*Math.Min(lane-104,delta*216*drive);
        if (CanStepLabGuard(start,next)) guard.SetActorLocation(next,false,out _,false);
    }

    private void PoseLabBeat()
    {
        double t=labPunchTime, hit=PunchContact;
        double sample;
        if (t<hit-ParryLead)
            sample=.45*RampLab(t,0,hit-ParryLead);
        else if (t<hit)
            sample=.45+.15*(t-hit+ParryLead)/ParryLead;
        else
        {
            double age=t-hit;
            // Only the attack animation catches on the block.
            // A deflection knocks it off the line, a dodge lets it run through.
            double hold=labContact switch
            {
                GuardContact.Parried => .027,
                GuardContact.Block or GuardContact.Broken => CurrentBeat.Heavy ? .065 : .035,
                _ => 0
            };
            double recover=CurrentBeat.Recover;
            if (labContact==GuardContact.Parried)
                sample=.60-.18*RampLab(age,hold,.115)-.42*RampLab(age,.115,recover);
            else
                sample=.60+.4*Math.Clamp((age-hold)/(recover-hold),0,1);
        }
        labManny!.SetPosition((float)sample,false);
    }
}
