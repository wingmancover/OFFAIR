using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Body is the planted chest strike. Heavy is the head shot.
    private enum LabFoley { Jab, Hook, Heavy, Body, Block, Sleeve, Skid }
    private readonly List<TStrongObjectPtr<USoundBase>> labFoley=new();
    private readonly int[] nextFoley=new int[Enum.GetValues<LabFoley>().Length];
    private TStrongObjectPtr<USoundBase>? labSlapCue;
    private UAudioComponent? punchSleeve;
    private double movementDuck;
    private double slapEchoAge=-1;

    // Early reflections of the existing palm recording, on real time so
    // contact freeze and focus dilation cannot stretch them into another hit.
    private void TickSlapEcho(double dt)
    {
        if (slapEchoAge<0) return;
        double before=slapEchoAge;
        slapEchoAge+=dt/Math.Max(.001,UGameplayStatics.GlobalTimeDilation);
        if (labSlapCue?.Value is { } slap)
        {
            if (before<.092 && slapEchoAge>=.092) UGameplayStatics.SpawnSound2D(slap,.38f,.93f);
            if (before<.163 && slapEchoAge>=.163) UGameplayStatics.SpawnSound2D(slap,.16f,.87f);
        }
        if (slapEchoAge>=.163) slapEchoAge=-1;
    }
    private readonly List<UAudioComponent> movementSounds=new();

    private void LoadBoxFoley()
    {
        labSlapCue=new(StaticLoadObject<USoundBase>("/Game/OFFAIR/MotionLab/S_LabSlapHeavy.S_LabSlapHeavy"));
        labFoley.Clear();
        foreach (var kind in Enum.GetValues<LabFoley>())
        foreach (char variant in "ABC")
        {
            string name=$"S_LabBox{kind}{variant}";
            labFoley.Add(new(StaticLoadObject<USoundBase>($"/Game/OFFAIR/MotionLab/{name}.{name}")));
        }
        Array.Clear(nextFoley);
    }

    private UAudioComponent? PlayBoxSound(LabFoley kind,float gain,float pitch)
    {
        // Independent cycles leave opponent decisions and punch selection untouched.
        ref int variant=ref nextFoley[(int)kind];
        int index=(int)kind*3+variant;
        variant=(variant+1)%3;
        return labFoley[index].Value is { } cue ? UGameplayStatics.SpawnSound2D(cue,gain,pitch) : null;
    }

    private void StopPunchSleeve()
    {
        if (punchSleeve is not null && SystemLibrary.IsValid(punchSleeve))
            punchSleeve.FadeOut(.007f,0);
        punchSleeve=null;
    }

    private void StartPunchSleeve(float gain,float pitch)
    {
        StopPunchSleeve();
        punchSleeve=PlayBoxSound(LabFoley.Sleeve,gain,pitch);
    }

    // Match the +5.34 dB audition on clean strikes only, before the game mix.
    private const float PunchContactGain=1.85f;

    private void PlayLabFoley(LabFoley kind,float gain,float pitch)
    {
        StopPunchSleeve();
        if (kind is LabFoley.Body or LabFoley.Heavy)
        {
            // Only the arena's movement bed ducks. Never mute other worlds,
            // enemy warnings, incoming hits or the next link in a chain.
            movementDuck=.19;
            foreach (var sound in movementSounds)
                if (SystemLibrary.IsValid(sound)) sound.FadeOut(.025f,0);
            movementSounds.Clear();
        }
        // Only true palm contact gets reflections, never a block or a miss.
        if (kind==LabFoley.Heavy && SlapStrike && labSlapCue?.Value is { } slap)
        {
            UGameplayStatics.SpawnSound2D(slap,2f,1f);
            slapEchoAge=0;
            return;
        }
        if (kind is LabFoley.Jab or LabFoley.Hook or LabFoley.Body or LabFoley.Heavy)
            gain*=PunchContactGain;
        PlayBoxSound(kind,gain,pitch);
    }

    private void PlayLabMovement(USoundBase cue,float gain,float pitch=1)
    {
        float scale=1f-.67f*(float)RampLab(movementDuck,0,.135);
        var sound=UGameplayStatics.SpawnSound2D(cue,gain*scale,pitch);
        movementSounds.RemoveAll(s=>!SystemLibrary.IsValid(s));
        if (sound is not null) movementSounds.Add(sound);
    }
}
