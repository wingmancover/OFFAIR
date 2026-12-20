using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // Across combinations, not across lives. Only actual blocks load the arms.
    private double labPressure, labPressureRest, labCompression, labYield;
    private FVector labYieldAxis;
    private void ResetLabPressure()
    {
        labPressure=labPressureRest=labCompression=labYield=0;
        labYieldAxis=default;
        labBreakerDue=false;
    }

    private void TakeLabBlock(FVector away)
    {
        labPressure=Math.Min(4,labPressure+1);
        labPressureRest=.55;
        // Keep the earned heavy through recovery even if the player lets go.
        if (AdaptiveGuard && labPressure>=2)
        {
            // Queue the heavy for the next exchange. Blocking two jabs must
            // leave the third beat available for its longer deflection.
            labBreakerDue=true;
        }
        labCompression=(labPressure-1)/3;
        // Centimetres of swept, horizontal displacement. Do not carry blocked
        // displacement past a wall, or add to launch velocity on a later frame.
        labYield=1.2+7.8*labCompression;
        labYieldAxis=FVector.Normalize(away);
    }

    private void EaseLabPressure(int amount=2)
    {
        labPressure=Math.Max(0,labPressure-amount);
        labYield=labCompression=0;
    }

    private void TickLabPressure(double dt)
    {
        if (labSentryDown || !Alive(labSentry) || RemoteActive || ExecutingSentry)
        {
            ResetLabPressure();
            return;
        }
        labPressureRest=Math.Max(0,labPressureRest-dt);
        if (labPressureRest<=0 && (!labBlockButton.Held || !LabGuardAggressive))
            labPressure=Math.Max(0,labPressure-dt*1.45);
        if (labYield<=0) return;
        if (labImpact!=LabImpact.Block || labBlockBeat<=0 || player!.CharacterMovement.IsFalling())
        {
            labYield=0;
            return;
        }
        double step=Math.Min(labYield,(1.2+7.8*labCompression)*dt/.12);
        var origin=player.ActorLocation;
        player.SetActorLocation(origin+labYieldAxis*step,true,out var hit,false);
        labYield=hit.BlockingHit ? 0 : labYield-step;
    }

    private void PlayLabRecoil(string clip,double duration)
    {
        labClashReturning=false;
        labFlinch=labFlinchDuration=duration;
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Death/{clip}.{clip}"),false);
        labManny.Stop();
        labManny.SetPosition(0,false);
    }
}
