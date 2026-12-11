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

    /// <summary>Scope to the main window and any controls, menus or popups it draws.</summary>
    public static ForegroundScope PushForeground(float value) => new(ForegroundOpacity(value));

    public readonly struct ForegroundScope : IDisposable
    {
        private readonly bool pushed;

        internal ForegroundScope(float opacity)
        {
            pushed = opacity < 1f;
            if (pushed)
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * opacity);
        }

        public void Dispose()
        {
            if (pushed)
                ImGui.PopStyleVar();
        }
    }

    public static void Prepare(float value, bool customCanvas)
    {
        var opacity = Normalize(value);
        if (opacity < 1f)
            ImGui.SetNextWindowBgAlpha(customCanvas ? 0f : opacity);
    }

    public void Draw(float width, float scale)
    {
        var percent = (int)MathF.Round(Normalize(Value) * 100f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4f, 2f) * scale);
        try
        {
            ImGui.SetNextItemWidth(width);
            if (ImGui.SliderInt("##SentinelWindowOpacity", ref percent, MinimumPercent, 100, "%d%%",
                    ImGuiSliderFlags.NoInput))
                Change(percent / 100f);
            if (ImGui.IsItemDeactivatedAfterEdit())
                Save();
            if (ImGui.IsItemHovered() || SentinelModernNavigationPresentation.HasVisibleNavigationFocus())
                ImGui.SetTooltip($"Background {percent}% · Controls {(100 + percent) / 2f:0.#}%");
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
