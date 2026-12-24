using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // References follow active opponents, never the player's focus/lock. Slots in
    // the inspector are zero-based spawn indices. -1 means a job is vacant.
    private LabOpponent? leadGuard, wingGuard, outerGuard;
    private double leadAge, blindTell;
    private bool changingLead;
    private double wingPress, wingRest;
    private int wingSide;
    private const double BlindLead=.55, WingRadius=300, OuterRadius=450;

    private void ResetFormation()
    {
        leadGuard=wingGuard=outerGuard=null;
        leadAge=blindTell=0;
        changingLead=false;
        wingPress=0;
        wingRest=3.2;
        wingSide=1;
        LabFormation="Lead=-1 Wing=-1 Outer=-1";
    }

    private static bool ReadyForFormation(LabOpponent? g,bool keepSlot=false) =>
        g is { Down:false, HammerRising:false } && g.Health>0 && (!g.InFault || g.PunchSide!=0)
        && Alive(g.Actor) && !g.Actor!.ActorHiddenInGame &&
        // A teammate briefly crossing the sight line should not shuffle the squad.
        // Attacking still requires actual sight, even during this grace period.
        (g.Watch==WatchMode.Chase && g.HasSight || keepSlot && g.Watch==WatchMode.Investigate && g.Lost<.26);

    private FVector GuardOffset(LabOpponent g)
    {
        var delta=g.Actor!.ActorLocation-player!.ActorLocation;
        delta.Z=0;
        return delta;
    }

    private double GuardBearing(LabOpponent g) =>
        Math.IEEERemainder(MathLibrary.MakeRotFromX(GuardOffset(g)).Yaw-controller!.ControlRotation.Yaw,360);

    private LabOpponent? NextGuard(LabOpponent? first,LabOpponent? second)
    {
        LabOpponent? best=null;
        double score=double.PositiveInfinity;
        foreach (var g in squad)
        {
            if (g==first || g==second || !ReadyForFormation(g)) continue;
            double cost=GuardOffset(g).Length()+(Math.Abs(GuardBearing(g))>80 ? 190 : 0)
                +(g.Flinch>0 || g.PunchSide!=0 ? 240 : 0);
            if (cost<score) { best=g; score=cost; }
        }
        return best;
    }

    // A complete chain owns the threat until the last contact. Its withdrawal
    // may overlap a teammate's advance, but no second blow can land during it.
    private bool Withdrawing => opponent.PunchSide!=0 && !WindingUp &&
        (opponent.Contact!=GuardContact.Hit || opponent.Beat+1>=opponent.ChainLimit);

    private void PlanFormation(double dt)
    {
        if (squad.Count<2 || !AdaptiveGuard)
        {
            if (leadGuard is not null) ResetFormation();
            return;
        }
        if (LabSettingsOpen || LabFinishing || LabClashActive || contactStop>0 || perfectSlip || ClosingForFinish) return;
        leadAge+=dt;
        var lead=ReadyForFormation(leadGuard,true) ? leadGuard : null;
        var wing=ReadyForFormation(wingGuard,true) ? wingGuard : null;
        var outer=ReadyForFormation(outerGuard,true) ? outerGuard : null;
        if (lead is null)
        {
            lead=wing ?? outer ?? NextGuard(null,null);
            if (wing==lead) wing=null;
            if (outer==lead) outer=null;
        }
        wing??=outer ?? NextGuard(lead,null);
        if (outer is null || outer==wing) outer=NextGuard(lead,wing);
        if (lead is not null && wing is not null && lead==leadGuard)
        {
            using var visit=new GuardVisit(this,lead.Slot);
            bool spent=Withdrawing || opponent.PunchSide==0 && (opponent.Flinch>0 ||
                opponent.ContactRun>=2 || opponent.OpeningTime>0 || opponent.Blocked>.4);
            // Prefer a visible replacement to an unseen punch behind the player.
            // Recheck only between attacks so turning cannot cancel a committed move.
            bool canSwitch=opponent.PunchSide==0 && leadAge>.48 && blindTell<=0;
            bool exposedBack=canSwitch && Math.Abs(GuardBearing(lead))>80;
            if (exposedBack && Math.Abs(GuardBearing(wing))>80 && outer is not null &&
                Math.Abs(GuardBearing(outer))<=80) (wing,outer)=(outer,wing);
            double range=GuardOffset(wing).Length();
            bool betterAngle=exposedBack && Math.Abs(GuardBearing(wing))<=80 && range<490;
            bool stalled=canSwitch && (GuardOffset(lead).Length()>range+145 || leadAge>3.2 && range<345);
            if (wing.Flinch<=0 && wing.PunchSide==0 && (betterAngle || stalled ||
                spent && range<365 && (Withdrawing || leadAge>.32)))
            {
                (lead,wing,outer)=(wing,outer ?? lead,outer is null ? null : lead);
            }
        }
        if (LabArena) RotateArenaReserves(lead,wing,ref outer);
        // Occasionally let the wing step in beside the lead. The attack turn
        // still belongs to the lead alone. Cancel if the formation breaks.
        if (wingPress>0)
        {
            wingPress=lead==leadGuard && wing==wingGuard ? Math.Max(0,wingPress-dt) : 0;
            if (wingPress==0) wingRest=4.5+Random.Shared.NextDouble()*1.5;
        }
        else if (lead is not null && wing is not null)
        {
            wingRest=Math.Max(0,wingRest-dt);
            if (wingRest<=0 && lead==leadGuard && wing==wingGuard && leadAge>.26 &&
                GuardOffset(lead).Length()<223 && GuardOffset(wing).Length()<365 &&
                wing.Flinch<=0 && wing.PunchSide==0 && Math.Abs(GuardBearing(wing))<85)
                wingPress=2.05;
        }
        if (lead==leadGuard && wing==wingGuard && outer==outerGuard) return;
        if (lead!=leadGuard)
        {
            changingLead=leadGuard is not null;
            leadAge=blindTell=0;
            if (lead is not null && (lead==wingGuard || lead==outerGuard) &&
                lead.Flinch<=0 && lead.PunchSide==0 && lead.Tactic==Duel.Support)
            {
                using var visit=new GuardVisit(this,lead.Slot);
                Tactic(Duel.Close);
            }
        }
        if (wing is not null && lead is not null && (lead!=leadGuard || wing!=wingGuard))
        {
            // Keep an open line between the two nearest guards, even if both
            // originally approached from the same side of the room.
            double angle=GuardBearing(lead);
            wingSide=Math.Abs(angle)>19 ? -Math.Sign(angle) : GuardBearing(wing)>=0 ? 1 : -1;
        }
        leadGuard=lead;
        wingGuard=wing;
        outerGuard=outer;
        LabFormation=$"Lead={lead?.Slot ?? -1} Wing={wing?.Slot ?? -1} Outer={outer?.Slot ?? -1}";
    }

    // Give the outgoing fighter time to clear the pocket. A trapped teammate
    // or a player walking into the group cannot stall the fight indefinitely.
    private bool YieldApproach()
    {
        // A promoted guard must keep playing the block while finishing its hold.
        if (!changingLead || leadAge>=.85 || opponent!=leadGuard || HoldingGuard || opponent.Tactic==Duel.Brace) return false;
        if (leadAge<.20) return true;
        foreach (var other in squad)
            if (other!=opponent && ReadyForFormation(other) && GuardOffset(other).Length()<198) return true;
        return false;
    }

    private bool WaitForBlindAttack(double dt)
    {
        if (!AdaptiveGuard || Math.Abs(GuardBearing(opponent))<=80) return false;
        if (blindTell==0 && labStepCue?.Value is { } sound)
            UGameplayStatics.SpawnSound2D(sound,.82f,.74f);
        blindTell+=dt;
        return blindTell<BlindLead;
    }

    // Follow separate arcs. Keep the body facing the player while using the
    // existing forward/back/side clips, floor probes and guard separation.
    private bool HoldFormation(double dt,FVector offset,double gap)
    {
        bool wing=opponent==wingGuard;
        int reserve=LabArena ? arenaReserves.IndexOf(opponent) : -1;
        if ((!wing && opponent!=outerGuard && reserve<0) || leadGuard is null || !Alive(leadGuard.Actor)) return false;
        double radius=reserve>=0 ? 550 : wing ? (wingPress>0 ? 205 : WingRadius) : OuterRadius;
        if (HoldingGuard || opponent.Tactic==Duel.Brace) return false;
        // The ring opens with a single advance. Others take their marks in beats.
        if (LabArena && gap>=radius-25 && arenaAge<(wing ? .32 : reserve<0 ? .58 : .88+reserve*.16))
        {
            ShowStep(Footwork.Ready,0);
            return true;
        }
        if (opponent.Tactic!=Duel.Support) Tactic(Duel.Support);
        opponent.Closing=false;
        opponent.DuelAge+=dt;
        var forward=offset/gap;
        var right=FVector.Cross(new FVector(0,0,1),forward);
        // Do not move a locked support guard's destination every time the
        // camera tracks them, which would send them running in circles.
        double Bearing(LabOpponent g) => !LabTargetLocked ? GuardBearing(g) :
            Math.IEEERemainder(MathLibrary.MakeRotFromX(GuardOffset(g)).Yaw-lockHeading,360);
        double center=Math.Clamp(Bearing(leadGuard),-55,55);
        double side=wing ? wingSide : -wingSide;
        double spread=(wing ? 43 : 34)+7*Math.Sin(opponent.DuelAge*1.9);
        double target=Math.Clamp(center*.14+side*spread,-62,62);
        if (reserve>=0)
        {
            // Keep each waiting guard on its own side and out of the striking lane.
            bool left=arenaReserves.Count==1 ? Bearing(opponent)<0 :
                Bearing(arenaReserves[0])<Bearing(arenaReserves[1]) == (reserve==0);
            target=(left ? -1 : 1)*(72+5*Math.Sin(opponent.DuelAge*1.4));
        }
        double angle=Math.IEEERemainder(Bearing(opponent)-target,360);
        double radial=gap-radius;
        double lateral=angle*Math.PI/180*gap;
        if (Math.Abs(radial)<13 && Math.Abs(lateral)<15)
        {
            ShowStep(Footwork.Ready,opponent.DuelAge%1);
            return true;
        }
        // Move clear of the inner lane before crossing the lead's line.
        double across=Math.Clamp(lateral,-130,130)*(gap<218 ? .30 : 1);
        var path=forward*radial+right*across;
        double stride=Math.Min(dt*(gap<218 ? 250 : wing && wingPress>0 ? 216 :
            wing ? 154 : reserve<0 ? 129 : 112),path.Length());
        var lateralPose=across>0 ? Footwork.Right : Footwork.Left;
        var radialPose=radial>0 ? Footwork.In : Footwork.Out;
        bool sidestep=Math.Abs(across)>Math.Abs(radial);
        if (StepOnDeck(FVector.Normalize(path),stride,sidestep ? lateralPose : radialPose) ||
            Math.Abs(radial)>18 && StepOnDeck(forward*Math.Sign(radial),stride,radialPose) ||
            Math.Abs(across)>12 && StepOnDeck(right*Math.Sign(across),stride,lateralPose)) return true;
        ShowStep(Footwork.Ready,opponent.DuelAge%1);
        return true;
    }
}
