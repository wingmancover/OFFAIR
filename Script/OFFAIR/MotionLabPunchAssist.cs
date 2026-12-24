using UnrealSharp;
using UnrealSharp.Core;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    private const double PunchAssistReach=242, PunchStepLimit=68, PunchSpacing=139;

    // A charged palm closes to cheek range on release. Preserve the normal
    // jab and occupied-hand budgets. Counters have their own committed step.
    private const double SlapReach=268, SlapStepLimit=105, SlapSpacing=118;
    private bool SlapReady => chargedSlap && FistLoaded;

    // A red opener can start beyond our usual acquisition radius. Keep the same
    // step budget and contact test as a jab. Armour is resolved after damage.
    private double GuardAssistReach => SlapReady ? SlapReach : HammerWinding ? HeavyStepReach : PunchAssistReach;
    private double GroundPunchReach => arenaBag is null && WindingUp ? InterceptReach : FistReach;

    // One budget per released punch. Never acquire a second target mid-swing.
    private struct PunchAssist
    {
        public LabOpponent? Target;
        public double Release, Travel, Turn, LastYaw;
        public bool Tried;
    }
    private PunchAssist punchAssist;

    private void StepIntoPunch(double previous,ref bool reachable,ref FVector toBody)
    {
        if (previous>=LabStrikeContact || labCounterStrike || LabAirStrike) return;
        ref var step=ref punchAssist;
        bool acquire=!step.Tried;
        step.Tried=true;
        var target=PunchTarget;
        if (!acquire && step.Target!=target) { step.Target=null; return; }
        var pawn=player!;
        var view=controller!.ControlRotation;
        var guard=target.Actor;
        step.Target=null;
        if (!Alive(guard) || guard!.ActorHiddenInGame || target.Down || pawn.CharacterMovement.IsFalling()
            || LabMoveIntent().X<-.15 || labDodgeMoving || LabDazed || lockTurnLeft>0
            || (arenaBag is null && opponent.Tactic==Duel.Slip)
            || (!acquire && Math.Abs(Math.IEEERemainder(view.Yaw-step.LastYaw,360))>3.5 && !LabTargetLocked))
            return;

        var gap=guard.ActorLocation-pawn.ActorLocation;
        if (-gap.Z is <=35 or >=145) return;
        gap.Z=0;
        double distance=gap.Length();
        bool slap=chargedSlap && powerFist;
        double spacing=slap ? SlapSpacing : PunchSpacing;
        if (distance<1 || distance>(slap ? SlapReach : arenaBag is null ? GuardAssistReach : PunchAssistReach)) return;
        var chest=arenaBag is null ? LockChest : guard.ActorLocation+new FVector(0,0,146);
        var eye=bodyEye!.GetSocketLocation(default);
        var aim=MathLibrary.FindLookAtRotation(eye,chest);
        double yaw=Math.IEEERemainder(aim.Yaw-view.Yaw,360);
        if (Math.Abs(yaw)>(slap ? 34 : 30) || Math.Abs(Math.IEEERemainder(aim.Pitch-view.Pitch,360))>27
            || !ClearLabSight(eye,chest,target) || !ClearLabSight(chest,pawn.ActorLocation,target)) return;

        if (acquire)
        {
            step.Release=previous;
            step.Travel=Math.Clamp(distance-spacing,0,slap ? SlapStepLimit : PunchStepLimit);
            step.Turn=slap ? Math.Clamp(yaw*.88,-17,17) : Math.Clamp(yaw*.66,-9,9);
        }
        double progress=RampLab(labStrikeAge,step.Release,LabStrikeContact)
            -RampLab(previous,step.Release,LabStrikeContact);
        double stride=Math.Min(step.Travel*progress,distance-spacing);
        if (stride>0)
        {
            // Use the same deck limits as a dodge. A blocked sweep discards the
            // rest of this step. The actual distance still decides the hit.
            var axis=gap/distance;
            var up=new FVector(0,0,1);
            for (;stride>0;stride-=10)
            {
                var next=pawn.ActorLocation+axis*Math.Min(10,stride);
                var foot=next-up*pawn.CapsuleComponent.ScaledCapsuleHalfHeight;
                if (!SystemLibrary.LineTraceByChannel(foot+up*12,foot-up*13,ETraceTypeQuery.TraceTypeQuery1,
                    false,target.SightIgnore,EDrawDebugTrace.None,out var floor,true) || floor.ImpactNormal.Z<.7)
                {
                    step.Travel=0;
                    break;
                }
                pawn.SetActorLocation(next,true,out var hit,false);
                if (hit.BlockingHit) { step.Travel=0; break; }
            }
            var offset=pawn.ActorLocation-guard.ActorLocation;
            offset.Z=0;
            double actual=offset.Length();
            if (arenaBag is null) toBody=offset;
            reachable=actual>1 && actual<GroundPunchReach
                && ClearLabSight(chest,pawn.ActorLocation,target);
        }
        if (!LabTargetLocked && Math.Abs(yaw)>1 && step.Turn*yaw>0)
        {
            view.Yaw+=Math.CopySign(Math.Min(Math.Abs(yaw),Math.Abs(step.Turn)*progress),yaw);
            controller.ControlRotation=view;
        }
        step.LastYaw=view.Yaw;
        if (labStrikeAge<LabStrikeContact) step.Target=target;
    }
}
