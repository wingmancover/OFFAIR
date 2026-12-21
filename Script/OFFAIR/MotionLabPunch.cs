using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private bool labHideAttackText;
    private double labGuardStun;
    private const double GuardStunTime=.40;
    private bool LabDazed => labGuardStun>0;
    internal float LabStagger => (float)(labGuardStun/GuardStunTime);

    // Own one move lock only. Looking around and resetting remain available.
    private void SetLabGuardStun(double seconds)
    {
        if (LabDazed != (seconds>0) && Alive(controller)) controller!.IgnoreMoveInput = seconds>0;
        labGuardStun = seconds;
        if (seconds<=0) return;
        player!.CharacterMovement.StopMovementImmediately();
        player.StopJumping();
        labBlockButton.ConsumeHold();
        labWaitForAimUp = labAimButton.Held;
        CancelLabSignal();
    }

    private void ResolveLabPunch(bool exposed,bool facing,FVector toBody)
    {
        if (!exposed) return;
        if (facing && slipAge<SlipWindow)
        {
            labContact=GuardContact.Slipped;
            chainLimit=labBeat+1;
            // Contact is consumed once. Follow-ups require a new attack edge.
            counterLeft=.44;
            slipAge=Math.Max(slipAge,.082);
            if (slipAge<=.16)
            {
                normalSpeed=UGameplayStatics.GlobalTimeDilation;
                UGameplayStatics.SetGlobalTimeDilation(normalSpeed*.52f);
                slipSpeed=UGameplayStatics.GlobalTimeDilation;
                slowLeft=.15;
            }
            if (labStepCue?.Value is { } cue) UGameplayStatics.SpawnSound2D(cue,.55f,1.17f);
            return;
        }

        labContact=GuardContact.Hit;
        ClearLabSlip();
        bool heavy=CurrentBeat.Heavy;
        if (heavy)
        {
            labStrikeSide=0;
            labCounterStrike=false;
            labReadyTime=0;
            SetLabGuardStun(GuardStunTime);
            bodyMotion?.Impulse(1.1);
        }
        player!.LaunchCharacter(FVector.Normalize(toBody)*(heavy ? 530 : 260),true,false);
        StartLabImpact(heavy ? LabImpact.Break : LabImpact.Hurt,labPunchSide);
        float before=Health;
        int attempt=AttemptId;
        ApplyRegionDamage(heavy ? 28 : 18,attempt);
        if (attempt==AttemptId && Health>0 && Health<before) RecordLabInjury(-toBody,heavy);
    }
}
