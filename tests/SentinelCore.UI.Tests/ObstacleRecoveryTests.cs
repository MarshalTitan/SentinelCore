using Dalamud.Plugin;
using SentinelCore.Navigation;
using System.Numerics;
using System.Text.Json;

// Run the public route API through MtrHarness's IPC proxies. State changes only
// when the test supplies a new actor sample or completes a provider operation.
internal sealed class ObstacleRecoveryTests : IObstaclePilot, IDisposable
{
    private const string Owner = "SentinelFarms";
    private static readonly Vector3 Target = new(35,0,0);
    private readonly MtrNavigation nav;
    private readonly MtrPreferences preferences = new();
    private readonly List<ObstacleAction> actions = [];
    private readonly List<(Vector3[] Path,bool Fly)> moves = [];
    private readonly List<(Vector3 From,Vector3 To,bool Fly)> queries = [];
    private ObstacleActor actor = new(true,false,false,false,true);
    private uint zone = 1;
    private Vector3 position;
    private bool sides = true, landable = true, flight = true, foreign;
    private int stops, probes, landings;
    private TaskCompletionSource? leg;
    private TaskCompletionSource<Vector3[]>? pending;
    private CancellationToken queryToken;
    private bool Moving => leg is { Task.IsCompleted:false };

    private ObstacleRecoveryTests(IDalamudPluginInterface pi,Dictionary<string,Delegate> bus)
    {
        void Gate(string name,Delegate function) => bus["MappingTheRealm."+name] = function;
        bus["SentinelHub.Navigation.Preferences.v1"] = () => JsonSerializer.Serialize(preferences);
        Gate("GetMeshStatus",() => (zone,true,flight,false,false,1f));
        Gate("CanFly",() => flight);
        Gate("IsPathing",() => Moving || foreign);
        Gate("IsMoving",() => Moving || foreign);
        Gate("IsPathingForCaller",() => Moving && !foreign);
        Gate("GetNearestPointOnMesh",(Vector3 p,float x,float y) =>
        {
            if (p == Target) return (Vector3?)p;
            probes++;
            return sides ? p : (Vector3?)null;
        });
        Gate("GetFloor",(Vector3 p,bool unreachable,float radius) => (Vector3?)new Vector3(p.X,0,p.Z));
        Gate("IsLandable",(Vector3 p) => { landings++; return (bool?)(landable && p==Target); });
        Gate("CalculatePath",(Vector3 from,Vector3 to,bool fly,CancellationToken token) =>
        {
            queries.Add((from,to,fly));
            queryToken = token;
            return pending?.Task ?? Task.FromResult(new[]{to});
        });
        Gate("MoveAlongPath",(Vector3[] path,bool fly) => Begin(path,fly));
        Gate("MoveTo",(Vector3 to,bool fly) => Begin([to],fly));
        Gate("StopAsync",() => { stops++; leg?.TrySetCanceled(); return Task.CompletedTask; });
        nav = new(pi,Owner,() => zone,() => position) { Pilot = this };
    }

    public void Dispose() => nav.Dispose();
    public ObstacleActor Read() => actor;
    public bool Request(ObstacleAction action,MtrPreferences travel)
    {
        actions.Add(action);
        return true;
    }

    private Task Begin(Vector3[] path,bool fly)
    {
        moves.Add((path,fly));
        leg = new();
        return leg.Task;
    }

    private void Check(bool ok,string description)
    {
        if (!ok) throw new Exception($"Obstacle recovery: {description} ({nav.Snapshot.LastDecision}, {nav.Error})");
    }

    private void Poll(Func<bool> done,string description)
    {
        for (int i=0;i<64 && !done();i++) nav.Refresh();
        Check(done(),description);
    }

    private void Block(bool follow=false,bool allowFlight=true,Vector3? avoid=null)
    {
        nav.Refresh();
        Check(follow ? nav.FollowRecoverable([Target],false,allowFlight,avoid,avoid==null?0:1.5f)
                     : nav.MoveCloseRecoverable(Target,false,1,allowFlight),"accept ground request");
        Check(moves.Count==1 && !moves[0].Fly && Moving,"submit ground route once");
        leg!.SetException(new InvalidOperationException("Blocked"));
        nav.Refresh();
    }

    private void WorkflowLimits()
    {
        int checkedPaths = 0;
        nav.Refresh();
        Check(nav.FollowRecoverable([Target],false,allowFlight:false,validateDetour:(from,path) =>
        {
            if (from==position && path.Count==2 && path[^1]==Target) checkedPaths++;
            return false;
        }),"accept initial approach with strict detour limits");
        leg!.SetResult();
        Poll(() => !nav.Owns,"caller rejects joined routes");
        Check(checkedPaths==6 && moves.Count==1 && actions.Count==0 && nav.ObstacleBlocked,
            "rejected detours cannot dispatch or fly");
        nav.Reset();
        Check(!nav.ObstacleBlocked,"clear exhausted state");
    }

    private void Exclusion()
    {
        var forbidden = new Vector3(-2.5f,0,6);
        Block(follow:true,avoid:forbidden);
        Poll(() => moves.Count>1,"find a detour outside the protected area");
        Check(queries[0].To==forbidden && moves[1].Path[0].Z<0 && moves[1].Path[^1]==Target,
            "a valid mesh path through the caller's exclusion area is never dispatched");
        Check(nav.Pause() && !nav.Owns && stops==1,"pause stops the dispatched detour");
    }

    private void BothSidesBlocked()
    {
        Block();
        Poll(() => moves.Count==2,"first side");
        leg!.SetResult(); // Route stopped short with no error.
        Poll(() => moves.Count==3,"second side");
        Check(moves[1].Path[0].Z*moves[2].Path[0].Z<0 && actions.Count==0,
            "a failed walk changes sides before flight");
        leg!.SetException(new InvalidOperationException("Blocked again"));
        Poll(() => actions.Count>0,"escalate after blocked walks");
        Check(actions[0]==ObstacleAction.Mount && moves.Count==3 && nav.Snapshot.Retries==2,
            "bounded ground retries escalate to flight");
        nav.Reset();
        actor = actor with { Mounted=true };
        nav.Refresh();
        Check(!nav.Owns && actions.Count==1,"reset between mount and takeoff cancels flight");
    }

    private void Ground()
    {
        Block(follow:true);
        Check(nav.RecoveringObstacle && nav.Snapshot.Motion=="RecoveringObstacle" &&
              nav.Snapshot.Owns && nav.Waypoints[^1]==Target,"recovery retains ownership and destination");
        Poll(() => moves.Count>1,"ground detour");
        var path = moves[1].Path;
        Check(!moves[1].Fly && actions.Count==0 && path.Length==2 && Math.Abs(path[0].Z)>3 &&
              path[^1]==Target && queries.Count==2 && queries[0]==(Vector3.Zero,path[0],false) &&
              queries[1]==(path[0],Target,false),"follow both calculated legs around the obstacle");
        position = Target;
        leg!.SetResult();
        Poll(() => !nav.Owns,"detour completes");
        Check(!nav.Paused && nav.Snapshot.LastSuccess!=null && !nav.Snapshot.Owns,"ground arrival releases lease");
    }

    private void Fly()
    {
        sides = false;
        Block();
        Poll(() => actions.Count>0,"mount when no safe detour exists");
        Check(probes>=2 && landings>0 && actions[0]==ObstacleAction.Mount && moves.Count==1,
            "probe both sides and verify landing before mounting");
        actor = actor with { Mounted=true };
        Poll(() => actions.Count>1,"take off");
        Check(actions[1]==ObstacleAction.TakeOff && moves.Count==1,"wait for airborne actor");
        actor = actor with { Airborne=true };
        Poll(() => moves.Count>1,"fly to approach");
        var above = Target+Vector3.UnitY*7f;
        Check(moves[1].Fly && moves[1].Path[^1]==above && nav.Waypoints[^1]==Target,"flight preserves ground objective");
        position = above;
        leg!.SetResult();
        Poll(() => moves.Count>2,"descend");
        Check(moves[2].Fly && moves[2].Path[^1]==Target-Vector3.UnitY*1.2f && actions.Count==2,
            "controlled descent without airborne dismount");
        position = Target;
        actor = actor with { Airborne=false };
        leg!.TrySetResult();
        Poll(() => actions.Count>2,"dismount after touchdown");
        Check(actions[2]==ObstacleAction.Dismount,"dismount only on ground");
        actor = actor with { Mounted=false };
        Poll(() => !nav.Owns,"flight completes");
        Check(nav.Snapshot.LastSuccess!=null && !nav.Paused && actions.Count==3 && moves.Count==3,
            "flight terminates without resubmission");
    }

    private void Interrupt(string interrupt)
    {
        pending = new();
        Block();
        Poll(() => queries.Count==1,"start cancellable query");
        switch (interrupt)
        {
            case "cancel": Check(nav.Control("cancel"),"cancel"); break;
            case "pause": Check(nav.Pause(),"pause"); break;
            case "zone": zone++; break;
            case "combat": actor = actor with { Safe=false }; break;
            case "foreign movement": foreign=true; break;
        }
        Poll(() => !nav.Owns,interrupt+" releases route");
        Check(queryToken.IsCancellationRequested,interrupt+" cancels in-flight path calculation");
        pending!.TrySetResult([queries[0].To]);
        nav.Refresh();
        Check(moves.Count==1 && actions.Count==0 && stops==0 && !nav.RecoveringObstacle &&
              !nav.Snapshot.Owns,interrupt+" cannot replay a stale path or stop another route");
    }

    private void Veto(string reason)
    {
        bool ground = true;
        switch (reason)
        {
            case "automatic recovery": preferences.AutomaticRecovery=false; break;
            case "zero retries": preferences.MaxRetries=0; break;
            case "path recovery": preferences.Movement.PathRecovery=false; break;
            case "stuck recovery": preferences.Movement.StuckRecovery=false; break;
            default:
                ground = sides = false;
                switch (reason)
                {
                    case "caller": break;
                    case "flight setting": preferences.UseFlight=false; break;
                    case "mount setting": preferences.UseMount=false; break;
                    case "no selected mount": preferences.UseMountRoulette=false; break;
                    case "dismount setting": preferences.LandAndDismount=false; break;
                    case "prefer flight": preferences.Movement.PreferFlight=false; break;
                    case "fly over": preferences.Movement.FlyOverObstacles=false; break;
                    case "plugin override": preferences.Overrides[Owner]=new() { Enabled=false, FlyOverObstacles=false }; break;
                    case "no unlock": actor = actor with { CanFly=false }; break;
                    case "no flight mesh": flight=false; break;
                    case "unsafe landing": landable=false; break;
                }
                break;
        }
        Block(allowFlight:reason!="caller");
        Poll(() => !nav.Owns,reason+" terminates recovery");
        Check(moves.Count==1 && actions.Count==0 && queries.Count==0 && (!ground || probes==0),
            reason+" prevents prohibited movement");
    }

    public static void Run(IDalamudPluginInterface pi, Dictionary<string,Delegate> bus)
    {
        var original = bus.ToArray();
        try
        {
            using (var ground = new ObstacleRecoveryTests(pi,bus)) ground.Ground();
            using (var limits = new ObstacleRecoveryTests(pi,bus)) limits.WorkflowLimits();
            using (var exclusion = new ObstacleRecoveryTests(pi,bus)) exclusion.Exclusion();
            using (var blocked = new ObstacleRecoveryTests(pi,bus)) blocked.BothSidesBlocked();
            using (var fly = new ObstacleRecoveryTests(pi,bus)) fly.Fly();
            foreach (string reason in new[]{"automatic recovery","zero retries","path recovery","stuck recovery",
                "caller","flight setting","mount setting","no selected mount","dismount setting","prefer flight","fly over","plugin override",
                "no unlock","no flight mesh","unsafe landing"})
            {
                using var test = new ObstacleRecoveryTests(pi,bus);
                test.Veto(reason);
            }
            foreach (string interrupt in new[]{"cancel","pause","zone","combat","foreign movement"})
            {
                using var test = new ObstacleRecoveryTests(pi,bus);
                test.Interrupt(interrupt);
            }
        }
        finally
        {
            bus.Clear();
            foreach (var entry in original) bus.Add(entry.Key,entry.Value);
        }
    }
}
