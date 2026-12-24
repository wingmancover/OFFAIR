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
    private bool LabGuardAggressive => opponent.Watch==WatchMode.Chase && opponent.HasSight;

    private void Watch(WatchMode next)
    {
        if (opponent.Watch==next && opponent.Alert==next.ToString()) return;
        opponent.Watch = next;
        opponent.Alert = next.ToString();
        opponent.Blocked = opponent.SearchAge = 0;
        if (next==WatchMode.Search) opponent.SearchYaw = labSentry!.ActorRotation.Yaw;
    }

    private void ResetLabPatrol()
    {
        ClearDuel();
        opponent.GuardTrail.Clear();
        opponent.SightIgnore.Clear();
        opponent.SightIgnore.Add(labSentry!);
        opponent.SightIgnore.Add(player!);
        opponent.Outbound = true;
        opponent.HasSight = opponent.Jogging = false;
        opponent.LastSeen = default;
        opponent.Pause = 1.75;
        opponent.Lost = opponent.SearchYaw = opponent.SearchAge = opponent.Blocked = opponent.Detection = 0;
        Watch(WatchMode.Patrol);
    }

    private bool ClearLabSight(FVector from,FVector to,LabOpponent? target=null) =>
        !SystemLibrary.LineTraceByChannel(from,to,ETraceTypeQuery.TraceTypeQuery1,
            false,(target ?? opponent).SightIgnore,EDrawDebugTrace.None,out _,true);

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
    private void ListenForLabNoise(double radius)
    {
        if (LabArena || !Alive(labSentry) || labSentryDown || ExecutingSentry || opponent.HasSight ||
            labSentry!.ActorHiddenInGame || opponent.Watch==WatchMode.Chase) return;
        var origin=player!.ActorLocation;
        var ear=labSentry.ActorLocation+new FVector(0,0,145);
        if ((ear-origin).Length()>radius || !ClearLabSight(ear,origin)) return;
        opponent.LastSeen=new FVector(origin.X,origin.Y,labSentryPost.Z);
        opponent.Lost=0;
        Watch(WatchMode.Investigate);
    }

    private void AlertLabImpact(FVector incoming)
    {
        if (LabArena || labSentryDown || ExecutingSentry) return;
        opponent.Detection = Math.Max(opponent.Detection,.78f);
        if (opponent.HasSight) return;
        incoming.Z = 0;
        if (incoming.Length()<.01) return;
        opponent.LastSeen = labSentry!.ActorLocation-FVector.Normalize(incoming)*250;
        opponent.Lost = 0;
        Watch(WatchMode.Investigate);
    }

    private void RememberLabStep(FVector start)
    {
        if (opponent.GuardTrail.Count>0 && (opponent.GuardTrail[^1]-start).Length()<=85) return;
        // Closing a loop around the player should not make the return trip retrace every lap.
        int revisit = opponent.GuardTrail.FindIndex(p => (p-start).Length()<36);
        if (revisit>=0) opponent.GuardTrail.RemoveRange(revisit,opponent.GuardTrail.Count-revisit);
        opponent.GuardTrail.Add(start);
    }

    private void UpdateLabDetection(FVector body,double delta)
    {
        double exposure = LabExposure(body,out double distance);
        // A sentry protects the deck. Beyond its post it searches the last
        // confirmed point instead of following the player across the level.
        var fromPost=body-labSentryPost;
        fromPost.Z=0;
        if (AdaptiveGuard && fromPost.Length()>PostRadius) exposure=0;
        opponent.HasSight = exposure>0;
        if (opponent.HasSight)
        {
            opponent.Lost = 0;
            opponent.LastSeen = new FVector(body.X,body.Y,labSentryPost.Z);
            // Seconds to confirm a fully visible, standing target straight ahead.
            double seconds = .31+.001*distance+.0000012*distance*distance;
            opponent.Detection = (float)Math.Min(1,opponent.Detection+delta*exposure/seconds);
            Watch(opponent.Detection>=1 ? WatchMode.Chase : WatchMode.Suspicious);
        }
        else
        {
            opponent.Lost += delta;
            if (opponent.Watch==WatchMode.Chase) Watch(WatchMode.Investigate);
            if (opponent.Watch==WatchMode.Suspicious && opponent.Lost>.32)
                Watch(opponent.Detection>=.45f ? WatchMode.Investigate : WatchMode.Return);
            if (opponent.Lost>.32)
            {
                double decay = opponent.Watch is WatchMode.Investigate or WatchMode.Search ? .17 : .48;
                opponent.Detection = (float)Math.Max(0,opponent.Detection-delta*decay);
            }
        }
    }

    private void TickLabPatrol(double delta)
    {
        if (!Alive(labSentry) || labSentry!.ActorHiddenInGame || labSentryDown || ExecutingSentry
            || LabSettingsOpen || labCounterStrike && labStrikeSide!=0 && (Focused || !clashFinish)) return;
        // During a red finisher the other guards keep their footwork, just
        // as in the white chain. UpdateLabPatrols holds all attack turns.
        var guard = labSentry!;
        var body = player!.ActorLocation;
        if (LabArena && !ArenaLive) return;
        if (!LabArena) UpdateLabDetection(body,delta);
        if (AdaptiveGuard && LabGuardAggressive) ObserveOpponent(delta);
        // Attack and hit clips own the mesh until they finish.
        if (opponent.Flinch>0 || opponent.PunchSide!=0 || LabWeak) return;
        if (opponent.Tactic!=Duel.None && (!AdaptiveGuard || !LabGuardAggressive))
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
            Turn(yaw,opponent.Watch==WatchMode.Patrol ? 136 : 275);
            if (gap<=stop+.5) return true;
            if (speed==0 || Math.Abs(Math.IEEERemainder(yaw-guard.ActorRotation.Yaw,360))>12) return false;
            var next = start+to*(Math.Min(gap-stop,speed*delta)/gap);
            var separation = body-next;
            separation.Z = 0;
            if ((separation.Length()<79 && Math.Abs(body.Z-next.Z)<150 && FVector.Dot(separation,next-start)>0)
                || !CanStepLabGuard(start,next))
            {
                opponent.Blocked += delta;
                return false;
            }
            if (opponent.Watch is WatchMode.Chase or WatchMode.Investigate) RememberLabStep(start);
            guard.SetActorLocation(next,false,out _,true);
            opponent.Blocked = 0;
            moving = true;
            running = speed>WalkSpeed;
            return false;
        }

        switch (opponent.Watch)
        {
            case WatchMode.Patrol:
                if (opponent.Pause>0) { opponent.Pause -= delta; break; }
                var route=opponent.Slot switch
                {
                    1=>new FVector(440,90,0), 2=>new FVector(340,-65,0), _=>new FVector(620,350,0)
                };
                var end = labSentryPost+route*(opponent.Outbound ? 1 : -.75);
                if (Approach(end,1,WalkSpeed) || opponent.Blocked>.55)
                {
                    opponent.Outbound = !opponent.Outbound;
                    opponent.Pause = 1.05;
                    opponent.Blocked = 0;
                }
                break;
            case WatchMode.Suspicious:
                Approach(opponent.LastSeen,0,0);
                break;
            case WatchMode.Chase:
                var offset=opponent.LastSeen-start;
                double gap=offset.Length();
                if (AdaptiveGuard && YieldApproach())
                {
                    Turn(MathLibrary.MakeRotFromX(offset).Yaw-90,235);
                    opponent.Closing=false;
                    ShowStep(Footwork.Ready,leadAge);
                    return;
                }
                if (AdaptiveGuard && gap>1 && (opponent==wingGuard || opponent==outerGuard || LabArena && opponent!=leadGuard))
                {
                    Turn(MathLibrary.MakeRotFromX(offset).Yaw-90,235);
                    if (HoldFormation(delta,offset,gap)) return;
                }
                if (AdaptiveGuard && gap>1 && gap<=DuelRange)
                {
                    Turn(MathLibrary.MakeRotFromX(offset).Yaw-90,opponent.Tactic==Duel.Recover ? 68 : 164);
                    TickDuel(delta,offset,gap);
                    return;
                }
                if (opponent.Tactic!=Duel.None) ClearDuel();
                double speed=AdaptiveGuard
                    ? WalkSpeed+(ChaseSpeed-WalkSpeed)*RampLab(gap,DuelRange,DuelRange+155)
                    : ChaseSpeed;
                // A scripted drill at a valid mark should spend its approach
                // during the attack, not sneak in a frame of sprint beforehand.
                double stop=AdaptiveGuard ? StandOff : CanStartLabStep(offset) ? gap : 112;
                Approach(opponent.LastSeen,stop,speed);
                break;
            case WatchMode.Investigate:
                opponent.SearchAge += delta;
                if (Approach(opponent.LastSeen,45,WalkSpeed) || opponent.Blocked>.55 || opponent.SearchAge>5)
                    Watch(WatchMode.Search);
                break;
            case WatchMode.Search:
                opponent.SearchAge += delta;
                Turn(opponent.SearchYaw+61*Math.Sin(Math.Tau*opponent.SearchAge/SearchSeconds),130);
                if (opponent.SearchAge>=SearchSeconds) Watch(WatchMode.Return);
                break;
            case WatchMode.Return:
                if (opponent.GuardTrail.Count==0)
                {
                    opponent.Pause = .42;
                    Watch(WatchMode.Patrol);
                }
                else if (Approach(opponent.GuardTrail[^1],3,WalkSpeed) || opponent.Blocked>.75)
                {
                    opponent.GuardTrail.RemoveAt(opponent.GuardTrail.Count-1);
                    opponent.Blocked = 0;
                }
                break;
        }
        if (moving==opponent.Closing && (!moving || running==opponent.Jogging)) return;
        opponent.Closing = moving;
        opponent.Jogging = running;
        if (!moving) { IdleLabSentry(); return; }
        string gait = running ? "Jog" : "Walk";
        string clip = $"MF_Unarmed_{gait}_Fwd";
        labManny!.PlayAnimation(StaticLoadObject<UAnimSequence>(
            $"/Game/Characters/Mannequins/Anims/Unarmed/{gait}/{clip}.{clip}"),true);
    }

    private bool CanStepLabGuard(FVector start,FVector next)
    {
        if (Crowded(next,start)) return false;
        var rise = new FVector(0,0,89);
        if (SystemLibrary.CapsuleTraceByChannel(start+rise,next+rise,36,85,ETraceTypeQuery.TraceTypeQuery1,
            false,opponent.SightIgnore,EDrawDebugTrace.None,out _,true)) return false;
        return SystemLibrary.LineTraceByChannel(next+new FVector(0,0,16),next-new FVector(0,0,12),
            ETraceTypeQuery.TraceTypeQuery1,false,opponent.SightIgnore,EDrawDebugTrace.None,out var hit,true)
            && hit.ImpactNormal.Z>.7 && Math.Abs(hit.ImpactPoint.Z-labSentryPost.Z)<5;
    }

    internal bool LabEye(out FVector anchor,out bool searching,out bool hostile)
    {
        anchor = default;
        searching = opponent.Watch is WatchMode.Investigate or WatchMode.Search;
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
        float fill = stage.CurrentDetection;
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
