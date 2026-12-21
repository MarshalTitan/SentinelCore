using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

[Serializable]
public sealed class ObsidianOptions
{
    private float textScale = 1;
    public float TextScale { get => textScale; set => textScale = float.IsFinite(value) ? Math.Clamp(value, .85f, 1.35f) : 1; }
    public void DrawTextSize(Action save)
    {
        int percent = (int)MathF.Round(100 * TextScale);
        ImGui.TextUnformatted("Text size");
        ImGui.SetNextItemWidth(MathF.Max(60, ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize("Reset").X - 50 * ObsidianStyle.Dpi));
        if (ImGui.SliderInt("##ObsidianTextSize", ref percent, 85, 135, "%d%%", ImGuiSliderFlags.AlwaysClamp)) TextScale = percent / 100f;
        if (ImGui.IsItemDeactivatedAfterEdit()) save();
        ImGui.SameLine();
        if (ImGui.Button("Reset##TextSize")) { TextScale = 1; save(); }
    }
    public bool Artwork { get; set; } = true;
    public bool Compact { get; set; }
    public bool IconRail { get; set; }
    public float Brightness { get; set; } = 1f;
    public bool ReducedMotion { get; set; }
    public float Light => float.IsFinite(Brightness) ? Math.Clamp(Brightness, .2f, 1f) : 1f;

    public void Draw(Action save, bool showMotion = true)
    {
        DrawTextSize(save);
        bool art = Artwork, compact = Compact, icons = IconRail, motion = ReducedMotion;
        if (ObsidianStyle.Checkbox("Illustrations", ref art)) { Artwork = art; save(); }
        var light = Light;
        if (ImGui.SliderFloat("Brightness", ref light, .2f, 1, "%.2f", ImGuiSliderFlags.AlwaysClamp)) Brightness = light;
        if (ImGui.IsItemDeactivatedAfterEdit()) save();
        if (ObsidianStyle.Checkbox("Compact banner", ref compact)) { Compact = compact; save(); }
        if (ObsidianStyle.Checkbox("Icons only in sidebar", ref icons)) { IconRail = icons; save(); }
        if (showMotion && ObsidianStyle.Checkbox("Reduced motion", ref motion)) { ReducedMotion = motion; save(); }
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

    public ObsidianArtwork(ITextureProvider provider, string manifestPath) : this(provider) => this.manifestPath = manifestPath;
    public ObsidianArtwork(Func<ObsidianTexture> frameAtlas, string manifestPath, Func<string, ObsidianTexture> fileSource) : this(frameAtlas)
    {
        this.fileSource = fileSource;
        index = Task.FromResult(ObsidianIndex.Load(manifestPath));
    }
    private readonly string? manifestPath;
    private readonly Func<string, ObsidianTexture>? fileSource;
    private Task<ObsidianIndex>? index;
    private ObsidianIndex? Manifest()
    {
        if (index == null && manifestPath != null) index = Task.Run(() => ObsidianIndex.Load(manifestPath));
        return index?.IsCompletedSuccessfully == true ? index.Result : null;
    }

    private static ObsidianTexture Read(ISharedImmediateTexture? source)
    {
        if (source != null && source.TryGetWrap(out var wrap, out _) && wrap.Width > 0 && wrap.Height > 0)
            return new(wrap.Handle, wrap.Width, wrap.Height);
        return default;
    }

    private ObsidianTexture Get(string? region, bool packaged = false)
    {
        if (region == null && atlasSource != null) return atlasSource();
        if (packaged && region != null && fileSource != null && Path.IsPathFullyQualified(region)) return fileSource(region);
        if (provider == null) return default;
        var key = region ?? Atlas;
        if (!requests.TryGetValue(key, out var source))
        {
            if (requests.Count >= 8) requests.Remove(requests.Keys.First());
            try
            {
                if (region == null) source = provider.GetFromManifestResource(typeof(ObsidianArtwork).Assembly, Atlas);
                else if (packaged) source = provider.GetFromFile(region);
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

    private bool FileImage(ObsidianCanvas c, ObsidianIndex.Art? entry, bool portrait, float light)
    {
        if (entry == null || c.Width <= 0 || c.Height <= 0) return false;
        var tex = Get(portrait ? entry.Portrait : entry.Banner, true);
        if (tex.Handle.IsNull || tex.Width <= 0 || tex.Height <= 0) return false;
        var ratio = (c.Width / c.Height) * tex.Height / tex.Width;
        var span = new Vector2(Math.Min(1, ratio), Math.Min(1, 1 / ratio));
        var anchor = portrait ? new Vector2(.5f) : new Vector2(.7f, .5f);
        var start = Vector2.Clamp((portrait ? anchor : entry.Focus) - anchor * span, Vector2.Zero, Vector2.One - span);
        var tint = ImGui.GetColorU32(SentinelWindowOpacity.Background(new Vector4(light, light, light, 1)));
        c.Draw.AddImageRounded(tex.Handle, c.Origin, c.Point(c.Width, c.Height), start, start + span, tint, (portrait ? 8 : 14) * c.Scale);
        return true;
    }

    public void Banner(ObsidianCanvas c, ObsidianOptions options, ObsidianSubject subject, string? region)
    {
        var art = subject.Banner;
        var pack = options.Artwork ? Manifest() : null;
        var entry = pack?.Find(subject);
        var hasArt = options.Artwork && (FileImage(c, entry, false, options.Light) ||
            entry != pack?.Fallback && FileImage(c, pack?.Fallback, false, options.Light) ||
            manifestPath == null && fileSource == null && (Image(c, art, options.Light, region, 14) ||
            art != ObsidianArt.Region && Image(c, ObsidianArt.Region, options.Light, region, 14)));
        if (!hasArt)
        {
            c.Fill(0, 0, c.Width, c.Height, 0x122623, 14, 1, true);
            c.Shade(5, 5, c.Width - 10, c.Height - 10, 0x268563, 0, .29f);
            float dx = c.Width - c.Height * .66f, dy = c.Height * .5f;
            for (int i = 0; i < 3; i++) c.Circle(dx, dy, c.Height * (.36f + .055f * i), 0x296653, 1);
            c.Icon(ObsidianIcon.Crest, dx, dy, c.Height * .55f, 0x468c77);
        }
        bool light = Appearance.Styled && ThemeSpec.Contrast(Appearance.Current.Text, 0xffffff) >
            ThemeSpec.Contrast(Appearance.Current.Text, 0);
        var fade = light ? .92f : c.Width < 780 ? .86f : .68f;
        uint shade = light ? 0x141618u : 0x07090du;
        c.Fade(shade, c.Width * fade, c.Height, .95f, false);
        c.Fade(shade, c.Width * fade, c.Height, .88f, false);
        c.Edge(0, 0, c.Width, c.Height, Appearance.Styled ? Rule : 0x45494c, 14, 1);
    }
    public void Portrait(ObsidianCanvas c, ObsidianOptions options, ObsidianSubject subject, string rank)
    {
        if (options.Artwork && FileImage(c, Manifest()?.Find(subject), true, options.Light))
            c.Edge(0, 0, c.Width, c.Height, 0x7b8583, 8);
        else Tile(c, options, ObsidianArt.Badge, ObsidianIcon.Shield, rank);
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
