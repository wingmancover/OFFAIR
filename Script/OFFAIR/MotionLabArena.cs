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

    // The warm-up target owns a body and impact effects, but never a squad slot.
    // Its pose is frozen, even on heavy hits. No AI, takedowns, lock or damage.
    private LabOpponent? arenaBag;
    internal int PracticeHits { get; private set; }
    internal bool FacingPracticeBag { get; private set; }
    private LabOpponent PunchTarget => arenaBag ?? opponent;

    private void RemovePracticeBag()
    {
        if (arenaBag is null) return;
        if (Alive(arenaBag.Actor)) arenaBag.Actor!.DestroyActor();
        arenaBag=null;
        PracticeHits=0;
        FacingPracticeBag=false;
    }

    private void ResetPracticeBag()
    {
        RemovePracticeBag();
        var rotation=StartA.ActorRotation;
        var post=StartA.ActorLocation+MathLibrary.GetRightVector(rotation)*260;
        post.Z=GuardSpawnPoints[0].ActorLocation.Z;
        arenaBag=new LabOpponent(-1,post) { SparkAge=-1 };
        SpawnLabMannequin(arenaBag,new FRotator(0,rotation.Yaw+180,0));
        arenaBag.Actor!.Tags.Add("OFFAIR_PRACTICE_BAG");
        arenaBag.SightIgnore.Add(arenaBag.Actor);
        arenaBag.SightIgnore.Add(player!);
        var mesh=arenaBag.Mesh!;
        mesh.PlayAnimation(labSteps[Footwork.Ready].Value!,false);
        mesh.Stop();
        mesh.SetPosition(0,false);
    }

    private double arenaAge;
    private void UpdateArenaEntry(double dt)
    {
        if (!ArenaLive)
        {
            var fromStart=player!.ActorLocation-StartA.ActorLocation;
            if (LabSettingsOpen || FVector.Dot(fromStart,MathLibrary.GetForwardVector(StartA.ActorRotation))<EntryDistance)
            {
                if (arenaBag is { } bag)
                {
                    if (!Alive(bag.Actor)) RemovePracticeBag();
                    else TickLabDamage(bag,dt);
                }
                return;
            }
            // A warm-up string cannot prime extra damage on the first guard.
            if (PracticeHits>0) hitBeat=nextHitBeat=0;
            RemovePracticeBag();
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
