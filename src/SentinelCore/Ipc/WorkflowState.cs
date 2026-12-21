using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentinelCore.Ipc;

/// <summary>Short-lived, local workflow description. Use fixed labels and counts only.</summary>
public sealed record WorkflowState(string Phase, string Task, string Step = "", int Done = 0, int Total = 0,
    int ElapsedSeconds = 0, int RemainingSeconds = -1, string Dependency = "", string Error = "",
    bool CanStart = false, bool CanPause = false, bool CanResume = false, bool CanStop = false)
{
    [JsonIgnore]
    public bool Active => Phase != "Idle";
    [JsonIgnore]
    public bool Valid => Phase is "Idle" or "Running" or "Waiting" or "Paused" or "Error" or "Stopping"
        && Label(Task) && Task.Length > 0 && Label(Step) && Label(Dependency) && Label(Error)
        && Done >= 0 && Total >= 0 && ElapsedSeconds >= 0 && RemainingSeconds >= -1;
    private static bool Label(string? s) => s is { Length: <= 192 } && !s.Any(char.IsControl);
    public bool Allows(string action, string id, string owner) => Valid && action switch
    {
        "Start" => !Active && CanStart && (owner == "" || owner == id),
        "Resume" => Phase is "Paused" or "Waiting" or "Error" && CanResume && (owner == "" || owner == id),
        "Pause" => Phase is "Running" or "Waiting" && CanPause,
        "Stop" => CanStop,
        _ => false
    };

    public string Encode() => Valid ? JsonSerializer.Serialize(this) : "";
    public static WorkflowState? Decode(string? json)
    {
        if (json is not { Length: > 0 and <= 8192 }) return null;
        try { return JsonSerializer.Deserialize<WorkflowState>(json) is { Valid: true } state ? state : null; }
        catch (JsonException) { return null; }
    }
}
