using Dalamud.Plugin;
using SentinelCore.Diagnostics;

namespace SentinelCore.UI;

/// <summary>Optional, process-local notification. No retained payloads, strings or remote transports.</summary>
public sealed class SentinelSignals(IDalamudPluginInterface pi, SignalSource source) : IDisposable
{
    private const string Channel = "Sentinel.SentinelCore.Signal.v1";
    private volatile bool stopped;

    public void Emit(SignalKind kind, int value = 0)
    {
        if (stopped || !new SentinelSignal(source, kind, value).Valid) return;
        try { pi.GetIpcProvider<int, int, int, object>(Channel).SendMessage((int)source, (int)kind, value); }
        catch (Exception) { /* Diagnostics must never block an action or require a listener. */ }
    }

    public static IDisposable Listen(IDalamudPluginInterface pi, Action<SentinelSignal> receive)
    {
        void Message(int plugin, int code, int value)
        {
            var signal = new SentinelSignal((SignalSource)plugin, (SignalKind)code, value);
            if (!signal.Valid) return;
            try { receive(signal); }
            catch (Exception) { /* Isolate receivers from each other. */ }
        }
        try
        {
            var listener = pi.GetIpcSubscriber<int, int, int, object>(Channel);
            listener.Subscribe(Message);
            return new Subscription(() => listener.Unsubscribe(Message));
        }
        catch (Exception) { return new Subscription(null); }
    }

    public void Dispose() => stopped = true;

    private sealed class Subscription(Action? detach) : IDisposable
    {
        public void Dispose()
        {
            try { Interlocked.Exchange(ref detach, null)?.Invoke(); }
            catch (Exception) { /* The IPC service may already have shut down. */ }
        }
    }
}
