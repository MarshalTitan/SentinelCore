using System.Numerics;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("SentinelCore.UI.Tests")]

namespace SentinelCore.Navigation;

internal readonly record struct ObstacleActor(bool Safe, bool Busy, bool Mounted, bool Airborne, bool CanFly);
internal enum ObstacleAction { Mount, TakeOff, Dismount }
internal interface IObstaclePilot
{
    ObstacleActor Read();
    bool Request(ObstacleAction action, MtrPreferences travel);
}

public sealed partial class MtrNavigation
{
    internal IObstaclePilot? Pilot { get; set; }
    public bool RecoveringObstacle => obstacle != null;
    public bool ObstacleBlocked => Error == ExhaustedMessage;
    private const string ExhaustedMessage = "Obstacle recovery exhausted";
    private Bypass? obstacle;

    private enum Leg { Search, Walk, Launch, Fly, Descend, Dismount }

    // Keep the original Request, waypoint suffix, sequence and movement lease.
    // Only replace the provider's active leg. All IPC is initiated on the
    // framework thread and a cancelled calculation cannot dispatch movement.
    private sealed class Bypass(Vector3 from, Request request, long now)
    {
        internal GroundDetour Search = new(from,request.Target!.Value,[..request.Points]);
        internal Leg Leg;
        internal long Started = now;
        internal long Since = now;
        internal Vector3 Floor;
        internal Vector3 Last = from;
        internal long Progress = now;
        internal int Attempts;
        internal long Next;
        internal ObstacleAction? Action;
        internal bool Sent;
        internal Task<List<Vector3>>? Query;
        private CancellationTokenSource? source;

        internal void Plan(MtrNavigation nav, Vector3 start, Vector3 target, bool fly)
        {
            source = new(TimeSpan.FromSeconds(12));
            Query = nav.Calculate(start,target,fly,source.Token);
            Observe(Query);
        }
        internal void Cancel()
        {
            source?.Cancel();
            source?.Dispose();
            source = null;
            Query = null;
        }
        internal void Enter(Leg leg,long time,Vector3 current)
        {
            Leg = leg;
            Since = Progress = time;
            Last = current;
            Sent = false;
            Attempts = 0;
            Next = 0;
        }
        internal bool Stalled(Vector3 p,long time)
        {
            if (Vector3.DistanceSquared(Last,p)>=.36f) { Last=p; Progress=time; }
            return time-Progress>=2800;
        }
    }

    private bool RecoveryEnabled => TravelPolicy.CanReplay(Optimization,preferences,true,true,0);
    private bool BeginObstacle(long now, Vector3 p)
    {
        if (route is not { Local:true, Fly:false, Obstacles:true, Target:{} goal } request ||
            !RecoveryEnabled || !lease.Held || Pilot==null || Paused || !IsReady ||
            Vector2.DistanceSquared(new(p.X,p.Z),new(goal.X,goal.Z))<4f) return false;
        try
        {
            if (!Pilot.Read().Safe || ForeignWorkflow()) return false;
            if (!StopCurrentLeg()) { Fail("Stop unavailable"); return true; }
            obstacle = new(p,request,now);
            recoveries++;
            eta = pathDistance = null;
            Report("GroundDetourSearch");
        }
        catch { Fail("Recovery unavailable"); }
        return true;
    }

    private void EndObstacle(string code)
    {
        Report(code);
        Error = ExhaustedMessage;
        if (route?.Replay == true) Fail(Error);
        else Finish(false); // Specialist decides whether to pause or re-evaluate.
    }

    private static bool ClearOfExclusion(Request req, Vector3 p, IEnumerable<Vector3> path)
    {
        if (req.Avoid is not { } center || req.AvoidRadius<=0) return true;
        foreach (var step in path)
        {
            if (!Clear(p,step,center,req.AvoidRadius)) return false;
            p=step;
        }
        return true;
    }

    private void SendLeg(Bypass b,List<Vector3> path,bool fly)
    {
        if (busy || Read<bool>("IsPathing") || Read<bool>("IsMoving") || !Read<bool>("IsReady"))
        {
            EndObstacle("OwnershipConflict");
            return;
        }
        active = pi.GetIpcSubscriber<Vector3[],bool,Task>(Prefix+"MoveAlongPath")
            .InvokeFunc(path.ToArray(),fly);
        Observe(active);
        b.Sent = true;
    }

    private bool CanHop(Request request,ObstacleActor actor) =>
        request.FlightFallback && actor.CanFly && CanFly && Optimization.FlyOverObstacles &&
        (!Optimization.Enabled || Optimization.PreferFlight) &&
        preferences.UseMount!=false && preferences.UseFlight!=false && preferences.LandAndDismount!=false &&
        (actor.Mounted || preferences.UseMountRoulette!=false || preferences.MountId is >0);

    private void TickObstacle(long now,Vector3 p,Request req)
    {
        var b=obstacle!;
        try
        {
            if (Paused || !lease.Held || ForeignWorkflow() || req.Zone!=zone || !RecoveryEnabled ||
                Pilot==null || now-b.Started>90000)
            {
                EndObstacle("ObstacleBlocked");
                return;
            }
            var actor=Pilot.Read();
            if (!actor.Safe) { EndObstacle("ObstacleInterrupted"); return; }
            if (actor.Busy) return;
            if (busy && !Read<bool>("IsPathingForCaller")) { EndObstacle("OwnershipConflict"); return; }
            var goal=req.Target!.Value;
            distance=Vector3.Distance(p,goal);
            if (b.Leg is Leg.Search or Leg.Walk)
            {
                if (actor.Airborne) { EndObstacle("UnexpectedFlight"); return; }
                if (distance<=req.Radius) { Finish(true); return; }
                if (b.Leg==Leg.Walk)
                {
                    if (active!.IsCanceled) { EndObstacle("UnexpectedCancellation"); return; }
                    if (!active.IsCompleted && !b.Stalled(p,now) && now-b.Since<30000) return;
                    if (!StopCurrentLeg()) { Fail("Stop unavailable"); return; }
                    if (!b.Search.Near(p)) b.Search=new(p,goal,[..req.Points]);
                    b.Enter(Leg.Search,now,p);
                    return;
                }
                if (busy) return;
                if (!b.Search.Near(p)) { EndObstacle("StartPositionChanged"); return; }
                if (retries<Math.Min(preferences.MaxRetries,2) && now-b.Since<18000 &&
                    (b.Query!=null || !b.Search.Exhausted))
                {
                    SearchSides(b,req,p,goal,now);
                    return;
                }
                b.Cancel();
                if (!CanHop(req,actor) || Landing(goal,2f) is not { } floor ||
                    Vector3.DistanceSquared(floor,goal)>4 || !ClearOfExclusion(req,floor,[floor]))
                {
                    EndObstacle("ObstacleBlocked");
                    return;
                }
                b.Floor=floor;
                b.Enter(Leg.Launch,now,p);
                Report("ObstacleFlightRequested");
            }
            FlyOver(b,req,p,actor,now);
        }
        catch { EndObstacle("ObstacleProviderError"); }
    }

    private void SearchSides(Bypass b, Request req, Vector3 p, Vector3 goal,long now)
    {
        var search=b.Search;
        if (b.Query==null)
        {
            if (search.TrySide(this,p)) b.Plan(this,p,search.Via,false);
            return;
        }
        if (!b.Query.IsCompleted) return;
        var leg=b.Query.IsCompletedSuccessfully ? b.Query.Result : null;
        b.Cancel();
        if (!search.Returning)
        {
            if (search.AcceptOutward(p,leg)) b.Plan(this,search.Via,goal,false);
            return;
        }
        var path=search.Join(leg,goal);
        if (path==null || Vector3.Distance(path[^1],goal)>req.Radius || !ClearOfExclusion(req,p,path)) return;
        // A workflow may be more restrictive than the provider. Pass a copy to
        // keep the validated endpoints and exclusion checks intact.
        if (req.ValidateDetour!=null && !req.ValidateDetour(p,[..path])) return;
        retries++;
        b.Enter(Leg.Walk,now,p);
        SendLeg(b,path,false);
        if (b.Sent) Report("GroundDetourStarted");
    }

    private void FlyOver(Bypass b,Request req,Vector3 p,ObstacleActor actor,long now)
    {
        if (now-b.Since>(b.Leg==Leg.Fly?45000:12000)) { EndObstacle("ObstacleTimeout"); return; }
        if (b.Leg==Leg.Launch)
        {
            if (!CanHop(req,actor)) { EndObstacle("ObstacleFlightDisabled"); return; }
            if (!actor.Airborne)
            {
                if (!actor.Mounted) Ask(b,ObstacleAction.Mount,now,2,3000);
                else Ask(b,ObstacleAction.TakeOff,now,10,400);
                return;
            }
            b.Enter(Leg.Fly,now,p);
            Report("ObstacleAirborne");
        }
        if (b.Leg==Leg.Fly)
        {
            var above=b.Floor+Vector3.UnitY*7;
            if (!actor.Airborne || (Vector2.DistanceSquared(new(p.X,p.Z),new(above.X,above.Z))<=1.96f &&
                p.Y>=b.Floor.Y-.4f && p.Y<=b.Floor.Y+10))
            {
                b.Cancel();
                if (!StopCurrentLeg()) { Fail("Stop unavailable"); return; }
                b.Enter(actor.Airborne?Leg.Descend:Leg.Dismount,now,p);
                return;
            }
            if (b.Sent)
            {
                if (active!.IsCompleted || b.Stalled(p,now)) EndObstacle("ObstacleFlightStopped");
                return;
            }
            if (busy) return;
            if (b.Query==null) { b.Plan(this,p,above,true); return; }
            if (!b.Query.IsCompleted) return;
            var path=b.Query.IsCompletedSuccessfully ? b.Query.Result : null;
            b.Cancel();
            if (path==null || Vector3.DistanceSquared(path[^1],above)>1.96f ||
                !ClearOfExclusion(req,p,path)) { EndObstacle("UnsafeFlightPath"); return; }
            SendLeg(b,path,true);
            if (b.Sent) Report("ObstacleFlightStarted");
            return;
        }
        if (b.Leg==Leg.Descend)
        {
            if (!actor.Airborne)
            {
                if (!StopCurrentLeg()) { Fail("Stop unavailable"); return; }
                b.Enter(Leg.Dismount,now,p);
                return;
            }
            if (b.Sent || busy) return;
            var down=b.Floor-Vector3.UnitY*1.2f;
            if (Landable(b.Floor)!=true || Vector2.DistanceSquared(new(p.X,p.Z),new(down.X,down.Z))>2.56f ||
                !ClearOfExclusion(req,p,[down])) { EndObstacle("UnsafeLanding"); return; }
            SendLeg(b,[down],true);
            return;
        }
        if (actor.Airborne || Vector3.DistanceSquared(p,b.Floor)>9) { EndObstacle("LandingFailed"); return; }
        if (actor.Mounted) { Ask(b,ObstacleAction.Dismount,now,2,1500); return; }
        Report("ObstacleFlightLanded");
        // A safe landing is not proof of arrival. The specialist must check
        // interaction range and decide whether a short final walk is required.
        Finish(distance<=req.Radius);
    }

    private void Ask(Bypass b,ObstacleAction action,long now,int limit,int delay)
    {
        if (busy) return;
        if (b.Action!=action) { b.Attempts=0; b.Next=0; b.Action=action; }
        if (now<b.Next) return;
        if (b.Attempts>=limit) { EndObstacle("ObstacleActionTimeout"); return; }
        b.Attempts++;
        b.Next=now+delay;
        bool accepted=Pilot!.Request(action,preferences);
        Report("Obstacle"+action+(accepted?"":"Rejected"));
    }
}
