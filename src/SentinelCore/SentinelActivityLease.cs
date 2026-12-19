namespace SentinelCore;

/// <summary>
/// Exclusive activity ownership inside one game process. Use before dispatching actions,
/// hold through acknowledgement and release on stop, handoff, logout and unload.
/// Cooperating plugins use separate copies of Core in different assembly load contexts.
/// </summary>
public sealed class SentinelActivityLease : IDisposable
{
    private const string Slot = "MarshalTitan.Sentinel.Activity.Owner.v1";
    // Keep only BCL data in the process-wide domain. Do not root any plugin or callback.
    private static readonly object Gate = string.Intern("MarshalTitan.Sentinel.Activity.Gate.v1");
    private readonly string token;
    private bool disposed;

    public SentinelActivityLease(string internalName)
    {
        if (string.IsNullOrEmpty(internalName) || internalName.Length > 64 ||
            !internalName.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new ArgumentException("Use a plugin internal name.", nameof(internalName));
        token = internalName + "/" + Guid.NewGuid().ToString("N");
    }

    private static string? Active => AppDomain.CurrentDomain.GetData(Slot) as string;
    public static string CurrentOwner
    {
        get
        {
            lock (Gate)
            {
                var value = Active;
                return value is null ? "" : value.Split('/', 2)[0];
            }
        }
    }
    public bool IsHeld { get { lock (Gate) return !disposed && Active == token; } }

    public bool TryAcquire()
    {
        lock (Gate)
        {
            if (disposed) return false;
            if (Active is { } current) return current == token;
            AppDomain.CurrentDomain.SetData(Slot, token);
            return true;
        }
    }

    public void Release()
    {
        lock (Gate)
            if (Active == token) AppDomain.CurrentDomain.SetData(Slot, null);
    }

    public void Dispose()
    {
        lock (Gate)
        {
            disposed = true;
            Release();
        }
    }
}
