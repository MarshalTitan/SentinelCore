using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Configuration;

namespace SentinelCore.UI;

[Serializable]
public class SentinelPreferences : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public int Theme { get; set; } = Obsidian.Theme;
    public ObsidianOptions Design { get; set; } = new();
    public float Opacity { get; set; } = 1;
    public bool Minimized { get; set; }
    public int Page { get; set; }
    public float Width { get; set; } = 1084;
    public float Height { get; set; } = 702;
    public float? Left { get; set; }
    public float? Top { get; set; }
}

/// <summary>Shared window for independent plugins. Geometry is persisted in unscaled units.</summary>
public sealed class SentinelPanel : IDisposable
{
    private readonly SentinelPreferences prefs;
    private readonly string title;
    private readonly ObsidianPage[] pages;
    private readonly Action save;
    private readonly Action<int, ObsidianCanvas> draw;
    private readonly ObsidianFonts? fonts;
    private readonly SentinelModernStyleScope modern = new();
    private bool open, first = true, dirty;
    private float lastScale;
    private bool? lastMini;
    private Vector2 display;

    public SentinelPanel(SentinelPreferences prefs, string title, ObsidianPage[] pages,
        Action save, Action<int, ObsidianCanvas> draw, ObsidianFonts? fonts = null)
    {
        this.prefs = prefs;
        this.title = title;
        this.pages = [.. pages, new(pages.Length, "Appearance", ObsidianIcon.Brush, true)];
        this.save = save;
        this.draw = draw;
        this.fonts = fonts;
        prefs.Design ??= new();
        if (prefs.Theme is <0 or >4) prefs.Theme = Obsidian.Theme;
        prefs.Opacity = SentinelWindowOpacity.Normalize(prefs.Opacity);
        prefs.Page = Math.Clamp(prefs.Page, 0, pages.Length);
    }

    public bool Open
    {
        get => open;
        set { if (value && !open) first = true; open = value; }
    }

    public void Reveal()
    {
        Open = true;
        if (prefs.Minimized) Toggle();
    }

    private void Toggle() { prefs.Minimized = !prefs.Minimized; dirty = true; }
    private void Select(int page) { prefs.Page = page; dirty = true; }
    private void Flush() { if (dirty) { dirty = false; save(); } }

    public void Draw()
    {
        if (!open) { Flush(); return; }
        var io = ImGui.GetIO();
        var scale = ObsidianStyle.Dpi;
        var viewport = ImGui.GetMainViewport();
        var extent = viewport.WorkSize;
        if (extent.X < 1 || extent.Y < 1) extent = io.DisplaySize;
        var origin = viewport.WorkPos;
        bool mini = prefs.Minimized, dark = Appearance.Resolve(prefs.Theme) >= Obsidian.Theme;
        var min = Vector2.Min(extent, new Vector2(680, mini ? 48 : 410) * scale);
        var max = mini ? new Vector2(extent.X, min.Y) : extent;
        var wanted = new Vector2(float.IsFinite(prefs.Width) ? prefs.Width : 1084,
            float.IsFinite(prefs.Height) ? prefs.Height : 702) * scale;
        var size = Vector2.Clamp(wanted, min, max);
        ImGui.SetNextWindowSizeConstraints(min, max);
        if (first || mini != lastMini || lastScale != scale || display != extent)
        {
            var pos = (extent - size) * .5f;
            if (prefs.Left is float x && float.IsFinite(x) && prefs.Top is float y && float.IsFinite(y))
                pos = new Vector2(x, y) * scale;
            ImGui.SetNextWindowPos(origin + Vector2.Clamp(pos, Vector2.Zero, extent - size), ImGuiCond.Always);
            ImGui.SetNextWindowSize(size, ImGuiCond.Always);
            lastScale = scale;
            lastMini = mini;
            display = extent;
            first = false;
        }

        var previous = Obsidian.ModernCanvas;
        Obsidian.ModernCanvas = !dark;
        try
        {
            using var style = ObsidianStyle.Push(prefs.Design, fonts, .86f);
            if (dark) modern.PushAppShell(scale);
            else modern.Push(scale);
            try
            {
                var flags = ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse |
                    ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
                if (mini) flags |= ImGuiWindowFlags.NoResize;
                if (dark) flags = SentinelModernWindowChrome.UseCustomHeader(flags | ImGuiWindowFlags.NoBackground);
                else
                {
                    ImGui.SetNextWindowBgAlpha(SentinelWindowOpacity.Effective(prefs.Opacity));
                    if (mini) flags |= ImGuiWindowFlags.NoTitleBar;
                }
                var visible = ImGui.Begin(title + "###" + title, ref open, flags);
                try
                {
                    if (!visible) return;
                    if (dark)
                        ObsidianWindow.Draw(title, scale, prefs.Design, new(prefs.Opacity, x => prefs.Opacity = x, save),
                            mini, Toggle, () => Open = false, pages[prefs.Page].Label, pages, prefs.Page,
                            Select, [], Content);
                    else DrawModern(scale);
                    var pos = (ImGui.GetWindowPos() - origin) / scale;
                    var actual = ImGui.GetWindowSize() / scale;
                    if (prefs.Left != pos.X || prefs.Top != pos.Y ||
                        (!mini && (prefs.Width != actual.X || prefs.Height != actual.Y)))
                    {
                        prefs.Left = pos.X;
                        prefs.Top = pos.Y;
                        if (!mini) { prefs.Width = actual.X; prefs.Height = actual.Y; }
                        dirty = true;
                    }
                }
                finally { ImGui.End(); }
            }
            finally { modern.Pop(); }
        }
        finally { Obsidian.ModernCanvas = previous; }
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left)) Flush();
    }

    private void DrawModern(float scale)
    {
        using var opacity = SentinelWindowOpacity.PushForeground(prefs.Opacity);
        if (prefs.Minimized)
        {
            ImGui.TextUnformatted(title);
            ImGui.SameLine();
            if (ImGui.Button("Restore")) Toggle();
            ImGui.SameLine();
            if (ImGui.Button("Close")) Open = false;
            return;
        }
        if (ImGui.Button("Minimize")) Toggle();
        ImGui.SameLine();
        ImGui.SetNextItemWidth(160 * scale);
        var pct = (int)MathF.Round(100 * Appearance.Backdrop(prefs.Opacity));
        if (ImGui.SliderInt("Opacity", ref pct, 20, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp))
            prefs.Opacity = pct / 100f;
        if (ImGui.IsItemDeactivatedAfterEdit()) save();
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Math.Min(260 * scale, ImGui.GetContentRegionAvail().X));
        if (ImGui.BeginCombo("##Page", pages[prefs.Page].Label))
        {
            try { foreach (var page in pages) if (ImGui.Selectable(page.Label, page.Id == prefs.Page)) Select(page.Id); }
            finally { ImGui.EndCombo(); }
        }
        ImGui.Separator();
        var visible = ImGui.BeginChild(pages[prefs.Page].Label);
        try
        {
            var unit = scale * .78f * Appearance.LayoutScale(prefs.Design.TextScale);
            var area = ImGui.GetContentRegionAvail() / unit;
            if (visible) Content(new(ImGui.GetCursorScreenPos(), unit, area.X, area.Y));
        }
        finally { ImGui.EndChild(); }
    }

    private void Content(ObsidianCanvas c)
    {
        if (prefs.Page != pages.Length - 1) { draw(prefs.Page, c); return; }
        c.Text("Appearance", 6, 40, 34, c.Width - 12, bold: true);
        c.Cursor(6, 82);
        var theme = prefs.Theme;
        if (ObsidianStyle.SelectTheme(ref theme)) { prefs.Theme = theme; first = true; save(); }
        prefs.Design.DrawTextSize(save);
        if (Appearance.Resolve(prefs.Theme) < Obsidian.Theme) return;
        bool icons = prefs.Design.IconRail;
        if (ObsidianStyle.Checkbox("Compact navigation", ref icons)) { prefs.Design.IconRail = icons; save(); }
    }

    public void Dispose() { modern.Dispose(); Flush(); }
}
