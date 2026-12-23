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
            !FormStrike ? .055 : ShortDrive ? .100 : .040;
        // A red attack never borrows a pause from the player's punch.
        bool armour=HammerWinding;
        contactStop=Math.Max(0,stop-(labStrikeAge-LabStrikeContact));
        labStrikeAge=LabStrikeContact;
        if (!blocked && !armour && stringLeft>0) nextHitBeat=(hitBeat+1)%4;
        bool hard=LabAirStrike || labCounterStrike || powerFist || ShortDrive;
        // Palm is the existing heavy chest-plate sound. Use it on the same
        // armour surface regardless of which part of the hand hits it.
        var shell=blocked || armour ? LabShell.Block : ShortDrive ? LabShell.Palm :
            hard ? LabShell.Heavy : LabShell.Head;
        PlayShell(shell,blocked ? .48f : hard ? .94f : .77f,powerFist ? .83f : .98f-.034f*fistBeat);
        if (!blocked && !armour)
        {
            if (leadCheck.HasValue && UnlitWindup) PlayShell(LabShell.Block,.28f,1.18f);
            StartLabSparks(PunchTarget,spot-forward*8,forward);
        }
    }

    private FVector ContactPoint()
    {
        var mesh=PunchTarget.Mesh!;
        var head=mesh.GetSocketLocation("head");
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
            // The first three vertical fists share one line through the chin.
            var local=LabRipostePoint(target,x+5);
            local.Y=Math.Clamp(local.Y*labStrikeSide+2,-8,16);
            local.Z=Math.Clamp(local.Z-(ShortDrive ? 2 : .8),-11,2);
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

    // Pak and straight, low straight, rising palm, short driving fist. Keep the
    // damage clock and the projected target independent of the wind-up.
    private bool FormStrike => labStrikeSide!=0 && !labCounterStrike && !LabAirStrike
        && !powerFist && !LabLeftOccupied && !labHammerCombo;

    // Cache only the incoming wrist projection for this opener. A check is part
    // of the punch animation, never a free parry or a change of collision rules.
    private FVector? leadCheck;
    private void SampleLeadCheck()
    {
        leadCheck=null;
        if (!FormStrike || fistBeat!=0 || !Alive(labSentry) || labSentryDown || labManny is null ||
            !UnlitWindup || CurrentBeat.Move is GuardMove.FrontKick or GuardMove.Knee
                or GuardMove.Wheel or GuardMove.PlantedHeel || !opponent.HasSight) return;
        var gap=player!.ActorLocation-labSentry!.ActorLocation;
        gap.Z=0;
        if (gap.Length()>=InterceptReach || !InGuardArc(gap) ||
            !CanLandLabMelee(MathLibrary.GetForwardVector(controller!.ControlRotation))) return;
        var point=LabRipostePoint(labManny.GetSocketLocation(CurrentBeat.Socket),36);
        leadCheck=new FVector(36,Math.Clamp(-point.Y+2,9,15),Math.Clamp(point.Z-4,-10,-3));
    }

    private double CheckPalm(int side) => side<0 && FormStrike && fistBeat==0 && leadCheck.HasValue
        ? (RampLab(FistPoseTime,0,.046)-RampLab(FistPoseTime,.116,.206))*(1-FistCoil) : 0;

    private bool ShortDrive => FormStrike && fistBeat==3;
    private double LinkedGuard => nextBeat>0 && !LabLeftOccupied && !labDodgeReturning
        ? RampLab(stringLeft,0,.14) : 0;

    // The outgoing fist travels above the returning fist, then sinks elbow-first.
    // Both paths share this exact pose at each link, even if a click is buffered.
    private static readonly FVector LowCover=new(24.5,11.4,-12.2);
    private static FVector LinkWrist(int next,int side) =>
        (next%2==0 ? 1 : -1)==side ? new(27,6.8,-9.5) : LowCover;

    private FVector CoverWrist(int side,double t)
    {
        if (fistBeat==0 && leadCheck is { } check)
        {
            var sweep=check+(new FVector(28,17,-10)-check)*RampLab(t,.061,.131);
            return sweep+(LinkWrist(1,side)-sweep)*RampLab(t,.138,.264);
        }
        if (ShortDrive)
            return LowCover+new FVector(-2,1.5,-.8)*FormDrive;
        // Start the next fist underneath the extension, without opening the hand.
        return LowCover+(LinkWrist(fistBeat+1,side)-LowCover)*RampLab(t,.123,.245);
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
            double open=CheckPalm(side);
            if (open>0)
            {
                var along=new FVector(1,.16,.49);
                var edge=new FVector(-.28,-.55,1);
                OrientLabPalm(arms,side,wrist,along,edge,open*close);
                ShapeOpenHand(arms,side,FVector.Normalize(view.RotateVector(along)),
                    FVector.Normalize(view.RotateVector(edge)),open*close,false);
            }
            double weight=close*(1-ReadyPalm(side))*(1-open)*(FormStrike ? 1-FistCoil : LinkedGuard);
            if (weight<=0) return;
            var original=Joint(wrist);
            var axis=FVector.Normalize(original-Joint(elbow));
            // Keep the covering fist on the same forearm axis on withdrawal.
            // Only the punching arm straightens into the centre line.
            double extend=strike ? JabLine(t) : 0;
            var goal=FVector.Normalize(view.RotateVector(new FVector(1,
                -side*(.4-.17*extend),.26+(ShortDrive ? -.09 : .03)*extend)));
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
            OrientLabPalm(arms,side,wrist,FQuat.Inverse(view).RotateVector(axis),
                new FVector(0,-side*.14,1),weight);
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
            Bend(root,mid,ready ? .045 : .10,(i-1.5)*(ready ? .118 : .068));
            Bend(mid,end,ready ? .14 : .25,(i-1.5)*(ready ? .061 : .035));
        }
        if (side<0)
        {
            Bend("thumb_01_l","thumb_02_l",.33,ready ? 1.12 : .54);
            Bend("thumb_02_l","thumb_03_l",.36,ready ? .31 : -.07);
        }
        else
        {
            Bend("thumb_01_r","thumb_02_r",.33,.54);
            Bend("thumb_02_r","thumb_03_r",.36,-.07);
        }
    }

    private double FormTwist => !FormStrike ? .30 : ShortDrive ? .44 : .13;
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
        // Same direct line for all three links. Delay only the last release.
        double release=ShortDrive ? .082 : 0;
        double phase=Math.Clamp((t-release)/(JabContact-release),0,1);
        double drive=ShortDrive ? phase*phase*(1.9-.9*phase) : phase*(.63+.37*phase);
        var path=start+(target-start)*drive;
        double hit=t-JabContact;
        if (labRebounded) path+=new FVector(-7,4,1)*RampLab(hit,0,.05);
        else if (connected)
            path.X+=(ShortDrive ? 3.5 : 1.6)*RampLab(hit,0,.019);
        else path.X+=4*RampLab(hit,0,.052);
        double reset=RampLab(hit,ShortDrive ? .056 : .023,.152);
        path+=(LinkWrist(nextBeat,labStrikeSide)-path)*reset;
        path.Z-=3.1*4*reset*(1-reset);
        return path;
    }

    private FVector FistPath(double t)
    {
        var rest=new FVector(20,14,-10);
        var chamber=new FVector(15.5,18,-11.7);
        var target=PredictedTouch(new FVector(39,FormStrike ? 2 : 5,ShortDrive ? -7 : -3));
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
