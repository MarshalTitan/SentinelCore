using System.Numerics;
using System.Text.Json;
using Dalamud.Plugin;
using SentinelCore.Ipc;

namespace SentinelCore.UI;

/// <summary>One session per isolated Dalamud plugin assembly. JSON strings are the only boundary type for looks.</summary>
public static partial class Appearance
{
    private const string ReadChannel="Sentinel.SentinelHub.Appearance.Read.v1";
    private const string AssignChannel="Sentinel.SentinelHub.Appearance.Assign.v1";
    private const string ProfileChannel="Sentinel.SentinelHub.Appearance.Profile.v1";
    private static string Channel(string id)=>$"Sentinel.{id}.Appearance.Apply.v1";
    private static Session? active;
    internal static bool Attached => active!=null;
    [ThreadStatic] private static ThemeSpec? preview;
    private static ThemeSpec? Owner => preview ?? active?.Effective;
    // Native/game palettes, profile capture and owner previews never borrow host chrome.
    public static bool OwnerManaged => Owner != null;
    public static ThemeSpec OwnerCurrent => Owner ?? ThemeSpec.BuiltIns[2];
    public static bool OwnerStyled => preview!=null || active?.Style==true;
    public static int OwnerLayout(int local) => Owner is { LocalTheme:false } e ? Math.Min((int)e.Kind,2) : local;
    private static ThemeSpec? Effective => EmbeddedTheme.Active?.Theme ?? Owner;
    public static bool Managed => Effective!=null;
    public static ThemeSpec Current => Effective ?? ThemeSpec.BuiltIns[2];
    public static string Caption => Current.Name;
    public static bool Styled => EmbeddedTheme.Active?.Wire.Styled ?? OwnerStyled;
    public static int Resolve(int local) => EmbeddedTheme.Active?.Wire.Layout ?? OwnerLayout(local);
    public static IReadOnlyList<string> Plugins { get; } = Array.AsReadOnly(HubDirectory.Entries.Select(x=>x.Id).ToArray());
    private static readonly Store Empty=new();
    public static ThemeSpec? Global => active?.Settings.Shared is {} patch ? patch.Merge(active.Settings.Global) : active?.Settings.Global;
    public static IReadOnlyDictionary<string,ThemeSpec> Overrides => (active?.Settings??Empty).Overrides;
    public static IReadOnlyList<ThemeSpec> Presets => (active?.Settings??Empty).Presets;

    public readonly struct PreviewScope : IDisposable
    {
        private readonly ThemeSpec? prior;
        internal PreviewScope(ThemeSpec spec) { prior=preview; preview=spec; }
        public void Dispose() => preview=prior;
    }
    public static PreviewScope Preview(ThemeSpec spec) => new(spec);

    public static IDisposable Attach(IDalamudPluginInterface pi,string id,bool hub=false)
    {
        if (active!=null) throw new InvalidOperationException("A theme session is already active in this plugin.");
        var session=new Session(pi,id,hub);
        active=session;
        session.Start();
        return session;
    }

    public static string Capture(int local=2) => (Owner??ThemeSpec.BuiltIns[IsBuiltIn(local) ? local : 2]).Export();
    public static bool RestoreProfile(string json)
    {
        if (!ThemeSpec.TryImport(json,out var spec) || active==null) return false;
        if (active.IsHub) return Profile(spec);
        if (active.Send(ProfileChannel,json)) return true;
        // No Hub is required for a profile switch among currently loaded plugins.
        if (!active.Receive(json)) return false;
        foreach (string id in Plugins) if (id!=active.Id) active.Send(Channel(id),json);
        return true;
    }

    private static bool IsBuiltIn(int index) => (uint)index < (uint)ThemeSpec.BuiltIns.Count;

    public static void ChooseLocal(int local)
    {
        if (local==-1 && active is {IsHub:false} client)
        {
            if (!client.AssignRemote("@local")) client.Receive("@local");
            return;
        }
        if (IsBuiltIn(local)) ChooseLocal(ThemeSpec.BuiltIns[local]);
    }
    public static bool ChooseLocal(ThemeSpec theme)
    {
        if (active==null || !theme.Valid()) return false;
        if (active.IsHub) return Assign(theme,[active.Id]);
        string json=theme.Export();
        if (active.AssignRemote(json)) return true;
        return active.Receive(json);
    }
    private static bool Profile(ThemeSpec spec) => Change(x=>
    {
        x.Global=spec with {};
        if (!x.Continuous) { x.Shared=null; x.Individual.Clear(); }
        if (x.Shared==null && x.Individual.Count==0) { x.Overrides.Clear(); x.Local.Clear(); }
    },Plugins);
    public static bool Apply(ThemeSpec spec,bool clearOverrides=false)
    {
        if (!spec.Valid()) return false;
        return Change(x=> { x.Global=spec with {}; if(clearOverrides) { x.Overrides.Clear(); x.Local.Clear(); x.Shared=null; x.Individual.Clear(); } },Plugins);
    }
    public static bool Assign(ThemeSpec spec,IEnumerable<string> ids)
    {
        if (!spec.Valid()) return false;
        string[] selected=ids.Distinct().Where(Plugins.Contains).ToArray();
        return selected.Length>0 && Change(x=>{foreach(var id in selected) { x.Local.Remove(id); x.Overrides[id]=spec with {}; }},selected);
    }
    public static bool Restore(IEnumerable<string> ids)
    {
        string[] selected=ids.Distinct().Where(Plugins.Contains).ToArray();
        return selected.Length>0 && Change(x=>{
            foreach(var id in selected)
            {
                x.Overrides.Remove(id); x.Local.Remove(id); x.Individual.Remove(id);
                if (x.Global==null) x.Restored.Add(id);
            }
        },selected);
    }
    public static bool FactoryReset() => Change(x=>
    {
        x.Global=ThemeSpec.BuiltIns[2] with {};
        x.Presets.Clear();
        x.Overrides.Clear();
        x.Local.Clear();
        x.Restored.Clear(); x.Individual.Clear(); x.Shared=null; x.Continuous=true;
    },Plugins);
    private static bool Same(string a,string b) => string.Equals(a.Trim(),b.Trim(),StringComparison.OrdinalIgnoreCase);
    public static bool SavePreset(ThemeSpec spec,string? replaceName=null)
    {
        if (!spec.Valid() || ThemeSpec.BuiltIns.Any(p=>Same(p.Name,spec.Name))) return false;
        int index=replaceName==null ? -1 : Presets.ToList().FindIndex(p=>Same(p.Name,replaceName));
        if (replaceName!=null && index<0 || index<0 && Presets.Count>=100 ||
            Presets.Where((p,i)=>i!=index).Any(p=>Same(p.Name,spec.Name))) return false;
        return Change(x=>{
            var copy=spec with { Name=spec.Name.Trim() };
            if (index<0) x.Presets.Add(copy); else x.Presets[index]=copy;
        },[]);
    }
    public static bool DeletePreset(string name) => Presets.Any(p=>Same(p.Name,name)) &&
        Change(x=>x.Presets.RemoveAll(p=>Same(p.Name,name)),[]);

    private static bool Change(Action<Store> edit,IEnumerable<string> targets)
    {
        if (active is not {IsHub:true} hub) return false;
        var copy=hub.Settings.Copy();
        edit(copy);
        if (!hub.Commit(copy)) return false;
        // Never send a custom preset library, other plugin preferences or identities.
        foreach(string id in targets)
            if (id!=hub.Id) hub.Send(Channel(id),hub.Read(id));
        return true;
    }

    internal sealed class Store
    {
        public int Schema { get; set; }=1;
        public ThemeSpec? Global { get; set; }
        public Dictionary<string,ThemeSpec> Overrides { get; set; }=new();
        public HashSet<string> Local { get; set; }=new();
        public HashSet<string> Restored { get; set; }=new();
        public Selection? Shared {get;set;}
        public bool Continuous {get;set;}=true;
        public Dictionary<string,Selection> Individual {get;set;}=new();
        public List<ThemeSpec> Presets { get; set; }=[];
        internal Store Copy()=>new(){Shared=Shared,Continuous=Continuous,Individual=new(Individual),Global=Global,Overrides=new(Overrides),Presets=[..Presets],Local=[..Local],Restored=[..Restored]};
        internal ThemeSpec? For(string id)
        {
            var local=Local.Contains(id)?null:Overrides.GetValueOrDefault(id)??Global??
                (Restored.Contains(id)?ThemeSpec.BuiltIns[2]:null);
            var basis=Shared?.Merge(local)??local;
            return Individual.GetValueOrDefault(id)?.Merge(basis)??basis;
        }
        internal static Store Decode(string json)
        {
            if (json.Length>512000) return new();
            try
            {
                var v=JsonSerializer.Deserialize<Store>(json,new JsonSerializerOptions{MaxDepth=8,AllowDuplicateProperties=false});
                if(v is {Schema:1,Individual.Count:<=128,Overrides.Count:<=128,Presets.Count:<=100,Local.Count:<=128,Restored.Count:<=128} &&
                    (v.Shared==null || v.Shared.Valid()) && v.Individual.All(k=>Plugins.Contains(k.Key) && k.Value?.Valid()==true) &&
                    v.Local.All(Plugins.Contains) && v.Restored.All(Plugins.Contains) &&
                    (v.Global==null||v.Global.Valid()) && v.Overrides.All(k=>Plugins.Contains(k.Key) && k.Value?.Valid()==true)
                    && v.Presets.All(p=>p?.Valid()==true)) return v;
            }
            catch(JsonException) { }
            return new();
        }
    }

    private sealed class Session(IDalamudPluginInterface pi,string id,bool hub) : IDisposable
    {
        private readonly Stack<Action> cleanup=new();
        private string file="";
        public bool IsHub=>hub;
        public string Id=>id;
        public Store Settings {get;private set;}=new();
        public ThemeSpec? Effective {get;private set;}
        public bool Style {get;private set;}
        private void Set(Store next)
        {
            Settings=next;
            Effective=next.For(id);
            Style=Effective is {} t && (id=="SentinelLeves" || t!=ThemeSpec.BuiltIns[2] && t!=ThemeSpec.BuiltIns[1]);
        }
        private void Register(Action add,Action remove)
        {
            try {add(); cleanup.Push(remove);} catch(Exception) { }
        }
        public string Read(string key)=>Plugins.Contains(key) ? Settings.For(key)?.Export()??(Settings.Local.Contains(key)?"@local":"") : "";
        public string Status(string key)
        {
            try
            {
                var sub=pi.GetIpcSubscriber<string,bool>($"Sentinel.{key}.Appearance.Check.v1");
                if(sub.HasFunction)return sub.InvokeFunc(Read(key))?"Applied":"Waiting for retry";
                return pi.GetIpcSubscriber<string,bool>(Channel(key)).HasFunction?"Update required":"Waiting for plugin";
            }
            catch(Exception){ return "Waiting for plugin"; }
        }
        private static bool FromClient(string key,string payload)
        {
            if(key=="SentinelHub" || !Plugins.Contains(key)) return false;
            if(payload=="@local") return Change(x=>{ x.Overrides.Remove(key); x.Local.Add(key); },[key]);
            return ThemeSpec.TryImport(payload,out var t) && Assign(t,[key]);
        }
        public void Start()
        {
            try
            {
                var dir=pi.GetPluginConfigDirectory();
                file=Path.Combine(dir,"appearance.v1.json");
                if(new FileInfo(file) is {Exists:true,Length:<512001}) Set(Store.Decode(File.ReadAllText(file)));
            }
            catch(Exception) { }
            try
            {
                if (hub)
                {
                    var read=pi.GetIpcProvider<string,string>(ReadChannel);
                    Register(()=>read.RegisterFunc(Read),read.UnregisterFunc);
                    var assign=pi.GetIpcProvider<string,string,bool>(AssignChannel);
                    Register(()=>assign.RegisterFunc(FromClient),assign.UnregisterFunc);
                    var profile=pi.GetIpcProvider<string,bool>(ProfileChannel);
                    Register(()=>profile.RegisterFunc(payload=>ThemeSpec.TryImport(payload,out var t) && Profile(t)),profile.UnregisterFunc);
                    foreach(var target in Plugins)
                        if (target!=id && Read(target) is {Length:>0} payload) Send(Channel(target),payload);
                }
                else
                {
                    var check=pi.GetIpcProvider<string,bool>($"Sentinel.{id}.Appearance.Check.v1");
                    Register(()=>check.RegisterFunc(raw=>raw=="" || (Effective?.Export()??"@local")==raw),check.UnregisterFunc);
                    var provider=pi.GetIpcProvider<string,bool>(Channel(id));
                    Register(()=>provider.RegisterFunc(Receive),provider.UnregisterFunc);
                    var sub=pi.GetIpcSubscriber<string,string>(ReadChannel);
                    if (sub.HasFunction && sub.InvokeFunc(id) is { Length:>0 } json) Receive(json);
                }
            }
            catch(Exception) { /* The local file and legacy configuration remain usable. */ }
        }
        internal bool Send(string channel,string json)
        {
            try
            {
                var sub=pi.GetIpcSubscriber<string,bool>(channel);
                return sub.HasFunction && sub.InvokeFunc(json);
            }
            catch(Exception) {return false;}
        }
        internal bool AssignRemote(string json)
        {
            try
            {
                var sub=pi.GetIpcSubscriber<string,string,bool>(AssignChannel);
                return sub.HasFunction && sub.InvokeFunc(id,json);
            }
            catch(Exception) {return false;}
        }
        internal bool Receive(string json)
        {
            if (hub) return false;
            ThemeSpec? next=null;
            if (json!="" && json!="@local")
            {
                if (!ThemeSpec.TryImport(json,out var theme)) return false;
                next=theme;
            }
            return Effective==next || Commit(new(){Global=next});
        }
        internal bool Commit(Store state)
        {
            if (string.IsNullOrEmpty(file)) return false;
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,JsonSerializer.Serialize(state));
                File.Move(temp,file,true);
                Set(state);
                return true;
            }
            catch(Exception) { return false; }
            finally { try { File.Delete(temp); } catch(Exception) { } }
        }
        public void Dispose()
        {
            while(cleanup.TryPop(out var remove)) try {remove();} catch(Exception) { }
            if (active==this) active=null;
        }
    }
}
