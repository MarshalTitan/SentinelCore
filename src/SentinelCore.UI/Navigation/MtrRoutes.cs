using System.Numerics;

namespace SentinelCore.Navigation;

public sealed partial class MtrNavigation
{
    private sealed record Request(string Mode, string Label, Vector3? Target, float Radius, bool Fly,
        Vector3[] Points, Func<Task> Dispatch, uint Zone, bool Local = true, bool Replay = false,
        bool Obstacles = false, bool FlightFallback = false, Vector3? Avoid = null, float AvoidRadius = 0,
        Func<Vector3,List<Vector3>,bool>? ValidateDetour = null);
    private Request? route, saved;
    private Task? active, stopping;
    private readonly List<Vector3> remaining = [];
    private long started, lastProgress, retryAt, lastStop, nextStart;
    private int retries;
    private string previousDestination = "";
    public bool AllowReplay { get; set; } = true;
    private float? distance, eta;
    private float best, tailDistance;
    private Vector3 origin;
    private DateTimeOffset? lastSuccess;

    private bool ForeignWorkflow()
    {
        if (SentinelActivityLease.CurrentOwner is not {Length:>0} owner || owner==plugin) return false;
        Report("OwnershipConflict");
        return true;
    }

    public bool Reserve(string workflow)
    {
        if (disposed || previewOnly || Paused || stopping != null) return false;
        if (ManualInput(Environment.TickCount64) || ForeignWorkflow()) return false;
        if (!lease.Held && (busy || !lease.Acquire())) { Report("OwnershipConflict"); return false; }
        this.workflow = Label(workflow);
        if (!reserved)
        {
            reserved = true;
            Report("Reserved");
        }
        return true;
    }

    public void Release()
    {
        reserved = false;
        if (!Owns && retryAt == 0)
        {
            if (lease.Held) Report("Released");
            lease.Release();
            workflow = initial;
        }
    }

    private void Idle()
    {
        if (!reserved && !Owns && retryAt == 0) lease.Release();
    }

    public bool MoveClose(Vector3 target,bool fly,float radius) =>
        MoveCore(target,fly,radius,AllowReplay,AllowReplay,AllowReplay);

    public bool MoveCloseRecoverable(Vector3 target,bool fly,float radius,bool allowFlight=true) =>
        MoveCore(target,fly,radius,false,true,allowFlight);

    private bool MoveCore(Vector3 target,bool fly,float radius,bool replay,bool recover,bool allowFlight)
    {
        if (!Valid(target) || !Extent(radius)) return false;
        var tolerance = Math.Max(0.1f,radius);
        return Start(new(fly ? "Flight" : "Ground", Format(target), target, tolerance, fly, [target],
            () => pi.GetIpcSubscriber<Vector3,bool,Task>(Prefix+"MoveTo").InvokeFunc(target,fly), territory(), Replay:replay, Obstacles:recover && !fly, FlightFallback:allowFlight));
    }

    public bool Follow(IReadOnlyList<Vector3> path,bool fly) =>
        FollowCore(path,fly,false,false,null,0);

    /// <summary>Only for open-world approaches whose intermediate waypoints may be replaced.
    /// The original target, exclusion circle and owning workflow remain binding.</summary>
    public bool FollowRecoverable(IReadOnlyList<Vector3> path,bool fly,bool allowFlight=true,
        Vector3? avoid=null,float radius=0,Func<Vector3,List<Vector3>,bool>? validateDetour=null) =>
        FollowCore(path,fly,true,allowFlight,avoid,radius,validateDetour);

    // Retain the five-argument signature for clients compiled against 0.13.0.4.
    public bool FollowRecoverable(IReadOnlyList<Vector3> path,bool fly,bool allowFlight,Vector3? avoid,float radius) =>
        FollowCore(path,fly,true,allowFlight,avoid,radius);

    private bool FollowCore(IReadOnlyList<Vector3> path,bool fly,bool recover,bool allowFlight,Vector3? avoid,float radius,
        Func<Vector3,List<Vector3>,bool>? validateDetour=null)
    {
        if (!Extent(radius) || (avoid.HasValue && !Valid(avoid.Value)) || (radius>0 && avoid==null)) return false;
        if (path.Count is 0 or > 32768 || !path.All(Valid)) return false;
        var points = path.ToArray();
        return Start(new(fly ? "Flight" : "Ground",Format(points[^1]),points[^1],0.5f,fly,points,
            () => pi.GetIpcSubscriber<Vector3[],bool,Task>(Prefix+"MoveAlongPath").InvokeFunc(points,fly),territory(), Obstacles:recover && !fly, FlightFallback:allowFlight,
            Avoid:avoid, AvoidRadius:radius, ValidateDetour:validateDetour));
    }

    private bool Start(Request request, bool retry = false)
    {
        if (disposed || previewOnly || Paused || stopping != null) return false;
        Tick();
        if (ManualInput(Environment.TickCount64) || ForeignWorkflow() || Paused || !IsReady || (request.Fly && !CanFly) || request.Zone != zone || stopping != null) return false;
        if (route != null) return route.Mode == request.Mode && route.Target == request.Target &&
            route.Radius == request.Radius && request.Local && route.Points.SequenceEqual(request.Points);
        if (!retry && retryAt != 0) return false;
        long now = Environment.TickCount64;
        if (now < nextStart || position() is not { } current || !Valid(current)) return false;
        if (!lease.Acquire()) { Report("OwnershipConflict"); return false; }
        try
        {
            if (Read<bool>("IsPathing") || Read<bool>("IsMoving") || !Read<bool>("IsReady"))
            {
                nextStart = now+500;
                Idle();
                Report("OwnershipConflict");
                return false;
            }
            if (!retry) retries = 0;
            if (request.Local && request.Target is { } dest && Vector3.Distance(current,dest) <= request.Radius)
            {
                lastSuccess = DateTimeOffset.UtcNow;
                Error = "";
                saved = null;
                Idle();
                return true;
            }
            nextStart = now+250;
            Error = "";
            saved = null;
            route = request;
            remaining.Clear();
            remaining.AddRange(request.Points);
            routeSequence++;
            float d=request.Target is {} destination ? Vector3.Distance(current,destination) : 0;
            pathDistance=null;
            tailDistance=0;
            if (request.Local && request.Points.Length>1)
            {
                float length=0;
                for (int i=1;i<request.Points.Length;i++) length+=Vector3.Distance(request.Points[i-1],request.Points[i]);
                tailDistance=length;
                pathDistance=length+Vector3.Distance(current,request.Points[0]);
            }
            tracker.Reset(now,current,d);
            distance=request.Local ? d : null;
            origin = current;
            started = lastProgress = now;
            nextCheck = 0;
            best = float.MaxValue;
            if (previousDestination.Length > 0 && previousDestination != request.Label) Report("DestinationChanged");
            previousDestination = request.Label;
            Report("Requested");
            active = request.Dispatch();
            Observe(active);
            return true;
        }
        catch
        {
            Error = "Provider rejected route";
            route = null;
            pathDistance=distance=eta=null;
            remaining.Clear();
            active = null;
            nextStart = now+1000;
            Idle();
            Report("ProviderError");
            return false;
        }
    }
    private static void Observe(Task task) =>
        _ = task.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private void MonitorRoute(long now)
    {
        if (stopping != null)
        {
            if (!stopping.IsCompleted)
            {
                if (now-lastStop < 10000) return;
                lastStop = now;
                try
                {
                    if (!Compatible || !Read<bool>("IsPathingForCaller"))
                        stopping = Task.CompletedTask;
                    else
                    {
                        Paused = true;
                        retryAt = 0;
                        Error = "Stop pending. Check MappingTheRealm.";
                        Report("ProviderError");
                        return;
                    }
                }
                catch { return; }
            }
            if (!stopping.IsCompletedSuccessfully && Compatible)
            {
                if (now-lastStop < 2000) return;
                try
                {
                    if (Read<bool>("IsPathingForCaller"))
                    {
                        Error = "Stop unconfirmed. Check MappingTheRealm.";
                        Paused = true;
                        retryAt = 0;
                        lastStop = now;
                        Report("ProviderError");
                        return;
                    }
                }
                catch { return; }
            }
            stopping = null;
            Idle();
        }
        if (retryAt != 0 && saved != null && now >= retryAt && !Paused)
        {
            if (now-retryAt > 30000) { Fail("Retry unavailable"); return; }
            if (!ready || busy) return;
            var next = saved;
            retryAt = 0;
            if (!Start(next,true)) Fail("Retry rejected");
            return;
        }
        if (route == null || active == null) return;
        if (!Compatible) { Report("ProviderError"); Fail("MappingTheRealm disconnected"); return; }
        if (route.Local && route.Zone != zone) { Stop(); Report("ZoneChanged"); return; }
        if (!route.Local)
        {
            if (active.IsCompletedSuccessfully) Finish(true);
            else if (active.IsCompleted || now-started > 600000) Fail(Reason());
            return;
        }
        if (!ready || position() is not { } p || !Valid(p))
        {
            if (now-lastProgress > 90000) Fail("Navigation data unavailable");
            return;
        }
        if (obstacle!=null)
        {
            TickObstacle(now,p,route);
            return;
        }
        if (remaining.Count>1)
        {
            while (remaining.Count>1 && Vector3.Distance(p,remaining[0])<2f)
            {
                tailDistance-=Vector3.Distance(remaining[0],remaining[1]);
                remaining.RemoveAt(0);
            }
            pathDistance=Math.Max(0,tailDistance)+Vector3.Distance(p,remaining[0]);
        }
        else pathDistance=null;
        var d = Vector3.Distance(p,route.Target!.Value);
        distance = d;
        var speed = Optimization.Enabled && Optimization.Prediction && tracker.Speed>.2f
            ? tracker.Speed : Vector3.Distance(origin,p)*1000/Math.Max(1,now-started);
        eta = speed > 0.2f && now-started > 1000 ? Math.Max(d,pathDistance??0)/speed : null;
        if (d <= route.Radius) { Finish(true); return; }
        if (active.IsCompleted)
        {
            if (active.IsCanceled) { Report("UnexpectedCancellation"); Fail("Route interrupted"); return; }
            if (route.Obstacles && BeginObstacle(now,p)) return;
            if (!route.Replay)
            {
                // The requesting specialist verifies its own landing/interaction tolerance.
                if (active.IsFaulted) { Error = Reason(); Report("CalculationFailed"); }
                Finish(false);
                return;
            }
            Recover(active.IsFaulted ? Reason() : "Stopped outside arrival radius");
            return;
        }
        Track(now,p,d);
        if (route==null || RecoveringObstacle) return;
        if (best - d >= 0.75f) { best = d; lastProgress = now; }
        if (now-lastProgress > (finding ? 60000 : 20000) || now-started > 300000)
        {
            var looping = Vector3.Distance(origin,p) > 3 && !finding;
            Report(looping ? "LoopDetected" : "Stalled");
            if (route.Obstacles && !finding && BeginObstacle(now,p)) return;
            Recover(looping ? "No progress towards destination" : "Route stalled", stalled:true);
        }
    }

    private string Reason()
    {
        try
        {
            var code = Label(Read<(string Code,string Message,string Report)>("GetLastRouteFailure").Code);
            if (code.Length > 0) return code;
        }
        catch { }
        return "Route failed";
    }
    private void Recover(string reason, bool stalled=false)
    {
        if (!TravelPolicy.CanReplay(Optimization,preferences,route?.Replay==true,stalled,retries))
        {
            Fail(reason);
            return;
        }
        saved = route;
        Error = reason;
        retryAt = Environment.TickCount64 + 1500 * ++retries;
        recoveries++;
        Report("Recovery");
        Finish(false);
    }
    private void Fail(string reason)
    {
        saved = route ?? saved;
        retryAt = 0;
        Error = reason;
        Paused = true;
        Report("Failed");
        Finish(false);
        Notify("pause");
    }
    private bool StopCurrentLeg()
    {
        bool accepted = true;
        if (route != null && active is { IsCompleted:false })
        {
            try
            {
                // Provider StopAsync is owner-scoped, including a request still entering its queue.
                if (Read<bool>("IsPathingForCaller") || !Read<bool>("IsPathing"))
                {
                    stopping = pi.GetIpcSubscriber<Task>(Prefix+"StopAsync").InvokeFunc();
                    Observe(stopping);
                    lastStop = Environment.TickCount64;
                }
            }
            catch
            {
                accepted = false;
                Error = "Provider stop unavailable";
                Paused = true;
                stopping = Task.FromException(new InvalidOperationException(Error));
                Observe(stopping);
                Report("ProviderError");
            }
        }
        active = Task.CompletedTask;
        return accepted;
    }
    private bool Finish(bool success)
    {
        obstacle?.Cancel();
        obstacle = null;
        bool accepted = StopCurrentLeg();
        if (success && accepted)
        {
            lastSuccess = DateTimeOffset.UtcNow;
            Error = "";
            Report("Arrived");
        }
        route = null;
        active = null;
        pathDistance = distance = eta = null;
        remaining.Clear();
        if (stopping?.IsCompletedSuccessfully == true) stopping = null;
        nextCheck = 0;
        Idle();
        return accepted;
    }

    public bool Stop()
    {
        if (disposed || previewOnly) return false;
        if (route != null) Report("Cancelled");
        saved = null;
        retryAt = 0;
        return Finish(false);
    }
    public bool Pause() => Control("pause");
    public bool Resume() => Control("resume");
    public void Reset()
    {
        if (RecoveringObstacle) Stop();
        retryAt = retries = 0;
        Error = "";
        Paused = false;
        saved = null;
        Idle();
    }
    private void Notify(string command)
    {
        try { OnControl?.Invoke(command); } catch { Error = "Workflow did not accept command"; }
    }
    public bool Control(string command)
    {
        if (disposed || previewOnly || inControl) return false;
        inControl = true;
        try
        {
            switch (command)
            {
                case "stop": case "cancel":
                    Paused = true;
                    Stop();
                    Notify(command);
                    if (reserved && OnControl == null) return false;
                    Release();
                    break;
                case "pause":
                    Paused = true;
                    retryAt = 0;
                    saved = route ?? saved;
                    Finish(false);
                    Report("Paused");
                    Notify(command);
                    break;
                case "retry": case "resume": case "recalculate":
                    var next = route ?? saved;
                    if (RecoveringObstacle || (command == "recalculate" && next?.Replay != true)) return false;
                    if (route != null && command != "recalculate") return false;
                    if (next != null && next.Zone != territory()) return false;
                    if (next == null && OnControl == null && !Paused) return false;
                    Reset();
                    if (next?.Replay == true)
                    {
                        saved = next;
                        retryAt = Environment.TickCount64 + 500;
                        Finish(false);
                    }
                    Report("Resumed");
                    Notify(command);
                    break;
                case "clear":
                    if (Owns || reserved) return false;
                    Reset();
                    Notify(command);
                    break;
                default: return false;
            }
            return true;
        }
        finally { inControl = false; }
    }
}
