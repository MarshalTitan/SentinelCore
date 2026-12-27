using System.Reflection;
using Dalamud.Plugin;
using SentinelCore.UI;

// Each listener loads a fresh Core assembly like a separate Dalamud plugin.
// The fake host supplies local files and a string-only synchronous IPC bus.
public class AppearanceHarness : DispatchProxy
{
    static readonly Dictionary<string,Delegate> bus=new();
    string directory="",channel="";
    static string root="";
    static byte[] image=null!;
    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        switch(method!.Name)
        {
            case "GetPluginConfigDirectory": return directory;
            case "GetIpcProvider":
            case "GetIpcSubscriber":
                var client=(AppearanceHarness)Create(method.ReturnType,typeof(AppearanceHarness));
                client.channel=(string)args![0]!;
                return client;
            case "RegisterFunc": bus.Add(channel,(Delegate)args![0]!); return null;
            case "UnregisterFunc": bus.Remove(channel); return null;
            case "get_HasFunction": return bus.ContainsKey(channel);
            case "InvokeFunc": return bus[channel].DynamicInvoke(args);
            default: throw new InvalidOperationException(method.Name);
        }
    }

    sealed class Instance : IDisposable
    {
        readonly Type type=Assembly.Load(image).GetType("SentinelCore.UI.Appearance")!;
        readonly IDisposable session;
        public Instance(string plugin)
        {
            var pi=Create<IDalamudPluginInterface,AppearanceHarness>();
            ((AppearanceHarness)(object)pi).directory=Directory.CreateDirectory(Path.Combine(root,plugin)).FullName;
            session=(IDisposable)Call("Attach",pi,plugin,plugin=="SentinelHub")!;
        }
        public object? Call(string method,params object?[] args)=>type.GetMethod(method)!.Invoke(null,args);
        public string Capture(int local=2)=>(string)Call("Capture",local)!;
        public object Theme(string json)
        {
            object?[] args=[json,null];
            bool valid=(bool)type.Assembly.GetType("SentinelCore.UI.ThemeSpec")!.GetMethod("TryImport")!.Invoke(null,args)!;
            if (!valid) throw new InvalidOperationException("Preset is invalid.");
            return args[1]!;
        }
        public bool Sync(ThemeSpec spec,LookField fields,string[]? targets=null) =>
            (bool)Call("Sync",Theme(spec.Export()),Enum.ToObject(type.Assembly.GetType("SentinelCore.UI.LookField")!,(int)fields),true,targets)!;
        public bool Matches(float scale=.85f)=>ThemeSpec.TryImport(Capture(),out var t) &&
            t.TextScale==scale && t.AbsoluteText && t.CompactNavigation==true && !t.Compact &&
            t.BackgroundOpacity==.8f;
        public bool Save(string json,string? old=null)=>(bool)Call("SavePreset",Theme(json),old)!;
        public int Presets=>((System.Collections.ICollection)type.GetProperty("Presets")!.GetValue(null)!).Count;
        public void Apply(int index,bool all)
        {
            object spec=((System.Collections.IList)type.Assembly.GetType("SentinelCore.UI.ThemeSpec")!
                .GetProperty("BuiltIns")!.GetValue(null)!)[index]!;
            Check((bool)Call("Apply",spec,all)!,"Hub Apply");
        }
        public void Choose(int index)=>type.GetMethod("ChooseLocal",new[]{typeof(int)})!.Invoke(null,[index]);
        public void Dispose()=>session.Dispose();
    }

    static int total;
    static void Check(bool status,string label)
    {
        if(!status) throw new InvalidOperationException(label);
        Console.WriteLine("PASS "+label);
        total++;
    }
    public static void Run(string path,byte[] assembly)
    {
        image=assembly;
        root=Directory.CreateDirectory(Path.Combine(path,"test-"+Guid.NewGuid().ToString("N"))).FullName;
        var obsidian=ThemeSpec.BuiltIns[2].Export();
        var crystal=ThemeSpec.BuiltIns[3].Export();
        var imperial=ThemeSpec.BuiltIns[4].Export();
        var custom=(ThemeSpec.BuiltIns[4] with {Name="Copperleaf",ReducedMotion=true,TextScale=1.15f}).Export();
        try
        {
            using(var a=new Instance("SentinelProfiles"))
            using(var b=new Instance("SentinelGoals"))
            using(var c=new Instance("SentinelRewind"))
            {
                Check(a.Capture(0)==ThemeSpec.BuiltIns[0].Export() && b.Capture(1)==ThemeSpec.BuiltIns[1].Export(),"Unmanaged legacy layouts");
                Check((bool)a.Call("RestoreProfile",imperial)! && a.Capture()==imperial && b.Capture()==imperial && c.Capture()==imperial,"Profiles direct restore without Hub");
                Check(!(bool)a.Call("RestoreProfile","{}")! && b.Capture()==imperial,"Invalid JSON ignored");
                using(var hub=new Instance("SentinelHub"))
                {
                    string duplicate=custom.Replace("Copperleaf","Copperleaf copy");
                    string rename=custom.Replace("Copperleaf","Chamber");
                    Check(hub.Save(custom) && hub.Presets==1 && !hub.Save(custom),"Save and reject duplicate name");
                    Check(hub.Save(duplicate) && hub.Presets==2,"Duplicate with a new name");
                    Check(hub.Save(rename,"Copperleaf copy") && hub.Presets==2 && !hub.Save(custom,"Chamber"),"Rename checks case-insensitive uniqueness");
                    Check((bool)hub.Call("DeletePreset","CHAMBER")! && hub.Presets==1 && a.Presets==0,"Delete preset and protect saved library");
                    Check(!hub.Save(crystal) && hub.Presets==1,"Reject built-in preset overwrite");
                    hub.Apply(3,false);
                    Check(hub.Capture()==crystal && a.Capture()==crystal && b.Capture()==crystal && c.Capture()==crystal,"Synchronous global switch");
                    b.Choose(4);
                    Check(a.Capture()==crystal && b.Capture()==imperial && c.Capture()==crystal,"Independent local override");
                    hub.Apply(2,false);
                    Check(a.Capture()==obsidian && b.Capture()==imperial,"Global retains overrides");
                    Check((bool)hub.Call("Restore",new object[]{new string[]{"SentinelGoals"}})! && b.Capture()==obsidian,"Rejoin global");
                    Check((bool)hub.Call("Assign",hub.Theme(crystal),new string[]{"SentinelRewind","SentinelGoals"})!
                        && a.Capture()==obsidian && b.Capture()==crystal && c.Capture()==crystal,"Apply to two selected plugins");
                    b.Choose(3);
                    Check((bool)a.Call("RestoreProfile",custom)! && hub.Capture()==custom && b.Capture()==custom && c.Capture()==custom,"Profile restore via Hub");
                    using(var late=new Instance("SRankSentinel"))
                        Check(late.Capture()==custom,"Newly loaded plugin follows Hub");
                }
                Check(a.Capture()==custom && b.Capture()==custom,"Hub unload retains local values");
                b.Choose(3);
                Check(b.Capture()==crystal && a.Capture()==custom,"Independent switch without Hub");
            }
            Check(bus.Count==0,"All IPC endpoints unregistered");
            using(var restart=new Instance("SentinelGoals"))
            {
                Check(restart.Capture()==crystal,"Plugin restart restores local appearance");
                using(var hub=new Instance("SentinelHub"))
                {
                    Check(hub.Capture()==custom && restart.Capture()==custom,"Hub reload synchronizes stored look");
                    Check(hub.Presets==1 && restart.Presets==0,"Preset library stays private on restart");
                    Check((bool)hub.Call("FactoryReset")! && restart.Capture()==obsidian && hub.Presets==0,"Factory reset");
                }
            }
            // Use one isolated UI assembly per directory entry. Exercise both load orders,
            // a local exception, global replacement and persistence with Hub unloaded.
            var liquid=ThemeSpec.LiquidCrystal.Export();
            var clients=new List<Instance>();
            try
            {
                using var hub=new Instance("SentinelHub");
                foreach (string id in Appearance.Plugins.Where(id=>id!="SentinelHub"))
                    clients.Add(new Instance(id));
                clients[0].Choose(ThemeSpec.LiquidCrystalIndex);
                Check(clients[0].Capture()==liquid && hub.Capture()==obsidian,"Prism local picker");
                hub.Apply(3,false);
                Check(clients[0].Capture()==liquid && clients.Skip(1).All(x=>x.Capture()==crystal),"Keep local Prism override");
                hub.Apply(ThemeSpec.LiquidCrystalIndex,true);
                Check(hub.Capture()==liquid && clients.All(x=>x.Capture()==liquid),
                    $"Prism applied across {clients.Count+1} isolated plugin sessions");
            }
            finally { foreach (var client in clients) client.Dispose(); }
            using (var standalone=new Instance("SentinelPrism"))
                Check(standalone.Capture()==liquid,"Prism appearance persists without Hub");
            using (var hub=new Instance("SentinelHub"))
            using (var late=new Instance("SentinelHUD"))
                Check(hub.Capture()==liquid && late.Capture()==liquid,"Prism survives Hub restart and late join");
            Check(bus.Count==0,"Prism IPC cleanup");
            try
            {
                clients.Clear();
                using var hub=new Instance("SentinelHub");
                foreach (string id in Appearance.Plugins.Where(id=>id!="SentinelHub"))
                    clients.Add(new Instance(id));
                clients[0].Choose(4);
                var settings=new ThemeSpec { TextScale=.85f,CompactNavigation=true,BackgroundOpacity=.8f,Compact=true };
                var fields=LookField.Text|LookField.Navigation|LookField.Background;
                Check(hub.Sync(settings,fields) && hub.Matches() && clients.All(x=>x.Matches()),
                    $"85 percent text, compact navigation, 80 percent background across {clients.Count+1} isolated sessions");
                Check(ThemeSpec.TryImport(clients[0].Capture(),out var kept) && kept.Kind==SentinelThemeKind.Imperial,
                    "Field update preserves theme override");
                Check(Appearance.Plugins.All(id=>(string)hub.Call("Delivery",id)! == "Applied"),"Check every receipt");
                var first=Appearance.Plugins.First(id=>id!="SentinelHub");
                Check(hub.Sync(settings with {TextScale=1.2f},LookField.Text,[first]) && clients[0].Matches(1.2f)
                    && clients.Skip(1).All(c=>c.Matches()),"Selected text override");
                Check((bool)hub.Call("Restore",new object[]{new[]{first}})! && clients[0].Matches(),"Restore individual fields");
                Check((bool)clients[0].Call("RestoreProfile",imperial)! && clients.All(x=>x.Matches()),"Profile change retains synchronization");
            }
            finally {foreach(var client in clients)client.Dispose();}
            using(var hub=new Instance("SentinelHub"))
            using(var later=new Instance("SentinelAzure"))
                Check(hub.Matches() && later.Matches(),"Sync restart and later enable");
            Check(bus.Count==0,"Field IPC cleanup");
            Console.WriteLine(total+" successful checks");
        }
        finally
        {
            foreach(string dir in Directory.EnumerateDirectories(root))
            {
                File.Delete(Path.Combine(dir,"appearance.v1.json"));
                Directory.Delete(dir);
            }
            Directory.Delete(root);
        }
    }
}
