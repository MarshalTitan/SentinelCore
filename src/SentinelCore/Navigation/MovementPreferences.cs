using System.Numerics;

namespace SentinelCore.Navigation;

/// <summary>Character defaults or a full plugin override. A profile cannot grant spending or duty entry.</summary>
public sealed record MovementPreferences
{
    public bool Enabled { get; set; } = true;
    public bool AutomaticSprint { get; set; } = true;
    public bool MaintainJog { get; set; } = true;
    public bool AutomaticPeloton { get; set; } = true;
    public bool FastMounting { get; set; } = true;
    public bool ImmediateTakeoff { get; set; } = true;
    public bool PreferFlight { get; set; } = true;
    public bool OptimizedLanding { get; set; } = true;
    public bool FastDismount { get; set; } = true;
    public bool IntelligentTeleport { get; set; } = true;
    public bool DirectFlight { get; set; } = true;
    public bool AdaptiveUpdates { get; set; } = true;
    public bool PathRecovery { get; set; } = true;
    public bool StuckRecovery { get; set; } = true;
    public bool FlyOverObstacles { get; set; } = true;
    public bool Prediction { get; set; } = true;
    public bool ChainDestinations { get; set; } = true;
    public bool RespectManual { get; set; } = true;
    public bool ShowMonitor { get; set; }
    public bool RecordDiagnostics { get; set; } = true;
    public bool RecordStatistics { get; set; } = true;
    public bool RemainMounted { get; set; } = true;
    public bool ResumeAfterTeleport { get; set; } = true;
    public bool ResumeAfterInteraction { get; set; } = true;
    public bool ReserveSprint { get; set; }
    public int SprintDistance { get; set; } = 15;
    public int PelotonDistance { get; set; } = 15;
    public int MountDistance { get; set; } = 35;

    public MovementPreferences Normalize() => this with
    {
        SprintDistance = Math.Clamp(SprintDistance,3,500), PelotonDistance = Math.Clamp(PelotonDistance,3,500),
        MountDistance = Math.Clamp(MountDistance,3,500)
    };

    public bool ShouldMount(float distance, bool flight, bool afterTeleport=false, bool afterInteraction=false)
        => Enabled && FastMounting && float.IsFinite(distance) && distance >= MountDistance &&
           (!afterTeleport || ResumeAfterTeleport) && (!afterInteraction || ResumeAfterInteraction) &&
           distance / 6f > 1.7f + distance / (flight && PreferFlight ? 20f : 10f);
}

public enum TravelBuff { None, Sprint, Peloton }
public readonly record struct BuffConditions(float Distance, bool Owned, bool Moving, bool Blocked,
    bool MountOrTeleportPending, bool Sprint, bool Jog, bool Peloton, bool SprintReady, bool PelotonReady);

public static class TravelPolicy
{
    // Only explicitly replayable paths qualify. Stalls also require the stuck retry setting.
    public static bool CanReplay(MovementPreferences policy, MtrPreferences travel, bool replayable,
        bool stalled, int retries) =>
        replayable && travel.AutomaticRecovery && retries >= 0 && retries < Math.Clamp(travel.MaxRetries,0,5) &&
        (!policy.Enabled || (policy.PathRecovery && (!stalled || policy.StuckRecovery)));

    public static TravelBuff Choose(MovementPreferences p, BuffConditions a)
    {
        if (!p.Enabled || !a.Owned || !a.Moving || a.Blocked || a.MountOrTeleportPending ||
            !float.IsFinite(a.Distance) || a.Sprint || a.Peloton) return TravelBuff.None;
        if (p.AutomaticSprint && !p.ReserveSprint && a.SprintReady && a.Distance >= p.SprintDistance &&
            (!a.Jog || !p.MaintainJog || a.Distance >= 2*p.SprintDistance)) return TravelBuff.Sprint;
        return p.AutomaticPeloton && a.PelotonReady && a.Distance >= p.PelotonDistance
            ? TravelBuff.Peloton : TravelBuff.None;
    }

    // Compare *validated path lengths*, never use this to authorize a teleport.
    public static double Estimate(float path, bool mounted, bool fly, MovementPreferences p, float speed=6)
    {
        if (!float.IsFinite(path) || path<0 || !float.IsFinite(speed) || speed<=0) return double.PositiveInfinity;
        double walk = path/speed;
        if (!mounted && !p.ShouldMount(path,fly)) return walk;
        double ride = (mounted ? 0 : 1.7) + path / (fly && p.PreferFlight ? 20d : 10d);
        return mounted ? ride : Math.Min(walk,ride);
    }

    public static bool PreferTeleport(MovementPreferences p, double directSeconds,double afterSeconds,
        double loadingSeconds,int fare,int limit,long balance,int reserve)
        => p.Enabled && p.IntelligentTeleport && fare>=0 && limit>=0 && fare<=limit &&
            reserve>=0 && balance>=fare && balance-fare>=reserve &&
            double.IsFinite(directSeconds) && double.IsFinite(afterSeconds) && afterSeconds>=0 &&
            double.IsFinite(loadingSeconds) && loadingSeconds>=0 &&
            directSeconds > 8 + Math.Clamp(loadingSeconds,1,120) + afterSeconds + 2;
}

public enum MotionIssue { None, Stalled, LoopDetected, MovingAway, Overshoot }

/// <summary>Fixed storage. Ignore discontinuities and deliberate holds. Samples use monotonic milliseconds.</summary>
public sealed class PathProgress
{
    private readonly Vector3[] samples=new Vector3[16];
    private int index,count,away;
    private long since,last,advanced;
    private float closest,previous,travelled;
    private Vector3 anchor;
    public float StationarySeconds { get; private set; }
    public float Speed { get; private set; }

    public void Reset(long now, Vector3 at, float remaining)
    {
        anchor=at;
        previous=closest=remaining;
        index=count=away=0;
        travelled=StationarySeconds=Speed=0;
        since=last=advanced=now;
    }

    public MotionIssue Sample(long now,Vector3 position,float remaining,bool hold)
    {
        long elapsed=now-last;
        if (hold || elapsed>2000 || elapsed<0 || !float.IsFinite(remaining) ||
            !NavigationMath.Finite(position))
        {
            Reset(now,position,remaining);
            return MotionIssue.None;
        }
        if (elapsed<400) return MotionIssue.None;
        Vector3 previousPoint=count==0 ? anchor : samples[(index+15)%16];
        var step=Vector3.Distance(previousPoint,position);
        if (step>elapsed*.045f+2)
        {
            Reset(now,position,remaining);
            return MotionIssue.None;
        }
        Speed = Speed*.6f + step*400/elapsed;
        travelled+=step;
        last=now;
        if (Vector3.DistanceSquared(anchor,position)>.36f) { anchor=position; since=now; }
        StationarySeconds=(now-since)/1000f;
        if (remaining+.65f<closest)
        {
            advanced=now;
            closest=remaining;
            travelled=0;
        }
        bool loop=count>=16 && Vector3.DistanceSquared(position,samples[index])<4;
        samples[index]=position;
        index=(index+1)%16;
        count=Math.Min(count+1,16);
        away=remaining>previous+.35f?away+1:0;
        previous=remaining;
        if (StationarySeconds>=8) return MotionIssue.Stalled;
        if (now-advanced>7500 && travelled>12 && loop) return MotionIssue.LoopDetected;
        if (now-advanced>4500 && away>6 && closest<3 && remaining>10) return MotionIssue.Overshoot;
        if (now-advanced>12000 && away>10 && remaining>closest+18) return MotionIssue.MovingAway;
        return MotionIssue.None;
    }
}
