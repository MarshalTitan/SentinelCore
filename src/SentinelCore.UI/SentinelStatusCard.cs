using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

public enum SentinelCardTone { Neutral, Enabled, Warning, Error }

public readonly record struct SentinelCardAction(string Label, bool Enabled, Action Invoke);

public static class SentinelStatusCard
{
    public static void Draw(string id, string name, string status, SentinelCardTone tone, float scale,
        string? description = null, IReadOnlyList<string>? details = null,
        SentinelCardAction? primary = null, SentinelCardAction? secondary = null)
        => DrawCore(id, name, status, tone, scale, description, details, primary, secondary, false, false);

    /// <summary>
    /// Depend on the caller's current mode and provider selection. A loaded plugin may
    /// still have a configuration or IPC problem. Report those separately in the text.
    /// </summary>
    public static SentinelCardTone PluginTone(bool loaded, bool required)
        => loaded ? SentinelCardTone.Enabled : required ? SentinelCardTone.Error : SentinelCardTone.Neutral;

    /// <summary>Shared fill for table rows that keep their own controls and state columns.</summary>
    public static Vector4 PluginBackground(bool loaded, bool required, bool hovered = false, bool selected = false)
        => PluginBackground(PluginTone(loaded, required), hovered, selected);

    // Dark status fills are unreadable with dark text on light themes such as Arctic.
    private static bool LightCard => Appearance.Styled &&
        Vector4.Dot(Obsidian.Direct(Appearance.Current.Card), new Vector4(.2126f,.7152f,.0722f,0)) > .5f;

    private static Vector4 PluginBackground(SentinelCardTone tone, bool hovered, bool selected)
    {
        var fill = LightCard ? Vector4.Lerp(Obsidian.Direct(Appearance.Current.Card), PluginTint(tone),
            tone == SentinelCardTone.Neutral ? 0 : .06f) : tone switch
        {
            SentinelCardTone.Enabled => Obsidian.Color(0x12362c),
            SentinelCardTone.Error => Obsidian.Color(0x3b1e23),
            _ => SentinelThemePalette.Surface,
        };
        return hovered || selected ? Vector4.Lerp(fill, PluginTint(tone), selected ? .09f : .05f) : fill;
    }

    /// <summary>Draw a dependency row with an optional selected outline and two inline actions.</summary>
    public static void DrawPlugin(string id, string name, string status, bool loaded, bool required, float scale,
        string? description = null, IReadOnlyList<string>? details = null,
        SentinelCardAction? primary = null, SentinelCardAction? secondary = null, bool selected = false)
    {
        if (!loaded && required && !status.Contains("required", StringComparison.OrdinalIgnoreCase))
            status = "REQUIRED · " + status;
        DrawCore(id, name, status, PluginTone(loaded, required), scale, description, details, primary, secondary, true, selected);
    }

    private static void DrawCore(string id, string name, string status, SentinelCardTone tone, float scale,
        string? description, IReadOnlyList<string>? details, SentinelCardAction? primary,
        SentinelCardAction? secondary, bool plugin, bool selected)
    {
        var width = ImGui.GetContentRegionAvail().X;
        if (width <= 0f)
            return;
        var padding = (ObsidianStyle.Active ? 13f : 8f) * scale;
        var inset = (ObsidianStyle.Active ? 9f : 5f) * scale;
        var gap = 8f * scale;
        var minimum = ImGui.GetCursorScreenPos();
        var content = minimum + new Vector2(padding, inset);
        var right = MathF.Max(content.X + 1f, minimum.X + width - padding);
        var available = right - content.X;
        var primaryWidth = primary is { } first ? ButtonWidth(first.Label) : 0f;
        var secondaryWidth = secondary is { } second ? ButtonWidth(second.Label) + gap : 0f;
        var actionsWidth = primaryWidth + secondaryWidth;
        var statusWidth = StatusWidth(status, tone, scale);
        var emphasis = plugin && ObsidianStyle.Active;
        float nameWidth;
        using (emphasis ? ObsidianStyle.Type(ImGui.GetFontSize(), true, name) : default)
            nameWidth = ImGui.CalcTextSize(name).X;
        var actionsOnFirstLine = actionsWidth == 0 || nameWidth + statusWidth + 2 * gap + actionsWidth <= available;
        var statusOnFirstLine = nameWidth + gap + statusWidth <= available
            - (actionsOnFirstLine ? actionsWidth + gap : 0f);
        var titleWidth = actionsOnFirstLine && actionsWidth > 0 ? available - actionsWidth - gap : available;
        var tint = plugin ? PluginTint(tone) : ToneColour(tone);
        var drawList = ImGui.GetWindowDrawList();

        ImGui.PushID(id);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(gap, 3f * scale));
        if (plugin) PushPluginButtons(tone);
        drawList.ChannelsSplit(2);
        drawList.ChannelsSetCurrent(1);
        try
        {
            ImGui.SetCursorScreenPos(content);
            ImGui.BeginGroup();
            using (emphasis ? ObsidianStyle.Type(ImGui.GetFontSize(), true, name) : default)
                Wrapped(name, content.X + titleWidth);
            if (statusOnFirstLine)
                ImGui.SameLine(0f, gap);
            DrawStatus(status, tone, tint, scale, right - (actionsOnFirstLine && actionsWidth > 0 ? actionsWidth + gap : 0f));

            if (actionsOnFirstLine && primary is { } inline)
            {
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(new Vector2(right - actionsWidth, content.Y));
                DrawAction(inline);
                if (secondary is { } next)
                {
                    ImGui.SameLine(0f, gap);
                    DrawAction(next);
                }
            }

            ImGui.SetCursorScreenPos(new Vector2(content.X, ImGui.GetCursorScreenPos().Y));
            if (!string.IsNullOrWhiteSpace(description))
            {
                ImGui.PushStyleColor(ImGuiCol.Text, emphasis ? Obsidian.Color(Obsidian.Silver) : SentinelThemePalette.Muted);
                Wrapped(description, right);
                ImGui.PopStyleColor();
            }

            if (!actionsOnFirstLine && primary is { } wrapped)
            {
                ImGui.SetCursorScreenPos(new Vector2(MathF.Max(content.X, right - actionsWidth), ImGui.GetCursorScreenPos().Y));
                DrawAction(wrapped);
                if (secondary is { } extra)
                {
                    if (actionsWidth <= available) ImGui.SameLine(0f, gap);
                    else ImGui.SetCursorScreenPos(new Vector2(MathF.Max(content.X, right - ButtonWidth(extra.Label)), ImGui.GetCursorScreenPos().Y));
                    DrawAction(extra);
                }
            }
            ImGui.EndGroup();

            var maximum = new Vector2(minimum.X + width, ImGui.GetItemRectMax().Y + inset);
            drawList.ChannelsSetCurrent(0);
            var fill = ObsidianStyle.Active ? SentinelThemePalette.Surface : tone == SentinelCardTone.Neutral ? SentinelThemePalette.Surface
                : Vector4.Lerp(SentinelThemePalette.Surface, tint, 0.13f);
            var border = ObsidianStyle.Active || tone == SentinelCardTone.Neutral ? SentinelThemePalette.Border
                : Vector4.Lerp(SentinelThemePalette.Border, tint, 0.36f);
            var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(minimum, maximum);
            if (plugin)
            {
                fill = PluginBackground(tone, hovered, selected);
                border = tone switch
                {
                    SentinelCardTone.Enabled => Obsidian.Color(0x297758),
                    SentinelCardTone.Error => Obsidian.Color(0x8e3f49),
                    _ => SentinelThemePalette.Border,
                };
                if (selected) border = tint;
                else if (hovered) border = Vector4.Lerp(border, tint, .4f);
            }
            drawList.AddRectFilled(minimum, maximum, ImGui.GetColorU32(SentinelWindowOpacity.Background(fill)), 6f * scale);
            drawList.AddRect(minimum, maximum, ImGui.GetColorU32(SentinelWindowOpacity.Background(border)), 6f * scale,
                ImDrawFlags.None, selected ? 2f * scale : 1f);
            drawList.ChannelsSetCurrent(1);

            if (details is { Count: > 0 } && hovered)
            {
                ImGui.BeginTooltip();
                ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + 370f * scale);
                foreach (var line in details)
                    ImGui.TextUnformatted(line);
                ImGui.PopTextWrapPos();
                ImGui.EndTooltip();
            }
            ImGui.SetCursorScreenPos(new Vector2(minimum.X, maximum.Y));
            ImGui.Dummy(Vector2.Zero);
        }
        finally
        {
            drawList.ChannelsMerge();
            if (plugin) ImGui.PopStyleColor(5);
            ImGui.PopStyleVar();
            ImGui.PopID();
        }
    }

    private static Vector4 PluginTint(SentinelCardTone tone) => LightCard ? Obsidian.Direct(tone switch
    {
        SentinelCardTone.Enabled => Appearance.Current.Success,
        SentinelCardTone.Error => Appearance.Current.Error,
        _ => Appearance.Current.Subtext,
    }) : tone switch
    {
        SentinelCardTone.Enabled => Obsidian.Color(0x63efbb),
        SentinelCardTone.Error => Obsidian.Color(0xff9197),
        _ => Obsidian.Color(0xb3b8bc),
    };

    private static void PushPluginButtons(SentinelCardTone tone)
    {
        if (LightCard)
        {
            var t = Appearance.Current;
            ImGui.PushStyleColor(ImGuiCol.Text, Obsidian.Direct(t.Text));
            ImGui.PushStyleColor(ImGuiCol.Button, Obsidian.Direct(t.Card));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Obsidian.Direct(t.Hover));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, Obsidian.Direct(t.Selected));
            ImGui.PushStyleColor(ImGuiCol.Border, Obsidian.Direct(t.Border));
            return;
        }
        var (normal, hover, active, edge) = tone switch
        {
            SentinelCardTone.Enabled => (0x20483cu, 0x24654du, 0x287959u, 0x428768u),
            SentinelCardTone.Error => (0x52272du, 0x7b353du, 0x923c47u, 0x9a4953u),
            _ => (0x2b2e31u, 0x3a3d42u, 0x464a4eu, 0x54585cu),
        };
        ImGui.PushStyleColor(ImGuiCol.Text, Obsidian.Color(Obsidian.Ink));
        ImGui.PushStyleColor(ImGuiCol.Button, Obsidian.Color(normal));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Obsidian.Color(hover));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Obsidian.Color(active));
        ImGui.PushStyleColor(ImGuiCol.Border, Obsidian.Color(edge));
    }

    private static Vector4 ToneColour(SentinelCardTone tone) => tone switch
    {
        SentinelCardTone.Enabled => ObsidianStyle.Active ? SentinelThemePalette.Accent : new(0.40f, 0.80f, 0.57f, 1f),
        SentinelCardTone.Warning => new(0.93f, 0.70f, 0.34f, 1f),
        SentinelCardTone.Error => new(0.96f, 0.48f, 0.51f, 1f),
        _ => SentinelThemePalette.Muted,
    };

    private static float ButtonWidth(string label)
        => ImGui.CalcTextSize(label).X + 2 * ImGui.GetStyle().FramePadding.X;

    private static float StatusWidth(string status, SentinelCardTone tone, float scale)
        => ImGui.CalcTextSize(status).X + (tone == SentinelCardTone.Enabled ? 25f : 12f) * scale;

    private static void Wrapped(string text, float right)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + MathF.Max(1f, right - ImGui.GetCursorScreenPos().X));
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
    }

    private static void DrawStatus(string status, SentinelCardTone tone, Vector4 tint, float scale, float right)
    {
        var cursor = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var height = ImGui.GetTextLineHeight();
        var width = StatusWidth(status, tone, scale);
        if (tone == SentinelCardTone.Enabled && cursor.X + width <= right)
        {
            var inset = 2f * scale;
            SentinelModernPaint.Pill(draw, cursor - new Vector2(0, inset), cursor + new Vector2(width, height + inset),
                SentinelModernPaint.WithAlpha(tint, 0.16f), SentinelModernPaint.WithAlpha(tint, 0.46f));
            SentinelModernPaint.StatusDot(draw, cursor + new Vector2(9f * scale, height * 0.5f),
                2.5f * scale, tint, 0.26f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 18f * scale);
        }
        else
        {
            draw.AddCircleFilled(cursor + new Vector2(3f * scale, height * 0.5f),
            2.5f * scale, ImGui.GetColorU32(tint));
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 12f * scale);
        }
        ImGui.PushStyleColor(ImGuiCol.Text, tint);
        Wrapped(status, right);
        ImGui.PopStyleColor();
    }

    private static void DrawAction(SentinelCardAction action)
    {
        ImGui.BeginDisabled(!action.Enabled);
        var clicked = ObsidianStyle.Active ? ImGui.Button(action.Label) : ImGui.SmallButton(action.Label);
        ImGui.EndDisabled();
        if (clicked)
            action.Invoke();
    }
}
