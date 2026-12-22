using System.Text.Json;

namespace SentinelCore.Ipc;

/// <summary>Bounded, local-only Prism reply. Commands are user requests. Themes never start native changes automatically.</summary>
public sealed record NativeAppearance(int Schema, bool Enabled, string Theme, string[] Themes, string[] Presets,
    int Quality, int Opacity, bool Sync, string Status, string Warning, int Applied)
{
    public const string Channel = "Sentinel.SentinelPrism.Native.v1";
    private static readonly JsonSerializerOptions Format = new() { MaxDepth = 6, AllowDuplicateProperties = false };

    public static bool Label(string? value) => value is { Length: > 0 and <= 80 } && !string.IsNullOrWhiteSpace(value) &&
        !value.Contains("##", StringComparison.Ordinal) && !value.Any(char.IsControl);

    public static NativeAppearance? Decode(string? json)
    {
        if (json is not { Length: > 1 and <= 32768 }) return null;
        try
        {
            var result = JsonSerializer.Deserialize<NativeAppearance>(json, Format);
            return result is { Schema: 1, Quality: >= 0 and <= 3, Opacity: >= 0 and <= 100, Applied: >= 0,
                Themes.Length: > 0 and <= 64, Presets.Length: <= 256, Status.Length: <= 1024, Warning.Length: <= 1024 }
                && Label(result.Theme) && result.Themes.All(Label) && result.Presets.All(Label) ? result : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Restrict a Hub command to a known setting or an exact choice from the most recent reply.</summary>
    public bool Allows(string? request)
    {
        if (request is "status" or "on" or "off" or "restore" or "preview" or "settings" or "presets"
            or "sync:0" or "sync:1" or "quality:0" or "quality:1" or "quality:2" or "quality:3") return true;
        if (request is null || request.Length > 90) return false;
        if (request.StartsWith("opacity:", StringComparison.Ordinal))
            return int.TryParse(request.AsSpan(8), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out int n) && n is >= 0 and <= 100;
        if (request.StartsWith("theme:", StringComparison.Ordinal))
            return Label(request[6..]) && Themes.Contains(request[6..], StringComparer.Ordinal);
        if (request.StartsWith("preset:", StringComparison.Ordinal))
            return Label(request[7..]) && Presets.Contains(request[7..], StringComparer.Ordinal);
        return false;
    }
}
