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
        if (Appearance.Styled) rgb = Appearance.Map(rgb);
        else if (ModernCanvas)
            rgb = rgb switch
            {
                Mint => 0x5ca6ff, Rule or 0x626569 => 0x344976,
                Panel or 0x191b1d or 0x121516 => 0x0c101e,
                0x40464a or 0x3c3f41 => 0x293857,
                _ => rgb
            };
        return Direct(rgb, alpha);
    }
    // Supplied RGB values are already resolved by the designer. Do not translate them twice.
    internal static Vector4 Direct(uint rgb, float alpha = 1)
    {
        return new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);
    }
    public static uint Paint(uint rgb, float alpha = 1) => ImGui.GetColorU32(Color(rgb, alpha));
    public static uint Surface(uint rgb, float alpha = 1) =>
        ImGui.GetColorU32(SentinelWindowOpacity.Background(Color(rgb, alpha)));
}

// Fixed, two-way associative cache. No timers, frame callbacks or work for hidden windows.
// An absent or stale channel snaps to its actual value, including after a theme switch.
internal static class CanvasMotion
{
    private struct Sample
    {
        public uint Key;
        public int Frame;
        public float Value;
    }
    [ThreadStatic] private static Sample[]? slots;
    internal static float Step(uint key, float target, bool enabled)
    {
        var t = Appearance.Current;
        if (!enabled || !ObsidianStyle.Motion) return target;
        var cache = slots ??= new Sample[1024];
        int frame = ImGui.GetFrameCount();
        int slot = (int)(key % 512) * 2;
        if (cache[slot].Key != key && (cache[slot+1].Key == key || cache[slot+1].Frame < cache[slot].Frame))
            slot++;
        ref var prev = ref cache[slot];
        if (prev.Key == key && prev.Frame == frame - 1 && prev.Frame > 0 && prev.Value != target)
            target = SentinelModernMotion.Smooth(prev.Value, target, ImGui.GetIO().DeltaTime, 21f * t.Speed, false);
        prev = new() { Frame = frame, Key = key, Value = target };
        return target;
    }

    // Existing progress and toggle primitives have no item ID. Key their local coordinates
    // inside the current ImGui window and ID stack, stable while dragging and scrolling.
    internal static float At(Vector2 point, int channel, float target, bool enabled)
    {
        if (!enabled || !ObsidianStyle.Motion) return target;
        var local = point - ImGui.GetWindowPos() + new Vector2(ImGui.GetScrollX(),ImGui.GetScrollY());
        int key = HashCode.Combine(channel, (int)MathF.Round(local.X), (int)MathF.Round(local.Y));
        return Step(ImGui.GetID((IntPtr)key), target, true);
    }
}

public readonly record struct ObsidianBar(string Label, int Total, int Tagged, string Tooltip);

/// <summary>Frame-local drawing coordinates in reference pixels. Hit areas are native, focusable ImGui items.</summary>
public readonly partial record struct ObsidianCanvas(Vector2 Origin, float Scale, float Width, float Height)
{
    public Vector2 Point(float x, float y) => Origin + new Vector2(x, y) * Scale;
    public ObsidianCanvas At(float x, float y, float w, float h) => new(Point(x, y), Scale, w, h);
    public ImDrawListPtr Draw => ImGui.GetWindowDrawList();
    public void Cursor(float x, float y) => ImGui.SetCursorScreenPos(Point(x, y));
    private float Stroke(float weight)
        => Math.Max(1, weight * Scale * (Appearance.Styled && (Width != 32 || Height != 32) ? Appearance.Current.BorderWidth : 1));
    internal static float Round(float radius, float height)
        => !Appearance.Styled || radius < 6 || radius >= height * .5f ? radius :
            Math.Min(height * .5f, radius * Appearance.Current.Radius / 13);
    internal static uint Tint(uint rgb, float alpha = 1, bool passive = false)
    {
        var vector = Obsidian.Direct(rgb, alpha);
        return ImGui.GetColorU32(passive ? SentinelWindowOpacity.Background(vector) : vector);
    }

    // Rounded tint wash. Adjust only vertices of the shape we just added.
    // The fallback simulates diffused light, never reads back the game framebuffer.
    private void Wash(uint rgb, float radius, float alpha, bool passive = true)
    {
        if (alpha <= 0 || Height <= 0 || Width <= 0) return;
        var draw = Draw;
        int start = draw.VtxBuffer.Size;
        draw.AddRectFilled(Origin, Point(Width, Height), Tint(rgb, alpha, passive), radius * Scale);
        var vertices = draw.VtxBuffer;
        for (int i = start; i < vertices.Size; i++)
        {
            var vertex = vertices[i];
            var relative = (vertex.Pos - Origin) / Scale;
            float gain = 1 - Math.Clamp(relative.Y / Height * .83f + relative.X / Width * .17f, 0, 1);
            vertex.Col = (vertex.Col & 0xffffffu) | ((uint)MathF.Round((vertex.Col >> 24) * gain) << 24);
            vertices[i] = vertex;
        }
    }

    internal void Diamond(float x, float y, float radius, uint rgb, float alpha = 1)
        => Draw.AddQuadFilled(Point(x, y - radius), Point(x + radius, y), Point(x, y + radius),
            Point(x - radius, y), Tint(rgb, alpha));

    private void SurfaceCard(float radius, float alpha, bool passive)
    {
        var t = Appearance.Current;
        float r = Round(radius, Height);
        bool full = Height >= 66 && Width >= 148;
        if (full && t.Effects && t.Shadow > 0)
        {
            int layers = t.Quality switch { ThemeQuality.Ultra => 3, ThemeQuality.Quality => 2, _ => 1 };
            for (int i = layers; i > 0; i--)
                Draw.AddRect(Point(-i, i), Point(Width+i, Height+3*i), Tint(0, .38f * t.Shadow / i, passive),
                    (r+i) * Scale, ImDrawFlags.None, MathF.Max(1, 3 * Scale));
        }
        float opacity = t.Effects ? t.CardOpacity : 1;
        Draw.AddRectFilled(Origin, Point(Width, Height), Tint(t.Card, alpha * opacity, passive), r * Scale);
        if (!full || !t.Effects) return;
        if (t.Kind == SentinelThemeKind.Crystal)
        {
            Wash(t.Secondary, r, .14f * alpha * t.Glass, passive);
            if (t.Quality >= ThemeQuality.Quality && t.Glass > 0)
            {
                float inset = r + 3, width = Width - 2 * inset;
                float band = Math.Min(width * .24f, 145);
                float right = Width - inset;
                float shift = Math.Min(width * .27f, 85);
                var sheen = Tint(t.Text, .027f * alpha * t.Glass, passive);
                Draw.AddQuadFilled(Point(right-band, 2), Point(right, 2), Point(right-shift, Height-2),
                    Point(right-band-shift, Height-2), sheen);
            }
            Draw.AddLine(Point(r+2, 1), Point(Width-r-2, 1), Tint(t.Accent, alpha * t.Glow * .68f, passive), Math.Max(1, Scale));
        }
        else if (t.Kind == SentinelThemeKind.Imperial)
        {
            Wash(t.Accent, r, .085f * alpha, passive);
            Draw.AddRect(Point(3, 3), Point(Width-3, Height-3), Tint(t.Border, alpha * .5f, passive),
                Math.Max(0, r-3)*Scale);
            float corner = 8+r;
            Draw.AddLine(Point(corner, 3), Point(corner+24, 3), Tint(t.Accent, .76f * alpha, passive));
            Draw.AddLine(Point(Width-corner, Height-3), Point(Width-corner-24, Height-3), Tint(t.Accent, .76f * alpha, passive));
            Diamond(corner, 3, 2.75f, t.Accent, .92f * alpha);
            Diamond(Width-corner, Height-3, 2.75f, t.Accent, .92f * alpha);
        }
    }

    // Use the same material for the main window and the compact floating title bar.
    internal void HeaderFinish(float height, bool collapsed)
    {
        if (!Appearance.Styled) return;
        var t = Appearance.Current;
        if (!t.Effects || collapsed || Width < 100 || height < 12) return;
        var strip = At(1, 1, Width - 2, height - 2);
        if (t.Kind == SentinelThemeKind.Crystal)
        {
            strip.Wash(t.Accent, Round(12, height), .18f * t.Glass);
            float cut = Math.Min(Width * .25f, height * 4);
            Draw.AddQuadFilled(Point(cut, 2), Point(2 * cut, 2), Point(2 * cut-height, height-2),
                Point(cut-height, height-2), Tint(t.Text, .038f * t.Glass, true));
            Draw.AddLine(Point(14, 1), Point(Width-14, 1), Tint(t.Secondary, t.Glow, true), Math.Max(1, Scale));
        }
        else if (t.Kind == SentinelThemeKind.Imperial)
        {
            strip.Wash(t.Secondary, Round(12, height), .105f);
            Draw.AddLine(Point(6, height-3), Point(Width-6, height-3), Tint(t.Accent, .65f, true));
            Diamond(Width*.5f, height-3, 3, t.Accent);
        }
    }

    internal void Divider(float x, float y, float end)
    {
        if (!Appearance.Styled || Appearance.Current.Kind != SentinelThemeKind.Imperial || end - x < 32)
        { Line(x, y, end, y); return; }
        float mid = (x + end) * .5f;
        Line(x, y, mid-7, y);
        Line(mid+7, y, end, y);
        Diamond(mid, y, 4, Appearance.Current.Accent, .83f);
    }

    public void Fill(float x, float y, float w, float h, uint color, float r = 0, float a = 1, bool passive = false)
    {
        if (w <= 0 || h <= 0 || !ImGui.IsRectVisible(Point(x,y), Point(x+w,y+h))) return;
        if (Appearance.Styled && color == Obsidian.Panel && w >= 72 && h >= 28)
        {
            At(x, y, w, h).SurfaceCard(r, a, passive);
            return;
        }
        Draw.AddRectFilled(Point(x, y), Point(x + w, y + h),
            passive ? Obsidian.Surface(color, a) : Obsidian.Paint(color, a), Round(r, h) * Scale);
    }
    public void Edge(float x, float y, float w, float h, uint color = Obsidian.Rule, float r = 10, float thickness = 1.35f)
        => Draw.AddRect(Point(x, y), Point(x + w, y + h), Obsidian.Paint(color), Round(r, h) * Scale, ImDrawFlags.None, Stroke(thickness));
    public void Line(float x, float y, float endX, float endY, uint color = Obsidian.Rule, float weight = 1, float alpha = 1)
        => Draw.AddLine(Point(x, y), Point(endX, endY), Obsidian.Paint(color, alpha), Stroke(weight));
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
        draw.AddRectFilled(Origin, Point(w, h), Obsidian.Surface(rgb, alpha), Round(13,h) * Scale,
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

    private float Raster(float size, bool bold)
        => size * Scale * (bold ? 1.27f : 1.20f) * (!Appearance.Styled ? 1 :
            bold && size >= 24 ? Appearance.Current.HeaderScale : Appearance.Current.TextScale);

    private static float Pixels(float desired, ObsidianFonts.Selection face)
        => face.Pixels > 0 ? face.Pixels : MathF.Max(1, MathF.Round(desired));

    private float WidthOf(string value, float pixels)
        => ImGui.CalcTextSize(value).X * pixels / (ImGui.GetFontSize() * Scale);

    public float Measure(string value, float size) => Measure(value, size, false);
    public float Measure(string value, float size, bool bold)
    {
        var target = Raster(size, bold);
        using var face = ObsidianStyle.Type(target, bold, value);
        return WidthOf(value, Pixels(target, face));
    }

    // Measure with the selected raster. Exactly one draw per label, snapped in physical pixels.
    public void Text(string value, float x, float mid, float size, float width, uint rgb = Obsidian.Ink,
        bool bold = false, float align = 0)
    {
        if (width <= 1 || string.IsNullOrEmpty(value) ||
            !ImGui.IsRectVisible(Point(x,mid-size), Point(x+width,mid+size))) return;
        var target = Raster(size, bold);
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
        var ink = Appearance.Styled && rgb == Obsidian.Ink && bold && size >= 24
            ? Tint(Appearance.Current.Header) : Obsidian.Paint(rgb);
        Draw.AddText(ImGui.GetFont(), px, p, ink, value);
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
        float hover;
        ImGui.PushID(id);
        try
        {
            clicked = ImGui.Button("##Hit", new Vector2(w, h) * Scale);
            hover = ImGui.IsItemVisible() ?
                CanvasMotion.Step(ImGui.GetID("##Hit"), ImGui.IsItemHovered() ? 1 : 0, Appearance.Current.HoverMotion) : 0;
        }
        finally { ImGui.PopID(); ImGui.PopStyleVar(); ImGui.PopStyleColor(3); }
        var focused = ImGui.GetIO().NavVisible && ImGui.IsItemFocused();
        float strength = focused ? 1 : hover;
        if (strength > 0)
        {
            if (Appearance.Styled)
            {
                var t = Appearance.Current;
                Draw.AddRectFilled(Point(x, y), Point(x + w, y + h),
                    Tint(ImGui.IsItemActive() ? t.Selected : t.Hover, strength * .42f), Round(radius, h) * Scale);
                if (t.Effects && t.Glow > 0)
                    Draw.AddRect(Point(x, y), Point(x + w, y + h), Tint(t.Accent, strength * t.Glow), Round(radius, h) * Scale);
            }
            else Fill(x, y, w, h, Obsidian.Mint, radius, strength * (ImGui.IsItemActive() ? .16f : .075f));
            if (focused) Edge(x, y, w, h, Obsidian.Mint, radius);
        }
        if ((focused || ImGui.IsItemHovered()) && !string.IsNullOrEmpty(hint)) ImGui.SetTooltip(hint);
        return clicked;
    }

    public bool Button(string id, string label, float x, float y, float w, float h, ObsidianIcon icon = ObsidianIcon.None,
        uint color = Obsidian.Ink, string? hint = null)
    {
        if (w <= 0 || h <= 0) return false;
        var t = Appearance.Current;
        if (Appearance.Styled && t.Effects && t.Kind is SentinelThemeKind.Imperial or SentinelThemeKind.Crystal)
        {
            bool gold = t.Kind == SentinelThemeKind.Imperial;
            float r = Round(10, h);
            Draw.AddRectFilled(Point(x, y), Point(x+w, y+h), Tint(t.Card, gold ? 1 : 1 - .18f * t.Glass), r * Scale);
            At(x,y,w,h).Wash(gold ? t.Accent : t.Secondary, r, gold ? .21f : .19f * t.Glass, false);
            if (w > 2*r+6)
            {
                Draw.AddLine(Point(x+r+2,y+2), Point(x+w-r-2,y+2), Tint(gold ? t.Header : t.Accent, .26f + t.Glow * .32f));
                if (gold) Draw.AddLine(Point(x+r+2,y+h-2), Point(x+w-r-2,y+h-2), Tint(0, .6f), Math.Max(1, 2 * Scale));
            }
        }
        else Fill(x, y, w, h, 0x191b1d, 10);
        Edge(x, y, w, h, color == Obsidian.Ink ? 0x919597 : color, 10, 1.45f);
        float pad = icon == ObsidianIcon.None ? 0 : Math.Min(46, w * .29f);
        if (pad > 0) Icon(icon, x + pad * .70f, y + h / 2, Math.Min(pad * .70f, h * .68f), color);
        Text(label, x + pad + 5, y + h * .5f, Math.Min(23, h * .55f), w - pad - 10, color, false, .5f);
        return Hit(id, x, y, w, h, hint);
    }

    public void Toggle(float x, float center, bool on, float w = 48, float h = 25)
    {
        if (w < h || h <= 0 || !ImGui.IsRectVisible(Point(x,center-h/2),Point(x+w,center+h/2))) return;
        var t = Appearance.Current;
        float blend = CanvasMotion.At(Point(x, center), 1, on ? 1 : 0, t.ToggleMotion);
        float knob = x + h / 2 + blend * (w-h);
        var track = Vector4.Lerp(Obsidian.Color(0x54585c), Appearance.Styled ? Obsidian.Direct(t.Toggle) : Obsidian.Color(Obsidian.Mint), blend);
        Draw.AddRectFilled(Point(x, center-h/2), Point(x+w, center+h/2), ImGui.GetColorU32(track), Scale * h/2);
        if (Appearance.Styled && t.Effects && t.Kind is SentinelThemeKind.Crystal or SentinelThemeKind.Imperial)
        {
            At(x, center-h/2, w, h).Wash(t.Header, h/2, .2f, false);
            Draw.AddCircleFilled(Point(knob, center), h * .43f * Scale, Tint(t.Sidebar), 24);
            if (t.Kind == SentinelThemeKind.Imperial) Diamond(knob, center, h * .29f, t.Accent);
            else
            {
                Draw.AddCircle(Point(knob, center), h * .36f * Scale, Tint(t.Accent), 20, Math.Max(1, h * Scale * .07f));
                Draw.AddCircleFilled(Point(knob-.12f*h, center-.12f*h), h * .085f * Scale, Tint(t.Header), 12);
            }
        }
        else Dot(knob, center, h * .42f, on ? 0xffffffu : 0xc7ccd0u);
    }
    public void Meter(float x, float mid, float width, float fraction, uint color)
    {
        if (width <= 0 || !ImGui.IsRectVisible(Point(x,mid-7),Point(x+width,mid+7))) return;
        var t = Appearance.Current;
        float value = float.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        float length = width * CanvasMotion.At(Point(x, mid), 2, value, t.ProgressMotion);
        bool imperial = Appearance.Styled && t.Kind == SentinelThemeKind.Imperial;
        float r = imperial ? 2 : 6;
        Fill(x, mid - 6, width, 12, 0x3c3f41, r);
        if (imperial) Edge(x-1, mid-7, width+2, 14, Obsidian.Rule, 2, 1);
        if (length <= 0) return;
        Draw.AddRectFilled(Point(x,mid-6), Point(x+length,mid+6),
            Appearance.Styled && color == Obsidian.Mint ? Tint(t.Progress) : Obsidian.Paint(color), r * Scale);
        if (Appearance.Styled && t.Effects && length > 12)
        {
            At(x, mid-6, length, 12).Wash(0xffffff, r, imperial ? .38f : .25f, false);
            if (imperial) Diamond(x+length-6, mid, 3.5f, t.Sidebar, .85f);
            else if (t.Kind == SentinelThemeKind.Crystal)
                Draw.AddCircleFilled(Point(x+length-6, mid), 4*Scale, Tint(0xffffff, .7f*t.Glow), 12);
        }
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
        if (!Appearance.Styled || Appearance.Current.Kind == SentinelThemeKind.Obsidian)
            Fade(0x40464a, Width, Math.Min(132, Height), .52f, true);
        Edge(0, 0, Width, Height, 0x626569, 13);
        Icon(icon, 40, head / 2, 32);
        Text(label, 74, head / 2, 27, Width - 98 - reserve - (link ? 35 : 0), bold: true);
        if (link) Icon(ObsidianIcon.Right, Width - 31, head / 2, 22);
        Divider(22, head, Width - 22);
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
