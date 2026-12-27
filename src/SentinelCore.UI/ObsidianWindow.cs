using System.Numerics;
using Dalamud.Bindings.ImGui;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

public readonly record struct ObsidianPage(int Id, string Label, ObsidianIcon Icon, bool Divider = false) { public uint Badge { get; init; } public uint BadgeColor { get; init; } }
public readonly record struct ObsidianSignal(string Label, uint Color, string? Detail = null);

/// <summary>The host owns Begin/End, persistent settings, page selection and plugin actions.</summary>
public static class ObsidianWindow
{
    public static float Unit(float width, float scale) => Math.Clamp(width / 1506f, .72f * scale, 1.15f * scale);
    public static float Rail(float logicalWidth, bool compact)
    {
        float rail = Appearance.Navigation(compact) || logicalWidth < 1240 ? 86 : 287;
        if (!Appearance.Styled) return rail;
        var t = Appearance.Current;
        return Math.Clamp(rail * t.SidebarScale, rail < 150 ? 78 : 232, rail < 150 ? 122 : Math.Max(232, logicalWidth - 935));
    }

    public static void Draw(string title, float scale, ObsidianOptions options, SentinelWindowOpacity opacity,
        bool collapsed, Action toggle, Action close, string status, ReadOnlySpan<ObsidianPage> pages, int selected,
        Action<int> select, ReadOnlySpan<ObsidianSignal> footer, Action<ObsidianCanvas> content)
    {
        using var style = ObsidianStyle.Active ? default : ObsidianStyle.Push(options);
        var size = ImGui.GetWindowSize();
        var unit = collapsed ? 48 * scale / 66 : Math.Min(Unit(size.X, scale) * Appearance.LayoutScale(options.TextScale), Math.Max(.55f * scale, size.X / 620));
        var root = new ObsidianCanvas(ImGui.GetWindowPos(), unit, size.X / unit, size.Y / unit);
        var rail = Rail(root.Width, options.IconRail);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, ObsidianStyle.Native(ImGuiCol.PopupBg, 0x1c1e20));
        ImGui.PushStyleColor(ImGuiCol.Header, ObsidianStyle.Native(ImGuiCol.Header, 0x24352f));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, ObsidianStyle.Native(ImGuiCol.HeaderHovered, 0x1b5441));
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, ObsidianStyle.Native(ImGuiCol.HeaderActive, 0x196347));
        ImGui.PushStyleColor(ImGuiCol.CheckMark, ObsidianStyle.Native(ImGuiCol.CheckMark, Mint));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, ObsidianStyle.Native(ImGuiCol.FrameBg, 0x292c2f));
        ImGui.PushStyleColor(ImGuiCol.Button, ObsidianStyle.Native(ImGuiCol.Button, 0x2b3031));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ObsidianStyle.Native(ImGuiCol.ButtonHovered, 0x1c5141));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ObsidianStyle.Native(ImGuiCol.ButtonActive, 0x196347));
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, ObsidianStyle.Native(ImGuiCol.SliderGrab, Mint));
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, ObsidianStyle.Native(ImGuiCol.SliderGrabActive, Mint));
        ImGui.PushStyleColor(ImGuiCol.Text, ObsidianStyle.Native(ImGuiCol.Text, Ink));
        ImGui.PushStyleColor(ImGuiCol.Border, ObsidianStyle.Native(ImGuiCol.Border, Rule));
        ImGui.PushStyleColor(ImGuiCol.Separator, ObsidianStyle.Native(ImGuiCol.Separator, Rule));
        try
        {
            using var alpha = SentinelWindowOpacity.PushForeground(opacity.Value);
            var t = Appearance.Current;
            bool crystal = Appearance.Styled && t.Kind == SentinelThemeKind.Crystal && t.Effects;
            float haze = crystal && !collapsed ? t.Glass * (1 - .6f * t.Blur) : 0;
            root.Fill(0, 0, root.Width, root.Height, 0x141618, 16, 1 - haze * .26f, true);
            if (Appearance.Styled && t.Effects && !collapsed)
            {
                if (crystal)
                {
                    // A broad vignette gives depth without a second render target or screen readback.
                    root.Shade(12, 18, root.Width - 24, root.Height - 36, Mint, .063f * t.Glass, 0);
                    if (t.Quality >= ThemeQuality.Quality)
                        root.Shade(12, 18, root.Width - 24, root.Height - 36, Blue, 0, .065f * t.Glass);
                }
                if (t.Dimming > 0)
                    root.Draw.AddRectFilled(root.Origin, root.Point(root.Width, root.Height),
                        ObsidianCanvas.Tint(0, .3f * t.Dimming, true), ObsidianCanvas.Round(16, root.Height) * unit);
            }
            root.Fill(1, 1, root.Width - 2, 64, 0x111214, 15, .88f, true);
            root.HeaderFinish(66, collapsed);
            if (!collapsed)
            {
                root.Fill(1, 66, rail - 1, root.Height - 67, 0x0e0f11, 12, .9f, true);
                root.Line(rail, 66, rail, root.Height - 1, 0x3c4042);
                root.Line(0, 66, root.Width, 66);
            }
            root.Edge(1, 1, root.Width - 2, root.Height - 2, Rule, 16);
            var move = Header(root, title, collapsed, toggle, close, status, opacity);
            if (!collapsed)
            {
                Navigation(root, rail, pages, selected, select, footer);
                float spacing = Appearance.Styled ? t.Spacing * (t.Compact ? .8f : 1) : 1;
                root.Cursor(rail + 18 * spacing, 68);
                ImGui.PushID(selected);
                var visible = ImGui.BeginChild("##ObsidianContent", new Vector2(root.Width - rail - 35 * spacing, root.Height - 78) * unit, false,
                    ImGuiWindowFlags.None);
                try
                {
                    if (visible)
                    {
                        var available = ImGui.GetContentRegionAvail() / unit;
                        content(new(ImGui.GetCursorScreenPos(), unit, available.X, (root.Height - 78)));
                    }
                }
                finally { ImGui.EndChild(); ImGui.PopID(); }
            }
            if (move) ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        }
        finally { ImGui.PopStyleColor(15); }
    }

    private static bool Header(ObsidianCanvas c, string title, bool collapsed, Action toggle, Action close, string status,
        SentinelWindowOpacity opacity)
    {
        var width = c.Width;
        var small = width < 890;
        var buttons = width - 124;
        var sliderWidth = small ? 106 : 137;
        var slider = buttons - sliderWidth - 24;
        var end = slider - (small ? 18 : 63);
        c.Icon(ObsidianIcon.Crest, small ? 36 : 56, 33, small ? 39 : 48, Mint);
        float start = small ? 66 : 93;
        var tw = Math.Min(end - start, c.Measure(title, 29, true) + 6);
        c.Text(title, start, 33, 29, tw, bold: true);
        if (end - start - tw > 150)
        {
            var sep = start + tw + 25;
            c.Line(sep, 18, sep, 48, Silver);
            c.Text(collapsed ? status : Appearance.Styled ? Appearance.Caption :
                end - sep < 228 ? "Obsidian" : "Modern 3  /  Obsidian", sep + 26, 33, 20, end - sep - 27, collapsed ? Mint : Ink);
        }
        c.Cursor(3, 2);
        ImGui.InvisibleButton("##ObsidianDrag", new Vector2(end - 3, 61) * c.Scale);
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) toggle();
        if (collapsed && ImGui.IsItemHovered() && !string.IsNullOrWhiteSpace(status)) ImGui.SetTooltip(status);
        var move = ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left);
        Controls(c, slider, sliderWidth, collapsed, toggle, close, opacity, !small);
        return move;
    }

    // Also used by the compact floating title bar. The control canvas is 66 design units high.
    internal static void Controls(ObsidianCanvas c, float slider, float sliderWidth, bool collapsed,
        Action toggle, Action close, SentinelWindowOpacity opacity, bool indicator)
    {
        var width = c.Width;
        if (indicator)
        {
            c.Circle(slider - 36, 33, 12, Silver);
            for (int j = 0; j < 10; j++)
            {
                float dy = MathF.Sqrt(120 - j * j);
                c.Line(slider - 36 + j, 33 - dy, slider - 36 + j, 33 + dy, Silver, 1.45f);
            }
        }
        var value = (int)MathF.Round(SentinelWindowOpacity.Normalize(Appearance.Backdrop(opacity.Value)) * 100);
        c.Cursor(slider, 33 - ImGui.GetFontSize() / c.Scale / 2 - 5);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(2, 5) * c.Scale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, 16 * c.Scale);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, Vector4.Zero);
        try
        {
            bool typing = ImGui.GetCurrentContext().TempInputId == ImGui.GetID("##ObsidianOpacity");
            ImGui.SetNextItemWidth(sliderWidth * c.Scale);
            ImGui.PushStyleColor(ImGuiCol.Text, typing ? Color(Ink) : Vector4.Zero);
            bool changed;
            try { changed = ImGui.SliderInt("##ObsidianOpacity", ref value, 20, 100, "%d", ImGuiSliderFlags.AlwaysClamp); }
            finally { ImGui.PopStyleColor(); }
            if (changed)
                opacity.Change(Math.Clamp(value, SentinelWindowOpacity.MinimumPercent, 100) / 100f);
            if (ImGui.IsItemDeactivatedAfterEdit()) opacity.Save();
            if (!typing)
            {
                var knob = slider + 10 + (sliderWidth - 20) * (value - 20) / 80f;
                c.Fill(slider, 31, sliderWidth, 4, 0x606368, 2);
                c.Fill(slider, 31, knob - slider, 4, Mint, 2);
                var t = Appearance.Current;
                if (Appearance.Styled && t.Kind == SentinelThemeKind.Imperial)
                {
                    c.Diamond(knob, 33, 10, t.Accent);
                    c.Diamond(knob, 33, 5, t.Sidebar);
                }
                else if (Appearance.Styled && t.Kind == SentinelThemeKind.Crystal && t.Effects)
                {
                    c.Draw.AddCircleFilled(c.Point(knob, 33), 12*c.Scale, ObsidianCanvas.Tint(t.Accent, .25f*t.Glow), 24);
                    c.Dot(knob, 33, 9);
                    c.Draw.AddCircleFilled(c.Point(knob-2, 30), 2.5f*c.Scale, ObsidianCanvas.Tint(0xffffff, .74f), 16);
                }
                else c.Dot(knob, 33, 9);
            }
            if (ImGui.IsItemHovered() || ImGui.GetIO().NavVisible && ImGui.IsItemFocused())
                ImGui.SetTooltip($"Background {value}% · Controls {(value + 100) / 2f:0.#}%\nCtrl+click to enter 20–100");
        }
        finally { ImGui.PopStyleColor(5); ImGui.PopStyleVar(3); }
        c.Icon(collapsed ? ObsidianIcon.Plus : ObsidianIcon.Minus, width - 94, 33, 27);
        c.Icon(ObsidianIcon.Close, width - 36, 33, 26);
        if (c.Hit("##ObsidianMin", width - 118, 9, 48, 48, collapsed ? "Restore" : "Minimize")) toggle();
        if (c.Hit("##ObsidianClose", width - 60, 9, 48, 48, "Close")) close();
    }

    private static void Navigation(ObsidianCanvas root, float rail, ReadOnlySpan<ObsidianPage> pages,
        int selected, Action<int> select, ReadOnlySpan<ObsidianSignal> footer)
    {
        bool narrow = rail < 150;
        var bottom = footer.Length == 0 ? 0 : footer.Length == 1 ? 70 : narrow ? 106 : 155;
        root.Cursor(2, 76);
        var show = ImGui.BeginChild("##ObsidianRail", new Vector2(rail - 4, root.Height - 78 - bottom) * root.Scale, false);
        try
        {
            if (show)
            {
                var w = ImGui.GetContentRegionAvail().X / root.Scale;
                var c = new ObsidianCanvas(ImGui.GetCursorScreenPos(), root.Scale, w, root.Height - 78 - bottom);
                float row = narrow ? 57 : 64, y = 18, pad = narrow ? 6 : 14;
                var t = Appearance.Current;
                if (Appearance.Styled)
                {
                    row *= Math.Clamp(t.Spacing * (t.Compact ? .85f : 1), .8f, 1.3f);
                    row = Math.Max(row, 32 * t.IconScale + 12);
                    pad *= t.Compact ? .8f : 1;
                }
                foreach (var page in pages)
                {
                    if (page.Divider) { c.Divider(20, y + 16, w - 20); y += 32; }
                    var active = page.Id == selected;
                    var center = y + (row - 6) / 2;
                    float level = CanvasMotion.Step(ImGui.GetID((IntPtr)page.Id), active ? 1 : 0, t.SidebarMotion);
                    if (level > 0)
                    {
                        c.Fill(pad, y, w - 2 * pad, row - 6, 0x15442f, 10, level);
                        float half = (row - 6) * .5f * level;
                        if (Appearance.Styled && t.Kind == SentinelThemeKind.Imperial)
                        {
                            c.Line(pad+3, center-half, pad+3, center+half, Mint, 1.5f, level);
                            c.Diamond(pad+3, center, 5, t.Accent, level);
                            c.Line(pad+12, y+1, w-pad-12, y+1, Mint, 1, .5f*level);
                            c.Line(pad+12, y+row-7, w-pad-12, y+row-7, Mint, 1, .5f*level);
                        }
                        else
                        {
                            c.Fill(pad, center-half, 6, 2*half, Mint, 4, level);
                            if (Appearance.Styled && t.Kind == SentinelThemeKind.Crystal && t.Effects)
                            {
                                c.Shade(pad+5, y+2, w-2*pad-10, row-10, Mint, .22f * level * t.Glow, 0);
                                c.Line(pad+9, y+1, w-pad-12, y+1, Mint, 1, t.Glow*level);
                            }
                        }
                    }
                    c.Icon(page.Icon, narrow ? w / 2 : 55, center, 32, active ? Mint : Ink);
                    if (!narrow) c.Text(page.Label, 91, center, 24, w - 107 - (page.BadgeColor != 0 ? 21 : page.Badge > 0 ? 45 : 0), Ink, active);
                    if (page.BadgeColor != 0) c.Dot(w - (narrow ? 12 : 28), narrow ? y + 9 : center, 6, page.BadgeColor);
                    else if (page.Badge > 0) c.Pill(page.Badge > 99 ? "99+" : page.Badge.ToString(), w - (narrow ? 38 : 59), narrow ? y : center - 15, 41, 30, Mint);
                    ImGui.PushID(page.Id);
                    try
                    {
                        if (c.Hit("##Navigate", pad, y, w - 2 * pad, row - 6, narrow ? page.Label : null)) select(page.Id);
                    }
                    finally { ImGui.PopID(); }
                    y += row;
                }
                c.Cursor(1, y);
                ImGui.Dummy(Vector2.One);
            }
        }
        finally { ImGui.EndChild(); }

        var line = root.Height - bottom;
        if (footer.Length > 1 && !narrow)
        {
            root.Text("REPORT SOURCES", 33, line + 14, 18, rail - 46, Silver);
            line += 31;
        }
        if (footer.Length > 0) root.Divider(22, line, rail - 22);
        for (int i = 0; i < footer.Length; i++)
        {
            var item = footer[i];
            var y = line + 30 + i * 43;
            root.Dot(narrow ? rail / 2 : 40, y, 7.5f, item.Color);
            if (!narrow) root.Text(item.Label, 63, y, 21, rail - 78);
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(root.Point(4, y - 18), root.Point(rail - 4, y + 18)))
                ImGui.SetTooltip(item.Detail ?? item.Label);
        }
    }
}

public readonly struct ObsidianDashboard(ObsidianCanvas page, bool compact, bool balanced)
{
    public int Columns => page.Width >= 995 ? 2 : 1;
    public float BannerHeight => compact ? 154 : page.Width < 780 ? 211 : 240;
    public ObsidianCanvas Banner => page.At(0, 83, page.Width, BannerHeight);
    private static float Gap => Appearance.Styled ? Appearance.Current.Spacing * (Appearance.Current.Compact ? .8f : 1) : 1;
    private float Top => 83 + BannerHeight + 17 * Gap;
    private float First => balanced ? 242 : 230;
    public ObsidianCanvas Widget(int i, int count = 4)
    {
        int columns = Columns;
        bool last = i == count - 1 && count % columns != 0;
        float horizontal = 18 * Gap, vertical = 17 * Gap;
        var w = last ? page.Width : (page.Width - horizontal * (columns - 1)) / columns;
        var row = i / columns;
        var top = Top + (row == 0 ? 0 : First + vertical + (row - 1) * ((balanced ? 265 : 279) + vertical));
        return page.At(i % columns * (w + horizontal), top, w, row == 0 ? First : balanced ? 265 : 279);
    }
    public float Bottom(int count = 4)
    {
        if (count == 0) return Top;
        var last = Widget(count - 1, count);
        return (last.Origin.Y - page.Origin.Y) / page.Scale + last.Height;
    }
    public void End(int count = 4) => page.At(0, 0, page.Width, Bottom(count) + 10).Finish();
}
