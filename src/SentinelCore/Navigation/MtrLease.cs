namespace SentinelCore.Navigation;

/// <summary>AppDomain data is shared across plugin load contexts but never across clients.
/// Only BCL values live in the slot, so an unloaded assembly cannot be rooted by the queue.</summary>
public sealed class MtrLease : IDisposable
{
    private const string Slot = "MarshalTitan.Sentinel.Navigation.v1";
    private static readonly object Gate = string.Intern(Slot);
    private readonly string key;
    private readonly int priority;
    private bool disposed;

    public MtrLease(string plugin, int priority)
    {
        if (string.IsNullOrWhiteSpace(plugin) || plugin.Length > 64 || !plugin.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Use a plugin ID", nameof(plugin));
        key = plugin + "/" + Guid.NewGuid().ToString("N");
        this.priority = Math.Clamp(priority, 0, 100);
    }

    private static Dictionary<string,(int Priority, long Since, long Expiry)> Queue
    {
        get
        {
            if (AppDomain.CurrentDomain.GetData(Slot) is Dictionary<string,(int,long,long)> q) return q;
            var created = new Dictionary<string,(int,long,long)>();
            AppDomain.CurrentDomain.SetData(Slot,created);
            return created;
        }
    }

    private static string? Active
    {
        get
        {
            var owner=AppDomain.CurrentDomain.GetData(Slot + ".Owner") as string;
            // A newer instance can recover a lease whose owner was collected without Dispose.
            // Never expire a live, idle, paused or legacy caller on a timer.
            if (owner!=null && AppDomain.CurrentDomain.GetData(Slot+".Guard") is ValueTuple<string,WeakReference> guard &&
                owner==guard.Item1 && !guard.Item2.IsAlive)
            {
                AppDomain.CurrentDomain.SetData(Slot+".Owner",null);
                AppDomain.CurrentDomain.SetData(Slot+".Guard",null);
                return null;
            }
            return owner;
        }
        set => AppDomain.CurrentDomain.SetData(Slot + ".Owner", value);
    }
    public static string Owner { get { lock (Gate) return Active?.Split('/')[0] ?? ""; } }
    public bool Held { get { lock (Gate) return Active == key; } }
    public bool Other { get { lock (Gate) return Active is { } a && a != key; } }
    public bool Pending { get { lock (Gate) return Queue.TryGetValue(key, out var value) && value.Expiry > Environment.TickCount64; } }

    // Keep cross-plugin cooldown data inside this game process, including a handoff between paths.
    public static bool TryBuff(long now)
    {
        lock (Gate)
        {
            if (Active == null || AppDomain.CurrentDomain.GetData(Slot+".Buff") is long until && now<until) return false;
            AppDomain.CurrentDomain.SetData(Slot+".Buff",now+3000);
            return true;
        }
    }

    public bool Acquire()
    {
        lock (Gate)
        {
            if (disposed) return false;
            if (Active == key) return true;
            var now = Environment.TickCount64;
            var q = Queue;
            foreach (var p in q.Where(x => x.Value.Expiry <= now).Select(x => x.Key).ToArray()) q.Remove(p);
            q[key] = (priority, q.TryGetValue(key, out var prev) ? prev.Since : now, now + 3000);
            if (Active != null || q.OrderByDescending(x => x.Value.Priority).ThenBy(x => x.Value.Since).First().Key != key)
                return false;
            q.Remove(key);
            Active = key;
            AppDomain.CurrentDomain.SetData(Slot+".Guard",(key,new WeakReference(this)));
            return true;
        }
    }

    public void Release()
    {
        lock (Gate)
        {
            Queue.Remove(key);
            if (Active == key) Active = null;
        }
    }
    public void Dispose() { lock (Gate) { disposed = true; Release(); } }
}
