using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

/// <summary>Per-plugin type ramp. One asynchronous build on first use, no rebuilds during resize.</summary>
public sealed class ObsidianFonts : IDisposable
{
    private static readonly int[] Regular = [12, 15, 17, 19, 21, 23, 26, 30, 34];
    private static readonly int[] Bold = [17, 20, 23, 26, 30, 34, 38, 42, 46, 52, 58];
    private readonly IDalamudPluginInterface? plugin;
    private readonly Func<int, bool, ImFontPtr>? lookup;
    private readonly Dictionary<(int, bool), IFontHandle> handles = new();
    private IFontAtlas? atlas;
    private bool started;
    private bool disposed;

    private readonly IDisposable? legacySession;
    public ObsidianFonts(IDalamudPluginInterface plugin)
    {
        this.plugin=plugin;
        // The original standalone Leves host predates SentinelHost.
        if (!Appearance.Attached && plugin.InternalName=="SentinelLeves") legacySession=Appearance.Attach(plugin,plugin.InternalName);
    }
    public ObsidianFonts(Func<int, bool, ImFontPtr> lookup) => this.lookup = lookup;
    internal void Prepare()
    {
        if (started || disposed || plugin == null) return;
        started = true;
        try
        {
            atlas = plugin.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async, true, "Obsidian");
            foreach (var bold in new[] { false, true })
            {
                var source = bold ? "Lato_700Bold.ttf" : "Lato_400Regular.ttf";
                foreach (var px in bold ? Bold : Regular)
                {
                    handles[(px, bold)] = atlas.NewDelegateFontHandle(t => t.OnPreBuild(b =>
                    {
                        using var stream = typeof(ObsidianFonts).Assembly.GetManifestResourceStream("SentinelCore.UI.Fonts." + source)!;
                        var cfg = new SafeFontConfig
                        {
                            SizePx = px,
                            PixelSnapH = true,
                            GlyphRanges = [0x20, 0x024f, 0x2000, 0x206f, 0x20ac, 0x20ac, 0x2212, 0x2212, 0x2264, 0x2265, 0]
                        };
                        var font = b.AddFontFromStream(stream, cfg, true, source);
                        b.Font = font;
                        if (!bold && px is >= 15 and <= 26)
                        {
                            var merge = new SafeFontConfig { SizePx = px, MergeFont = font };
                            b.AttachExtraGlyphsForDalamudLanguage(merge);
                            b.AddGameSymbol(merge);
                        }
                    }));
                }
            }
        }
        catch (Exception) { Dispose(); }
    }

    internal readonly struct Selection(IFontHandle? handle, bool pushed, int pixels) : IDisposable
    {
        public int Pixels { get; } = pixels;
        public void Dispose()
        {
            if (handle != null) handle.Pop();
            else if (pushed) ImGui.PopFont();
        }
    }

    internal Selection Use(float physical, bool bold)
    {
        if (disposed) return default;
        var px = Math.Max(1, (int)MathF.Round(physical));
        if (lookup != null)
        {
            var ptr = lookup(px, bold);
            if (ptr.IsNull) return default;
            ImGui.PushFont(ptr);
            return new(null, true, (int)MathF.Round(ImGui.GetFontSize()));
        }
        float scale = ObsidianStyle.Dpi;
        var sizes = bold ? Bold : Regular;
        var nearest = sizes[0];
        foreach (var size in sizes)
            if (MathF.Abs(size * scale - px) < MathF.Abs(nearest * scale - px)) nearest = size;
        if (!handles.TryGetValue((nearest, bold), out var h) || !h.Available) return default;
        h.Push();
        return new(h, true, (int)MathF.Round(nearest * scale));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        legacySession?.Dispose();
        foreach (var h in handles.Values) h.Dispose();
        handles.Clear();
        atlas?.Dispose();
    }
}

/// <summary>Surround one plugin's draw callback or a window's PreDraw through PostDraw.</summary>
public static class ObsidianStyle
{
    [ThreadStatic] private static int depth;
    [ThreadStatic] private static ObsidianFonts? fonts;
    [ThreadStatic] private static float multiplier;
    [ThreadStatic] private static bool reducedMotion;
    internal static bool Motion => EmbeddedTheme.Active is {} host ? !host.Wire.ReducedMotion : !reducedMotion && Appearance.Current.Motion;
    internal static float Dpi => MathF.Max(.25f, ImGui.GetIO().FontGlobalScale);
    public static bool Active => EmbeddedTheme.Active is {} host ? host.Wire.Layout >= Obsidian.Theme : depth != 0 && !Obsidian.ModernCanvas;
    public static float Scale => EmbeddedTheme.Active?.Wire.Scale ?? Dpi * (Active ? multiplier : 1);
    internal static ObsidianFonts.Selection Type(float px, bool bold, string? label = null)
    {
        // For scripts outside the bundled Latin family keep the localized body face.
        if (label != null && (label.AsSpan().IndexOfAnyInRange('\u0300', '\u1fff') >= 0 ||
            label.AsSpan().IndexOfAnyInRange('\u2e80', '\uffff') >= 0)) return default;
        return fonts?.Use(px, bold) ?? default;
    }
    private static readonly string[] Themes = ThemeSpec.BuiltIns.Select(x=>x.Name).ToArray();
    private static readonly string[] Modern = Themes[1..];
    public static bool SelectTheme(ref int theme, bool classic = true)
    {
        var choices = classic ? Themes : Modern;
        var index = Appearance.Managed ? Array.IndexOf(choices,Appearance.Caption) :
            Math.Clamp(theme - (classic ? 0 : 1), 0, choices.Length - 1);
        if (index<0) ImGui.TextUnformatted(Appearance.Caption);
        if (!ImGui.Combo("Window theme", ref index, choices, choices.Length)) return false;
        var chosen = index + (classic ? 0 : 1);
        Appearance.ChooseLocal(ThemeSpec.BuiltIns[chosen]);
        theme = Math.Min(2,chosen);
        return true;
    }
    public static bool Checkbox(string label, ref bool value)
    {
        if (!Active) return ImGui.Checkbox(label, ref value);
        var pos = ImGui.GetCursorScreenPos();
        var split = label.IndexOf("##", StringComparison.Ordinal);
        var text = split < 0 ? label : label[..split];
        var size = ImGui.GetFontSize();
        var gap = size * 2.65f;
        var limit = Math.Max(1, ImGui.GetContentRegionAvail().X - gap);
        var extent = ImGui.CalcTextSize(text, false, limit);
        var height = Math.Max(ImGui.GetFrameHeight(), extent.Y);
        var box = new ObsidianCanvas(pos, size, Math.Min(extent.X, limit) / size + 2.65f, height / size);
        var clicked = box.Hit(label, 0, 0, box.Width, box.Height, radius: .25f);
        if (clicked) value = !value;
        box.Toggle(0, box.Height / 2, value, 2.16f, 1.1f);
        if (text.Length != 0) box.Draw.AddText(ImGui.GetFont(), size, new Vector2(MathF.Round(pos.X + gap), MathF.Round(pos.Y + (height - extent.Y) / 2)), ImGui.GetColorU32(ImGuiCol.Text), text, limit);
        return clicked;
    }
    private static readonly (ImGuiCol, uint)[] Colors =
    [
        (ImGuiCol.Text,Ink),(ImGuiCol.TextDisabled,Muted),(ImGuiCol.WindowBg,0x141618),(ImGuiCol.ChildBg,0x151719),
        (ImGuiCol.Border,Rule),(ImGuiCol.PopupBg,0x1b1d20),(ImGuiCol.MenuBarBg,0x191b1e),
        (ImGuiCol.TitleBg,0x101113),(ImGuiCol.TitleBgActive,0x1e2825),(ImGuiCol.TitleBgCollapsed,0x101113),
        (ImGuiCol.Button,0x292c2f),(ImGuiCol.ButtonHovered,0x225742),(ImGuiCol.ButtonActive,0x17604a),
        (ImGuiCol.FrameBg,0x272a2d),(ImGuiCol.FrameBgHovered,0x254239),(ImGuiCol.FrameBgActive,0x224f40),
        (ImGuiCol.CheckMark,Mint),(ImGuiCol.SliderGrab,Mint),(ImGuiCol.SliderGrabActive,0x9dffd9),
        (ImGuiCol.Header,0x24282a),(ImGuiCol.HeaderHovered,0x204b3a),(ImGuiCol.HeaderActive,0x17604a),
        (ImGuiCol.Separator,Rule),(ImGuiCol.SeparatorHovered,0x35bc8b),(ImGuiCol.SeparatorActive,Mint),
        (ImGuiCol.ScrollbarBg,0x101113),(ImGuiCol.ScrollbarGrab,0x4c5554),(ImGuiCol.ScrollbarGrabHovered,0x437962),(ImGuiCol.ScrollbarGrabActive,0x48bc8f),
        (ImGuiCol.ResizeGrip,0x414947),(ImGuiCol.ResizeGripHovered,0x35bc8b),(ImGuiCol.ResizeGripActive,Mint),
        (ImGuiCol.Tab,0x1e2022),(ImGuiCol.TabHovered,0x296449),(ImGuiCol.TabActive,0x15442f),
        (ImGuiCol.TabUnfocused,0x161819),(ImGuiCol.TabUnfocusedActive,0x21342e),
        (ImGuiCol.TableHeaderBg,0x24282b),
        (ImGuiCol.TableBorderStrong,Rule),(ImGuiCol.TableBorderLight,0x35383b),
        (ImGuiCol.TextSelectedBg,0x235f49),(ImGuiCol.NavHighlight,Mint),(ImGuiCol.DragDropTarget,Mint)
    ];
    internal static Vector4 Native(ImGuiCol key, uint rgb)
    {
        if (!Appearance.Styled) return Color(rgb);
        var t = Appearance.Current;
        return key switch
        {
            ImGuiCol.Text => Direct(t.Text),
            ImGuiCol.TextDisabled => Direct(t.Subtext, .82f),
            ImGuiCol.WindowBg or ImGuiCol.ChildBg => Direct(t.Background),
            ImGuiCol.MenuBarBg or ImGuiCol.TitleBg or ImGuiCol.TitleBgCollapsed or ImGuiCol.ScrollbarBg => Direct(t.Sidebar),
            ImGuiCol.PopupBg or ImGuiCol.TabUnfocused => Direct(t.Card),
            ImGuiCol.Button or ImGuiCol.FrameBg or ImGuiCol.Tab or ImGuiCol.TableHeaderBg =>
                Vector4.Lerp(Direct(t.Card), Direct(t.Text), t.Kind == SentinelThemeKind.Imperial ? .075f : .055f),
            ImGuiCol.CheckMark => Direct(t.Toggle),
            ImGuiCol.Border or ImGuiCol.Separator or ImGuiCol.TableBorderStrong => Direct(t.Border),
            ImGuiCol.TableBorderLight => Direct(t.Border, .58f),
            ImGuiCol.ScrollbarGrab or ImGuiCol.ResizeGrip => Direct(t.Border),
            ImGuiCol.ScrollbarGrabHovered or ImGuiCol.ResizeGripHovered or ImGuiCol.SeparatorHovered or
                ImGuiCol.SliderGrabActive => Direct(t.Secondary),
            ImGuiCol.TabHovered or ImGuiCol.FrameBgHovered or ImGuiCol.ButtonHovered or ImGuiCol.HeaderHovered => Direct(t.Hover),
            ImGuiCol.Header or ImGuiCol.HeaderActive or ImGuiCol.TabActive or ImGuiCol.TitleBgActive or
                ImGuiCol.FrameBgActive or ImGuiCol.ButtonActive or ImGuiCol.TabUnfocusedActive => Direct(t.Selected),
            ImGuiCol.TextSelectedBg => Direct(t.Accent, .38f),
            _ => Direct(t.Accent)
        };
    }

    public static Scope Push(ObsidianOptions? options, ObsidianFonts? fontSet = null, float panelScale = 1)
        => new(options, fontSet, panelScale);
    public readonly struct Scope : IDisposable
    {
        private readonly bool enabled, styled, priorReducedMotion;
        private readonly ObsidianFonts? previous;
        private readonly float old;
        private readonly ObsidianFonts.Selection body;
        internal Scope(ObsidianOptions? options, ObsidianFonts? set, float panelScale)
        {
            previous = fonts; old = multiplier;
            priorReducedMotion = reducedMotion;
            reducedMotion |= options?.ReducedMotion == true;
            set?.Prepare();
            fonts = set;
            multiplier = Appearance.LayoutScale(options?.TextScale ?? 1) * Math.Clamp(panelScale, .5f, 2);
            depth++;
            enabled = true;
            styled = Appearance.Styled;
            var t = Appearance.Current;
            body = Type(19 * Scale * (styled ? t.TextScale : 1), false);
            foreach (var (key, rgb) in Colors) ImGui.PushStyleColor(key, Native(key, rgb));
            ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, styled ? Direct(t.Text, .053f) : Color(0x939998, .065f));
            float curve = Scale * (styled ? t.Radius / 10 : 1);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6 * curve);
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 9 * curve);
            ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 9 * curve);
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 9 * curve);
            if (styled)
            {
                ImGui.PushStyleColor(ImGuiCol.PlotLines, Direct(t.Secondary));
                ImGui.PushStyleColor(ImGuiCol.PlotLinesHovered, Direct(t.Accent));
                ImGui.PushStyleColor(ImGuiCol.PlotHistogram, Direct(t.Progress));
                ImGui.PushStyleColor(ImGuiCol.PlotHistogramHovered, Direct(t.Secondary));
                ImGui.PushStyleColor(ImGuiCol.ModalWindowDimBg, Direct(0, t.Dimming));
                ImGui.PushStyleColor(ImGuiCol.NavWindowingHighlight, Direct(t.Accent));
                ImGui.PushStyleColor(ImGuiCol.NavWindowingDimBg, Direct(0, t.Dimming));
                ImGui.PushStyleColor(ImGuiCol.BorderShadow, Direct(0, t.Effects ? t.Shadow * .66f : 0));
                ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10 * curve);
                ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8 * curve);
                ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, 6 * curve);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, t.BorderWidth * Scale);
                ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, t.BorderWidth * Scale);
                ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, t.BorderWidth * Scale);
                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8, 5) * Scale * t.Spacing * (t.Compact ? .75f : 1));
            }
        }
        public void Dispose()
        {
            if (!enabled) return;
            if (styled) { ImGui.PopStyleVar(7); ImGui.PopStyleColor(8); }
            ImGui.PopStyleVar(4); ImGui.PopStyleColor(Colors.Length + 1);
            body.Dispose(); depth--; fonts = previous; multiplier = old; reducedMotion = priorReducedMotion;
        }
    }
}
