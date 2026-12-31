using System.Numerics;

namespace SentinelCore.Navigation;

public sealed partial class MtrNavigation
{
    private static bool Valid(Vector3 p) => float.IsFinite(p.LengthSquared()) && p.LengthSquared() < 1e10f;
    private static bool Extent(float n) => float.IsFinite(n) && n >= 0;
    private static string Format(Vector3 p) => FormattableString.Invariant($"{p.X:F1}, {p.Y:F1}, {p.Z:F1}");
    public Vector3? Floor(Vector3 point,bool allowUnreachable=false,float radius=5)
    {
        if (!IsReady || !Valid(point) || !Extent(radius)) return null;
        try
        {
            var p = pi.GetIpcSubscriber<Vector3,bool,float,Vector3?>(Prefix+"GetFloor").InvokeFunc(point,allowUnreachable,radius);
            return p.HasValue && Valid(p.Value) ? p : null;
        }
        catch { return null; }
    }
    public Vector3? Nearest(Vector3 point,float horizontal=5,float vertical=5)
    {
        if (!IsReady || !Valid(point) || !Extent(horizontal) || !Extent(vertical)) return null;
        try
        {
            var p = pi.GetIpcSubscriber<Vector3,float,float,Vector3?>(Prefix+"GetNearestPointOnMesh").InvokeFunc(point,horizontal,vertical);
            return p.HasValue && Valid(p.Value) ? p : null;
        }
        catch { return null; }
    }
    public Vector3? NearestReachable(Vector3 point,float horizontal=5,float vertical=5)
    {
        var candidate = Nearest(point,horizontal,vertical);
        if (candidate == null) return null;
        var floor = Floor(candidate.Value + Vector3.UnitY * 0.5f,false,horizontal);
        if (floor is not { } f || Math.Abs(f.Y-point.Y) > vertical) return null;
        return Vector2.Distance(new(point.X,point.Z),new(f.X,f.Z)) <= horizontal ? floor : null;
    }
    public bool? Landable(Vector3 point)
    {
        if (!IsReady || !Valid(point)) return null;
        try { return pi.GetIpcSubscriber<Vector3,bool?>(Prefix+"IsLandable").InvokeFunc(point); }
        catch { return null; }
    }
    public Vector3? Landing(Vector3 point,float radius=5)
    {
        var candidate = NearestReachable(point,radius,radius);
        return candidate is { } p && Landable(p) == true ? candidate : null;
    }
    private CancellationTokenSource Query(CancellationToken token)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(token,epoch.Token);
        source.CancelAfter(TimeSpan.FromSeconds(60));
        return source;
    }
    public async Task<List<Vector3>> Calculate(Vector3 from,Vector3 to,bool fly,CancellationToken token=default,float tolerance=0)
    {
        token.ThrowIfCancellationRequested();
        if (!IsReady || (fly && !CanFly) || !Valid(from) || !Valid(to) || !Extent(tolerance) || zone != territory())
            throw new InvalidOperationException("Path query unavailable or invalid");
        using var source = Query(token);
        try
        {
            var result = await pi.GetIpcSubscriber<Vector3,Vector3,bool,CancellationToken,Task<Vector3[]>>(Prefix+"CalculatePath")
                .InvokeFunc(from,to,fly,source.Token).WaitAsync(source.Token).ConfigureAwait(false);
            source.Token.ThrowIfCancellationRequested();
            if (result.Length is 0 or > 32768 || !result.All(Valid) ||
                tolerance > 0 && Vector3.Distance(to,result[^1]) > tolerance)
                throw new InvalidOperationException("No path within tolerance");
            return [.. result];
        }
        catch (OperationCanceledException) { throw; }
        catch { Interlocked.Exchange(ref calculationError,1); throw; }
    }

    // Keep avoidance local. Never persist a global polygon or let another user inherit it.
    private static bool Clear(Vector3 a,Vector3 b,Vector3 center,float radius)
    {
        var v = new Vector2(b.X-a.X,b.Z-a.Z);
        var c = new Vector2(center.X-a.X,center.Z-a.Z);
        var t = Math.Clamp(Vector2.Dot(c,v)/Math.Max(1e-6f,v.LengthSquared()),0,1);
        return (c-v*t).LengthSquared() >= radius*radius;
    }
    public async Task<List<Vector3>> CalculateAvoid(Vector3 from,Vector3 to,bool fly,Vector3 center,float radius,CancellationToken token=default)
    {
        if (!Valid(center) || !Extent(radius) || !Valid(from) || !Valid(to)) throw new ArgumentOutOfRangeException(nameof(radius));
        List<Vector3> path;
        if (Clear(from,to,center,radius)) path = await Calculate(from,to,fly,token).ConfigureAwait(false);
        else
        {
            // Both endpoints must be outside. Pick the nearer safe chord around the exclusion disk.
            var delta = new Vector2(to.X-from.X,to.Z-from.Z);
            if (delta.LengthSquared() < 0.01f) throw new InvalidOperationException("No safe chord");
            var normal = Vector2.Normalize(new(-delta.Y,delta.X));
            if (Vector2.Dot(normal,new Vector2(from.X-center.X,from.Z-center.Z)) < 0) normal = -normal;
            Vector3? via = null;
            foreach (var scale in new[]{1.4f,2,3,4})
            {
                var point = new Vector3(center.X+normal.X*(radius+1)*scale, Math.Max(from.Y,to.Y), center.Z+normal.Y*(radius+1)*scale);
                var candidate = fly ? point : NearestReachable(point,5,10);
                if (candidate is { } p && Clear(from,p,center,radius) && Clear(p,to,center,radius)) { via = p; break; }
            }
            if (via == null) throw new InvalidOperationException("No safe detour");
            var legs = await Task.WhenAll(Calculate(from,via.Value,fly,token,3),Calculate(via.Value,to,fly,token)).ConfigureAwait(false);
            path = [..legs[0],..legs[1]];
        }
        foreach (var point in path)
        {
            if (!Clear(from,point,center,radius))
            {
                Interlocked.Exchange(ref calculationError,1);
                throw new InvalidOperationException("Route crosses protected area");
            }
            from = point;
        }
        return path;
    }

    // A structural IPC DTO. Dalamud converts the options into the provider's load context.
    private sealed record Options
    {
        public bool QueueIfBusy => false;
        public bool ReplaceOwnRoute => false;
        public bool? PreferCheapest { get; init; }
        public bool? PreferFastest { get; init; }
        public bool? UseMount { get; init; }
        public uint? MountId { get; init; }
        public bool? UseMountRoulette { get; init; }
        public bool? UseFlight { get; init; }
        public bool? UseSprint { get; init; }
        public bool? LandAndDismount { get; init; }
        public bool? UseAetherytes { get; init; }
        public bool? UseAethernet { get; init; }
        public bool? UseWarps { get; init; }
        public bool? UseChocoboPorter { get; init; }
        public int? MinimumGilReserve { get; init; }
        public uint[]? ExcludedAetheryteIds { get; init; }
    }
    private Options Policy()
    {
        var p = preferences;
        bool limit = p.MaximumCost >= 0;
        var optimize=Optimization.Enabled;
        var auto=optimize && Optimization.IntelligentTeleport;
        return new()
        {
            PreferCheapest = p.PreferCheapest ? true : null, PreferFastest = p.PreferCheapest ? false : p.PreferFastest || auto ? true : null,
            UseMount = p.UseMount, UseMountRoulette = p.UseMountRoulette, MountId = p.UseMountRoulette == true ? null : p.MountId,
            UseFlight = p.UseFlight ?? (optimize ? Optimization.PreferFlight : null),
            UseSprint = optimize && (Optimization.ReserveSprint || !Optimization.AutomaticSprint) ? false : p.UseSprint,
            LandAndDismount = p.LandAndDismount,
            UseAetherytes = limit ? false : p.UseAetherytes, UseAethernet = p.UseAethernet,
            UseWarps = limit ? false : p.UseWarps, UseChocoboPorter = limit ? false : p.UseChocoboPorter,
            MinimumGilReserve = limit ? int.MaxValue : p.MinimumGilReserve > 0 ? p.MinimumGilReserve : null,
            ExcludedAetheryteIds = p.ExcludedAetheryteIds is { Length: > 0 } ids ? ids.Where(x=>x!=0).Distinct().Take(64).ToArray() : null
        };
    }
    public async Task<bool> Reachable(uint territory,Vector3 point,CancellationToken token=default)
    {
        if (!Compatible || disposed || territory == 0 || !Valid(point)) return false;
        using var source = Query(token);
        var result = await pi.GetIpcSubscriber<uint,Vector3,CancellationToken,Options,Task<bool>>(Prefix+"CanReach")
            .InvokeFunc(territory,point,source.Token,Policy()).WaitAsync(source.Token).ConfigureAwait(false);
        source.Token.ThrowIfCancellationRequested();
        return result;
    }
    public async Task<string> Simulate(uint territory,Vector3 point,CancellationToken token=default)
    {
        if (!Compatible || disposed || territory == 0 || !Valid(point)) throw new InvalidOperationException("Preview unavailable");
        using var source = Query(token);
        var result = await pi.GetIpcSubscriber<uint,Vector3,CancellationToken,Task<string>>(Prefix+"SimulateRoute")
            .InvokeFunc(territory,point,source.Token).WaitAsync(source.Token).ConfigureAwait(false);
        source.Token.ThrowIfCancellationRequested();
        return result;
    }
    public bool Travel(uint targetZone,Vector3 target,float radius=1) =>
        targetZone != 0 && Valid(target) && Extent(radius) && Start(new("Travel",$"{targetZone} / {Format(target)}",target,radius,false,[],
            () => pi.GetIpcSubscriber<uint,Vector3,float,bool,Options,Task>(Prefix+"PathToArea").InvokeFunc(targetZone,target,radius,true,Policy()),territory(),false));
    public bool Npc(uint id) => id != 0 && Start(new("NPC",$"NPC {id}",null,0,false,[],
        () => pi.GetIpcSubscriber<uint,Options,Task>(Prefix+"PathToEnpc").InvokeFunc(id,Policy()),territory(),false));
    public bool Interactable(uint targetZone,uint id,float range=2) => targetZone != 0 && id != 0 && Extent(range) &&
        Start(new("Interactable",$"{targetZone} / object {id}",null,range,false,[],
            () => pi.GetIpcSubscriber<uint,uint,float,Options,Task>(Prefix+"PathToInteractableById").InvokeFunc(targetZone,id,range,Policy()),territory(),false));
    public bool FollowObject(ulong id,float min,float max,bool approachOnly=false) =>
        id != 0 && Extent(min) && Extent(max) && max >= min && Start(new("Follow","Moving target",null,min,false,[],
            () => pi.GetIpcSubscriber<ulong,float,float,bool,Options,Task>(Prefix+"FollowObject").InvokeFunc(id,min,max,approachOnly,Policy()),territory(),false));
}
