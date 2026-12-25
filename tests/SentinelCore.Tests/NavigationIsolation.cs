using System.Diagnostics;
using System.Runtime.Loader;
using SentinelCore.Navigation;

internal static class NavigationIsolation
{
    public static void Check()
    {
        using var primary = new MtrLease("SentinelTrain",40);
        if (!primary.Acquire()) throw new Exception("Expected clean movement slot");
        var context = new AssemblyLoadContext("SeparateMovementOwner",true);
        try
        {
            var type = context.LoadFromAssemblyPath(typeof(MtrLease).Assembly.Location).GetType(typeof(MtrLease).FullName!)!;
            using var other = (IDisposable)Activator.CreateInstance(type,"SentinelLeves",70)!;
            if ((bool)type.GetMethod("Acquire")!.Invoke(other,null)!) throw new Exception("Bypassed process ownership");
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            start.ArgumentList.Add(typeof(NavigationIsolation).Assembly.Location);
            start.ArgumentList.Add("--movement-child");
            using var child = Process.Start(start)!;
            if (!child.WaitForExit(15000) || child.ExitCode != 0 || !primary.Held)
                throw new Exception("Simultaneous client isolation");
            primary.Dispose();
            if (!(bool)type.GetMethod("Acquire")!.Invoke(other,null)! || MtrLease.Owner != "SentinelLeves")
                throw new Exception("Unload and handoff");
        }
        finally { context.Unload(); }
        if (MtrLease.Owner.Length != 0) throw new Exception("Stale movement owner");
    }
}
