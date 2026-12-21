using Dalamud.Plugin;
using SentinelCore.Ipc;

namespace SentinelCore.UI;

/// <summary>Optional versioned registration. Run callbacks on the game thread, never accept chat commands.</summary>
public sealed class WorkflowPort : IDisposable
{
    private Action? detach;
    private bool busy;
    private static string Key(string id, string key) => SentinelIpcContract.Endpoint(id, key);

    public WorkflowPort(IDalamudPluginInterface pi, string id, Func<WorkflowState> read, Func<string,bool> control)
    {
        try
        {
            var report = pi.GetIpcProvider<string>(Key(id, "Workflow"));
            var command = pi.GetIpcProvider<string,bool>(Key(id, "Control"));
            report.RegisterFunc(() => read().Encode());
            detach = report.UnregisterFunc;
            command.RegisterFunc(action =>
            {
                if (busy || detach == null) return false;
                busy = true;
                try { return read().Allows(action, id, SentinelActivityLease.CurrentOwner) && control(action); }
                catch { return false; }
                finally { busy = false; }
            });
            detach += command.UnregisterFunc;
        }
        catch { Dispose(); }
    }

    public static WorkflowState? Read(IDalamudPluginInterface pi, string id)
    {
        try
        {
            var remote = pi.GetIpcSubscriber<string>(Key(id, "Workflow"));
            return remote.HasFunction ? WorkflowState.Decode(remote.InvokeFunc()) : null;
        }
        catch { return null; }
    }
    public static bool Request(IDalamudPluginInterface pi, string id, string action)
    {
        try
        {
            if (Read(pi,id)?.Allows(action, id, SentinelActivityLease.CurrentOwner) != true) return false;
            var remote = pi.GetIpcSubscriber<string,bool>(Key(id, "Control"));
            return remote.HasFunction && remote.InvokeFunc(action);
        }
        catch { return false; }
    }
    public void Dispose()
    {
        var actions = Interlocked.Exchange(ref detach, null);
        if (actions == null) return;
        foreach (Action release in actions.GetInvocationList())
            try { release(); } catch { /* Isolate a provider unloading mid-call. */ }
    }
}
