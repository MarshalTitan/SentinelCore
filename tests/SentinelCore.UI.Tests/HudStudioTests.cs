using System.Reflection;
using System.Text.Json;
using Dalamud.Plugin;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

public class HudStudioTests : DispatchProxy
{
    private static readonly Dictionary<string,Delegate> Bus=new();
    private string channel="",directory="";
    private static int calls,checks;
    private static ulong character=100;
    private static string root="";
    private static readonly byte[] Image=File.ReadAllBytes(typeof(HudStudio).Assembly.Location);

    protected override object? Invoke(MethodInfo? method,object?[]? args)
    {
        switch (method!.Name)
        {
            case "GetPluginConfigDirectory": return directory;
            case "GetIpcProvider":
            case "GetIpcSubscriber":
                var client=(HudStudioTests)Create(method.ReturnType,typeof(HudStudioTests));
                client.channel=(string)args![0]!;
                return client;
            case "RegisterFunc": Bus.Add(channel,(Delegate)args![0]!); return null;
            case "UnregisterFunc": Bus.Remove(channel); return null;
            case "get_HasFunction": return Bus.ContainsKey(channel);
            case "InvokeFunc":
                if (++calls>120) throw new InvalidOperationException("loop");
                return Bus[channel].DynamicInvoke(args);
            default: throw new InvalidOperationException(method.Name);
        }
    }

    private sealed class Host : IDisposable
    {
        private readonly Type type;
        private readonly IDisposable session;
        public int Draws;
        public Host(string name,bool current=false)
        {
            type=current ? typeof(HudStudio) : Assembly.Load(Image).GetType("SentinelCore.UI.HudStudio")!;
            var pi=Create<IDalamudPluginInterface,HudStudioTests>();
            ((HudStudioTests)pi).directory=Path.Combine(root,"Sentinel"+name);
            session=(IDisposable)type.GetMethod("AttachStudio",BindingFlags.NonPublic|BindingFlags.Static)!
                .Invoke(null,[pi,"Sentinel"+name,null,(Func<ulong>)(()=>character),
                    (Func<string,bool>)(_=>{ Draws++; return true; })])!;
            if (name=="HUD") Call("ReportHud",(object)new[]{"parameters","casts"});
            if (name=="Prism") Call("ReportPrism",true,new[]{"parameters","party"},
                JsonSerializer.Deserialize("{\"Opacity\":0.7}",type.Assembly.GetType("SentinelCore.UI.HudLook")!));
        }
        public object? Call(string method,params object?[] args)=>type.GetMethod(method)!.Invoke(null,args);
        public string Data=>(string)Call("Export")!;
        public bool Import(string json)=>(bool)Call("Import",json,true)!;
        public HudDecision Read(string id)=>JsonSerializer.Deserialize<HudDecision>(JsonSerializer.Serialize(Call("For",id)));
        public void Dispose()=>session.Dispose();
    }

    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }
    public static void Run()
    {
        root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Studio-"+Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            foreach (var mode in Enum.GetValues<HudMode>())
            foreach (bool enabled in new[]{false,true})
            foreach (bool loaded in new[]{false,true})
            foreach (bool ready in new[]{false,true})
            {
                var d=HudStudio.Resolve(new(){Mode=mode,Enabled=enabled},loaded,ready,true);
                Check(!(d.AllowHud && loaded && d.UsePrism),"dual rendering");
                Check(d.UsePrism==(enabled && ready && mode!=HudMode.Native && !(loaded && d.AllowHud)),"native handoff");
                Check(d.AllowHud==(mode is HudMode.Automatic or HudMode.Hud or HudMode.Combined),"ownership");
            }
            using (var p=new Host("Prism"))
                Check(p.Read("parameters").UsePrism && !p.Read("focus").UsePrism,"standalone Prism");
            using (var h=new Host("HUD"))
                Check(h.Read("parameters").AllowHud && !h.Read("parameters").UsePrism,"standalone HUD");
            var hud=new Host("HUD");
            var prism=new Host("Prism");
            Check(!prism.Read("parameters").UsePrism && hud.Read("party").UsePrism,"automatic handoff");
            Check(Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length==0,"no initialization writes");
            var previous=prism.Data;
            using (var hub=new Host("Hub",true))
            {
                Check(HudStudio.Set("parameters",new(){Mode=HudMode.Combined,Thickness=3}),"Hub change");
                Check(hud.Read("parameters").Look.Opacity==.7f && prism.Read("parameters").Look.Thickness==3,"combined");
                Check(prism.Data==hud.Data && hud.Data==hub.Data,"synchronous replication");
                Check((bool)prism.Call("SetEnabled","party",false)! && !HudStudio.For("party").UsePrism,"Prism to Hub");
                Check(hud.Import("""{"Schema":1,"Elements":{"casts":{"Mode":1,"Opacity":0.2}}}""") &&
                    !prism.Read("casts").AllowHud && !HudStudio.For("casts").UsePrism,"HUD to all");
                using var profiles=new Host("Profiles");
                var saved=profiles.Data;
                Check(saved==hud.Data && !saved.Contains("Revision") && !saved.Contains("Presets"),"late Profiles");
                Check(profiles.Import(previous) && hud.Data==previous && profiles.Import(saved),"profile round trip");
                foreach (var json in new[]{"{}", """{"Schema":2,"Elements":{}}""",
                    """{"Schema":1,"Schema":1,"Elements":{}}""",
                    """{"Schema":1,"Elements":{"party":{"Mode":4}}}""",
                    """{"Schema":1,"Elements":{"casts":{"Opacity":9}}}""",
                    """{"Schema":1,"Elements":{"unknown":{}}}"""})
                    Check(!profiles.Import(json) && hub.Data==saved,"malformed input");
                var path=Directory.GetFiles(root,"*.json",SearchOption.AllDirectories).Single();
                var before=File.ReadAllText(path);
                int ipc=calls;
                Check(profiles.Import(saved) && ipc==calls && before==File.ReadAllText(path),"unchanged profile");
                for (int i=0;i<2000;i++) _=HudStudio.For("party");
                long alloc=GC.GetAllocatedBytesForCurrentThread();
                for (int i=0;i<100000;i++) _=HudStudio.For("party");
                Check(GC.GetAllocatedBytesForCurrentThread()==alloc && ipc==calls,"cached decisions");
                Check(File.Exists(path+".bak"),"backup");
                character=101;
                Check(HudStudio.Export()=="" && !HudStudio.Import(previous,true),"late character guard");
                character=100;
                if (OperatingSystem.IsWindows()) Windows();
                var edited=System.Text.Json.Nodes.JsonNode.Parse(before)!;
                edited["Revision"]=Guid.NewGuid();
                File.WriteAllText(path,edited.ToJsonString());
                Check(!HudStudio.Import(previous,true) && HudStudio.Export()==saved,"stale writer refused");
                Check(HudStudio.SetEnabled("parameters",true),"retry changed revision");
                Check(Bus.Values.Count==4 && calls<120,"no echo");
                Check((string)Bus["Sentinel.SentinelHUD.HudStudio.v1"].DynamicInvoke("draw/parameters")! == "ok"
                    && hud.Draws==1,"embedded inspector");
                hud.Dispose();
                Check(HudStudio.For("parameters").UsePrism,"HUD unload fallback");
                prism.Dispose();
                Check(!HudStudio.For("parameters").UsePrism,"Prism unload fallback");
                previous=hub.Data;
            }
            character=101;
            using (var other=new Host("Prism")) Check(other.Data!=previous,"character separation");
            character=100;
            using (var reload=new Host("HUD")) Check(reload.Data==previous,"restart");
            var book=Directory.GetFiles(root,"*.json",SearchOption.AllDirectories).Single();
            File.WriteAllText(book,"{invalid");
            using (var repair=new Host("Hub",true))
            {
                Check(!HudStudio.Connected && !repair.Import(previous) && File.ReadAllText(book)=="{invalid","reject damaged book");
                var instance=typeof(HudStudio).GetField("session",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
                instance.GetType().GetMethod("Recover",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(instance,null);
                Check(HudStudio.Connected && Directory.GetFiles(root,"*.invalid",SearchOption.AllDirectories).Length==1,"restore backup");
            }
            Check(Bus.Count==0,"disposal");
            Console.WriteLine($"PASS {checks} studio checks across four isolated hosts");
        }
        finally { Directory.Delete(root,true); }
    }
    private static unsafe void Windows()
    {
        var context=ImGui.CreateContext();
        try
        {
            var io=ImGui.GetIO();
            io.IniFilename=null;
            io.LogFilename=null;
            io.DisplaySize=new(1300,1200);
            io.DeltaTime=1f/60;
            io.Fonts.AddFontDefault();
            Check(io.Fonts.Build(),"atlas");
            foreach (int width in new[]{370,720,1150})
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowSize(new(width,1060));
                ImGui.Begin("Shared studio");
                foreach (var id in HudStudio.Ids)
                {
                    ImGui.PushID("Sentinel.HudStudio.v1");
                    ImGui.PushID(id);
                    ImGui.GetStateStorage().SetInt(ImGui.GetID(HudStudio.Name(id)),1);
                    ImGui.PopID();
                    ImGui.PopID();
                }
                HudStudio.Draw();
                ImGui.End();
                ImGui.Render();
            }
        }
        finally { ImGui.DestroyContext(context); }
    }
}
