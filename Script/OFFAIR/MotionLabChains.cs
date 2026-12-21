using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Side belongs to the sentry. Contact timing drives animation and sound.
    // LabGuardWindow controls how late a fresh guard must be.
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

    private enum GuardContact { Miss, Hit, Block, Broken, Deflected, Parried }
    private GuardContact labContact;
    private int labChain, labBeat, labLastChain;
    private GuardBeat CurrentBeat => GuardChains[labChain][labBeat];
    // The adaptive clip reuses drill 3's hand order, sockets and recovery.
    // The original training strings and coloured wind-up bank stay unchanged.
    private bool LabPlainAttack => AdaptiveGuard && labPunch==LabPunch.Plain;
    private bool LabPlainString => LabPlainAttack && labChain==PlainCombination;
    private bool LabCanDeflect => LabPlainString && labBeat<2;
    private const double DeflectHold=.042;
    private double PunchContact => labPunch switch
    {
        LabPunch.Blue => LabClashAttack ? .80 : .75,
        LabPunch.Red => .90,
        LabPunch.Plain when AdaptiveGuard => labBeat switch { 0 => .60, 1 => .50, _ => .66 },
        _ => CurrentBeat.Contact
    };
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
            if (chain!=PlainCombination) chainLimit=1;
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
        bool longStep=AdaptiveGuard ? pressureFinish : LabAttackDrill==RedHammer;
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
        // Meet the incoming left fist on the step the guard already committed to.
        if (LabClashLead) phase=Math.Max(phase,RampLab(labStrikeAge,0,ClashContact));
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

    // The wind-up bank contains two 24-frame slots per move, in enum order.
    // They connect to the flow on frame 28 and rejoin it on frame 36.
    private bool labOnWindup;
    private void PoseLabBeat(double delta)
    {
        double t=labPunchTime, hit=PunchContact, releaseAt=hit-ParryLead;
        if (HammerAttack) { PoseHammer(t); return; }
        if (LabClashAttack)
        {
            // The straight has its own chamber and exit. On interception close
            // the remaining gap with the fist, even if the player read it early.
            double frame=t<releaseAt ? 27*RampLab(t,0,releaseAt)
                : t<hit ? 27+9*RampLab(t,releaseAt,hit-Math.Min(.03,delta))
                : 36+23*RampLab(t-hit,.055,CurrentBeat.Recover);
            if (LabClashLead)
                frame+=(36-frame)*RampLab(labStrikeAge,0,ClashContact-Math.Min(.03,delta));
            labManny!.SetPosition((float)(frame/60),false);
            return;
        }
        bool coloured=labPunch!=LabPunch.Plain;
        double loadAt=releaseAt*.55;
        bool load=coloured && t>=loadAt && t<hit && labWindups?.Value!=null;
        if (load!=labOnWindup)
        {
            labManny!.PlayAnimation(load ? labWindups!.Value! : labGuardClips[labChain].Value!,false);
            labManny.Stop();
            labOnWindup=load;
        }
        double sample;
        if (t<releaseAt)
        {
            if (load)
                sample=.2*(t-loadAt)/(releaseAt-loadAt);
            else if (coloured)
                sample=(28.0/60)*RampLab(t,0,loadAt);
            else if (LabPlainAttack)
            {
                // Clear the previous strike early, then show the loaded shoulder
                // through frames 23–27. The final 160 ms still drive the fist.
                double readyAt=releaseAt*.58;
                sample=t<readyAt ? 23*RampLab(t,0,readyAt)/60
                    : (23+4*RampLab(t,readyAt,releaseAt))/60;
            }
            else
                sample=.45*RampLab(t,0,releaseAt);
        }
        else if (t<hit)
        {
            // The mesh evaluates after this tick. Anticipate contact by one frame.
            double drive=RampLab(t,releaseAt,hit-Math.Min(delta,.03));
            if (labPunch==LabPunch.Red) drive*=drive;
            sample=load ? (12+8*drive)/60 : .45+.15*drive;
        }
        else
        {
            double age=t-hit;
            if (LabPlainString && labContact is GuardContact.Deflected or GuardContact.Parried)
            {
                // Fourth second of AS_LabFlowProbe_Straight_LeftHook. Hold the
                // contact pose locally, then sweep to the next join or recoil.
                double slotFrame=180+20*labBeat;
                double phase=labContact==GuardContact.Deflected
                    ? RampLab(age,DeflectHold,CurrentBeat.Join) : RampLab(age,.018,.12);
                labManny!.SetPosition((float)((slotFrame+16*phase)/60),false);
                return;
            }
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
        double slot=load ? ((int)CurrentBeat.Move*2+(labPunch==LabPunch.Red ? 1 : 0))*.4 : labBeat;
        labManny!.SetPosition((float)(slot+Math.Min(.96,sample)),false);
    }
}
