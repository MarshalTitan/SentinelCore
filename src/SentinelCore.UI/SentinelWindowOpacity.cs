using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

/// <summary>Fades the main window canvas and keeps its controls more opaque than the canvas.</summary>
public readonly record struct SentinelWindowOpacity(float Value, Action<float> Change, Action Save)
{
    public const int MinimumPercent = 20;
    public const float Minimum = MinimumPercent / 100f;

    public static float Normalize(float value)
        => float.IsFinite(value) ? Math.Clamp(value, Minimum, 1f) : 1f;

    public static float ForegroundOpacity(float value) => (1f + Normalize(value)) * 0.5f;

    // ImGui applies style.Alpha to every vertex, including custom draw-list surfaces.
    // Adjust passive fills by the remaining factor only. Keep the foreground factor
    // for native and custom buttons, switch tracks, menu items and popup backgrounds.
    [ThreadStatic] private static float? surfaceFactor;
    internal static float? SurfaceFactor => EmbeddedTheme.Active is {} host ? host.Wire.Surface : surfaceFactor;
    private static readonly ImGuiCol[] SurfaceColours =
        [ImGuiCol.ChildBg, ImGuiCol.TableRowBg, ImGuiCol.TableRowBgAlt, ImGuiCol.TableHeaderBg, ImGuiCol.ScrollbarBg];

    public static Vector4 Background(Vector4 colour)
        => colour with { W = colour.W * (SurfaceFactor ?? 1f) };

    /// <summary>Scope to the main window and any controls, menus or popups it draws.</summary>
    public static float Effective(float value) => Appearance.Current.BackgroundOpacity is {} bg ? Normalize(bg) : Appearance.Styled
        ? Appearance.Current.Effects ? Normalize(value * Appearance.Current.WindowOpacity) : 1f
        : Normalize(value);
    public static ForegroundScope PushForeground(float value) => new(Effective(value));

    public readonly struct ForegroundScope : IDisposable
    {
        private readonly bool pushed;
        private readonly bool text;
        private readonly float? previousFactor;

        internal ForegroundScope(float opacity)
        {
            text = !ObsidianStyle.Active && Appearance.Current.AbsoluteText && surfaceFactor==null;
            if(text) ImGui.SetWindowFontScale(Appearance.Current.TextScale * Appearance.Current.InterfaceScale);
            pushed = opacity < 1f;
            previousFactor = surfaceFactor;
            if (!pushed) return;

            var foreground = Appearance.Current.BackgroundOpacity.HasValue ? 1f : ForegroundOpacity(opacity);
            surfaceFactor = opacity / foreground;
            ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * foreground);
            foreach (var colour in SurfaceColours)
                ImGui.PushStyleColor(colour, Background(ImGui.GetStyle().Colors[(int)colour]));
        }

        public void Dispose()
        {
            if(text) ImGui.SetWindowFontScale(1f);
            if (!pushed) return;
            ImGui.PopStyleColor(SurfaceColours.Length);
            ImGui.PopStyleVar();
            surfaceFactor = previousFactor;
        }
    }

    public static void Prepare(float value, bool customCanvas)
    {
        var opacity = Effective(value);
        if (opacity < 1f)
            ImGui.SetNextWindowBgAlpha(customCanvas ? 0f : opacity);
    }

    public void Draw(float width, float scale)
    {
        var percent = (int)MathF.Round(Normalize(Appearance.Backdrop(Value)) * 100f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4f, 2f) * scale);
        try
        {
            ImGui.SetNextItemWidth(width);
            if (ImGui.SliderInt("##SentinelWindowOpacity", ref percent, MinimumPercent, 100, "%d%%",
                    ImGuiSliderFlags.AlwaysClamp))
                Change(Math.Clamp(percent, MinimumPercent, 100) / 100f);
            if (ImGui.IsItemDeactivatedAfterEdit())
                Save();
            if (ImGui.IsItemHovered() || SentinelModernNavigationPresentation.HasVisibleNavigationFocus())
                ImGui.SetTooltip($"Background {percent}% · Controls {(100 + percent) / 2f:0.#}%\nDrag or Ctrl+click to type a whole percentage ({MinimumPercent}–100).");
        }
        finally
        {
            ImGui.PopStyleVar();
        }
    }

    public void DrawClassic(float scale)
    {
        var width = MathF.Min(100f * scale, ImGui.GetContentRegionAvail().X);
        if (width <= 0f)
            return;

        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width);
        Draw(width, scale);
    }
}
