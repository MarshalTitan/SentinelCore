using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace SentinelCore.UI;

/// <summary>One instance per Dalamud load context. Storage owns preferences. IPC only
/// announces changes, advertises live capabilities and embeds the owner's editor.</summary>
public static partial class HudStudio
{
    private const string Hud="SentinelHUD", Prism="SentinelPrism";
    private static readonly string[] Peers=[Hud,Prism,"SentinelHub","SentinelProfiles"];
    private static Session? session;
    public static bool Connected => session?.Ready==true;
    public static event Action? Changed;
    private static string Channel(string id)=>"Sentinel."+id+".HudStudio.v1";

    public static IDisposable Connect(IDalamudPluginInterface pi,string plugin,IFramework framework,
        IClientState client,IPlayerState player,Func<string,bool>? drawHud=null)
    {
        ulong Current()=> !client.IsLoggedIn ? 0 : player.IsLoaded && player.ContentId!=0 ? player.ContentId : ulong.MaxValue;
        return AttachStudio(pi,plugin,framework,Current,drawHud);
    }

    private static IDisposable AttachStudio(IDalamudPluginInterface pi,string plugin,IFramework? framework,
        Func<ulong> character,Func<string,bool>? drawHud)
    {
        if (!Peers.Contains(plugin)) throw new ArgumentException("Unknown studio host.",nameof(plugin));
        session?.Dispose();
        var next=new Session(pi,plugin,framework,character,drawHud);
        session=next;
        next.Start();
        return next;
    }

    // Renderers report original preferences, never a result from For(). This prevents
    // a suppressed replacement from turning its own saved preference off.
    public static void ReportHud(params string[] enabled) =>
        session?.Report(Hud,new(true,enabled.Where(SupportsHud).Distinct().Order().ToArray(),null));
    public static void ReportPrism(bool ready,string[] enabled,HudLook theme) =>
        session?.Report(Prism,new(ready,enabled.Where(Labels.ContainsKey).Distinct().Order().ToArray(),
            theme.Valid ? theme : null));

    private sealed record Capability(bool Ready,string[] Enabled,HudLook? Theme)
    {
        internal bool Valid => Enabled is { Length:<=14 } && Enabled.All(Labels.ContainsKey) && Theme?.Valid!=false;
    }

    private sealed class Session(IDalamudPluginInterface pi,string plugin,IFramework? framework,
        Func<ulong> character,Func<string,bool>? drawHud) : IDisposable
    {
        internal readonly Dictionary<string,HudDecision> Decisions=new();
        internal readonly Editor Ui=new();
        internal Book Data=Book.Empty();
        internal string Error="";
        internal bool Ready=>file!=null && owner!=0 && !damaged && !disposed;
        internal Capability? HudState,PrismState;
        private string? file;
        private ulong owner;
        private string local="";
        private long checkAt;
        private bool disposed,damaged,sending,drawing;
        private Action? unregister;

        internal bool IsCurrent()
        {
            try { return Ready && owner==character(); } catch { return false; }
        }

        internal void Start()
        {
            try
            {
                var endpoint=pi.GetIpcProvider<string,string>(Channel(plugin));
                endpoint.RegisterFunc(Receive);
                unregister=endpoint.UnregisterFunc;
            }
            catch { Error="Studio connection unavailable. Reload the affected plugin."; }
            if (framework!=null) framework.Update+=Tick;
            CheckOwner();
            Discover();
            Rebuild();
        }

        private void Tick(IFramework _)
        {
            long now=Environment.TickCount64;
            if (now<checkAt) return;
            checkAt=now+300;
            CheckOwner();
        }

        private void CheckOwner()
        {
            ulong next;
            try { next=character(); } catch { return; }
            if (next==ulong.MaxValue) next=0;
            if (owner==next) return;
            owner=next;
            file=null;
            Data=Book.Empty();
            damaged=false;
            Ui.Reset();
            if (owner!=0)
            {
                try
                {
                    string token=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"SentinelStudio/v1/{owner:X16}")));
                    var parent=Directory.GetParent(Path.TrimEndingDirectorySeparator(pi.GetPluginConfigDirectory()))!;
                    file=Path.Combine(parent.FullName,"SentinelShared","HudStudio",token+".json");
                    Reload();
                }
                catch { damaged=true; Error="Shared settings directory unavailable."; }
            }
            Rebuild();
        }

        internal bool CanRecover => damaged && file!=null && File.Exists(file+".bak");
        internal void Recover()
        {
            if (!CanRecover || file==null) return;
            try
            {
                if (owner!=character()) return;
                using var writer=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                if (Read(file+".bak").Revision==Guid.Empty) throw new InvalidDataException();
                // Never replace a book repaired by another process during review.
                try { Read(); }
                catch (Exception ex) when (ex is JsonException or InvalidDataException)
                {
                    File.Replace(file+".bak",file,file+"."+Guid.NewGuid().ToString("N")+".invalid");
                }
                Reload();
            }
            catch { Error="Could not recover this backup. Existing data was kept."; return; }
            Rebuild();
            Broadcast("reload");
        }

        private Book Read(string? path=null)
        {
            path??=file;
            if (path==null) throw new InvalidOperationException();
            var info=new FileInfo(path);
            if (!info.Exists) return Book.Empty();
            if (info.Length is <=0 or >524288) throw new InvalidDataException();
            var book=JsonSerializer.Deserialize<Book>(File.ReadAllBytes(path),Json);
            if (book?.Valid!=true || book.Revision==Guid.Empty) throw new InvalidDataException();
            return book;
        }

        private void Reload()
        {
            try
            {
                var latest=Read();
                if (latest.Revision!=Data.Revision) Ui.Invalidate();
                Data=latest;
                damaged=false;
                Error="";
            }
            catch
            {
                damaged=true;
                Error="Cannot read this character's saved HUD appearance. Existing file left intact.";
            }
        }

        internal bool Change(Book next)
        {
            if (!Ready || file==null || sending || !next.Valid) return false;
            if (ReferenceEquals(next,Data)) return true;
            bool wrote=false;
            try
            {
                if (!IsCurrent()) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                // Cross-client guard. Reject, reload and show conflicts instead of losing a change.
                using var writer=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
                var disk=Read();
                if (disk.Revision!=Data.Revision)
                {
                    Data=disk;
                    Ui.Invalidate();
                    Error="Another client changed this appearance. Its settings were loaded. Review and retry.";
                }
                else
                {
                    next=next with {Revision=Guid.NewGuid()};
                    var temp=file+"."+next.Revision.ToString("N")+".tmp";
                    try
                    {
                        var bytes=JsonSerializer.SerializeToUtf8Bytes(next,Json);
                        if (bytes.Length>524288) throw new InvalidDataException();
                        File.WriteAllBytes(temp,bytes);
                        if (File.Exists(file)) File.Replace(temp,file,file+".bak");
                        else File.Move(temp,file);
                    }
                    finally { try { File.Delete(temp); } catch { } }
                    Data=next;
                    Error="";
                    wrote=true;
                }
            }
            catch { Error="Could not save shared appearance. Check storage and retry."; return false; }
            Rebuild();
            if (wrote) Broadcast("reload");
            return wrote;
        }

        internal void Report(string source,Capability state)
        {
            if (source!=plugin || !state.Valid || disposed) return;
            var json=JsonSerializer.Serialize(state,Json);
            if (json==local) return;
            local=json;
            SetState(source,state);
            Broadcast("state/"+source);
        }

        private void SetState(string from,Capability? cap)
        {
            if (from==Hud) HudState=cap;
            if (from==Prism) PrismState=cap;
            Rebuild();
        }

        private void Discover()
        {
            if (plugin!=Hud) Query(Hud);
            if (plugin!=Prism) Query(Prism);
        }

        private void Query(string source)
        {
            Capability? current=null;
            try
            {
                var json=Send(source,"get");
                if (json.Length is >0 and <8192)
                {
                    var value=JsonSerializer.Deserialize<Capability>(json,Json);
                    if (value?.Valid==true) current=value;
                }
            }
            catch { }
            SetState(source,current);
        }

        private void Rebuild()
        {
            bool dirty=false;
            foreach (var id in Ids)
            {
                var value=Resolve(Data.Current.Get(id),HudState?.Enabled.Contains(id)==true,
                    PrismState?.Ready==true,PrismState?.Enabled.Contains(id)==true,PrismState?.Theme);
                if (!Decisions.TryGetValue(id,out var prior) || value!=prior) dirty=true;
                Decisions[id]=value;
            }
            if (dirty && !sending)
            {
                sending=true;
                try { Changed?.Invoke(); } catch { Error="An appearance listener could not update."; }
                finally { sending=false; }
            }
        }

        internal bool DrawLocal(string id)
        {
            if (drawing || !SupportsHud(id) || !IsCurrent()) return false;
            if (plugin!=Hud) return Send(Hud,"draw/"+id)=="ok";
            drawing=true;
            try { return drawHud?.Invoke(id)==true; }
            finally { drawing=false; }
        }

        private string Receive(string command)
        {
            if (disposed || command is not {Length:>0 and <80}) return "";
            if (command=="get") return local;
            if (framework?.IsInFrameworkUpdateThread==false)
            {
                if (command=="reload" || command=="state/"+Hud || command=="state/"+Prism ||
                    command=="left/"+Hud || command=="left/"+Prism)
                    _=framework.RunOnFrameworkThread(() => { Receive(command); });
                return "";
            }
            if (command=="reload" && file!=null)
            {
                Reload();
                Rebuild();
            }
            else if (command=="state/"+Hud || command=="state/"+Prism) Query(command[6..]);
            else if (command=="left/"+Hud || command=="left/"+Prism) SetState(command[5..],null);
            else if (plugin==Hud && command.StartsWith("draw/",StringComparison.Ordinal) &&
                DrawLocal(command[5..])) return "ok";
            return "";
        }

        private string Send(string target,string command)
        {
            try
            {
                var peer=pi.GetIpcSubscriber<string,string>(Channel(target));
                if (peer.HasFunction) return peer.InvokeFunc(command)??"";
            }
            catch { }
            return "";
        }
        private void Broadcast(string message)
        {
            foreach (var other in Peers) if (other!=plugin) Send(other,message);
        }

        internal void Refresh()
        {
            CheckOwner();
            if (file!=null) Reload();
            Discover();
            Rebuild();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            if (framework!=null) framework.Update-=Tick;
            try { unregister?.Invoke(); } catch { }
            if (plugin is Hud or Prism) Broadcast("left/"+plugin);
            if (session==this) session=null;
        }
    }
}
