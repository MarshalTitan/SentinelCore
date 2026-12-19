using SentinelCore;
using SentinelCore.Ipc;
using System.Runtime.Loader;

static class LeaseTests
{
    public static void Run()
    {
        using var first = new SentinelActivityLease("Workshop");
        using var second = new SentinelActivityLease("Workshop");
        if (!first.TryAcquire() || !first.TryAcquire() || second.TryAcquire()) throw new Exception("Exclusive lease");
        second.Release();
        if (!first.IsHeld || SentinelActivityLease.CurrentOwner != "Workshop") throw new Exception("Non-owner release");
        var context = new AssemblyLoadContext("IndependentPlugin", true);
        try
        {
            var t = context.LoadFromAssemblyPath(typeof(SentinelActivityLease).Assembly.Location)
                .GetType("SentinelCore.SentinelActivityLease")!;
            using var other = (IDisposable)Activator.CreateInstance(t, "Exchange")!;
            bool Acquire() => (bool)t.GetMethod("TryAcquire")!.Invoke(other, [])!;
            if (Acquire()) throw new Exception("Plugin isolation bypass");
            first.Dispose();
            if (!Acquire() || first.TryAcquire() || second.TryAcquire() || SentinelActivityLease.CurrentOwner != "Exchange")
                throw new Exception("Handoff failed");
        }
        finally { context.Unload(); }
        if (!second.TryAcquire()) throw new Exception("Resume");
        second.Release();
        using var a = new SentinelActivityLease("A");
        using var b = new SentinelActivityLease("B");
        bool left = false, right = false;
        Parallel.Invoke(() => left = a.TryAcquire(), () => right = b.TryAcquire());
        if (left == right) throw new Exception("Concurrent acquisition");
        if (!Production.CanReceive(900, 1000, 100) || Production.CanReceive(long.MaxValue, long.MaxValue, 1)
            || Production.CanReceive(-1, 100, 20) || Production.Spendable(10, 3, 2) != 5
            || Production.Spendable(10, int.MaxValue, int.MaxValue) != 0) throw new Exception("Inventory bounds");
    }
}
