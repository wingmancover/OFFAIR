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
    private int nextBeat, fistBeat;
    private double stringLeft;
    private bool followUp, connected;
    private FVector labTouch; // Hand target in view space, latched at first contact.

    private void TickContactClock(double delta)
    {
        double spent=Math.Min(contactStop,delta);
        contactStop-=spent;
        strikeDelta=delta-spent;
        stringLeft=Math.Max(0,stringLeft-delta);
        if (contactStop<=0 && pendingFall is { } impulse)
        {
            pendingFall=null;
            if (labSentryDown && Alive(labSentry)) ReleaseLabBody(impulse);
        }
    }

    private void ResetFistString()
    {
        ClearFistWind();
        nextBeat=fistBeat=0;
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
        : powerFist ? PowerDamage : fistBeat%2==0 ? 18 : 22;

    private void FistContact(FVector forward,bool blocked)
    {
        connected=!blocked;
        var spot=labManny!.GetSocketLocation(BodyHook ? "spine_02" : "head");
        if (blocked) spot=labManny.GetSocketLocation(labStrikeSide>0 ? "lowerarm_l" : "lowerarm_r");
        labTouch=ProjectFist(spot,blocked);
        double stop=blocked ? .025 : LabAirStrike ? .083 : labCounterStrike ? .10 : powerFist ? .09 : fistBeat%2==0 ? .042 : .058;
        // A red attack never borrows a pause from the player's punch.
        bool armour=HammerWinding;
        contactStop=Math.Max(0,stop-(labStrikeAge-LabStrikeContact));
        labStrikeAge=LabStrikeContact;
        if (blocked || armour || LabAirStrike || labCounterStrike || powerFist)
        {
            nextBeat=0;
            stringLeft=0;
        }
        else
        {
            nextBeat=(fistBeat+1)%4;
            stringLeft=.56;
        }
        bool hard=LabAirStrike || labCounterStrike || powerFist || fistBeat==3;
        var shell=blocked || armour ? LabShell.Block : hard ? LabShell.Heavy
            : BodyHook ? LabShell.Body : LabShell.Head;
        PlayShell(shell,blocked ? .48f : hard ? .89f : .68f,powerFist ? .83f : 1.04f-.034f*fistBeat);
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
        double x=Math.Clamp(20+distance*.065,23,31)-(blocked ? 3 : 0);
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

    // One view-space curve per beat. The hook loads low, the short right sweeps
    // across the jaw, and the last left rises through the centre line.
    private FVector FistPath(double t)
    {
        var rest=new FVector(20,14,-10);
        var chamber=new FVector(16.5,17.7,-11.4);
        var load=powerFist ? chamber : fistBeat switch {
            1=>new FVector(18,18,-15), 2=>new FVector(22,19,-4),
            3=>new FVector(18,15,-18), _=>new FVector(20,14,-9) };
        var target=PredictedTouch(new FVector(30,5,BodyHook ? -10 : -3));
        double drive=RampLab(t,powerFist ? .05 : .035,JabContact);
        double arc=4*drive*(1-drive);
        var wrist=load+(target-load)*drive;
        wrist.Y+=arc*(powerFist ? 2 : fistBeat is 1 or 2 ? 4 : 0);
        wrist.Z+=arc*(powerFist ? -1 : fistBeat==3 ? -3 : fistBeat==2 ? 1.7 : 0);
        // All four combo entries settle at the same wrist position before release.
        if (!powerFist) wrist+=(chamber-wrist)*FistCoil;
        double hit=t-JabContact;
        if (labRebounded) wrist+=new FVector(-6,5,1)*RampLab(hit,0,.06);
        else if (connected)
        {
            wrist.X+=(powerFist ? 2.7 : 1.1)*RampLab(hit,0,.021)-3.8*RampLab(hit,.021,.073);
            wrist.Y-=(fistBeat==2 ? 3 : 1)*RampLab(hit,0,.073);
            if (fistBeat==3) wrist.Z+=3*RampLab(hit,0,.07);
        }
        else wrist.X+=4*RampLab(hit,0,.055);
        return wrist+(rest-wrist)*RampLab(t,JabContact+.055,JabLength);
    }
}
