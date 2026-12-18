using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

public static class Obsidian
{
    public const int Theme = (int)SentinelThemeKind.Obsidian;
    public const uint Ink = 0xf5f6f7, Silver = 0xcbd0d4, Muted = 0xa9afb6, Rule = 0x53575b,
        Mint = 0x50f1b5, Blue = 0x65bffd, Gold = 0xffc65c, Danger = 0xff8e78, Panel = 0x1b1d1f;

    [ThreadStatic] internal static bool ModernCanvas;

    public static Vector4 Color(uint rgb, float alpha = 1)
    {
        if (ModernCanvas)
            rgb = rgb switch
            {
                Mint => 0x5ca6ff, Rule or 0x626569 => 0x344976,
                Panel or 0x191b1d or 0x121516 => 0x0c101e,
                0x40464a or 0x3c3f41 => 0x293857,
                _ => rgb
            };
        return new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);
    }
    public static uint Paint(uint rgb, float alpha = 1) => ImGui.GetColorU32(Color(rgb, alpha));
    public static uint Surface(uint rgb, float alpha = 1) =>
        ImGui.GetColorU32(SentinelWindowOpacity.Background(Color(rgb, alpha)));
}

public readonly record struct ObsidianBar(string Label, int Total, int Tagged, string Tooltip);

/// <summary>Frame-local drawing coordinates in reference pixels. Hit areas are native, focusable ImGui items.</summary>
public readonly partial record struct ObsidianCanvas(Vector2 Origin, float Scale, float Width, float Height)
{
    public Vector2 Point(float x, float y) => Origin + new Vector2(x, y) * Scale;
    public ObsidianCanvas At(float x, float y, float w, float h) => new(Point(x, y), Scale, w, h);
    public ImDrawListPtr Draw => ImGui.GetWindowDrawList();
    public void Cursor(float x, float y) => ImGui.SetCursorScreenPos(Point(x, y));
    public void Fill(float x, float y, float w, float h, uint color, float r = 0, float a = 1, bool passive = false)
    {
        if (w > 0 && h > 0) Draw.AddRectFilled(Point(x, y), Point(x + w, y + h),
            passive ? Obsidian.Surface(color, a) : Obsidian.Paint(color, a), r * Scale);
    }
    public void Edge(float x, float y, float w, float h, uint color = Obsidian.Rule, float r = 10, float thickness = 1.35f)
        => Draw.AddRect(Point(x, y), Point(x + w, y + h), Obsidian.Paint(color), r * Scale, ImDrawFlags.None, Math.Max(1, thickness * Scale));
    public void Line(float x, float y, float endX, float endY, uint color = Obsidian.Rule, float weight = 1, float alpha = 1)
        => Draw.AddLine(Point(x, y), Point(endX, endY), Obsidian.Paint(color, alpha), Math.Max(1, weight * Scale));
    public void Dot(float x, float y, float radius, uint color = Obsidian.Mint)
        => Draw.AddCircleFilled(Point(x, y), radius * Scale, Obsidian.Paint(color), 24);
    public void Circle(float x, float y, float radius, uint color, float weight = 2)
        => Draw.AddCircle(Point(x, y), radius * Scale, Obsidian.Paint(color), 32, Math.Max(1, weight * Scale));
    public void Shade(float x, float y, float w, float h, uint rgb, float left, float right)
    {
        var a = Obsidian.Surface(rgb, left);
        var b = Obsidian.Surface(rgb, right);
        Draw.AddRectFilledMultiColor(Point(x, y), Point(x + w, y + h), a, b, b, a);
    }
    // Tint only vertices of our own rounded shape so no sharp rectangular corners leak out.
    public void Fade(uint rgb, float w, float h, float alpha, bool vertical)
    {
        var draw = Draw;
        var first = draw.VtxBuffer.Size;
        draw.AddRectFilled(Origin, Point(w, h), Obsidian.Surface(rgb, alpha), 13 * Scale,
            vertical ? ImDrawFlags.RoundCornersTop : ImDrawFlags.RoundCornersLeft);
        var verts = draw.VtxBuffer;
        for (int i = first; i < verts.Size; i++)
        {
            var v = verts[i];
            var pos = (v.Pos - Origin) / Scale;
            var f = 1 - Math.Clamp(vertical ? pos.Y / h : pos.X / w, 0, 1);
            v.Col = (v.Col & 0xffffffu) | ((uint)MathF.Round((v.Col >> 24) * f) << 24);
            verts[i] = v;
        }
    }

    private static float Pixels(float desired, ObsidianFonts.Selection face)
        => face.Pixels > 0 ? face.Pixels : MathF.Max(1, MathF.Round(desired));

    private float WidthOf(string value, float pixels)
        => ImGui.CalcTextSize(value).X * pixels / (ImGui.GetFontSize() * Scale);

    public float Measure(string value, float size) => Measure(value, size, false);
    public float Measure(string value, float size, bool bold)
    {
        var target = size * Scale * (bold ? 1.27f : 1.20f);
        using var face = ObsidianStyle.Type(target, bold, value);
        return WidthOf(value, Pixels(target, face));
    }

    // Measure with the selected raster. Exactly one draw per label, snapped in physical pixels.
    public void Text(string value, float x, float mid, float size, float width, uint rgb = Obsidian.Ink,
        bool bold = false, float align = 0)
    {
        if (width <= 1 || string.IsNullOrEmpty(value)) return;
        var target = size * Scale * (bold ? 1.27f : 1.20f);
        using var face = ObsidianStyle.Type(target, bold, value);
        var px = Pixels(target, face);
        var w = WidthOf(value, px);
        // Step down to an actual smaller raster before ellipsizing. Never compress a label to fit.
        using var smaller = w > width ? ObsidianStyle.Type(Math.Clamp(px * width / w, px * .82f, px * .90f), bold, value) : default;
        if (smaller.Pixels > 0) { px = smaller.Pixels; w = WidthOf(value, px); }
        if (w > width)
        {
            int lo = 0, hi = value.Length;
            while (lo < hi)
            {
                var n = (lo + hi + 1) / 2;
                if (WidthOf(value[..n] + "...", px) <= width) lo = n;
                else hi = n - 1;
            }
            if (lo > 0 && char.IsHighSurrogate(value[lo - 1])) lo--;
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(Point(x, mid - size * .5f), Point(x + width, mid + size * .5f)))
                ImGui.SetTooltip(value);
            value = value[..lo] + "...";
            w = WidthOf(value, px);
            if (w > width) return;
        }
        var p = Point(x + (width - w) * align, mid);
        p = new(MathF.Round(p.X), MathF.Round(p.Y - px * .5f));
        Draw.AddText(ImGui.GetFont(), px, p, Obsidian.Paint(rgb), value);
    }

    public bool Hit(string id, float x, float y, float w, float h, string? hint = null, float radius = 8)
    {
        if (w <= 0 || h <= 0) return false;
        Cursor(x, y);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        bool clicked;
        ImGui.PushID(id);
        try { clicked = ImGui.Button("##Hit", new Vector2(w, h) * Scale); }
        finally { ImGui.PopID(); ImGui.PopStyleVar(); ImGui.PopStyleColor(3); }
        var focused = ImGui.GetIO().NavVisible && ImGui.IsItemFocused();
        if (ImGui.IsItemHovered() || focused)
        {
            Fill(x, y, w, h, Obsidian.Mint, radius, ImGui.IsItemActive() ? .16f : .075f);
            if (focused) Edge(x, y, w, h, Obsidian.Mint, radius);
            if (!string.IsNullOrEmpty(hint)) ImGui.SetTooltip(hint);
        }
        return clicked;
    }

    public bool Button(string id, string label, float x, float y, float w, float h, ObsidianIcon icon = ObsidianIcon.None,
        uint color = Obsidian.Ink, string? hint = null)
    {
        Fill(x, y, w, h, 0x191b1d, 10);
        Edge(x, y, w, h, color == Obsidian.Ink ? 0x919597 : color, 10, 1.45f);
        float pad = icon == ObsidianIcon.None ? 0 : Math.Min(46, w * .29f);
        if (pad > 0) Icon(icon, x + pad * .70f, y + h / 2, Math.Min(pad * .70f, h * .68f), color);
        Text(label, x + pad + 5, y + h * .5f, Math.Min(23, h * .55f), w - pad - 10, color, false, .5f);
        return Hit(id, x, y, w, h, hint);
    }

    public void Toggle(float x, float center, bool on, float w = 48, float h = 25)
    {
        Fill(x, center - h / 2, w, h, on ? Obsidian.Mint : 0x54585c, h / 2);
        Dot(x + (on ? w - h / 2 : h / 2), center, h * .42f, on ? 0xffffffu : 0xc7ccd0u);
    }
    public void Meter(float x, float mid, float width, float fraction, uint color)
    {
        Fill(x, mid - 6, width, 12, 0x3c3f41, 6);
        Fill(x, mid - 6, width * Math.Clamp(fraction, 0, 1), 12, color, 6);
    }
    public void Pill(string text, float x, float y, float w, float h, uint color, bool dot = false)
    {
        Fill(x, y, w, h, 0x121516, h / 2);
        Edge(x, y, w, h, color, h / 2, 1.5f);
        if (dot) Dot(x + 28, y + h / 2, 7, color);
        var offset = dot ? 32 : 0;
        Text(text, x + offset + 5, y + h / 2, 21, w - offset - 10, color, false, .5f);
    }

    public void Card(string label, ObsidianIcon icon, bool link = false, float reserve = 0, float head = 61)
    {
        Fill(0, 0, Width, Height, Obsidian.Panel, 13, 1, true);
        Fade(0x40464a, Width, Math.Min(132, Height), .52f, true);
        Edge(0, 0, Width, Height, 0x626569, 13);
        Icon(icon, 40, head / 2, 32);
        Text(label, 74, head / 2, 27, Width - 98 - reserve - (link ? 35 : 0), bold: true);
        if (link) Icon(ObsidianIcon.Right, Width - 31, head / 2, 22);
        Line(22, head, Width - 22, head);
    }

    public void Chart(ReadOnlySpan<ObsidianBar> bars, string summary)
    {
        if (bars.Length == 0) return;
        const float pad = 28;
        float max = 1, bottom = Height - 83, step = (Width - pad * 2) / bars.Length;
        foreach (var bar in bars) max = Math.Max(max, bar.Total);
        for (var i = 0; i <= 5; i++) Line(pad, i * bottom / 5, Width - pad, i * bottom / 5, i == 5 ? 0xa3a6a8 : Obsidian.Rule);
        for (var i = 0; i < bars.Length; i++)
        {
            var bar = bars[i];
            var left = pad + step * i;
            var w = Math.Min(step * .55f, 40);
            var x = left + (step - w) / 2;
            var total = bar.Total * bottom / max;
            var tagged = Math.Clamp(bar.Tagged, 0, bar.Total) * bottom / max;
            if (total > 0)
            {
                var radius = Math.Min(8, Math.Min(total * .5f, w * .4f));
                Draw.AddRectFilled(Point(x, bottom - total), Point(x + w, bottom), Obsidian.Paint(Obsidian.Blue),
                    radius * Scale, ImDrawFlags.RoundCornersTop);
                if (tagged > 0) Draw.AddRectFilled(Point(x, bottom - tagged), Point(x + w, bottom),
                    Obsidian.Paint(Obsidian.Mint), Math.Min(radius, tagged * .5f) * Scale, ImDrawFlags.RoundCornersTop);
            }
            if (bars.Length <= 7 || i % 2 == 0) Text(bar.Label, left, bottom + 19, 19, step, Obsidian.Silver, false, .5f);
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(Point(left, 0), Point(left + step, bottom + 27)))
                ImGui.SetTooltip(bar.Tooltip);
        }
        Text(summary, 12, Height - 26, 20, Width - 24, align: .5f);
    }

    public void Finish()
    {
        Cursor(0, Math.Max(0, Height - 1));
        ImGui.Dummy(new Vector2(1, Scale));
    }
}
