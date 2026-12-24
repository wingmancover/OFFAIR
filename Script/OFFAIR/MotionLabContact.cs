using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum LabReaction { Left, Right, Body, Lift, Stumble, Heavy, Slam, Open, Fault,
        SnapJab, SnapCross, SnapHookL, SnapHookR, SnapSwingL, SnapSwingR, SnapDrive }
    private enum LabShell { Head, Body, Lift, Palm, Heavy, Block, Fault }
    private readonly Dictionary<LabReaction,TStrongObjectPtr<UAnimSequence>> labReactions=new();
    private readonly Dictionary<LabShell,TStrongObjectPtr<USoundBase>> labShellSounds=new();

    private void LoadLabReactions()
    {
        foreach (var kind in Enum.GetValues<LabReaction>())
        {
            string name="AS_LabReact"+kind;
            labReactions[kind]=new(StaticLoadObject<UAnimSequence>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        }
        foreach (var kind in Enum.GetValues<LabShell>())
        {
            string name="S_LabReact"+kind;
            labShellSounds[kind]=new(StaticLoadObject<USoundBase>($"/Game/OFFAIR/MotionLab/{name}.{name}"));
        }
    }

    // Separate the local pose clock from movement, input, camera and perfect-dodge dilation.
    private double contactStop, strikeDelta;
    private FVector? pendingFall;
    private int nextBeat, fistBeat, nextHitBeat, hitBeat;
    private double stringLeft;
    private bool followUp, connected;
    private FVector labTouch; // Hand target in view space, latched at first contact.

    private void TickContactClock(double delta)
    {
        double spent=Math.Min(contactStop,delta);
        contactStop-=spent;
        strikeDelta=delta-spent;
        stringLeft=Math.Max(0,stringLeft-delta);
        if (contactStop<=0 && pendingFall is { } impulse && !PlayingFinishRecoil)
        {
            pendingFall=null;
            if (labSentryDown && Alive(labSentry)) ReleaseLabBody(impulse);
        }
    }

    private void ResetFistString()
    {
        ClearFistWind();
        punchWind=default;
        nextBeat=fistBeat=nextHitBeat=hitBeat=0;
        stringLeft=0;
        connected=followUp=false;
        if (pendingFall is null) contactStop=0;
    }

    private void PlayShell(LabShell shell,float volume,float pitch=1)
    {
        if (labShellSounds[shell].Value is { } cue)
            UGameplayStatics.SpawnSound2D(cue,volume,pitch);
    }

    private void ReactLab(LabReaction reaction,double seconds)
    {
        opponent.PalmTravel=default;
        opponent.FaultAge=0;
        opponent.Flinch=opponent.FlinchDuration=seconds;
        labManny!.PlayAnimation(labReactions[reaction].Value!,false);
        labManny.Stop();
        // Show the first displaced pose during hit stop. Don't freeze the neutral stance.
        labManny.SetPosition(.11f,false);
    }

    private void TickLabFault(double dt)
    {
        if (dt<=0) return;
        if (opponent.FaultAge==0)
        {
            ClearDuel();
            opponent.Closing=false;
            labManny!.PlayAnimation(labReactions[LabReaction.Fault].Value!,false);
            labManny.Stop();
        }
        if (opponent.FaultAge==0 || (int)(opponent.FaultAge/1.7)!=(int)((opponent.FaultAge+dt)/1.7))
        {
            PlayShell(LabShell.Fault,opponent.FaultAge==0 ? .6f : .23f);
            StartLabSparks(labManny!.GetSocketLocation("upperarm_l"),
                MathLibrary.GetRightVector(labSentry!.ActorRotation));
        }
        opponent.FaultAge+=dt;
        if (opponent.FaultAge>=FaultEnd)
        {
            // Low HP remains real. Only respawn or restart arms another kneel.
            opponent.RecoveredFromFault=true;
            opponent.FaultAge=0;
            opponent.PunchTime=0;
            // Frame zero is the shared combat-ready pose. Going through the
            // taller patrol idle here creates a one-frame pop before a jab.
            if (LabGuardAggressive) labManny!.SetPosition(0,false);
            else IdleLabSentry();
            return;
        }
        double cursor=opponent.FaultAge>=FaultDrop && opponent.FaultAge<FaultRise
            ? FaultDrop+(opponent.FaultAge-FaultDrop)%1 : opponent.FaultPose;
        labManny!.SetPosition((float)cursor,false);
    }

    private int StrikePower => labCounterStrike ? LabCounterDamage : LabAirStrike ? AirDamage
        : powerFist ? PowerDamage : !FormStrike ? 18 : hitBeat switch { 1=>18, 2=>20, 3=>28, _=>14 };

    private void FistContact(FVector forward,bool blocked)
    {
        connected=!blocked;
        var spot=ContactPoint();
        if (blocked) spot=labManny!.GetSocketLocation(labStrikeSide>0 ? "lowerarm_l" : "lowerarm_r");
        labTouch=ProjectFist(spot,blocked);
        double stop=blocked ? .025 : LabAirStrike ? .083 : labCounterStrike ? .10 : powerFist ? .09 :
            !FormStrike ? .055 : PowerCross ? .100 : fistBeat==2 ? .072 : fistBeat==1 ? .058 : .038;
        // A red attack never borrows a pause from the player's punch.
        bool armour=HammerWinding;
        contactStop=Math.Max(0,stop-(labStrikeAge-LabStrikeContact));
        labStrikeAge=LabStrikeContact;
        if (!blocked && !armour && stringLeft>0) nextHitBeat=(hitBeat+1)%4;
        bool hard=LabAirStrike || labCounterStrike || powerFist || PowerCross;
        // Palm is the existing chest-plate layer, independent of striking hand.
        var shell=blocked || armour ? LabShell.Block : PowerCross ? LabShell.Palm :
            hard ? LabShell.Heavy : LabShell.Head;
        PlayShell(shell,blocked ? .48f : hard ? .94f : .77f,powerFist ? .83f : .98f-.034f*fistBeat);
        if (!blocked && !armour) StartLabSparks(PunchTarget,spot-forward*8,forward);
    }

    private FVector ContactPoint()
    {
        var mesh=PunchTarget.Mesh!;
        if (PowerCross) return mesh.GetSocketLocation("spine_05");
        var head=mesh.GetSocketLocation("head");
        if (CurvedPunch)
            return head+MathLibrary.GetRightVector(controller!.ControlRotation)*(labStrikeSide*(WideSwing ? 8 : 4))
                -new FVector(0,0,WideSwing ? 2 : 6);
        return FormStrike ? head-new FVector(0,0,2) : head;
    }

    // Use the target's projected location, not its full world depth on the owner-only mesh.
    private FVector ProjectFist(FVector target,bool blocked)
    {
        var view=controller!.ControlRotation;
        var ray=target-bodyEye!.GetSocketLocation(default);
        var ahead=MathLibrary.GetForwardVector(view);
        var right=MathLibrary.GetRightVector(view);
        double distance=Math.Max(36,FVector.Dot(ray,ahead));
        // Depth changes the foreshortening. Preserve the knuckle's projected
        // contact while the shoulder reaches further on a distant straight.
        double x=LabAirStrike ? Math.Clamp(20+distance*.065,23,31) :
            Math.Clamp(26+distance*.10,32,43);
        if (blocked) x-=4;
        if (FormStrike)
        {
            // Aim past the near cheek so the knuckles stay on the moving head
            // through the first displaced frame of the reaction.
            var local=LabRipostePoint(target,x+(RisingHook ? 0 : WideSwing ? 3 : PowerCross ? 8 : RearCross ? 6 : 4));
            local.Y=Math.Clamp(local.Y*labStrikeSide+(WideSwing ? 2.6 : RisingHook ? 3.0 : 2.2),-7,17);
            local.Z=Math.Clamp(local.Z+(PowerCross ? -.45 : WideSwing ? 3.0 : RisingHook ? -2.0 : 1.15),-13,3);
            return local;
        }
        double edge=LabAirStrike ? 5 : 5.8;
        double y=Math.Clamp(FVector.Dot(ray,right)*labStrikeSide*x/distance+edge,2,10);
        double z=Math.Clamp(FVector.Dot(ray,FVector.Cross(ahead,right))*x/distance-3.5,-10,1.2);
        return new FVector(x,y,z);
    }

    private FVector PredictedTouch(FVector fallback)
    {
        if (connected || labRebounded) return labTouch;
        if (!Alive(PunchTarget.Actor) || PunchTarget.Down || PunchTarget.Mesh is null) return fallback;
        var spot=ContactPoint();
        var ray=spot-bodyEye!.GetSocketLocation(default);
        double distance=ray.Length();
        if (distance<1 || distance>InterceptReach+30) return fallback;
        double align=FVector.Dot(ray,MathLibrary.GetForwardVector(controller!.ControlRotation))/distance;
        double blend=RampLab(align,.66,.85)*(1-RampLab(distance,InterceptReach+8,InterceptReach+30));
        return fallback+(ProjectFist(spot,false)-fallback)*blend;
    }

    // Orthodox guard. Air attacks, counters and the occupied left hand
    // keep their independent poses. The hands share a guard at every link.
    private bool FormStrike => labStrikeSide!=0 && !labCounterStrike && !LabAirStrike
        && !powerFist && !LabLeftOccupied && !labHammerCombo;
    // Draw once per combination. A group of three covers every middle punch
    // on both sides, without two rising hooks or two swings back to back.
    private enum BoxPunch { Jab, Cross, Hook, Swing, Drive }
    private int comboRow, rowsLeft, rowStep;
    private bool swapLead;
    private void DrawBoxingString()
    {
        if (rowsLeft==0)
        {
            comboRow=rowStep==0 ? Random.Shared.Next(3) : (comboRow+Random.Shared.Next(1,3))%3;
            rowStep=Random.Shared.Next(1,3);
            swapLead=Random.Shared.Next(2)==0;
            rowsLeft=3;
        }
        else comboRow=(comboRow+rowStep)%3;
        --rowsLeft;
    }

    private BoxPunch BoxingPunch => fistBeat switch
    {
        1=>comboRow switch { 0=>BoxPunch.Cross, 1=>BoxPunch.Hook, _=>BoxPunch.Swing },
        2=>(comboRow,swapLead) switch
        {
            (0,false) or (2,true)=>BoxPunch.Hook,
            (1,false) or (0,true)=>BoxPunch.Swing,
            _=>BoxPunch.Jab
        },
        3=>BoxPunch.Drive,
        _=>BoxPunch.Jab
    };
    private bool RearCross => FormStrike && BoxingPunch==BoxPunch.Cross;
    private bool RisingHook => FormStrike && BoxingPunch==BoxPunch.Hook;
    private bool WideSwing => FormStrike && BoxingPunch==BoxPunch.Swing;
    private bool CurvedPunch => RisingHook || WideSwing;
    private bool PowerCross => FormStrike && fistBeat==3;
    private LabReaction BoxingReaction => BoxingPunch switch
    {
        BoxPunch.Hook=>labStrikeSide<0 ? LabReaction.SnapHookL : LabReaction.SnapHookR,
        BoxPunch.Swing=>labStrikeSide<0 ? LabReaction.SnapSwingL : LabReaction.SnapSwingR,
        BoxPunch.Drive=>LabReaction.SnapDrive,
        BoxPunch.Cross=>LabReaction.SnapCross,
        _=>LabReaction.SnapJab
    };
    private double LinkedGuard => nextBeat>0 && !LabLeftOccupied && !labDodgeReturning
        ? RampLab(stringLeft,0,.14) : 0;
    private bool BoxingPose => LabMeleeEquipped && !LabLeftOccupied && !LabDazed && !LabFinishing
        && !LabCarryBusy && !labClimbing && !labDodgeReturning && !RemoteActive && !LabSliding
        && !LabAirStrike && !labCounterStrike && !LabSwitching && !LabClashActive && !labHammerCombo;

    // Camera space in cm, Y points outwards on each side. Keep the rear
    // knuckles close to the cheek and the lead a little further forward.
    private static FVector BoxGuard(int side) => side<0 ? new(29,15.7,-10.8) : new(21,14.2,-11.4);
    private static FVector LinkWrist(int next,int side) => (next,side) switch
    {
        (1,-1)=>new(23,14,-10), (1,1)=>new(20,13,-11),
        (2,-1)=>new(24,15,-10.3), (2,1)=>new(22,13,-9.8),
        (3,-1)=>new(23,14,-9.7), (3,1)=>new(20,14,-11.4),
        _=>BoxGuard(side)
    };
    private static FVector LoadedWrist(int side) => side>0 ? new(17,15,-12) : new(23,14,-9.2);

    private FVector CoverWrist(int side,double t)
    {
        var start=LinkWrist(fistBeat,side);
        var cheek=side<0 ? new FVector(23,15.6,-10.4) : new FVector(21,14.7,-10.1);
        var hand=start+(cheek-start)*RampLab(t,0,.085);
        return hand+(LinkWrist((fistBeat+1)%4,side)-hand)*RampLab(t,.16,JabLength);
    }

    // Local forward is the metacarpal, local up runs from little finger to index.
    private void AlignKnuckles(UPoseableMeshComponent arms,int side,FName wrist,FVector palm,FVector edge,double weight)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        var fingers=side<0 ? leftDigits : rightDigits;
        var from=MathLibrary.MakeRotFromXZ(Joint(fingers[1].Base)-Joint(wrist),
            Joint(fingers[0].Base)-Joint(fingers[3].Base)).ToQuaternion;
        var to=controller!.ControlRotation.ToQuaternion*MathLibrary.MakeRotFromXZ(palm,edge).ToQuaternion;
        var old=new FQuat(arms.GetBoneRotationByName(wrist,space));
        var q=FQuat.Slerp(FQuat.Identity,to*FQuat.Inverse(from),weight);
        arms.SetBoneRotationByName(wrist,new FRotator(q*old),space);
    }

    private void AlignFormHands(UPoseableMeshComponent arms,double close)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        var view=controller!.ControlRotation.ToQuaternion;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        void Align(int side,FName elbow,FName wrist)
        {
            bool strike=side==labStrikeSide;
            double t=FistPoseTime;
            double weight=close;
            var original=Joint(wrist);
            var axis=FVector.Normalize(original-Joint(elbow));
            // Raise the forearm from a tucked elbow. Rotate the arm into the
            // punch as a unit. Keep knuckles, wrist and forearm on one axis.
            double reach=strike ? (RampLab(t,PowerCross ? .076 : .022,.113)
                -RampLab(t,.157,.272))*(1-FistCoil) : 0;
            var guard=new FVector(side<0 ? .69 : .43,-side*.38,1);
            var delivery=WideSwing ? new FVector(.38,-side,-.09) :
                RisingHook ? new FVector(.62,-side*.57,.72) :
                new FVector(1,-side*(PowerCross ? .32 : .26),PowerCross ? .15 : .26);
            var goal=FVector.Normalize(view.RotateVector(guard+(delivery-guard)*reach));
            var turn=new FQuat(FVector.Cross(axis,goal),1+FVector.Dot(axis,goal));
            if (turn.Length()>.0001)
            {
                var basis=new FQuat(arms.GetBoneRotationByName(elbow,space));
                var bend=FQuat.Slerp(FQuat.Identity,FQuat.Normalize(turn),weight);
                arms.SetBoneRotationByName(elbow,new FRotator(bend*basis),space);
                FName top=side<0 ? "upperarm_l" : "upperarm_r";
                arms.SetBoneLocationByName(top,Joint(top)+(original-Joint(wrist)),space);
                axis=bend.RotateVector(axis);
            }
            var fist=FQuat.Inverse(view).RotateVector(axis);
            // Turn over late. Use lateral (thumb side) of the fist as the
            // reference, so a hook can turn across the view without wrist roll.
            double turnOver=strike ? (RampLab(t,PowerCross ? .086 : .055,.112)
                -RampLab(t,.15,.244))*(1-FistCoil) : 0;
            var edge=new FVector(.32,-side,-.06);
            var flat=WideSwing ? new FVector(-1,-side*.38,.14) :
                RisingHook ? new FVector(-.64,-side*.62,.06) : new FVector(-.3,-side,.08);
            AlignKnuckles(arms,side,wrist,fist,edge+(flat-edge)*turnOver,weight);
        }
        Align(-1,"lowerarm_l","hand_l");
        Align(1,"lowerarm_r","hand_r");
    }

    private double FormTwist => !FormStrike ? .30 : PowerCross ? .59 : WideSwing ? .82 :
        RisingHook ? .54 : RearCross ? .45 : .20;
    private double FormGather => !FormStrike ? 0 :
        (PowerCross ? 1 : RisingHook ? .86 : WideSwing ? .55 : RearCross ? .43 : .17)*
        (RampLab(FistPoseTime,0,.056)-RampLab(FistPoseTime,.073,.110))*(1-FistCoil);
    // Start with the legs, then whip the torso through the last part of the
    // extension. Keep that commitment through the local pause at contact.
    private double FormDrive => RampLab(FistPoseTime,PowerCross ? .084 : .054,JabContact)
        -RampLab(FistPoseTime,labRebounded ? JabContact : .145,.274);
    private double FormWeight => !FormStrike ? 0 :
        (RampLab(FistPoseTime,PowerCross ? .065 : .034,.107)
        -RampLab(FistPoseTime,labRebounded ? .115 : .164,.281))*(1-FistCoil);
    private double BoxTravel => PowerCross ? 19 : RearCross ? 14.5 : WideSwing ? 12 :
        RisingHook ? 13.5 : fistBeat==2 ? 11 : 8.5;

    private FVector FormPath(double t,FVector target)
    {
        var start=LinkWrist(fistBeat,labStrikeSide);
        double release=PowerCross ? .080 : CurvedPunch ? .022 : RearCross ? .032 : .016;
        double phase=Math.Clamp((t-release)/(JabContact-release),0,1);
        double drive=PowerCross ? phase*phase*(1.75-.75*phase) : phase*(.44+.56*phase);
        var path=start+(target-start)*drive;
        double arc=4*drive*(1-drive);
        if (WideSwing)
        {
            // The long arc starts outside the shoulder and sweeps back over the cheek.
            path+=new FVector(7.5,13.8,6.3)*arc;
        }
        else if (RisingHook)
        {
            // Drop inside the guard, then rotate up into the jaw.
            path+=new FVector(-1,5.8,-8.7)*arc;
        }
        else path+=new FVector(-2.7,1.1,PowerCross ? -1.5 : -.4)*FormGather;
        double hit=t-JabContact;
        if (labRebounded) path+=new FVector(-7,4,1)*RampLab(hit,0,.05);
        else
        {
            double carry=RampLab(hit,0,connected ? .026 : .050);
            if (WideSwing) path.Y-=carry*(connected ? 7.6 : 13);
            else if (RisingHook) path+=new FVector(1.8,-3.8,connected ? 4.8 : 8)*carry;
            else path.X+=carry*(connected ? PowerCross ? 3.6 : RearCross ? 2.4 : 1.4 : 5);
        }
        double reset=RampLab(hit,labRebounded ? .005 : PowerCross ? .045 : .023,JabLength-JabContact);
        path+=(LinkWrist(nextBeat,labStrikeSide)-path)*reset;
        path+=new FVector(0,WideSwing ? 5 : RisingHook ? 2.8 : 1,PowerCross ? -2.3 : -.8)*(4*reset*(1-reset));
        return path;
    }

    private FVector FistPath(double t)
    {
        var rest=BoxingPose ? BoxGuard(labStrikeSide) : new FVector(20,14,-10);
        var chamber=BoxingPose ? LoadedWrist(labStrikeSide) : new FVector(15.5,18,-11.7);
        var target=PredictedTouch(WideSwing ? new FVector(39,8,-3) : RisingHook ? new FVector(35,6,-5) :
            new FVector(PowerCross ? 44 : 39,FormStrike ? 2.8 : 5,PowerCross ? -8 : -3));
        if (FormStrike)
        {
            var form=FormPath(t,target);
            return form+(chamber-form)*FistCoil;
        }
        var load=powerFist ? chamber : new FVector(16.5,16.5,-9.5);
        double phase=Math.Clamp((t-.05)/(JabContact-.05),0,1);
        double drive=phase*phase*(1.65-.65*phase);
        double arc=4*drive*(1-drive);
        var wrist=load+(target-load)*drive;
        wrist.Y+=arc*(powerFist ? 2 : .45);
        if (powerFist) wrist.Z-=arc;
        // All four combo entries settle at the same wrist position before release.
        if (!powerFist) wrist+=(chamber-wrist)*FistCoil;
        double hit=t-JabContact;
        if (labRebounded) wrist+=new FVector(-6,5,1)*RampLab(hit,0,.06);
        else if (connected)
        {
            wrist.X+=(powerFist ? 3.2 : 1.8)*RampLab(hit,0,.019)-6.1*RampLab(hit,.019,.065);
            wrist.Y-=RampLab(hit,0,.073);
        }
        else wrist.X+=4*RampLab(hit,0,.055);
        var reset=RampLab(hit,.030,.148);
        wrist+=(rest-wrist)*reset;
        wrist.Y+=1.5*4*reset*(1-reset);
        return wrist;
    }
}
