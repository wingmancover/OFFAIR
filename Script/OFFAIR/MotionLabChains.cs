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
            else if (labBlocks>=2) chain=labLastChain switch { 4 => 13, 13 => 12, 12 => 9, _ => 4 };
            else
            {
                // Prefer mixed strings. Avoid repeating the same opening move
                // even when two routes share it.
                int first=labLastChain>=7 && Random.Shared.Next(4)==0 ? 1 : 7;
                int end=first==1 ? 6 : GuardChains.Length;
                chain=Random.Shared.Next(first,end);
                while (labLastChain>0 && GuardChains[chain][0].Move==GuardChains[labLastChain][0].Move)
                    chain=chain+1==end ? first : chain+1;
            }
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

    // The colour reads first. The last 160 ms remain the only counter window.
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
            sample=.45+.15*RampLab(t,hit-ParryLead,arrive);
        }
        else
        {
            double age=t-hit;
            double hold=labContact switch
            {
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
