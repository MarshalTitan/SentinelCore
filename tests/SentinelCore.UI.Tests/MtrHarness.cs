using Dalamud.Plugin;
using SentinelCore.Navigation;
using System.Numerics;
using System.Reflection;

public class MtrHarness : DispatchProxy
{
    private static readonly Dictionary<string,Delegate> Bus = [];
    private static bool installed, enabled, both;
    private static int legacyCalls;
    private static Version version = new(2,0,0,0);
    private string channel = "";
    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        switch (method!.Name)
        {
            case "get_InstalledPlugins":
                IExposedPlugin[] list = !installed ? [] : !both ? [Create<IExposedPlugin,MtrHarness>()] :
                    [Create<IExposedPlugin,MtrHarness>(),Create<IExposedPlugin,MtrHarness>()];
                if (both) ((MtrHarness)list[0]).channel = "vnavmesh";
                return list;
            case "get_IsLoaded": return enabled;
            case "get_IsOutdated": return false;
            case "get_InternalName": return channel == "" ? "MappingTheRealm" : channel;
            case "get_Version": return version;
            case "GetIpcProvider":
            case "GetIpcSubscriber":
                var client = (MtrHarness)Create(method.ReturnType,typeof(MtrHarness));
                client.channel = (string)args![0]!;
                if (client.channel.StartsWith("vnav",StringComparison.OrdinalIgnoreCase))
                    { legacyCalls++; throw new Exception("Legacy dependency"); }
                return client;
            case "RegisterFunc": Bus.Add(channel,(Delegate)args![0]!); return null;
            case "UnregisterFunc": Bus.Remove(channel); return null;
            case "get_HasFunction": return Bus.ContainsKey(channel);
            case "InvokeFunc": return Bus[channel].DynamicInvoke(args);
            default: throw new InvalidOperationException(method.Name);
        }
    }
    public static void Run()
    {
        void Expect(bool ok,string message) { if (!ok) throw new Exception(message); }
        uint zone=1, mesh=1;
        int stops=0, moves=0, api=1;
        bool flight=false,building=false,other=false,mine=false;
        var pi = Create<IDalamudPluginInterface,MtrHarness>();
        Vector3 target = new(10,0,0);
        using var a = new MtrNavigation(pi,"SentinelTrain",()=>zone,()=>Vector3.Zero);
        using var b = new MtrNavigation(pi,"SentinelAzure",()=>zone,()=>Vector3.Zero);
        using var c = new MtrNavigation(pi,"SentinelAtlas",()=>zone,()=>Vector3.Zero,previewOnly:true);
        Bus["SentinelHub.Navigation.Preferences.v1"]=()=>"""{"Movement":{"SprintDistance":40},"Overrides":{"SentinelTrain":{"SprintDistance":20}}}""";
        a.Refresh(); b.Refresh();
        Expect(a.Optimization.SprintDistance==20 && b.Optimization.SprintDistance==40,"distinct Hub settings");
        Bus.Remove("SentinelHub.Navigation.Preferences.v1");
        a.Refresh(); Expect(a.Optimization.SprintDistance==15,"standalone defaults");
        a.Refresh(); Expect(!a.Installed && a.Status=="Not installed","absence");
        installed=true; a.Refresh(); Expect(a.Installed && !a.Enabled,"disabled");
        enabled=true; version=new(1,9); a.Refresh(); Expect(a.Status=="Incompatible version","old provider");
        version=new(2,0,0,0); a.Refresh(); Expect(!a.Compatible,"absent IPC");
        void Gate(string name,Delegate function)=>Bus["MappingTheRealm."+name]=function;
        Gate("ApiVersion",()=>api);
        Gate("IsReady",()=>true);
        Gate("IsMoving",()=>mine);
        Gate("IsPathing",()=>mine||other);
        Gate("IsPathfinding",()=>false);
        Gate("IsPathingForCaller",()=>mine);
        Gate("CanFly",()=>flight);
        Gate("GetMeshStatus",()=>(mesh,!building,flight,false,building,building ? .3f : 1f));
        Gate("CalculatePath",(Vector3 from,Vector3 to,bool fly,CancellationToken token)=>Task.FromResult(new[]{to}));
        Gate("StopAsync",()=>{stops++; mine=false; return Task.CompletedTask;});
        Gate("MoveTo",(Vector3 to,bool fly)=>{moves++; mine=true; return new TaskCompletionSource().Task;});
        Gate("MoveAlongPath",(Vector3[] points,bool fly)=>throwing());
        static Task throwing()=>throw new InvalidOperationException("unplanned movement");
        void VerifyInstalledAction()
        {
            var card = MtrDependency.Inspect(pi);
            Expect(!card.ShowRepository && card.ActionLabel=="Open Settings" && card.Guidance=="", a.Status);
        }
        api=2; a.Refresh(); VerifyInstalledAction(); Expect(!a.Compatible,"unknown API");
        api=1; building=true; a.Refresh(); VerifyInstalledAction(); Expect(!a.IsReady && a.Progress==.3f,"building");
        building=false; mesh=2; a.Refresh(); VerifyInstalledAction(); Expect(!a.IsReady,"stale mesh");
        mesh=1; a.Refresh(); Expect(a.IsReady && !a.CanFly && !a.MoveClose(target,true,1),"ground only "+a.Status);
        flight=true; c.Refresh();
        Expect(c.CanFly && c.Calculate(Vector3.Zero,target,true).GetAwaiter().GetResult().Single()==target,"preview");
        Expect(!c.MoveClose(target,true,1) && !c.Follow([target],false) && !c.Reserve("p") && !c.Stop(),"preview isolation");
        Expect(!a.MoveClose(new(float.NaN),false,1),"invalid coordinates");
        using (var held=new SentinelCore.SentinelActivityLease("SentinelWorkshop"))
            Expect(held.TryAcquire() && !a.Reserve("Train") && !a.MoveClose(target,false,1),"other activity");
        Expect(a.Reserve("Train") && !b.Reserve("Blue Mage") && !a.Busy,"reservation");
        a.Release(); Expect(b.Reserve("Blue Mage"),"handoff"); b.Release();
        a.Refresh(); b.Refresh();
        Expect(a.MoveClose(target,true,1) && a.MoveClose(target,true,1) && moves==1,"duplicate");
        Expect(a.Snapshot.Navigating && a.Snapshot.Sequence==1 && !b.Snapshot.Navigating,"verified ownership");
        Expect(!b.MoveClose(target,true,1) && b.Stop() && stops==0,"foreign stop");
        Expect(MtrNavigation.ReadAll(pi).Count==2 && MtrNavigation.Send(pi,"SentinelTrain","pause") && stops==1,"Hub owner");
        a.Reset();
        other=true; b.Refresh(); Expect(!b.MoveClose(target,false,1) && stops==1,"manual route");
        other=false; b.Refresh();
        using var d = new MtrNavigation(pi,"SentinelWorkshop",()=>zone,()=>Vector3.Zero);
        d.Refresh(); Expect(d.MoveClose(target,true,1),"next route");
        zone=2; d.Tick(); Expect(stops==2 && !d.Owns && !d.IsReady,"zoning");
        enabled=false; d.Refresh(); Expect(!d.Compatible,"unload");
        using var low = new MtrLease("Low",1);
        using var high = new MtrLease("High",99);
        using var first = new MtrLease("First",50);
        Expect(first.Acquire() && !low.Acquire() && !high.Acquire(),"simultaneous ownership");
        first.Dispose();
        Expect(!low.Acquire() && high.Acquire(),"priority");
        low.Dispose();
        high.Dispose();
        mesh=zone;
        enabled=both=true;
        d.Refresh();
        Expect(d.IsReady && d.CanFly && legacyCalls==0,"reload with both providers");
        var pending = new TaskCompletionSource<Vector3[]>();
        Gate("CalculatePath",(Vector3 from,Vector3 to,bool fly,CancellationToken token)=>pending.Task);
        c.Refresh();
        var stale = c.Calculate(Vector3.Zero,target,true);
        zone++; mesh=zone;
        c.Refresh();
        pending.TrySetResult([target]);
        try { stale.GetAwaiter().GetResult(); throw new Exception("Stale path accepted"); }
        catch (OperationCanceledException) { }
        Gate("CalculatePath",(Vector3 from,Vector3 to,bool fly,CancellationToken token)=>Task.FromResult(Array.Empty<Vector3>()));
        try { c.Calculate(Vector3.Zero,target,false).GetAwaiter().GetResult(); throw new Exception("Empty route accepted"); }
        catch (InvalidOperationException) { }
        Gate("CalculatePath",(Vector3 from,Vector3 to,bool fly,CancellationToken token)=>Task.FromResult(new[]{to}));
        var points = c.CalculateAvoid(Vector3.Zero,target,true,new(5,0,0),2).GetAwaiter().GetResult();
        Expect(points.Count==2 && points[^1]==target,"safe detour");
        Gate("GetNearestPointOnMesh",(Vector3 v,float x,float y)=>(Vector3?)v);
        Gate("GetFloor",(Vector3 v,bool un,float radius)=>(Vector3?)new Vector3(10,-60,0));
        Expect(c.NearestReachable(target)==null,"rejected alternate cave floor");
        Gate("SimulateRoute",(uint t,Vector3 p,CancellationToken token)=>Task.FromResult("preview"));
        Expect(c.Simulate(zone,target).GetAwaiter().GetResult()=="preview" && !c.Npc(4) &&
            !c.Travel(zone,target) && !c.Interactable(zone,43) && !c.FollowObject(1,1,3) && stops==2,"query-only travel");
        Bus.Remove("MappingTheRealm.StopAsync");
        d.Refresh();
        Expect(!d.Compatible && !d.IsReady,"missing stop"); VerifyInstalledAction();
        Gate("StopAsync",()=>{stops++; mine=false; return Task.CompletedTask;});
        using var e = new MtrNavigation(pi,"SentinelLeves",()=>zone,()=>Vector3.Zero);
        e.Refresh();
        Expect(e.MoveClose(target,true,1),"online");
        enabled=false; e.Refresh();
        Expect(e.Paused && !e.Owns && stops==3 && !e.Compatible,"mid-route disconnect");
        enabled=true; e.Refresh();
        Expect(e.IsReady && e.Paused && !e.MoveClose(target,true,1),"no replay after reload");
        e.Reset();
        // Use a new owner. A just-disconnected owner has a duplicate-submit cooldown.
        using var otherOwner = new MtrNavigation(pi,"SRankSentinel",()=>zone,()=>Vector3.Zero);
        otherOwner.Refresh();
        var delivery = new TaskCompletionSource();
        Gate("MoveAlongPath",(Vector3[] path,bool fly)=>delivery.Task);
        Expect(otherOwner.Follow([target],false) && otherOwner.Waypoints.Count==1,"reviewed path");
        delivery.TrySetException(new Exception("failed route"));
        otherOwner.Refresh();
        Expect(!otherOwner.IsRecovering && !otherOwner.Owns && otherOwner.Error.Length!=0,"reviewed path never auto-replans");
        Expect(legacyCalls==0,"no bridge calls");

        // Simulate the callback branch after a sampled key or stick movement.
        // The public IPC verbs must not be able to impersonate local input.
        using var handoff = new MtrNavigation(pi,"SentinelGoals",()=>zone,()=>Vector3.Zero);
        handoff.Refresh();
        int previousStops=stops;
        Expect(handoff.MoveClose(target,false,1),"start handoff route");
        var sources = new List<(string,bool)>();
        handoff.OnControl = command => sources.Add((command,handoff.HandlingManualOverride));
        var interrupt=typeof(MtrNavigation).GetMethod("PauseForInput",BindingFlags.NonPublic|BindingFlags.Instance)!;
        interrupt.Invoke(handoff,null);
        Expect(stops==previousStops+1 && handoff.Paused && !handoff.Owns &&
            sources.Count==1 && sources[0]==("pause",true),"movement stops and notifies once");
        Expect(!handoff.HandlingManualOverride && !handoff.Control("ManualOverride"),"local origin is scoped");
        handoff.Reset();
        Expect(!handoff.IsRecovering && !handoff.Paused && handoff.Snapshot.Destination=="","reset drops previous route");
        Expect(handoff.Pause() && sources.Count==2 && sources[1]==("pause",false),"explicit pause remains latched");
        handoff.OnControl = _ => throw new InvalidOperationException();
        interrupt.Invoke(handoff,null);
        Expect(!handoff.HandlingManualOverride && handoff.Paused && handoff.Error.Length>0,"callback failure stays paused");

        ObstacleRecoveryTests.Run(pi,Bus);
        Expect(legacyCalls==0,"no legacy IPC during obstacle recovery");
    }
}
