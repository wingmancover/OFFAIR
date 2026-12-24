using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Side belongs to the sentry. Contact timing drives animation and sound.
    // The last portion of every wind-up drives the strike.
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
        // The old withdrawal continues under the next wind-up. At the join,
        // frame 42 of the old strike and frame 0 of the new strike are identical.
        internal double Join => Heavy ? .16 : .125;
    }

    // One opening beat for the live jab, combo opener and charged right.
    private const double OpeningContact=.54;
    private static readonly GuardBeat[][] GuardChains =
    {
        new GuardBeat[] { new(GuardMove.Lift,.58,.46), new(GuardMove.Cross,.58,.32) },
        new GuardBeat[] { new(GuardMove.Cross,.58,.32), new(GuardMove.Lift,.58,.46) },
        new GuardBeat[] { new(GuardMove.Jab,.43,.19), new(GuardMove.Cross,.48,.36) },
        new GuardBeat[] { new(GuardMove.Jab,.46,.18), new(GuardMove.Cross,.43,.22), new(GuardMove.Lift,.62,.44) },
        new GuardBeat[] { new(GuardMove.Jab,.49,.24), new(GuardMove.Hammer,.94,.57) },
        new GuardBeat[] { new(GuardMove.Lift,.54,.29), new(GuardMove.PlantedHeel,.76,.56) },
        new GuardBeat[] { new(GuardMove.Hammer,OpeningContact,.59) },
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

    private enum GuardContact { Miss, Hit, Slipped }
    private GuardBeat CurrentBeat => GuardChains[opponent.Chain][opponent.Beat];
    private bool LabPlainAttack => AdaptiveGuard && opponent.Chain is PlainJab or PlainCombination;
    // Sample once per beat. Turning the camera never moves a committed hit.
    private double PunchContact => (opponent.BlindStart ? .05 : 0)+BeatContact;
    private double BeatContact => opponent.QuickReply ? .365 : LabPlainAttack
        ? opponent.Beat switch { 0=>OpeningContact, 1=>.46, _=>.58 } : CurrentBeat.Contact;
    private double DriveLead => CurrentBeat.Heavy && !HammerAttack ? .22 : PerfectSlipLead;

    private void ChooseLabChain()
    {
        int chain=AdaptiveGuard ? PickDuelChain() : LabAttackDrill;
        opponent.LastChain=chain;
        opponent.QuickReply=AdaptiveGuard && opponent.Tactic==Duel.Reply && opponent.OpeningTime>0;
        opponent.Chain=!AdaptiveGuard && chain==1 ? Random.Shared.Next(2) : chain;
        opponent.ChainLimit=GuardChains[opponent.Chain].Length;
        if (AdaptiveGuard)
        {
            opponent.ChainLimit=chain switch
            {
                PlainCombination => 3,
                5 or 12 or 17 => opponent.ChainLimit,
                _ => 1
            };
            Tactic(Duel.Attack);
            opponent.GuardPose=null;
        }
        opponent.Beat=0;
        StartLabPunch();
    }

    // Metres on the engagement line are spent as real footwork. The short
    // contact test is separate, so leaving the lane can still make a fist miss.
    private const double StepReach=220, HeavyStepReach=265, StrikeReach=170, ImpactGap=118;

    private bool CanStartLabStep(FVector offset)
    {
        bool longStep=AdaptiveGuard ? opponent.HammerPlanned : LabAttackDrill==HammerChain;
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
        opponent.StepDistance=opponent.Beat==0 && lane>ImpactGap && lane>delta.Length()*.96
            ? Math.Clamp(lane-ImpactGap,0,(CurrentBeat.Move==GuardMove.Hammer ? HeavyStepReach : StepReach)-ImpactGap)
            : 0;
        opponent.StepTaken=0;
    }

    private void AdvanceLabStep(double delta)
    {
        if (opponent.PunchSide==0 || delta<=0) return;
        if (!LabGuardAggressive) { opponent.StepDistance=0; return; }
        var guard=labSentry!;
        var start=guard.ActorLocation;
        var axis=MathLibrary.GetRightVector(guard.ActorRotation);
        var offset=player!.ActorLocation-start;
        offset.Z=0;
        double lane=FVector.Dot(offset,axis);
        // Room for the fists and the view near plane. Never move the player or
        // slide backwards in response to an in-progress dodge.
        if (WindingUp && (HammerAttack || CurrentBeat.Move is GuardMove.Jab or GuardMove.Cross)
            && !labDodgeMoving && slipAge>=SlipLength && lane>0 && offset.Length()<112)
        {
            var back=start-axis*Math.Min(112-offset.Length(),delta*145);
            if ((back-labSentryPost).Length()<=PostRadius && CanStepLabGuard(start,back))
            {
                RememberLabStep(start);
                guard.SetActorLocation(back,false,out _,false);
            }
            return;
        }
        if (opponent.StepTaken>=opponent.StepDistance) return;
        double phase=RampLab(opponent.PunchTime+delta,PunchContact*.14,PunchContact-.105);
        double travel=Math.Min(opponent.StepDistance*phase-opponent.StepTaken,lane-112);
        if (travel<=0) return;
        var next=start+axis*travel;
        if (!CanStepLabGuard(start,next) || AdaptiveGuard && (next-labSentryPost).Length()>PostRadius)
        {
            opponent.StepDistance=0;
            return;
        }
        RememberLabStep(start);
        guard.SetActorLocation(next,false,out _,false);
        opponent.StepTaken+=travel;
    }

    private void PoseLabBeat(double delta)
    {
        double t=opponent.PunchTime, hit=PunchContact, releaseAt=hit-DriveLead;
        if (HammerAttack) { PoseChargedStraight(t); return; }
        double sample;
        if (t<releaseAt)
        {
            double readyAt=releaseAt*.58;
            sample=t<readyAt ? 23*RampLab(t,0,readyAt)/60
                : (23+4*RampLab(t,readyAt,releaseAt))/60;
        }
        else if (t<hit) sample=.45+.15*RampLab(t,releaseAt,hit-Math.Min(delta,.03));
        else
        {
            double age=t-hit, join=CurrentBeat.Join;
            sample=age<=join ? .60+.10*RampLab(age,0,join) : .70+.30*RampLab(age,join,CurrentBeat.Recover);
        }
        labManny!.SetPosition((float)(opponent.Beat+Math.Min(.96,sample)),false);
    }
}
