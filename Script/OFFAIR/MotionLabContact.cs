using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum LabReaction { Left, Right, Body, Lift, Stumble, Heavy, Slam, Open, Fault }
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
        leadCheck=null;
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
            !FormStrike ? .055 : ShortDrive ? .100 : PalmLift ? .067 : HandCut ? .055 : .040;
        // A red attack never borrows a pause from the player's punch.
        bool armour=HammerWinding;
        contactStop=Math.Max(0,stop-(labStrikeAge-LabStrikeContact));
        labStrikeAge=LabStrikeContact;
        if (!blocked && !armour && stringLeft>0) nextHitBeat=(hitBeat+1)%4;
        bool hard=LabAirStrike || labCounterStrike || powerFist || ShortDrive;
        // Palm is the existing heavy chest-plate sound. Use it on the same
        // armour surface regardless of which part of the hand hits it.
        var shell=blocked || armour ? LabShell.Block : ShortDrive ? LabShell.Palm :
            hard ? LabShell.Heavy : HandCut ? LabShell.Body : PalmLift ? LabShell.Lift : LabShell.Head;
        PlayShell(shell,blocked ? .48f : hard ? .94f : .77f,powerFist ? .83f : .98f-.034f*fistBeat);
        if (!blocked && !armour)
        {
            if (leadCheck.HasValue && FormStrike && UnlitWindup) PlayShell(LabShell.Block,.28f,1.18f);
            StartLabSparks(PunchTarget,spot-forward*8,forward);
        }
    }

    private FVector ContactPoint()
    {
        var mesh=PunchTarget.Mesh!;
        var head=mesh.GetSocketLocation("head");
        if (HandCut) return mesh.GetSocketLocation("spine_04");
        if (PalmLift) return head-new FVector(0,0,8);
        if (FormStrike && !ShortDrive) return head-new FVector(0,0,2);
        if (ShortDrive) return mesh.GetSocketLocation("spine_05");
        return head;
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
            // Put the outside of the hand across the ribs, then the heel of
            // the other palm below the chin. The contact isn't the wrist pivot.
            var local=LabRipostePoint(target,x+(HandCut ? 2 : 5));
            local.Y=Math.Clamp(local.Y*labStrikeSide+(HandCut ? 6 : PalmLift ? 1.65 : 2),-8,16);
            local.Z=Math.Clamp(local.Z-(HandCut ? 0 : PalmLift ? 2.65 : ShortDrive ? 2 : .8),-13,2);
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

    // Only the two-handed ground string uses the coordinated palm poses.
    private bool FormStrike => labStrikeSide!=0 && !labCounterStrike && !LabAirStrike
        && !powerFist && !LabLeftOccupied && !labHammerCombo;
    private bool HandCut => FormStrike && fistBeat==1;
    private bool PalmLift => FormStrike && fistBeat==2;
    private bool ShortDrive => FormStrike && fistBeat==3;
    private double LinkedGuard => nextBeat>0 && !LabLeftOccupied && !labDodgeReturning
        ? RampLab(stringLeft,0,.14) : 0;

    // Sample the defending wrist too, so the paired opening reads against a
    // stationary target. This only poses the hand. There is no second hit.
    private FVector? leadCheck;
    private void SampleLeadCheck()
    {
        leadCheck=null;
        var target=PunchTarget;
        if (!FormStrike || fistBeat!=0 || !Alive(target.Actor) || target.Down ||
            target.Mesh is null || HammerWinding) return;
        if (arenaBag is null && (!opponent.HasSight || (UnlitWindup &&
            CurrentBeat.Move is GuardMove.FrontKick or GuardMove.Knee or GuardMove.Wheel or GuardMove.PlantedHeel))) return;
        var gap=player!.ActorLocation-target.Actor!.ActorLocation;
        gap.Z=0;
        if (gap.Length()>=(UnlitWindup ? InterceptReach : FistReach) ||
            FVector.Dot(gap,MathLibrary.GetRightVector(target.Actor.ActorRotation))<.7*gap.Length() ||
            !CanLandLabMelee(MathLibrary.GetForwardVector(controller!.ControlRotation))) return;
        var wrist=UnlitWindup ? target.Mesh.GetSocketLocation(CurrentBeat.Socket) : target.Mesh.GetSocketLocation("hand_r");
        var point=LabRipostePoint(wrist,37);
        leadCheck=new FVector(37,Math.Clamp(-point.Y+2,7,13),Math.Clamp(point.Z-3,-10,-3));
    }

    // These are shared exit and entry poses, also used while waiting for a click.
    // Y is measured outward on either side, in centimetres.
    private static FVector LinkWrist(int next,int side) => next switch
    {
        1=>side<0 ? new(29,16,-10) : new(26,9,-10),
        2=>side<0 ? new(32,11,-6.5) : new(26,10.5,-14),
        3=>side<0 ? new(25,8,-10.5) : new(32,13,-7),
        _=>side<0 ? new(34,16,-12) : new(27,7,-10)
    };

    private double FormOpen(int side)
    {
        if (!FormStrike)
            return labStrikeSide==0 && (nextBeat!=3 || side>0) ? LinkedGuard : 0;
        double t=FistPoseTime;
        double open=fistBeat switch
        {
            0 when side>0 => RampLab(t,.154,.25),
            0 => leadCheck.HasValue ? 1 : RampLab(t,.154,.25),
            2 when side<0 => 1-RampLab(t,.147,.24),
            3 when side<0 => 0,
            _ => 1
        };
        return open*(1-FistCoil);
    }

    private FVector CoverWrist(int side,double t)
    {
        var start=LinkWrist(fistBeat,side);
        var end=LinkWrist(fistBeat+1,side);
        FVector hand;
        if (fistBeat==0 && leadCheck is { } check)
        {
            hand=start+(check-start)*RampLab(t,0,.047);
            // Brush the wrist outward as the right fist passes inside.
            hand+=(new FVector(34,15.6,-8.4)-hand)*RampLab(t,.048,.124);
        }
        else
        {
            var press=fistBeat switch
            {
                1 => new FVector(34,9.8,-6.1),   // high right guard over the cutting hand
                2 => new FVector(34,11.2,-10.7),  // draw the left hand down past the ribs
                3 => new FVector(35,11.5,-5.55), // press the shoulder as the left fist drives in
                _ => new FVector(24.5,11.4,-12.2)
            };
            hand=start+(press-start)*RampLab(t,0,.09);
        }
        return hand+(end-hand)*RampLab(t,.143,.265);
    }

    // Local forward is the metacarpal, local up runs from little finger to index.
    private void OrientLabPalm(UPoseableMeshComponent arms,int side,FName wrist,FVector palm,FVector edge,double weight)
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
            double open=FormOpen(side);
            double weight=close*(1-ReadyPalm(side))*(FormStrike ? 1-FistCoil : LinkedGuard);
            if (weight<=0) return;
            var original=Joint(wrist);
            var axis=FVector.Normalize(original-Joint(elbow));
            // Keep the covering fist on the same forearm axis on withdrawal.
            // Only the punching arm straightens into the centre line.
            double extend=strike ? JabLine(t) : 0;
            var goal=FVector.Normalize(view.RotateVector(new FVector(1,
                -side*(.4-.17*extend),.26+(ShortDrive ? -.09 : .03)*extend)));
            var along=new FVector(1,-side*.46,.43);
            var edge=new FVector(-.18,side*.34,1);
            double shape=RampLab(t,.008,.085)-RampLab(t,.179,.278);
            if (HandCut && strike)
            {
                // Fingers sweep across the chest, the thumb sits above the
                // working edge. Bring the elbow around with the hand.
                along+=(new FVector(.48,1,.04)-along)*shape;
                edge+=(new FVector(-1,.42,.26)-edge)*shape;
                goal=FVector.Normalize(goal+(view.RotateVector(new FVector(1,.77,.06))-goal)*shape);
            }
            else if (PalmLift && strike)
            {
                along+=(new FVector(.39,.95,.74)-along)*shape;
                edge+=(new FVector(-.55,-.64,1)-edge)*shape;
                goal=FVector.Normalize(goal+(view.RotateVector(new FVector(1,.18,.58))-goal)*shape);
            }
            else if (PalmLift && !strike)
            {
                along+=(new FVector(1,.57,-.08)-along)*shape;
                edge+=(new FVector(-.6,1,.32)-edge)*shape;
            }
            else if (HandCut && !strike)
            {
                along+=(new FVector(1,-.46,.60)-along)*shape;
                edge+=(new FVector(-.68,-.45,.98)-edge)*shape;
            }
            else if (ShortDrive && !strike)
            {
                along+=(new FVector(.98,-.21,.30)-along)*shape;
                edge+=(new FVector(-.22,-.92,.36)-edge)*shape;
                goal=FVector.Normalize(goal+(view.RotateVector(new FVector(1,-.41,.1))-goal)*shape);
            }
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
            var thumb=new FVector(0,-side*.14,1);
            OrientLabPalm(arms,side,wrist,fist+(along-fist)*open,thumb+(edge-thumb)*open,weight);
            if (open>0)
            {
                var fingers=side<0 ? leftDigits : rightDigits;
                var line=FVector.Normalize(Joint(fingers[1].Base)-Joint(wrist));
                var across=FVector.Normalize(Joint(fingers[0].Base)-Joint(fingers[3].Base));
                ShapeOpenHand(arms,side,line,across,open*weight,false);
            }
        }
        Align(-1,"lowerarm_l","hand_l");
        Align(1,"lowerarm_r","hand_r");
    }

    private void ShapeOpenHand(UPoseableMeshComponent arms,int side,FVector along,FVector across,double weight,bool ready)
    {
        const EBoneSpaces space=EBoneSpaces.WorldSpace;
        FVector Joint(FName bone) => arms.GetBoneLocationByName(bone,space);
        var fingers=side<0 ? leftDigits : rightDigits;
        var normal=FVector.Normalize(FVector.Cross(along,across))*side;
        void Bend(FName fromBone,FName toBone,double curl,double lateral)
        {
            var a=FVector.Normalize(Joint(toBone)-Joint(fromBone));
            var b=FVector.Normalize(along+normal*curl+across*lateral);
            var delta=new FQuat(FVector.Cross(a,b),1+FVector.Dot(a,b));
            if (delta.Length()<.0001) return;
            var rot=new FQuat(arms.GetBoneRotationByName(fromBone,space));
            var align=FQuat.Slerp(FQuat.Identity,FQuat.Normalize(delta),weight);
            arms.SetBoneRotationByName(fromBone,new FRotator(align*rot),space);
        }
        for (int i=0;i<fingers.Count;i++)
        {
            var (root,mid,end)=fingers[i];
            Bend(root,mid,ready ? .045 : .10,(i-1.5)*(ready ? .118 : .107));
            Bend(mid,end,ready ? .14 : .25,(i-1.5)*(ready ? .061 : .078));
        }
        if (side<0)
        {
            Bend("thumb_01_l","thumb_02_l",.33,ready ? 1.12 : .27);
            Bend("thumb_02_l","thumb_03_l",.36,ready ? .31 : -.29);
        }
        else
        {
            Bend("thumb_01_r","thumb_02_r",.33,ready ? .54 : .28);
            Bend("thumb_02_r","thumb_03_r",.36,ready ? -.07 : -.26);
        }
    }

    private double FormTwist => !FormStrike ? .30 : ShortDrive ? .44 : HandCut ? .38 : PalmLift ? .24 : .13;
    private double FormGather => ShortDrive ?
        (RampLab(FistPoseTime,0,.055)-RampLab(FistPoseTime,.078,.111))*(1-FistCoil) : 0;
    private double FormDrive => RampLab(FistPoseTime,ShortDrive ? .079 : .014,JabContact)
        -RampLab(FistPoseTime,labRebounded ? JabContact : .146,.264);
    // Lead with the hip on the last beat only.
    private double FormWeight => !FormStrike ? 0 :
        (RampLab(FistPoseTime,ShortDrive ? .063 : .012,.103)
        -RampLab(FistPoseTime,labRebounded ? .115 : .15,.269))*(1-FistCoil);

    private FVector FormPath(double t,FVector target)
    {
        var start=LinkWrist(fistBeat,labStrikeSide);
        if (ShortDrive)
            start+=new FVector(-4.5,0,-1.7)*RampLab(t,0,.057);
        // Travel outside-in across the torso, then underneath the chin.
        double release=ShortDrive ? .082 : 0;
        double phase=Math.Clamp((t-release)/(JabContact-release),0,1);
        double drive=ShortDrive ? phase*phase*(1.9-.9*phase) : phase*(.63+.37*phase);
        var path=start+(target-start)*drive;
        double arc=4*phase*(1-phase);
        if (HandCut) path+=new FVector(1.5,6.8,2)*arc;
        if (PalmLift) path+=new FVector(2.2,-1.4,-3.8)*arc;
        double hit=t-JabContact;
        if (!labRebounded)
        {
            double through=RampLab(hit,0,.047);
            if (HandCut) path.Y-=through*(connected ? 6.2 : 11);
            if (PalmLift) path.Z+=through*(connected ? 4.7 : 6.5);
        }
        if (labRebounded) path+=new FVector(-7,4,1)*RampLab(hit,0,.05);
        else if (connected)
            path.X+=(ShortDrive ? 3.5 : 1.6)*RampLab(hit,0,.019);
        else path.X+=4*RampLab(hit,0,.052);
        double reset=RampLab(hit,ShortDrive ? .056 : .023,.152);
        path+=(LinkWrist(nextBeat,labStrikeSide)-path)*reset;
        double recovery=4*reset*(1-reset);
        if (HandCut) path.Z-=2.5*recovery;
        else if (PalmLift) path.Y+=3*recovery;
        else path.Z-=3.1*recovery;
        return path;
    }

    private FVector FistPath(double t)
    {
        var rest=new FVector(20,14,-10);
        var chamber=new FVector(15.5,18,-11.7);
        var target=PredictedTouch(HandCut ? new FVector(37,6,-9) : PalmLift ? new FVector(39,1.65,-5)
            : new FVector(39,FormStrike ? 2 : 5,ShortDrive ? -7 : -3));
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
