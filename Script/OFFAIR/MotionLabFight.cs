using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private bool LabCounterJab => labCounterStrike && LabFistsEquipped && labStrikeSide<0;
    private bool LabUpper => labCounterStrike && labStrikeSide>0 && LabFistsEquipped;
    private const double JabContact = .115, JabLength = .285, UpperContact = .29, UpperLength = .78;
    private int labNextJab = 1;
    private double labJabFlow, labMissRecovery;
    private bool labCounterStrike, labRebounded, labLeftAlt, labRightAlt, labWaitForAimUp;
    private bool LabAltHeld => labLeftAlt || labRightAlt;
    private double LabStrikeContact => LabBladeEquipped ? CutContact : LabUpper ? UpperContact : JabContact;
    private double LabStrikeLength => LabBladeEquipped ? CutLength : LabUpper ? UpperLength : JabLength;


    // UE can report both mouse buttons up for a single sample as one is released.
    // Require two up samples before the other held button can produce another edge.
    private struct FightButton
    {
        private int remaining;
        private bool consumed;
        public bool Held => remaining>0 && !consumed;
        public void ConsumeHold() => consumed = remaining>0;

        public bool Sample(bool down,bool pressed)
        {
            bool fresh = remaining==0 && pressed;
            if (down || fresh) remaining = 2;
            else if (remaining>0 && --remaining==0) consumed = false;
            return fresh;
        }
    }
    private FightButton labBlockButton, labJabButton, labAimButton;
    private bool labGuardHeld;
    private double labGuard, labReadyTime;
    internal bool LabTargetLocked { get; private set; }
    internal FVector LabLockPoint => labManny!.GetSocketLocation("spine_04");
    private int labPunchSide, labStrikeSide;
    private double labStrikeAge, labUpperLane;
    private string? LabFightStance => LabDazed ? "STAGGER" : labHammerCombo ? "THROW"
        : LabClashActive ? ClashStance : labStrikeSide!=0
        ? labCounterStrike ? "COUNTER" : LabBladeEquipped ? labStrikeSide>0 ? "R CUT" : "L CUT"
            : labStrikeSide>0 ? "R JAB" : "L JAB"
        : slipAge<SlipLength ? "SLIP" : labGuard>.5 ? "READY" : null;

    public override void EndPlay(EEndPlayReason endPlayReason)
    {
        if (MotionLab)
        {
            ClearLabInjury();
            SetLabGuardStun(0);
            ClearLabCarry();
            ResetLabPuck();
            ReleaseLabWorldBody();
            CloseLabSettings(false);
            RestoreLabLook();
            if (labTakeTarget is not null) EndLabTakedown(resetting:true);
            ClearLabFight();
        }
        base.EndPlay(endPlayReason);
    }

    private void ClearLabFight(bool keepHurt = false)
    {
        EndHammerCounter(interrupted:true);
        CancelLabClash();
        ClearLabSlip();
        if (!keepHurt || labImpact is not (LabImpact.Hurt or LabImpact.Break)) ClearLabImpact();
        SetLabLock(false);
        labGuard=labReadyTime=labJabFlow=labStrikeAge=labMissRecovery=0;
        labStrikeSide=0;
        labCounterStrike=labRebounded=false;
    }

    // A stepping heavy can start outside the range of melee aim assist.
    private bool LookingAtLabAttack(FVector toBody) =>
        FVector.Dot(MathLibrary.GetForwardVector(controller!.ControlRotation),-toBody)>toBody.Length()*.78;

    // Unreal stacks IgnoreLookInput. Own exactly one layer, even when menus
    // or takedowns also suppress look input. Never suppress character movement.
    private void SetLabLock(bool locked)
    {
        if (locked==LabTargetLocked) return;
        if (Alive(controller)) controller!.IgnoreLookInput=locked;
        LabTargetLocked=locked;
    }

    private void TickLabLock(bool melee,bool present,double distance,FVector chest)
    {
        bool toggle=LabPress("MiddleMouseButton");
        if (LabTargetLocked && toggle) { SetLabLock(false); return; }
        if (!LabTargetLocked && !toggle) return;
        // Guard break temporarily blocks actions, but the target is still valid.
        bool stunnedInLock=LabTargetLocked && LabDazed && LabMeleeEquipped && !RemoteActive;
        if ((!melee && !stunnedInLock) || !present || labSentryDown ||
            (!LabTargetLocked && !LabGuardAggressive) || distance<1 ||
            distance>(LabTargetLocked ? DuelRange+65 : DuelRange))
        {
            SetLabLock(false);
            return;
        }
        var eye=bodyEye!.GetSocketLocation(default);
        if (!ClearLabSight(eye,chest)) { SetLabLock(false); return; }
        // Centre on a stable torso height. Only the marker follows individual
        // bone movement, keeping a winding punch from jerking the camera.
        var aim=MathLibrary.FindLookAtRotation(eye,chest);
        if (!LabTargetLocked)
        {
            var view=controller!.ControlRotation;
            if (Math.Abs(Math.IEEERemainder(aim.Yaw-view.Yaw,360))>60 ||
                Math.Abs(Math.IEEERemainder(aim.Pitch-view.Pitch,360))>52) return;
            SetLabLock(true);
        }
        controller!.ControlRotation=aim;
    }

    private void TickLabFight(double delta,bool slipPressed,bool usePressed,bool selecting)
    {
        usePressed=labJabButton.Sample(labUseHeld,usePressed);
        bool melee=!LabDazed && LabMeleeEquipped && !LabSwitching && !LabControls && !selecting
            && (labAction<=0 || labInspect>0) && !RemoteActive && !labClimbing
            && !LabSliding && labTakeTarget is null && bodyEye is not null;
        if (!melee && !LabDazed) ClearLabFight(keepHurt: !RemoteActive && !selecting && !LabSwitching
            && labTakeTarget is null && !labClimbing && !LabSliding);
        if (ExecutingSentry || LabSettingsOpen) return;
        TickLabSlip(delta);
        labMissRecovery=Math.Max(0,labMissRecovery-delta);
        if (labImpact!=LabImpact.None)
        {
            labImpactAge+=delta;
            if (labImpactAge>=labImpactLength) ClearLabImpact();
        }
        bool present=Alive(labSentry) && !labSentry!.ActorHiddenInGame && !labSentryDown;
        if (!present && (labHammerCombo || LabClashActive || counterLeft>0)) ClearLabFight();
        if (labHammerCombo) { AdvanceHammerCounter(delta); return; }
        bool reachable=false, front=false;
        FVector chest=default,toBody=default;
        double distance=0;
        if (present && !RemoteActive && labTakeTarget is null && !labClimbing && !LabSliding)
        {
            AdvanceLabStep(delta);
            var guard=labSentry!;
            chest=guard.ActorLocation+new FVector(0,0,146);
            toBody=player!.ActorLocation-guard.ActorLocation;
            double height=toBody.Z;
            toBody.Z=0;
            distance=toBody.Length();
            reachable=distance>1 && distance<145 && height>35 && height<145 && ClearLabSight(chest,player.ActorLocation);
            front=reachable && InGuardArc(toBody);
        }
        bool exposed=LabGuardAggressive && front && distance<StrikeReach;
        TickLabLock(melee,present,distance,chest);
        bool boxing=melee && present && LabGuardAggressive && distance>1 && distance<=235
            && LookingAtLabAttack(toBody) && !LabSprintHeld;
        bool facing=melee && front && LookingAtLabAttack(toBody);
        if (counterLeft>0 && !facing) ClearLabSlip();
        if (LabClashActive)
        {
            AdvanceLabClash(delta,facing);
            return;
        }
        if (melee && slipPressed && !labCounterStrike && slipAge>=SlipLength
            && !player!.CharacterMovement.IsFalling() && !labCasting)
            BeginLabSlip();
        else if (labStrikeSide!=0)
            AdvanceLabStrike(delta,reachable && (distance<125 || labCounterStrike),toBody);
        else if (melee && usePressed && (counterLeft>0 || slipAge>=.26 && labMissRecovery<=0))
            BeginLabStrike(facing);

        bool striking=labStrikeSide!=0;
        labReadyTime=!melee ? 0 : striking ? .22 : Math.Max(0,labReadyTime-delta);
        labGuard=Math.Clamp(labGuard+(boxing || striking || labReadyTime>0 || slipAge<SlipLength
            ? striking ? 19 : 11 : -8)*delta,0,1);
        if (LabDazed && LabMeleeEquipped) labGuard=Math.Max(labGuard,RampLab(labGuardStun,0,.21));
        if (striking && !LabScanning) PromptText="";
        if (!present || labSentryDown || labHammerCombo) return;
        int attempt=AttemptId;
        TickLabSentry(delta,exposed,facing && !striking,toBody);
        if (attempt!=AttemptId || LabScanning || LabDazed || labCasting || labHideAttackText) return;
        if (LabGuardFinishable && CanReachLabGuard()) PromptText="[E]  Finish";
        else if (facing && LabSentryGuarding && CanReachLabGuard()) PromptText="[E]  Break guard";
        else if (counterLeft>0) PromptText="[LMB]  Counter";
        else if (boxing && labMissRecovery>0) PromptText="[ALT]  Slip";
        else if (boxing && !striking && PromptText.Length==0) PromptText="[LMB]  Strike      [ALT]  Slip";
    }

    private void BeginLabStrike(bool facing)
    {
        labRebounded=false;
        labCounterStrike=counterLeft>0 && facing;
        if (!labCounterStrike) HearLabNoise(200);
        labJabFlow=labCounterStrike ? 0 : SmoothLab(Math.Clamp(labReadyTime/.22,0,1));
        labStrikeAge=0;
        if (labCounterStrike)
        {
            ClearLabSlip();
            labStrikeSide=1;
            if (slipMotion==SlipMotion.Pivot && HammerAttack && StartHammerCounter()) return;
            if (LabFistsEquipped && slipMotion==SlipMotion.Side && !LabLeftOccupied)
                labStrikeSide=-1;
            if (LabUpper)
            {
                var view=controller!.ControlRotation;
                var jaw=labManny!.GetSocketLocation("head")-bodyEye!.GetSocketLocation(default);
                double depth=Math.Max(28,FVector.Dot(jaw,MathLibrary.GetForwardVector(view)));
                labUpperLane=Math.Clamp(4+FVector.Dot(jaw,MathLibrary.GetRightVector(view))*22/depth,1.2,7);
            }
        }
        else if (LabBladeEquipped) { labStrikeSide=labNextCut; labNextCut=-labNextCut; }
        else { labStrikeSide=LabLeftOccupied ? 1 : labNextJab; labNextJab=-labNextJab; }
        if (labJabAir?.Value is { } air)
            UGameplayStatics.SpawnSound2D(air,labCounterStrike ? .67f : LabBladeEquipped ? .59f : .39f,
                labCounterStrike ? .79f : LabBladeEquipped ? 1.13f+.08f*labStrikeSide : 1f+labStrikeSide*.03f);
    }

    private void AdvanceLabStrike(double delta,bool reachable,FVector toBody)
    {
        double previous=labStrikeAge;
        labStrikeAge+=delta;
        if (previous<LabStrikeContact && labStrikeAge>=LabStrikeContact)
        {
            var view=controller!.ControlRotation;
            var forward=MathLibrary.GetForwardVector(view);
            var across=MathLibrary.GetRightVector(view)*-labStrikeSide;
            if (!reachable || !CanLandLabMelee(forward) || duel==Duel.Slip && InGuardArc(toBody))
                NoteMissedSwing();
            else if (!labCounterStrike && GuardCatches(forward,toBody))
            {
                labRebounded=true;
                if (LabBladeEquipped) labNextCut=labStrikeSide;
                StartLabImpact(LabImpact.Rebound,labStrikeSide);
            }
            else
            {
                HitLabSentry(forward,across,melee:true);
                if (LabBladeEquipped)
                {
                    StartLabSparks(labManny!.GetSocketLocation("spine_04")-forward*14,forward);
                    StartLabImpact(LabImpact.Cut,labStrikeSide);
                    if (GuardHitSound is not null) UGameplayStatics.PlaySound2D(GuardHitSound,.37f,1.47f);
                }
                else StartLabImpact(labCounterStrike ? LabImpact.Upper : LabImpact.Jab,labStrikeSide);
                bodyMotion?.Impulse(labCounterStrike ? 1.15 : .48);
                LabPulse=labCounterStrike ? .18f : .095f;
            }
        }
        if (labStrikeAge<LabStrikeLength) return;
        labStrikeSide=0;
        labCounterStrike=false;
    }

    private bool CanLandLabMelee(FVector forward)
    {
        var eye = bodyEye!.GetSocketLocation(default);
        var point = labSentry!.ActorLocation+new FVector(0,0,Math.Clamp(eye.Z+forward.Z*95,92,155));
        if (FVector.Dot(FVector.Normalize(point-eye),forward)<.88) return false;
        return !SystemLibrary.LineTraceByChannel(eye,point,ETraceTypeQuery.TraceTypeQuery1,false,
            labDiscIgnore,EDrawDebugTrace.None,out var hit,true) || hit.Actor==labSentry;
    }

    private void ApplyLabFightView(ref FVector offset)
    {
        var view = controller!.ControlRotation;
        var forward = MathLibrary.GetForwardVector(view);
        var right = MathLibrary.GetRightVector(view);
        bodyEye!.FieldOfView -= (float)(2*SmoothLab(labGuard));
        if (labHammerCombo) { HammerView(ref offset); return; }
        if (LabClashActive)
        {
            ApplyLabClashView(ref offset,forward,right);
            return;
        }
        if (labStrikeSide==0) return;
        double t = labStrikeAge;
        if (LabBladeEquipped && !LabCounterJab)
        {
            double load = RampLab(t,0,.08)-RampLab(t,.08,LabStrikeContact);
            double cutDrive = RampLab(t,.07,LabStrikeContact)-RampLab(t,LabStrikeContact+.05,LabStrikeLength);
            offset += forward*(cutDrive*3.6-load*1.4)+right*(labStrikeSide*(1.5*load-2.3*cutDrive));
            offset.Z += .7*load-1.2*cutDrive;
            if (labCounterStrike)
            {
                offset += forward*(4*cutDrive)-right*(2*cutDrive);
                bodyEye.FieldOfView -= (float)(6*(1-RampLab(t,0,LabStrikeContact)));
            }
            return;
        }
        if (!LabUpper)
        {
            double shoulder = JabReach(t);
            offset += (forward*(3.1+1.1*labJabFlow)-right*(labStrikeSide*(1.6+.5*labJabFlow)))*shoulder;
            return;
        }

        double dip = RampLab(t,0,.115)-RampLab(t,.135,UpperContact);
        double drive = RampLab(t,.135,UpperContact)-RampLab(t,.33,.58);
        double lift = RampLab(t,UpperContact,.42)-RampLab(t,.48,.64);
        offset += forward*(7*drive-2*dip)+right*(labStrikeSide*(2.5*dip-1.8*drive));
        offset.Z += -9*dip+2*drive+4*lift;
        bodyEye.FieldOfView += (float)(-12*(1-RampLab(t,.08,UpperContact))+3*lift);
    }

    private double JabReach(double t) => RampLab(t,.014,JabContact)
        -RampLab(t,labImpact==LabImpact.Jab ? .15 : JabContact,JabLength);
    private static double JabLine(double t) => RampLab(t,0,.066)-RampLab(t,.185,JabLength);

    // The view mesh is solved afresh each tick. Close the boxing grip in the plane of
    // the knuckles and keep the thumb against the outside of the curled fingers.
    private void FinishLabBoxingPose()
    {
        if (labGuard<=0 || !posingArms || movingArms is null) return;
        const EBoneSpaces space = EBoneSpaces.WorldSpace;
        var arms = movingArms;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        double close = SmoothLab(labGuard);
        void Turn(FName bone,FVector axis,double angle)
        {
            var q = new FQuat(arms.GetBoneRotationByName(bone,space));
            var turn = FQuat.CreateFromAxisAngle(axis,angle*close);
            arms.SetBoneRotationByName(bone,new FRotator(turn*q),space);
        }
        void Fist(int side,FName hand,FName thumb)
        {
            var digits = side<0 ? leftDigits : rightDigits;
            var palm = FVector.Normalize(Joint(digits[1].Base)-Joint(hand));
            var edge = Joint(digits[0].Base)-Joint(digits[3].Base);
            var hinge = FVector.Normalize(palm*FVector.Dot(palm,edge)-edge)*side;
            // Close the gaps between the curled fingers without pronating the wrist.
            double squeeze = HammerHands || LabClashActive ? 0
                : (!LabBladeEquipped || LabCounterJab) && labStrikeSide==side && !LabUpper ? JabLine(labStrikeAge) : 0;
            for (int i=0;i<digits.Count;i++)
            {
                Turn(digits[i].Base,hinge,.215+.07*squeeze);
                if (squeeze>0) Turn(digits[i].Base,palm,side*(1.5-i)*.085*squeeze);
            }
            Turn(thumb,hinge,-.145);
            if (squeeze>0) Turn(thumb,palm,side*.155*squeeze);
            // The owner-only mesh gets a fresh pose each frame. Preserve its wrist pivot.
            var scale = arms.GetBoneScaleByName(hand,space);
            arms.SetBoneScaleByName(hand,scale*(1-.10*close),space);
        }
        if (HammerHands)
        {
            if (HammerGrab(-1)<.05) Fist(-1,"hand_l","thumb_01_l");
            if (HammerGrab(1)<.05) Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (LabClashActive)
        {
            if (!LabClashCombo || labStrikeAge>.84) Fist(-1,"hand_l","thumb_01_l");
            Fist(1,"hand_r","thumb_01_r");
            return;
        }
        if (!LabLeftOccupied || LabNeedsBothHands) Fist(-1,"hand_l","thumb_01_l");
        if (LabBladeEquipped && !LabCounterJab) return;
        if (!LabBladeEquipped) Fist(1,"hand_r","thumb_01_r");
        if (labStrikeSide==0) return;

        // Translate the solved chain along the jab. The wrist stays neutral.
        var look = controller!.ControlRotation;
        double t = LabPunchPoseTime;
        var forward = MathLibrary.GetForwardVector(look);
        var right = MathLibrary.GetRightVector(look);
        var up = FVector.Cross(forward,right);
        bool left = labStrikeSide<0;
        FName hand = left ? "hand_l" : "hand_r";
        FVector shift;
        if (LabUpper)
        {
            double rise = RampLab(t,.145,.39)-RampLab(t,.49,UpperLength);
            shift = (forward*(8+4.6*RampLab(t,UpperContact,.43))+up)*rise;
            Turn(hand,right,-.14*rise);
            var axis = FVector.Normalize(Joint(left ? "middle_01_l" : "middle_01_r")-Joint(hand));
            double roll = RampLab(t,.03,.225)-RampLab(t,.49,.70);
            Turn(hand,axis,-labStrikeSide*.63*roll);
        }
        else
        {
            double reach = JabReach(t);
            double push = 19.5+(6.45+.65*labJabFlow)*reach;
            if (labRebounded)
                push -= 5.6*RampLab(t,JabContact,JabContact+.068);
            if (labImpact==LabImpact.Jab)
            {
                double hit = t-JabContact;
                push -= 2.65*(RampLab(hit,.019,.058)-RampLab(hit,.058,.15));
            }
            // Vary the return path and shoulder follow-through without moving the aim point.
            double pull = RampLab(t,.15,JabLength);
            double arc = 4*pull*(1-pull);
            double width = 13.5-7*reach+arc*(.8+.75*labJabFlow);
            double drop = 7.8-(5.65+.28*labStrikeSide)*reach+.45*arc;
            var wrist = bodyEye!.GetSocketLocation(default)+forward*push
                +right*(labStrikeSide*width)-up*drop;
            shift = (wrist-Joint(hand))*JabLine(t);
        }
        FName shoulder = labStrikeSide>0 ? "upperarm_r" : "upperarm_l";
        arms.SetBoneLocationByName(shoulder,Joint(shoulder)+shift,space);
    }

    private LabHand PoseLabFight(LabHand pose,int side)
    {
        if (LabBladeEquipped && side>0) return PoseLabCut(pose);
        double amount = SmoothLab(labGuard);
        double high = SlipWeight*.52;
        double breath = .22*Math.Sin(labTime*3+side*.35);
        var chin = new FVector(20+(side<0 ? 1.5 : 0),14.2,-11.8+breath);
        var temple = new FVector(18,10.6,-4.08+breath);
        var wrist = chin+(temple-chin)*high;
        double brace = -1.38-.30*high;
        wrist+=new FVector(-1.8,2.3*side*slipSide,1.8)*SlipWeight;
        if (LabBladeEquipped && !LabCounterJab)
        {
            // Keep the free fist up between cuts, clear the blade during either diagonal.
            double clear=labStrikeSide==0 ? 0 : RampLab(labStrikeAge,0,.09)*(1-RampLab(labStrikeAge,CutLength-.14,CutLength));
            wrist += (new FVector(18,22,-23)-wrist)*clear*(1-high);
        }
        else if (labStrikeSide==side)
        {
            double t = LabPunchPoseTime;
            if (LabUpper)
            {
                // Drop below the frame. The palm faces the player as the elbow follows the fist.
                double load = RampLab(t,0,.11);
                double lift = RampLab(t,.115,.454);
                double recover = RampLab(t,.49,UpperLength);
                var low = new FVector(23,11,-26);
                var highPoint = new FVector(14,labUpperLane+1,10.3);
                var path = low+(highPoint-low)*lift;
                path.Y = labUpperLane+(11-labUpperLane)*(1-RampLab(t,.108,UpperContact)) + lift;
                wrist += (path-wrist)*(load-recover);
                brace += (.18-.72*lift)*(load-recover);
            }
            else
            {
                // Set the palm down as the arm leaves guard. Hold that angle through the strike.
                double ready = RampLab(t,0,.044)-RampLab(t,.205,JabLength);
                brace += (1.02-brace)*ready;
                var reach=new FVector(33,-.5,-8.7);
                wrist += (reach-wrist)*JabLine(t);
            }
        }
        else if (labStrikeSide!=0)
        {
            // The non-striking hand stays beside the chin, with just enough room for the shoulder.
            double tuck = LabUpper ? RampLab(labStrikeAge,.018,.15)-RampLab(labStrikeAge,.46,UpperLength)
                : JabReach(labStrikeAge);
            wrist += (chin+new FVector(0,.85-.75*labJabFlow,.6+.55*labJabFlow)-wrist)*tuck;
            brace += (-1.38-brace)*tuck;
        }
        wrist+=LabBrokenWrist(side);
        return pose with {
            Wrist=pose.Wrist+(wrist-pose.Wrist)*amount, Open=pose.Open*(1-amount),
            Brace=pose.Brace+(brace-pose.Brace)*amount, Fist=pose.Fist+(1-pose.Fist)*amount
        };
    }
}
