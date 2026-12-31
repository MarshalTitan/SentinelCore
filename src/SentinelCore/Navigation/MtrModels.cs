namespace SentinelCore.Navigation;

public sealed record MtrPreferences
{
    public MovementPreferences Movement { get; set; } = new();
    public Dictionary<string,MovementPreferences> Overrides { get; set; } = [];
    public MovementPreferences Effective(string id) =>
        (Overrides?.GetValueOrDefault(id) ?? Movement ?? new MovementPreferences()).Normalize();
    public bool PreferFastest { get; set; }
    public bool PreferCheapest { get; set; }
    public int MinimumGilReserve { get; set; }
    public int MaximumCost { get; set; } = -1;
    public bool? UseMount { get; set; }
    public bool? UseMountRoulette { get; set; }
    public uint? MountId { get; set; }
    public bool? UseFlight { get; set; }
    public bool? UseSprint { get; set; }
    public bool? LandAndDismount { get; set; }
    public bool? UseAetherytes { get; set; }
    public bool? UseAethernet { get; set; }
    public bool? UseWarps { get; set; }
    public bool? UseChocoboPorter { get; set; }
    public uint[] ExcludedAetheryteIds { get; set; } = [];
    public bool AutomaticRecovery { get; set; } = true;
    public int MaxRetries { get; set; } = 2;
}

public sealed record MtrStatus
{
    public string Plugin { get; init; } = "";
    public string Workflow { get; init; } = "";
    public bool Installed { get; init; }
    public bool Enabled { get; init; }
    public bool Compatible { get; init; }
    public string Version { get; init; } = "";
    public int ApiVersion { get; init; }
    public uint Territory { get; init; }
    public bool IsReady { get; init; }
    public bool CanFly { get; init; }
    public bool Building { get; init; }
    public float Progress { get; init; }
    public bool Owns { get; init; }
    public bool Pending { get; init; }
    public int Priority { get; init; }
    public bool Busy { get; init; }
    public bool Paused { get; init; }
    public string Status { get; init; } = "";
    public string Mode { get; init; } = "";
    public string Destination { get; init; } = "";
    public float? Distance { get; init; }
    public float? EtaSeconds { get; init; }
    public string Error { get; init; } = "";
    public int Retries { get; init; }
    public string Motion { get; init; } = "Idle";
    public bool Navigating { get; init; }
    public int Recoveries { get; init; }
    public float? RemainingPath { get; init; }
    public float? StationarySeconds { get; init; }
    public string LastDecision { get; init; } = "";
    public long Sequence { get; init; }
    public DateTimeOffset? LastSuccess { get; init; }
}

public sealed record MtrEvent(string Code, MtrStatus State);
