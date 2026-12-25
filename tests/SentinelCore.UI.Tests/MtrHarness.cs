using Dalamud.Plugin;
using SentinelCore.Navigation;
using System.Numerics;
using System.Reflection;

public class MtrHarness : DispatchProxy
{
    private static readonly Dictionary<string,Delegate> Bus = [];
    private static bool installed, enabled;
    private static Version version = new(2,0,0,0);
    private string channel = "";
    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        switch (method!.Name)
        {
            case "get_InstalledPlugins":
                IExposedPlugin[] list = installed ? [Create<IExposedPlugin,MtrHarness>()] : [];
                return list;
            case "get_IsLoaded": return enabled;
            case "get_InternalName": return "MappingTheRealm";
            case "get_Version": return version;
            case "GetIpcProvider":
            case "GetIpcSubscriber":
                var client = (MtrHarness)Create(method.ReturnType,typeof(MtrHarness));
                client.channel = (string)args![0]!;
                if (client.channel.StartsWith("vnav",StringComparison.OrdinalIgnoreCase))
                    throw new Exception("Legacy dependency");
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
        api=2; a.Refresh(); Expect(!a.Compatible,"unknown API");
        api=1; building=true; a.Refresh(); Expect(!a.IsReady && a.Progress==.3f,"building");
        building=false; mesh=2; a.Refresh(); Expect(!a.IsReady,"stale mesh");
        mesh=1; a.Refresh(); Expect(a.IsReady && !a.CanFly && !a.MoveClose(target,true,1),"ground only "+a.Status);
        flight=true; c.Refresh();
        Expect(c.CanFly && c.Calculate(Vector3.Zero,target,true).GetAwaiter().GetResult().Single()==target,"preview");
        Expect(!c.MoveClose(target,true,1) && !c.Follow([target],false) && !c.Reserve("p") && !c.Stop(),"preview isolation");
        Expect(!a.MoveClose(new(float.NaN),false,1),"invalid coordinates");
        Expect(a.Reserve("Train") && !b.Reserve("Blue Mage") && !a.Busy,"reservation");
        a.Release(); Expect(b.Reserve("Blue Mage"),"handoff"); b.Release();
        a.Refresh(); b.Refresh();
        Expect(a.MoveClose(target,true,1) && a.MoveClose(target,true,1) && moves==1,"duplicate");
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
    }
}
