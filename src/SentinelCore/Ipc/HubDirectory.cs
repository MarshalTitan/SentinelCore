using System.Text.Json;
using System.Text.RegularExpressions;

namespace SentinelCore.Ipc;

/// <summary>A reviewed static identity, even when an optional plugin is not installed.</summary>
public sealed record HubEntry(string Id, string Name, string Command, string Description, string Icon,
    string ShortTitle, string Adapter, string[] Integrations)
{
    public string Summary => SentinelIpcContract.Endpoint(Id, "Summary");
    public string Registration => SentinelIpcContract.Endpoint(Id, "Registration");
    public string OpenSettings => SentinelIpcContract.Endpoint(Id, "OpenSettings");

    // This is descriptive metadata, never a remote script or permission to act.
    public string Describe(bool capture = false) => JsonSerializer.Serialize(new
    {
        Schema = 1, Id, Name, Summary, OpenSettings, Integrations,
        Actions = capture ? new[] { "OpenSettings", "CapturePreview" } : new[] { "OpenSettings" },
        Dashboard = true, QuickLaunch = true, Profiles = true
    });
}

/// <summary>Local registry used by Hub, companion hosts and the release compatibility tests.</summary>
public static class HubDirectory
{
    public static IReadOnlyList<HubEntry> Entries { get; } = Load();
    public static HubEntry? Find(string? id) => Entries.FirstOrDefault(x => x.Id == id);
    private static IReadOnlyList<HubEntry> Load()
    {
        using var stream = typeof(HubDirectory).Assembly.GetManifestResourceStream("SentinelCore.HubCatalog.json")!;
        var rows = JsonSerializer.Deserialize<HubEntry[]>(stream)!;
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (!ids.Add(row.Id) || !commands.Add(row.Command) ||
                !Regex.IsMatch(row.Command, "^/[a-z0-9]+( config)?$") ||
                row.Adapter is not ("Summary" or "Hub" or "Bridge") || string.IsNullOrWhiteSpace(row.Description))
                throw new InvalidDataException("Duplicate or invalid Hub registration.");
            _ = row.Summary;
        }
        return Array.AsReadOnly(rows);
    }
}
