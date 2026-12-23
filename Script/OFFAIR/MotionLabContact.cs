using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private enum LabReaction { Left, Right, Body, Heavy, Slam, Open, Fault }
    private enum LabShell { Head, Body, Heavy, Block, Fault }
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

    private bool BodyHook => fistBeat==1 && !labCounterStrike && !LabAirStrike && !powerFist;
    private int StrikePower => labCounterStrike ? LabCounterDamage : LabAirStrike ? AirDamage
        : powerFist ? PowerDamage : hitBeat%2==0 ? 18 : 22;

    private void FistContact(FVector forward,bool blocked)
    {
        connected=!blocked;
        var spot=labManny!.GetSocketLocation(BodyHook ? "spine_02" : "head");
        if (blocked) spot=labManny.GetSocketLocation(labStrikeSide>0 ? "lowerarm_l" : "lowerarm_r");
        labTouch=ProjectFist(spot,blocked);
        double stop=blocked ? .025 : LabAirStrike ? .083 : labCounterStrike ? .10 : powerFist ? .09 : fistBeat%2==0 ? .055 : .070;
        // A red attack never borrows a pause from the player's punch.
        bool armour=HammerWinding;
        contactStop=Math.Max(0,stop-(labStrikeAge-LabStrikeContact));
        labStrikeAge=LabStrikeContact;
        if (!blocked && !armour && stringLeft>0) nextHitBeat=(hitBeat+1)%4;
        bool hard=LabAirStrike || labCounterStrike || powerFist || fistBeat==3;
        var shell=blocked || armour ? LabShell.Block : hard ? LabShell.Heavy
            : BodyHook ? LabShell.Body : LabShell.Head;
        PlayShell(shell,blocked ? .48f : hard ? .94f : .77f,powerFist ? .83f : .98f-.034f*fistBeat);
        if (!blocked && !armour) StartLabSparks(spot-forward*8,forward);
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
            Math.Clamp(26+distance*.10,32,43)-(BodyHook ? 3 : 0);
        if (blocked) x-=4;
        if (FormStrike)
        {
            // Match the two lenses. Give the low hook room for a horizontal
            // forearm and seat the last palm on its heel instead of the fingers.
            var local=LabRipostePoint(target,x+5);
            local.Y=Math.Clamp(local.Y*labStrikeSide+(BodyHook ? 6 : 3),-8,16);
            local.Z=Math.Clamp(local.Z-(BodyHook ? 1 : fistBeat==3 ? 5 : fistBeat==2 ? 4 : .65),BodyHook ? -15 : -11,2);
            return local;
        }
        // The wrist trails the knuckles. Keep the opposite cheek visible through impact.
        double edge=BodyHook ? 1.6 : LabAirStrike ? 5 : fistBeat switch
            { 2=>7.5, 3=>7.1, _=>5.8 };
        double y=Math.Clamp(FVector.Dot(ray,right)*labStrikeSide*x/distance+edge,BodyHook ? 0 : 2,10);
        double z=Math.Clamp(FVector.Dot(ray,FVector.Cross(ahead,right))*x/distance-(BodyHook ? 1.8 : fistBeat>=2 ? 5.1 : 3.5),
            BodyHook ? -13 : -10,BodyHook ? -5 : 1.2);
        return new FVector(x,y,z);
    }

    private FVector PredictedTouch(FVector fallback)
    {
        if (connected || labRebounded) return labTouch;
        if (!Alive(labSentry) || labSentryDown || labManny is null) return fallback;
        var spot=labManny.GetSocketLocation(BodyHook ? "spine_02" : "head");
        var ray=spot-bodyEye!.GetSocketLocation(default);
        double distance=ray.Length();
        if (distance<1 || distance>InterceptReach+30) return fallback;
        double align=FVector.Dot(ray,MathLibrary.GetForwardVector(controller!.ControlRotation))/distance;
        double blend=RampLab(align,.66,.85)*(1-RampLab(distance,InterceptReach+8,InterceptReach+30));
        return fallback+(ProjectFist(spot,false)-fallback)*blend;
    }

    // Check and straight, shovel hook, outward backfist, rising palm. Keep the
    // damage clock and the projected target independent of the wind-up.
    private bool FormStrike => labStrikeSide!=0 && !labCounterStrike && !LabAirStrike
        && !powerFist && !LabLeftOccupied && !labHammerCombo;

    private double FormCheck => (RampLab(FistPoseTime,0,.058)-RampLab(FistPoseTime,.147,.251))*(1-FistCoil);
    private double FormOpen(int side)
    {
        if (!FormStrike) return 0;
        if (side!=labStrikeSide) return fistBeat>=2 ? 0 : .93*FormCheck;
        return fistBeat==3 ? (RampLab(FistPoseTime,.02,.085)-RampLab(FistPoseTime,.191,.275))*(1-FistCoil) : 0;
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
            if (!strike && fistBeat>=2) return;
            double t=FistPoseTime;
            double weight=close*(strike ? JabLine(t)*(1-FistCoil) : FormCheck);
            if (weight<=0) return;
            double drive=JabReach(t);
            var line=strike ? fistBeat switch
            {
                1=>new FVector(1,.43+.68*drive,.43),
                2=>new FVector(1,-.64+.23*drive,.42),
                3=>new FVector(1,.31,.45),
                _=>new FVector(1,-.33,.34)
            } : new FVector(1,-side*.38,.33);
            var original=Joint(wrist);
            var axis=FVector.Normalize(original-Joint(elbow));
            var goal=FVector.Normalize(view.RotateVector(line));
            var turn=new FQuat(FVector.Cross(axis,goal),1+FVector.Dot(axis,goal));
            if (strike && fistBeat!=2 && turn.Length()>.0001)
            {
                var basis=new FQuat(arms.GetBoneRotationByName(elbow,space));
                var bend=FQuat.Slerp(FQuat.Identity,FQuat.Normalize(turn),weight);
                arms.SetBoneRotationByName(elbow,new FRotator(bend*basis),space);
            }
            FName top=side<0 ? "upperarm_l" : "upperarm_r";
            if (strike) arms.SetBoneLocationByName(top,Joint(top)+(original-Joint(wrist)),space);
            var palm=line;
            var edge=new FVector(0,-side,.22);
            if (!strike) palm=fistBeat==0 ? new FVector(1,.38,.33) : new FVector(.65,-.17,.94);
            else if (fistBeat==3) palm=new FVector(.54,-.23,1);
            else if (fistBeat==2) edge=new FVector(0,.23,1);
            else if (fistBeat==1) edge=new FVector(0,.67,.82);
            OrientLabPalm(arms,side,wrist,palm,edge,weight);
            double open=FormOpen(side);
            if (open<=.1) return;
            // Keep the four fingers together in the check and on palm impact.
            ShapeOpenHand(arms,side,FVector.Normalize(view.RotateVector(palm)),
                FVector.Normalize(view.RotateVector(edge)),open*weight,false);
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

    private double FormTwist => !FormStrike ? .30 : fistBeat switch
        { 1=>.57, 2=>-.38, 3=>.46, _=>.28 };

    private double FormLift => !FormStrike ? 0 : fistBeat switch
        { 1=>-6.2, 2=>.6, 3=>3.8, _=>0 };

    // In the backfist the elbow leads outwards. Fold across the centre
    // first and let the knuckles continue past the point of contact.
    private double WhipFollow => FormStrike && fistBeat==2 && !labRebounded
        ? RampLab(FistPoseTime,JabContact,.175)-RampLab(FistPoseTime,.175,.255) : 0;

    private FVector FistPath(double t)
    {
        var rest=new FVector(20,14,-10);
        var chamber=new FVector(15.5,18,-11.7);
        var load=powerFist ? chamber : !FormStrike ? new FVector(16.5,16.5,-9.5) : fistBeat switch {
            1=>new FVector(21,19,-13), 2=>new FVector(26,-6,-6),
            3=>new FVector(23,11,-12), _=>new FVector(20,13,-8) };
        var target=PredictedTouch(new FVector(39,5,BodyHook ? -10 : -3));
        // Let the shoulder lead, accelerating the fist through the last half
        // of the stroke rather than easing to a stop before contact.
        double phase=Math.Clamp((t-.05)/(JabContact-.05),0,1);
        double drive=phase*phase*(1.65-.65*phase);
        double arc=4*drive*(1-drive);
        var wrist=load+(target-load)*drive;
        wrist.Y+=arc*(powerFist ? 2 : !FormStrike ? .45 : fistBeat switch
            { 1=>5, 2=>-4, 3=>-4, _=>-.85 });
        wrist.Z+=arc*(powerFist ? -1 : !FormStrike ? 0 : fistBeat switch
            { 1=>-1, 2=>2.5, 3=>-2, _=>0 });
        // All four combo entries settle at the same wrist position before release.
        if (!powerFist) wrist+=(chamber-wrist)*FistCoil;
        double hit=t-JabContact;
        if (labRebounded) wrist+=new FVector(-6,5,1)*RampLab(hit,0,.06);
        else if (connected)
        {
            wrist.X+=(powerFist ? 3.2 : 1.8)*RampLab(hit,0,.019)-6.1*RampLab(hit,.019,.065);
            wrist.Y-=(fistBeat==2 && !FormStrike ? 3 : 1)*RampLab(hit,0,.073);
            if (fistBeat==3) wrist.Z+=3*RampLab(hit,0,.07);
            if (BodyHook && FormStrike) wrist.Y-=6*RampLab(hit,0,.067);
        }
        else wrist.X+=4*RampLab(hit,0,.055);
        wrist+=new FVector(-1,16,.8)*WhipFollow;
        var reset=RampLab(hit,.030,.148);
        wrist+=(rest-wrist)*reset;
        wrist.Y+=1.5*4*reset*(1-reset);
        return wrist;
    }
}
