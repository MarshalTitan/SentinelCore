using Dalamud.Plugin;
using SentinelCore.Ipc;
using System.Numerics;
using System.Text.Json;
using Mesh = (uint Territory, bool Ground, bool Flight, bool Jumps, bool Building, float Progress);

namespace SentinelCore.Navigation;

/// <summary>One framework-thread instance per plugin. No service, actor or IPC calls from continuations.</summary>
public sealed partial class MtrNavigation : IDisposable
{
    public const string Repository = "https://love.puni.sh/ment.json";
    public const string Source = "https://github.com/PunishXIV/MappingTheRealm";
    private const string Prefix = "MappingTheRealm.";
    private readonly IDalamudPluginInterface pi;
    private readonly string plugin, initial;
    private readonly Func<uint> territory;
    private readonly Func<Vector3?> position;
    private readonly int priority;
    private readonly bool previewOnly;
    private readonly MtrLease lease;
    private string workflow;
    private Action? detach;
    private long nextCheck, nextDiscovery, nextPreferences, lastReport;
    private string lastCode = "";
    private MtrPreferences preferences = new();
    private CancellationTokenSource epoch = new();
    private uint zone;
    private bool disposed, reserved, busy, building, moving, finding, ready, inControl;
    private int calculationError;
    public Action<string>? OnControl { get; set; }

    /// <summary>True during the synchronous pause notification triggered by movement input.
    /// Consumers that distinguish a temporary handoff should capture this in OnControl.
    /// Explicit IPC controls, failures and later callbacks never inherit it.</summary>
    public bool HandlingManualOverride { get; private set; }

    private void PauseForInput()
    {
        Report("ManualOverride");
        HandlingManualOverride = true;
        try { Pause(); }
        finally { HandlingManualOverride = false; }
    }

    public MtrNavigation(IDalamudPluginInterface pi, string plugin, Func<uint> territory,
        Func<Vector3?> position, string workflow = "Navigation", int priority = 50, bool previewOnly = false)
    {
        this.pi = pi;
        this.plugin = plugin;
        this.territory = territory;
        this.position = position;
        this.priority = priority;
        this.previewOnly = previewOnly;
        initial = this.workflow = Label(workflow);
        lease = new(plugin,priority);
        if (!previewOnly)
        {
            try { runtime=pi.Create<MovementRuntime>(); Pilot=runtime; }
            catch { runtime=null; }
        }
        if (!previewOnly)
        {
            try
            {
                var state = pi.GetIpcProvider<string>(Key(plugin,"State"));
                var control = pi.GetIpcProvider<string,bool>(Key(plugin,"Control"));
                state.RegisterFunc(() => JsonSerializer.Serialize(Snapshot));
                detach = state.UnregisterFunc;
                control.RegisterFunc(Control);
                detach += control.UnregisterFunc;
            }
            catch
            {
                // Hub is optional. A failed control registration must not disable standalone play.
                try { detach?.Invoke(); } catch { }
                detach = null;
            }
        }
    }

    public bool Installed { get; private set; }
    public bool Enabled { get; private set; }
    public string Version { get; private set; } = "";
    public int ApiVersion { get; private set; }
    public bool Compatible { get; private set; }
    public bool IsReady => !disposed && ready;
    public bool CanFly { get; private set; }
    public float Progress { get; private set; }
    public bool Busy => busy || Owns || lease.Other;
    public bool IsRecovering => RecoveringObstacle || (retryAt != 0 && saved != null);
    public bool Owns => route != null || stopping != null || IsRecovering;
    public bool IsMoving => route != null && moving;
    public bool IsPathfinding => route != null && finding;
    public bool Paused { get; private set; }
    public bool Blocked => disposed || Paused || lease.Other || stopping != null;
    public bool MovementAllowed => !previewOnly && !Blocked && IsReady && (!busy || Owns);
    public float Tolerance => route?.Radius ?? 0.5f;
    public IReadOnlyList<Vector3> Waypoints => retryAt != 0 && saved != null ? saved.Points : remaining;
    public string Error { get; private set; } = "";
    public string Status => !Installed ? "Not installed" : !Enabled ? "Installed but disabled" :
        !supported ? "Incompatible version" : ApiVersion > 0 && ApiVersion != 1 ? "Incompatible IPC" :
        !Compatible ? "IPC unavailable" : Paused ? (Error.Length > 0 ? "Navigation failed" : "Paused") :
        !ready ? (building ? "Building navigation mesh" : "Loading") : Busy ? "Busy" :
        Error.Length > 0 ? "Navigation failed" : CanFly ? "Flight navigation ready" : "Ground navigation ready";
    private bool supported;
    public MtrStatus Snapshot => new()
    {
        Plugin = plugin, Workflow = workflow, Installed = Installed, Enabled = Enabled,
        Version = Version, ApiVersion = ApiVersion, Compatible = Compatible, Territory = zone,
        IsReady = IsReady, CanFly = CanFly, Building = building, Progress = Progress,
        Owns = lease.Held, Pending = lease.Pending, Priority = priority, Busy = Busy || reserved, Paused = Paused,
        Status = Status, Mode = stopping != null ? "Stopping" : route?.Mode ?? (reserved ? "External" : "Idle"),
        Destination = (route ?? saved)?.Label ?? "", Distance = distance, EtaSeconds = eta,
        Error = Error, Retries = retries, LastSuccess = lastSuccess,
        Motion = MotionState, Navigating = route!=null && !Paused && lease.Held,
        Recoveries = recoveries, LastDecision = decision, Sequence = routeSequence,
        RemainingPath = pathDistance, StationarySeconds = route is {Local:true} ? tracker.StationarySeconds : null
    };

    private static string Key(string id,string op) => $"Sentinel.{id}.Navigation.{op}.v1";
    private static string Label(string text) => new(text.Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_').Take(64).ToArray());
    public static IReadOnlyList<MtrStatus> ReadAll(IDalamudPluginInterface pi)
    {
        List<MtrStatus> states = [];
        foreach (var entry in HubDirectory.Entries)
        {
            try
            {
                var read = pi.GetIpcSubscriber<string>(Key(entry.Id,"State"));
                if (read.HasFunction && read.InvokeFunc() is { Length: > 1 and < 8192 } json &&
                    JsonSerializer.Deserialize<MtrStatus>(json) is { } state && state.Plugin == entry.Id)
                    states.Add(state);
            }
            catch { /* an optional peer may unload mid-query */ }
        }
        return states;
    }
    public static bool Send(IDalamudPluginInterface pi, string plugin, string command)
    {
        if (HubDirectory.Find(plugin) == null) return false;
        try
        {
            var send = pi.GetIpcSubscriber<string,bool>(Key(plugin,"Control"));
            return send.HasFunction && send.InvokeFunc(command);
        }
        catch { return false; }
    }
    public bool Report(string code)
    {
        code = Label(code);
        if (code!="MeshChanged") decision=code;
        if (!Optimization.RecordDiagnostics) return false;
        long now = Environment.TickCount64;
        if (disposed || code.Length == 0 || (code == lastCode && now-lastReport < 3000)) return false;
        lastCode = code;
        lastReport = now;
        try
        {
            var send = pi.GetIpcSubscriber<string,bool>("SentinelRewind.Navigation.Event.v1");
            return send.HasFunction && send.InvokeFunc(JsonSerializer.Serialize(new MtrEvent(code,Snapshot)));
        }
        catch { return false; }
    }

    public void Refresh()
    {
        nextCheck = nextPreferences = nextDiscovery = 0;
        Tick();
    }
    public void Tick()
    {
        if (disposed) return;
        long now = Environment.TickCount64;
        uint current = territory();
        if (current != zone)
        {
            zone = current;
            RenewEpoch();
            nextCheck = 0;
            if (route is { Local: true } || saved is { Local:true })
            {
                Stop();
                Report("ZoneChanged");
            }
        }
        if (Interlocked.Exchange(ref calculationError,0) != 0) Report("CalculationFailed");
        if (!Paused && route!=null && ManualInput(now))
        {
            PauseForInput();
            return;
        }
        if (now < nextCheck) return;
        nextCheck = now + (Owns ? Optimization.Enabled && Optimization.AdaptiveUpdates ?
            (stopping!=null || distance<=8 ? 75 : finding ? 220 : 150) : 150 : 750);
        if (now >= nextPreferences)
        {
            nextPreferences = now + 2000;
            preferences = new();
            try
            {
                var get = pi.GetIpcSubscriber<string>("SentinelHub.Navigation.Preferences.v1");
                if (get.HasFunction && get.InvokeFunc() is { Length: > 1 and <= 65536 } json)
                    preferences = JsonSerializer.Deserialize<MtrPreferences>(json) ?? new();
            }
            catch { /* standalone defaults */ }
            Optimization=preferences.Effective(plugin);
        }
        var previous = (ready,building,CanFly,Compatible);
        Probe(now);
        if (previous != (ready,building,CanFly,Compatible)) Report("MeshChanged");
        if (previous.Compatible && !Compatible) RenewEpoch();
        if (!previewOnly) MonitorRoute(now);
    }
    private void RenewEpoch()
    {
        var old = epoch;
        epoch = new();
        try { old.Cancel(); } catch { }
        old.Dispose();
    }
    private void Probe(long now)
    {
        ready = CanFly = Compatible = busy = building = moving = finding = false;
        ApiVersion = 0;
        Progress = 0;
        try
        {
            if (now >= nextDiscovery)
            {
                nextDiscovery = now + (Owns ? 750 : 3000);
                var provider = pi.InstalledPlugins.Where(x => x.InternalName == "MappingTheRealm").OrderByDescending(x => x.IsLoaded).FirstOrDefault();
                Installed = provider != null;
                Enabled = provider?.IsLoaded == true;
                Version = provider?.Version?.ToString() ?? "";
                supported = provider?.Version is { Major: >= 2 };
            }
            if (!Enabled || !supported) return;
            ApiVersion = Read<int>("ApiVersion");
            if (ApiVersion != 1) return;
            var mesh = Read<Mesh>("GetMeshStatus");
            var available = Read<bool>("IsReady");
            busy = Read<bool>("IsPathing");
            moving = Read<bool>("IsMoving");
            finding = Read<bool>("IsPathfinding");
            busy |= moving;
            var flight = Read<bool>("CanFly");
            Compatible = pi.GetIpcSubscriber<Vector3,Vector3,bool,CancellationToken,Task<Vector3[]>>(Prefix+"CalculatePath").HasFunction &&
                ((previewOnly && plugin != "SentinelHub") || (pi.GetIpcSubscriber<bool>(Prefix+"IsPathingForCaller").HasFunction &&
                pi.GetIpcSubscriber<Task>(Prefix+"StopAsync").HasFunction &&
                pi.GetIpcSubscriber<Vector3,bool,Task>(Prefix+"MoveTo").HasFunction &&
                pi.GetIpcSubscriber<Vector3[],bool,Task>(Prefix+"MoveAlongPath").HasFunction));
            building = mesh.Building;
            Progress = float.IsFinite(mesh.Progress) ? Math.Clamp(mesh.Progress,0,1) : 0;
            ready = Compatible && available && zone != 0 && mesh.Territory == zone && mesh.Ground;
            CanFly = ready && mesh.Flight && flight;
        }
        catch { nextDiscovery = 0; }
    }
    private T Read<T>(string channel) => pi.GetIpcSubscriber<T>(Prefix+channel).InvokeFunc();
    public void Dispose()
    {
        if (disposed) return;
        if (!previewOnly) Stop();
        disposed = true;
        RenewEpoch();
        epoch.Dispose();
        lease.Dispose();
        if (detach != null)
            foreach (Action release in detach.GetInvocationList())
                try { release(); } catch { }
        detach = null;
        OnControl = null;
    }
}
