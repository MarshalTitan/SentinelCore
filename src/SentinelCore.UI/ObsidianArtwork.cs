using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

[Serializable]
public sealed class ObsidianOptions
{
    public bool Artwork { get; set; } = true;
    public bool Compact { get; set; }
    public bool IconRail { get; set; }
    public float Brightness { get; set; } = 1f;
    public bool ReducedMotion { get; set; }
    public float Light => float.IsFinite(Brightness) ? Math.Clamp(Brightness, .2f, 1f) : 1f;

    public void Draw(Action save, bool showMotion = true)
    {
        bool art = Artwork, compact = Compact, icons = IconRail, motion = ReducedMotion;
        if (ImGui.Checkbox("Illustrations", ref art)) { Artwork = art; save(); }
        var light = Light;
        if (ImGui.SliderFloat("Brightness", ref light, .2f, 1, "%.2f", ImGuiSliderFlags.AlwaysClamp)) Brightness = light;
        if (ImGui.IsItemDeactivatedAfterEdit()) save();
        if (ImGui.Checkbox("Compact banner", ref compact)) { Compact = compact; save(); }
        if (ImGui.Checkbox("Icons only in sidebar", ref icons)) { IconRail = icons; save(); }
        if (showMotion && ImGui.Checkbox("Reduced motion", ref motion)) { ReducedMotion = motion; save(); }
    }
}

public enum ObsidianArt { Region, Uldah, Kaiser, Golem, Gigantoad, Fish, Ship, KaiserPortrait, Badge }
public enum ObsidianElite { None, Rebellion, Ker, ArchAethereater }
public readonly record struct ObsidianSubject(uint Territory, uint DataId = 0, ObsidianElite Elite = ObsidianElite.None)
{
    public ObsidianArt Banner => Elite != ObsidianElite.None ? ObsidianArt.Region : DataId switch
    {
        4374 => ObsidianArt.Kaiser,
        0 when Territory is 130 or 131 => ObsidianArt.Uldah,
        _ => ObsidianArt.Region
    };
    public ObsidianArt Portrait => Elite != ObsidianElite.None ? ObsidianArt.Badge : DataId switch
    {
        4374 => ObsidianArt.KaiserPortrait,
        2960 => ObsidianArt.Golem,
        2963 => ObsidianArt.Gigantoad,
        _ => ObsidianArt.Badge
    };
}

public readonly record struct ObsidianTexture(ImTextureID Handle, int Width, int Height);

/// <summary>Owns only shared request handles. Dalamud schedules decoding and owns every frame-scoped wrap.
/// Lookup is keyed by the currently requested resource. A previously pending request cannot replace a new one.</summary>
public sealed class ObsidianArtwork
{
    private readonly ITextureProvider? provider;
    private readonly Func<ObsidianTexture>? atlasSource;
    private readonly Dictionary<string, ISharedImmediateTexture?> requests = new(8);
    private readonly Dictionary<uint, ISharedImmediateTexture?> jobs = new(8);
    private const string Atlas = "SentinelCore.UI.Obsidian.jpg";
    public ObsidianArtwork(ITextureProvider provider) => this.provider = provider;
    public ObsidianArtwork(Func<ObsidianTexture> frameAtlas) => atlasSource = frameAtlas;

    private static ObsidianTexture Read(ISharedImmediateTexture? source)
    {
        if (source != null && source.TryGetWrap(out var wrap, out _) && wrap.Width > 0 && wrap.Height > 0)
            return new(wrap.Handle, wrap.Width, wrap.Height);
        return default;
    }

    private ObsidianTexture Get(string? region)
    {
        if (region == null && atlasSource != null) return atlasSource();
        if (provider == null) return default;
        var key = region ?? Atlas;
        if (!requests.TryGetValue(key, out var source))
        {
            if (requests.Count >= 8) requests.Clear();
            try
            {
                if (region == null) source = provider.GetFromManifestResource(typeof(ObsidianArtwork).Assembly, Atlas);
                else if (region.StartsWith("-nowloading_base", StringComparison.Ordinal) && region.Length <= 18 &&
                    region.AsSpan(16).IndexOfAnyExceptInRange('0', '9') < 0)
                    source = provider.GetFromGame($"ui/loadingimage/{region}.tex");
            }
            catch (Exception) { source = null; }
            requests[key] = source;
        }
        try { return Read(source); } catch (Exception) { requests[key] = null; return default; }
    }

    public static (Vector2 Min, Vector2 Max) Crop(ObsidianArt art, float aspect, float nativeAspect = 1)
    {
        (float x, float y, float w, float h, float fx, float fy) = art switch
        {
            ObsidianArt.Uldah => (2, 2, 1532, 336, .73f, .34f),
            ObsidianArt.Kaiser => (2, 342, 1532, 336, .73f, .42f),
            ObsidianArt.KaiserPortrait => (817, 350, 400, 318, .50f, .38f),
            ObsidianArt.Golem => (2, 682, 380, 340, .62f, .14f),
            ObsidianArt.Gigantoad => (386, 682, 380, 340, .50f, .28f),
            ObsidianArt.Fish => (770, 682, 380, 340, .5f, .35f),
            ObsidianArt.Ship => (1154, 682, 380, 340, .5f, .52f),
            _ => (0, 0, nativeAspect, 1, .5f, .44f)
        };
        float cw = Math.Min(w, h * aspect), ch = Math.Min(h, w / aspect);
        var start = new Vector2(x + (w - cw) * fx, y + (h - ch) * fy);
        var atlas = art == ObsidianArt.Region ? new Vector2(nativeAspect, 1) : new Vector2(1536, 1024);
        return (start / atlas, (start + new Vector2(cw, ch)) / atlas);
    }

    private bool Image(ObsidianCanvas area, ObsidianArt art, float brightness, string? region, float radius)
    {
        if (art == ObsidianArt.Badge || art == ObsidianArt.Region && string.IsNullOrEmpty(region)) return false;
        var tex = Get(art == ObsidianArt.Region ? region : null);
        if (tex.Handle.IsNull || tex.Width <= 0 || tex.Height <= 0) return false;
        var uv = Crop(art, area.Width / area.Height, (float)tex.Width / tex.Height);
        var tint = ImGui.GetColorU32(SentinelWindowOpacity.Background(new Vector4(brightness, brightness, brightness, 1)));
        area.Draw.AddImageRounded(tex.Handle, area.Origin, area.Point(area.Width, area.Height), uv.Min, uv.Max, tint, radius * area.Scale);
        return true;
    }

    public void Banner(ObsidianCanvas c, ObsidianOptions options, ObsidianSubject subject, string? region)
    {
        var art = subject.Banner;
        var hasArt = options.Artwork && (Image(c, art, options.Light, region, 14) ||
            art != ObsidianArt.Region && Image(c, ObsidianArt.Region, options.Light, region, 14));
        if (!hasArt)
        {
            c.Fill(0, 0, c.Width, c.Height, 0x122623, 14, 1, true);
            c.Shade(5, 5, c.Width - 10, c.Height - 10, 0x268563, 0, .29f);
            float dx = c.Width - c.Height * .66f, dy = c.Height * .5f;
            for (int i = 0; i < 3; i++) c.Circle(dx, dy, c.Height * (.36f + .055f * i), 0x296653, 1);
            c.Icon(ObsidianIcon.Crest, dx, dy, c.Height * .55f, 0x468c77);
        }
        var fade = c.Width < 780 ? .84f : .51f;
        c.Fade(0x07090d, c.Width * fade, c.Height, .95f, false);
        c.Fade(0x07090d, c.Width * fade * .84f, c.Height, .88f, false);
        c.Edge(0, 0, c.Width, c.Height, 0x45494c, 14, 1);
    }
    public void Tile(ObsidianCanvas c, ObsidianOptions options, ObsidianArt art, ObsidianIcon fallback, string? rank = null)
    {
        if (!options.Artwork || !Image(c, art, options.Light, null, 8))
        {
            c.Fill(0, 0, c.Width, c.Height, 0x152a26, 8);
            if (rank == null) c.Icon(fallback, c.Width / 2, c.Height / 2, c.Height * .60f, Mint);
            else c.Text(rank, 0, c.Height / 2, 28, c.Width, Gold, true, .5f);
        }
        c.Edge(0, 0, c.Width, c.Height, 0x7b8583, 8);
    }
    public void Job(ObsidianCanvas c, uint job)
    {
        if (job != 0 && provider != null)
        {
            if (!jobs.TryGetValue(job, out var source))
            {
                if (jobs.Count >= 8) jobs.Clear();
                try { provider.TryGetFromGameIcon(62000 + job, out source); } catch (Exception) { source = null; }
                jobs[job] = source;
            }
            try
            {
                var tex = Read(source);
                if (!tex.Handle.IsNull)
                {
                    c.Draw.AddImage(tex.Handle, c.Origin, c.Point(c.Width, c.Height));
                    return;
                }
            }
            catch (Exception) { jobs[job] = null; }
        }
        c.Icon(ObsidianIcon.Shield, c.Width / 2, c.Height / 2, c.Height * .85f, Gold);
    }
}
