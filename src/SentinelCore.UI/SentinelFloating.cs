using System.Numerics;
using Dalamud.Bindings.ImGui;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

/// <summary>
/// Compact, draggable title bar and scrolling content for a caller-owned ImGui window.
/// Use the custom header flags, no background and zero outer padding. Persist expanded size
/// independently of the collapsed height. The caller owns Begin, End and all model changes.
/// </summary>
public static class SentinelFloating
{
    public const float HeaderHeight = 42f;
    public const float MinimumWidth = 300f;

    /// <summary>Draw inside the existing window and font scope. Pass DPI-adjusted scale exactly once.</summary>
    public static void Draw(string title, ObsidianIcon icon, float scale, SentinelWindowOpacity opacity,
        bool collapsed, Action toggle, Action close, Action<ObsidianCanvas> content,
        bool obsidian = true, bool locked = false, bool independentContent = false, float padding = 0)
    {
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        var size = ImGui.GetWindowSize();
        if (size.X <= 1 || size.Y <= 1) return;
        // Keep the title controls reachable if an existing saved width is smaller than the new minimum.
        var unit = MathF.Min(scale, MathF.Min(size.X / MinimumWidth, size.Y / HeaderHeight));
        var c = new ObsidianCanvas(ImGui.GetWindowPos(), unit, size.X / unit, size.Y / unit);
        var previous = ModernCanvas;
        if (Appearance.Styled) obsidian = true;
        ModernCanvas = !obsidian;
        try
        {
            bool move;
            using (SentinelWindowOpacity.PushForeground(opacity.Value))
            {
                var fill = obsidian ? 0x151719u : 0x0c101eu;
                var titleFill = Appearance.Styled ? 0x101113u : obsidian ? 0x101214u : 0x10182du;
                // A single layer keeps the canvas opacity identical in the header and body.
                var draw = c.Draw;
                float rounding = ObsidianCanvas.Round(10, HeaderHeight) * unit;
                draw.AddRectFilled(c.Origin, c.Point(c.Width, HeaderHeight), Surface(titleFill), rounding,
                    collapsed ? ImDrawFlags.RoundCornersAll : ImDrawFlags.RoundCornersTop);
                c.HeaderFinish(HeaderHeight, collapsed);
                if (!collapsed && c.Height > HeaderHeight)
                {
                    var t = Appearance.Current;
                    float haze = Appearance.Styled && t.Kind == SentinelThemeKind.Crystal && t.Effects
                        ? t.Glass * (1 - .6f * t.Blur) : 0;
                    draw.AddRectFilled(c.Point(0, HeaderHeight), c.Point(c.Width, c.Height), Surface(fill, 1 - haze * .26f),
                        rounding, ImDrawFlags.RoundCornersBottom);
                    c.Line(1, HeaderHeight, c.Width - 2, HeaderHeight, Rule, 1, .8f);
                }
                c.Edge(.5f, .5f, c.Width - 1, c.Height - 1, Rule, 10, 1);
                move = DrawTitle(c, title, icon, collapsed, toggle, close, opacity, locked);
            }
            var inset = float.IsFinite(padding) ? Math.Clamp(padding, 0, 40) : 0;
            if (!collapsed && c.Height > HeaderHeight + 2 * inset + 1)
            {
                using var alpha = independentContent ? default : SentinelWindowOpacity.PushForeground(opacity.Value);
                c.Cursor(inset, HeaderHeight + inset);
                var body = size - new Vector2(2 * inset, HeaderHeight + 2 * inset) * unit;
                // Honor click-through on the whole overlay, including the scrolling child.
                var input = ImGui.GetCurrentContext().CurrentWindow.Flags & ImGuiWindowFlags.NoInputs;
                bool show = ImGui.BeginChild("##SentinelFloatingContent", body, false,
                    ImGuiWindowFlags.NoBackground | input);
                try
                {
                    if (show)
                    {
                        var available = ImGui.GetContentRegionAvail();
                        content(new(ImGui.GetCursorScreenPos(), scale, available.X / scale, body.Y / scale));
                    }
                }
                finally { ImGui.EndChild(); }
            }
            if (move) ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
        }
        finally { ModernCanvas = previous; }
    }

    private static bool DrawTitle(ObsidianCanvas c, string title, ObsidianIcon icon,
        bool collapsed, Action toggle, Action close, SentinelWindowOpacity opacity, bool locked)
    {
        var sliderWidth = Math.Clamp(c.Width * .23f, 68, 100);
        var slider = c.Width - 94 - sliderWidth;
        var titleStart = icon == ObsidianIcon.None ? 12 : 37;
        var wide = c.Width >= 420;
        var titleEnd = slider - (wide ? 41 : 9);
        if (icon != ObsidianIcon.None) c.Icon(icon, 19, 21, 21, Mint);
        c.Text(title, titleStart, 21, 15.5f, titleEnd - titleStart, Ink, true);
        c.Cursor(3, 2);
        ImGui.InvisibleButton("##SentinelFloatingDrag", new Vector2(titleEnd - 3, HeaderHeight - 4) * c.Scale);
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) toggle();
        bool move = !locked && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left);
        // The same shader-free ImGui items, typed input and tooltip as the main Obsidian window.
        const float ratio = HeaderHeight / 66;
        var controls = new ObsidianCanvas(c.Origin, c.Scale * ratio, c.Width / ratio, 66);
        ObsidianWindow.Controls(controls, slider / ratio, sliderWidth / ratio, collapsed, toggle, close, opacity, wide);
        return move;
    }
}
