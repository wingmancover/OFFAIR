using UnrealSharp;
using UnrealSharp.CoreUObject;
using UnrealSharp.Engine;

namespace Offair.Managed;

public partial class ARegionLoopDirector
{
    // The lab uses a skeletal actor, not an AI pawn. Keep all goals on the
    // training deck. Off-route steps are retraced when the search ends.
    private enum WatchMode { Patrol, Suspicious, Chase, Investigate, Search, Return }
    private const double SightRange = 1800, HalfView = 53, WalkSpeed = 138, ChaseSpeed = 350;
    private const double SearchSeconds = 3.6, CrouchExposure = .52;
    private WatchMode labWatch;
    private double labPause, labLost, labSearchYaw, labSearchAge, labBlocked;
    private bool labOutbound, labJogging, labHasSight;
    private FVector labLastSeen;
    private readonly List<FVector> labGuardTrail = new();
    private readonly List<AActor> labSightIgnore = new();
    private bool LabGuardAggressive => labWatch==WatchMode.Chase && labHasSight;

    private void Watch(WatchMode next)
    {
        if (labWatch==next && LabAlert==next.ToString()) return;
        labWatch = next;
        LabAlert = next.ToString();
        labBlocked = labSearchAge = 0;
        if (next==WatchMode.Search) labSearchYaw = labSentry!.ActorRotation.Yaw;
    }

    private void ResetLabPatrol()
    {
        ClearDuel();
        labGuardTrail.Clear();
        labSightIgnore.Clear();
        labSightIgnore.Add(labSentry!);
        labSightIgnore.Add(player!);
        labOutbound = true;
        labHasSight = labJogging = false;
        labLastSeen = default;
        labPause = 1.75;
        labLost = labSearchYaw = labSearchAge = labBlocked = LabDetection = 0;
        Watch(WatchMode.Patrol);
    }

    private bool ClearLabSight(FVector from,FVector to) =>
        !SystemLibrary.LineTraceByChannel(from,to,ETraceTypeQuery.TraceTypeQuery1,
            false,labSightIgnore,EDrawDebugTrace.None,out _,true);

    private FVector LabGuardHead => labManny!.GetSocketLocation("head")+new FVector(0,0,5);

    // Visibility comes from the guard's yaw and the physical body. Looking through
    // another camera never relocates either end of the sight test.
    private double LabExposure(FVector body,out double distance)
    {
        var eye = LabGuardHead;
        var delta = body-eye;
        delta.Z = 0;
        distance = delta.Length();
        if (distance<1 || distance>SightRange) return 0;
        var front = MathLibrary.GetRightVector(labSentry!.ActorRotation);
        double cosine = FVector.Dot(front,delta)/distance;
        if (cosine<Math.Cos(HalfView*Math.PI/180)) return 0;
        double half = player!.CapsuleComponent.ScaledCapsuleHalfHeight;
        bool Visible(double h)
        {
            var point = body+new FVector(0,0,h);
            return Math.Abs(point.Z-eye.Z)<delta.Length()*1.28 && ClearLabSight(eye,point);
        }
        bool head = Visible(half-13), chest = Visible(half*.28);
        if (!head && !chest) return 0;
        double fraction = head && chest ? 1 : .55;
        return fraction*(player.IsCrouched ? CrouchExposure : 1)*(.7+.3*RampLab(cosine,.60,.93));
    }

    // A hit from outside the cone gives a direction to check, not continuous
    // knowledge of a hidden attacker. Normal sight is needed to start a chase.
    // Investigate one sound position. A missed shot does not grant persistent sight.
    private void HearLabNoise(double radius)
    {
        if (!Alive(labSentry) || labSentryDown || ExecutingSentry || labHasSight ||
            labSentry!.ActorHiddenInGame || labWatch==WatchMode.Chase) return;
        var origin=player!.ActorLocation;
        var ear=labSentry.ActorLocation+new FVector(0,0,145);
        if ((ear-origin).Length()>radius || !ClearLabSight(ear,origin)) return;
        labLastSeen=new FVector(origin.X,origin.Y,labSentryPost.Z);
        labLost=0;
        Watch(WatchMode.Investigate);
    }

    private void AlertLabImpact(FVector incoming)
    {
        if (labSentryDown || ExecutingSentry) return;
        LabDetection = Math.Max(LabDetection,.78f);
        if (labHasSight) return;
        incoming.Z = 0;
        if (incoming.Length()<.01) return;
        labLastSeen = labSentry!.ActorLocation-FVector.Normalize(incoming)*250;
        labLost = 0;
        Watch(WatchMode.Investigate);
    }

    private void RememberLabStep(FVector start)
    {
        if (labGuardTrail.Count>0 && (labGuardTrail[^1]-start).Length()<=85) return;
        // Closing a loop around the player should not make the return trip retrace every lap.
        int revisit = labGuardTrail.FindIndex(p => (p-start).Length()<36);
        if (revisit>=0) labGuardTrail.RemoveRange(revisit,labGuardTrail.Count-revisit);
        labGuardTrail.Add(start);
    }

    private void TickLabPatrol(double delta)
    {
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || LabSettingsOpen || labCounterStrike && labStrikeSide!=0) return;
        var guard = labSentry!;
        var body = player!.ActorLocation;
        double exposure = LabExposure(body,out double distance);
        // A sentry protects the deck. Beyond its post it searches the last
        // confirmed point instead of following the player across the level.
        var fromPost=body-labSentryPost;
        fromPost.Z=0;
        if (AdaptiveGuard && fromPost.Length()>PostRadius) exposure=0;
        labHasSight = exposure>0;
        if (labHasSight)
        {
            labLost = 0;
            labLastSeen = new FVector(body.X,body.Y,labSentryPost.Z);
            // Seconds to confirm a fully visible, standing target straight ahead.
            double seconds = .31+.001*distance+.0000012*distance*distance;
            LabDetection = (float)Math.Min(1,LabDetection+delta*exposure/seconds);
            Watch(LabDetection>=1 ? WatchMode.Chase : WatchMode.Suspicious);
        }
        else
        {
            labLost += delta;
            if (labWatch==WatchMode.Chase) Watch(WatchMode.Investigate);
            if (labWatch==WatchMode.Suspicious && labLost>.32)
                Watch(LabDetection>=.45f ? WatchMode.Investigate : WatchMode.Return);
            if (labLost>.32)
            {
                double decay = labWatch is WatchMode.Investigate or WatchMode.Search ? .17 : .48;
                LabDetection = (float)Math.Max(0,LabDetection-delta*decay);
            }
        }
        if (AdaptiveGuard && LabGuardAggressive) ObserveOpponent(delta);
        // Attack and hit clips own the mesh until they finish.
        if (labFlinch>0 || labPunchSide!=0 || LabWeak) return;
        if (duel!=Duel.None && (!AdaptiveGuard || !LabGuardAggressive))
        {
            ClearDuel();
            IdleLabSentry();
        }
        var start = guard.ActorLocation;
        bool moving = false, running = false;
        void Turn(double yaw,double speed)
        {
            var pose = guard.ActorRotation;
            pose.Yaw += Math.Clamp(Math.IEEERemainder(yaw-pose.Yaw,360),-speed*delta,speed*delta);
            guard.SetActorRotation(pose,false);
        }
        bool Approach(FVector goal,double stop,double speed)
        {
            var to = goal-start;
            to.Z = 0;
            double gap = to.Length();
            if (gap<.5) return true;
            double yaw = MathLibrary.MakeRotFromX(to).Yaw-90;
            Turn(yaw,labWatch==WatchMode.Patrol ? 136 : 275);
            if (gap<=stop+.5) return true;
            if (speed==0 || Math.Abs(Math.IEEERemainder(yaw-guard.ActorRotation.Yaw,360))>12) return false;
            var next = start+to*(Math.Min(gap-stop,speed*delta)/gap);
            var separation = body-next;
            separation.Z = 0;
            if ((separation.Length()<79 && Math.Abs(body.Z-next.Z)<150 && FVector.Dot(separation,next-start)>0)
                || !CanStepLabGuard(start,next))
            {
                labBlocked += delta;
                return false;
            }
            if (labWatch is WatchMode.Chase or WatchMode.Investigate) RememberLabStep(start);
            guard.SetActorLocation(next,false,out _,true);
            labBlocked = 0;
            moving = true;
            running = speed>WalkSpeed;
            return false;
        }

        switch (labWatch)
        {
            case WatchMode.Patrol:
                if (labPause>0) { labPause -= delta; break; }
                var end = labSentryPost+new FVector(620,350,0)*(labOutbound ? 1 : -.75);
                if (Approach(end,1,WalkSpeed) || labBlocked>.55)
                {
                    labOutbound = !labOutbound;
                    labPause = 1.05;
                    labBlocked = 0;
                }
                break;
            case WatchMode.Suspicious:
                Approach(labLastSeen,0,0);
                break;
            case WatchMode.Chase:
                var offset=labLastSeen-start;
                double gap=offset.Length();
                if (AdaptiveGuard && gap>1 && gap<=DuelRange)
                {
                    Turn(MathLibrary.MakeRotFromX(offset).Yaw-90,duel==Duel.Recover ? 68 : 164);
                    TickDuel(delta,offset,gap);
                    return;
                }
                if (duel!=Duel.None) ClearDuel();
                double speed=AdaptiveGuard
                    ? WalkSpeed+(ChaseSpeed-WalkSpeed)*RampLab(gap,DuelRange,DuelRange+155)
                    : ChaseSpeed;
                // A scripted drill at a valid mark should spend its approach
                // during the attack, not sneak in a frame of sprint beforehand.
                double stop=AdaptiveGuard ? StandOff : CanStartLabStep(offset) ? gap : 112;
                Approach(labLastSeen,stop,speed);
                break;
            case WatchMode.Investigate:
                labSearchAge += delta;
                if (Approach(labLastSeen,45,WalkSpeed) || labBlocked>.55 || labSearchAge>5)
                    Watch(WatchMode.Search);
                break;
            case WatchMode.Search:
                labSearchAge += delta;
                Turn(labSearchYaw+61*Math.Sin(Math.Tau*labSearchAge/SearchSeconds),130);
                if (labSearchAge>=SearchSeconds) Watch(WatchMode.Return);
                break;
            case WatchMode.Return:
                if (labGuardTrail.Count==0)
                {
                    labPause = .42;
                    Watch(WatchMode.Patrol);
                }
                else if (Approach(labGuardTrail[^1],3,WalkSpeed) || labBlocked>.75)
                {
                    labGuardTrail.RemoveAt(labGuardTrail.Count-1);
                    labBlocked = 0;
                }
                break;
        }
        if (moving==labClosing && (!moving || running==labJogging)) return;
        labClosing = moving;
        labJogging = running;
        if (!moving) { IdleLabSentry(); return; }
        string gait = running ? "Jog" : "Walk";
        string clip = $"MF_Unarmed_{gait}_Fwd";
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Unarmed/{gait}/{clip}.{clip}"),true);
    }

    private bool CanStepLabGuard(FVector start,FVector next)
    {
        var rise = new FVector(0,0,89);
        if (SystemLibrary.CapsuleTraceByChannel(start+rise,next+rise,36,85,ETraceTypeQuery.TraceTypeQuery1,
            false,labSightIgnore,EDrawDebugTrace.None,out _,true)) return false;
        return SystemLibrary.LineTraceByChannel(next+new FVector(0,0,16),next-new FVector(0,0,12),
            ETraceTypeQuery.TraceTypeQuery1,false,labSightIgnore,EDrawDebugTrace.None,out var hit,true)
            && hit.ImpactNormal.Z>.7 && Math.Abs(hit.ImpactPoint.Z-labSentryPost.Z)<5;
    }

    internal bool LabEye(out FVector anchor,out bool searching,out bool hostile)
    {
        anchor = default;
        searching = labWatch is WatchMode.Investigate or WatchMode.Search;
        hostile = LabGuardAggressive;
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown
            || ExecutingSentry || !Alive(controller) || labManny is null) return false;
        var head = LabGuardHead;
        controller!.GetPlayerViewPoint(out var eye,out var view);
        if (FVector.Dot(head-eye,MathLibrary.GetForwardVector(view))<=0 || (head-eye).Length()>2600
            || !ClearLabSight(eye,head)) return false;
        anchor = head+new FVector(0,0,20);
        return true;
    }
}

public partial class ARegionHUD
{
    private void DrawLabEye(ARegionLoopDirector stage)
    {
        if (!stage.LabEye(out var anchor,out bool searching,out bool hostile)) return;
        var projected = Project(anchor,true);
        float x = (float)projected.X/unit, y = (float)projected.Y/unit-24;
        if (x<45 || x>viewW-45 || y<25 || y>viewH-65) return;
        float fill = stage.LabDetection;
        var ink = hostile ? new FLinearColor(1,.075f,.038f,1)
            : searching || fill>.01f ? amber : white;
        // Outline the eye against both the lit floor and the dark wall.
        // Widen the lids with suspicion. The scanning pupil remains distinct
        // from a confirmed target even when the meter is still nearly full.
        float width = 22+fill*4, height = 8+fill*5;
        float sweep = searching ? MathF.Sin(stage.LabSignalPhase*MathF.Tau)*8 : 0;
        for (int pass=0;pass<2;pass++)
        {
            var pen = pass==0 ? shadow : ink;
            float weight = pass==0 ? 8 : 3.5f;
            float a=x-width, b=0;
            for(int i=1;i<=16;i++)
            {
                float t=i/8f-1, next=x+width*t, h=height*(1-t*t);
                if (pass==0) Box(a,y-h,2*width/16+1,h*2,shadow);
                Stroke(a,y-b,next,y-h,pen,weight);
                Stroke(a,y+b,next,y+h,pen,weight);
                a=next;
                b=h;
            }
        }
        Dot(x+sweep,y,5+3*fill,ink);
        Dot(x+sweep,y,2+1.7f*fill,black);
        Dot(x+sweep+1.8f,y-2,1.5f,white);
        if (fill<=0 && !searching) return;
        Box(x-39,y+19,78,9,shadow);
        Box(x-37,y+21,74,5,new FLinearColor(.15f,.15f,.15f,1));
        if (fill>0) Box(x-37,y+21,74*fill,5,ink);
        if (hostile)
        {
            Stroke(x,y-32,x,y-21,shadow,9);
            Stroke(x,y-32,x,y-23,ink,5);
        }
    }
}
