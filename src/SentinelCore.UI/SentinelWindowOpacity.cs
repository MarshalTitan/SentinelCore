using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

/// <summary>Changes only the main window background. Foreground and interactions stay opaque.</summary>
public readonly record struct SentinelWindowOpacity(float Value, Action<float> Change, Action Save)
{
    public const float Minimum = 0.35f;

    public static float Normalize(float value)
        => float.IsFinite(value) ? Math.Clamp(value, Minimum, 1f) : 1f;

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
            if (ImGui.SliderInt("##SentinelWindowOpacity", ref percent, 35, 100, "%d%%",
                    ImGuiSliderFlags.NoInput))
                Change(percent / 100f);
            if (ImGui.IsItemDeactivatedAfterEdit())
                Save();
            if (ImGui.IsItemHovered() || ImGui.IsItemFocused())
                ImGui.SetTooltip($"Window background opacity: {percent}%");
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
