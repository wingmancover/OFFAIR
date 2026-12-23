using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Opt-in on this director only. The entrance is a stripe across the full
    // deck, 1.6 m in front of the single PlayerStart, in its local forward axis.
    internal bool LabArena { get; private set; }
    internal bool ArenaLive { get; private set; }
    internal int ArenaRemaining => squad.Count(g=>!g.Down && Alive(g.Actor));
    private const double EntryDistance=160;

    private double arenaAge;
    private void UpdateArenaEntry(double dt)
    {
        if (!ArenaLive)
        {
            var fromStart=player!.ActorLocation-StartA.ActorLocation;
            if (LabSettingsOpen || FVector.Dot(fromStart,MathLibrary.GetForwardVector(StartA.ActorRotation))<EntryDistance)
                return;
            ArenaLive=true;
            arenaAge=0;
            if (labServoCue?.Value is { } sound) UGameplayStatics.PlaySound2D(sound,.52f,.88f);
        }

        if (!LabSettingsOpen) arenaAge+=dt;
        // Acquire all five before assigning the first lead. Physical hit traces
        // and facing checks still run at contact, without a stealth buildup.
        foreach (var guard in squad)
        {
            if (guard.Down || !Alive(guard.Actor)) continue;
            guard.HasSight=true;
            guard.Watch=WatchMode.Chase;
            guard.Alert="Chase";
            guard.LastSeen=player!.ActorLocation;
            guard.LastSeen.Z=guard.Post.Z;
        }
    }

    // A pair of waiting positions extends the regular three roles. Each time
    // the lead finishes an exchange, send it to the back of this queue.
    private readonly List<LabOpponent> arenaReserves=new(2);

    private void RotateArenaReserves(LabOpponent? lead,LabOpponent? wing,ref LabOpponent? outer)
    {
        if (lead!=leadGuard && leadGuard is not null && outer==leadGuard)
        {
            foreach (var reserve in arenaReserves)
            {
                if (reserve==lead || reserve==wing || !ReadyForFormation(reserve)) continue;
                outer=reserve;
                break;
            }
        }
        var third=outer;
        bool Waiting(LabOpponent g) => g!=lead && g!=wing && g!=third && ReadyForFormation(g);
        arenaReserves.RemoveAll(g=>!Waiting(g));
        foreach (var g in squad)
            if (Waiting(g) && !arenaReserves.Contains(g)) arenaReserves.Add(g);
    }
}
