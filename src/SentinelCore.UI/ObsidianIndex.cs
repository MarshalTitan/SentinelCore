using System.Numerics;
using System.Text.Json;

namespace SentinelCore.UI;

/// <summary>Immutable after loading. The hunt controller supplies identity, never inferred from a territory.</summary>
internal sealed class ObsidianIndex
{
    internal sealed record Art(string Banner, string Portrait, Vector2 Focus);
    private readonly Dictionary<uint, Art> byZone = new(), byId = new();
    private readonly Dictionary<ObsidianElite, Art> byProfile = new();
    internal Art? Fallback { get; private set; }

    internal Art? Find(ObsidianSubject subject)
        => subject.Elite != ObsidianElite.None ? byProfile.GetValueOrDefault(subject.Elite)
            : subject.DataId != 0 ? byId.GetValueOrDefault(subject.DataId)
            : byZone.GetValueOrDefault(subject.Territory) ?? Fallback;

    internal static ObsidianIndex Load(string path)
    {
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            using var file = File.OpenRead(path);
            using var json = JsonDocument.Parse(file);
            var root = json.RootElement;
            if (root.GetProperty("schemaVersion").GetInt32() != 1) return new();
            var index = new ObsidianIndex();
            var zones = root.TryGetProperty("artwork", out var illustrations);
            var entries = new Dictionary<string, Art>();
            foreach (var item in (zones ? illustrations : root.GetProperty("marks")).EnumerateArray())
            {
                string Resolve(string field)
                {
                    var name = item.GetProperty(field).GetString()!;
                    if (!name.StartsWith(field + "s/", StringComparison.Ordinal) || !name.EndsWith(".jpg", StringComparison.Ordinal)
                        || name.AsSpan(field.Length + 2).ContainsAny('/', '\\', ':')) throw new InvalidDataException();
                    return Path.GetFullPath(name, directory);
                }
                var key = item.GetProperty("key").GetString()!;
                var focus = item.GetProperty("bannerFocus");
                var art = new Art(Resolve("banner"), Resolve("portrait"), new(focus.GetProperty("x").GetSingle(), focus.GetProperty("y").GetSingle()));
                if (zones) entries.Add(key, art);
                else if (key == "SS.ShB") index.byProfile.Add(ObsidianElite.Rebellion, art);
                else if (key == "SS.EW") index.byProfile.Add(ObsidianElite.Ker, art);
                else if (key == "SS.DT") index.byProfile.Add(ObsidianElite.ArchAethereater, art);
                else if (item.GetProperty("dataId").TryGetUInt32(out var id) && id > 0 && key == $"S.{id}")
                    index.byId.Add(id, art);
            }
            if (zones)
            {
                index.Fallback = entries[root.GetProperty("defaultKey").GetString()!];
                foreach (var pair in root.GetProperty("byTerritoryId").EnumerateObject())
                    if (uint.TryParse(pair.Name, out var id) && entries.TryGetValue(pair.Value.GetString()!, out var art))
                        index.byZone.Add(id, art);
            }
            return index;
        }
        catch (Exception) { return new(); }
    }
}
