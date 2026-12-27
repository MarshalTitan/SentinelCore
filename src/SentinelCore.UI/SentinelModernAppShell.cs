using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace SentinelCore.UI;

public readonly record struct SentinelModernIconDrawContext(
    ImDrawListPtr DrawList,
    Vector2 Minimum,
    Vector2 Maximum,
    float Scale);

public enum SentinelModernAppSurfaceStyle
{
    Unified = 0,
    Segmented = 1,
}

/// <summary>
/// Renderer-independent defaults for the polished Sentinel Modern application shell.
/// </summary>
public static class SentinelModernAppShellDefaults
{
    public const bool EnableWindowDragging = false;

    public const float AmbientIntensity = 0.9f;

    public const SentinelModernAppSurfaceStyle SurfaceStyle = SentinelModernAppSurfaceStyle.Unified;
}

public readonly record struct SentinelModernAppShellOptions(
    string Id,
    string Title,
    string SelectedPageId)
{
    public string? PluginGlyph { get; init; }

    public string? ContextLabel { get; init; }

    public SentinelModernStatusPillOptions? Status { get; init; }

    public Action<SentinelModernIconDrawContext>? DrawPluginIcon { get; init; }

    public Action? RequestCollapse { get; init; }

    public Action? RequestClose { get; init; }

    public string CollapseTooltip { get; init; } = "Minimize";

    /// <summary>Consumer-owned collapse state; affects only the header chevron.</summary>
    public bool IsCollapsed { get; init; }

    public string CloseTooltip { get; init; } = "Close";

    public float Scale { get; init; } = 1f;

    public float DeltaTime { get; init; } = 1f / 60f;

    public bool ReducedMotion { get; init; }

    /// <summary>
    /// Enables dragging the consumer-owned top-level ImGui window from unused header space.
    /// Consumers should combine this with <see cref="SentinelModernWindowChrome.UseCustomHeader"/>.
    /// </summary>
    public bool EnableWindowDragging { get; init; } = SentinelModernAppShellDefaults.EnableWindowDragging;

    public bool DrawAmbientBackground { get; init; } = true;

    public float AmbientIntensity { get; init; } = SentinelModernAppShellDefaults.AmbientIntensity;

    /// <summary>
    /// Opacity of the painted application canvas and ambient decoration. For a translucent
    /// canvas, the consumer must also make its native top-level window background transparent
    /// before Begin. Use WindowOpacity to also fade navigation, content and controls.
    /// </summary>
    public float CanvasOpacity { get; init; } = 1f;

    public SentinelWindowOpacity? WindowOpacity { get; init; }

    public SentinelModernAppSurfaceStyle SurfaceStyle { get; init; }
        = SentinelModernAppShellDefaults.SurfaceStyle;

    public SentinelModernAppLayoutOptions Layout { get; init; } = SentinelModernAppLayoutOptions.Default;
}

/// <summary>
/// Canonical Sentinel Modern 2 application shell. It draws inside an already-open Dalamud window
/// and never calls the top-level ImGui Begin/End pair.
/// </summary>
public static class SentinelModernAppShell
{
    public static void Draw(
        SentinelModernAppShellOptions options,
        SentinelModernAppShellState state,
        IReadOnlyList<SentinelModernNavItem> primaryNavigation,
        Action<string> selectPage,
        Action drawPage,
        Action? drawSecondaryNavigation = null,
        Action? drawActionDock = null)
    {
        Validate(options);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(primaryNavigation);
        ArgumentNullException.ThrowIfNull(selectPage);
        ArgumentNullException.ThrowIfNull(drawPage);
        if (primaryNavigation.Count == 0 && !options.Layout.HidePrimaryNavigation)
            throw new ArgumentException("At least one primary navigation item is required.", nameof(primaryNavigation));

        var visual = Appearance.Current;
        if (Appearance.Managed)
        {
            var shape = options.Layout == default ? SentinelModernAppLayoutOptions.Default : options.Layout;
            options = options with { Scale = options.Scale * visual.InterfaceScale,
                CanvasOpacity = Appearance.Backdrop(options.CanvasOpacity),
                Layout = shape with { RailWidth = Math.Max(shape.RailButtonSize+4, shape.RailWidth *
                    (visual.CompactNavigation==true ? .8f : visual.SidebarScale)),
                    ContentPadding = shape.ContentPadding * visual.Spacing * (visual.Compact ? .8f : 1) } };
        }
        state.BeginFrame(options.SelectedPageId, options.DeltaTime, options.ReducedMotion);
        var origin = ImGui.GetCursorScreenPos();
        var available = ImGui.GetContentRegionAvail();
        var headerOptions = options with { ContextLabel = options.ContextLabel
            ?? (options.Layout.HidePrimaryNavigation ? string.Empty
                : primaryNavigation.First(item => item.Id == options.SelectedPageId).Label) };
        var header = MeasureHeader(headerOptions, available.X);
        var layoutOptions = options.Layout == default ? SentinelModernAppLayoutOptions.Default : options.Layout;
        layoutOptions = layoutOptions with { HeaderHeight = header.Height / options.Scale };
        var layout = SentinelModernAppLayout.Resolve(
            available,
            options.Scale,
            drawSecondaryNavigation is not null,
            drawActionDock is not null,
            layoutOptions);
        var maximum = origin + available;
        var headerSize = new Vector2(available.X, layout.HeaderHeight);

        DrawApplicationSurface(origin, maximum, options.Scale, options.SurfaceStyle, options.CanvasOpacity);

        if (options.DrawAmbientBackground)
        {
            SentinelModernAmbient.DrawAnimated(
                state.Motion,
                origin,
                maximum,
                options.Scale,
                options.AmbientIntensity * options.CanvasOpacity,
                options.ReducedMotion);
        }

        DrawHeaderSurface(headerOptions, origin, origin + headerSize);
        using var foreground = SentinelWindowOpacity.PushForeground(options.WindowOpacity?.Value ?? 1f);
        ImGui.PushID(options.Id);
        try
        {
            DrawHeader(headerOptions, state, origin, headerSize, header);

            var bodyTop = origin.Y + layout.HeaderHeight;
            var railMinimum = new Vector2(origin.X, bodyTop);
            var railMaximum = railMinimum + new Vector2(layout.RailWidth, layout.BodyHeight);
            if (!options.Layout.HidePrimaryNavigation)
                DrawRail(
                    options,
                    state,
                    primaryNavigation,
                    selectPage,
                    railMinimum,
                    railMaximum,
                    layout.RailButtonSize);

            var contentX = railMaximum.X;
            if (drawSecondaryNavigation is not null)
            {
                var sidebarMinimum = new Vector2(contentX, bodyTop);
                var sidebarMaximum = sidebarMinimum + new Vector2(
                    layout.SecondarySidebarWidth,
                    layout.BodyHeight);
                DrawSecondarySidebar(
                    drawSecondaryNavigation,
                    sidebarMinimum,
                    sidebarMaximum,
                    options.Scale,
                    options.SurfaceStyle);
                contentX = sidebarMaximum.X;
            }

            DrawPage(
                drawPage,
                state,
                new Vector2(contentX, bodyTop),
                new Vector2(layout.ContentWidth, layout.ContentHeight),
                layout.ContentPadding,
                options.Scale);

            if (drawActionDock is not null)
            {
                DrawActionDock(
                    drawActionDock,
                    new Vector2(origin.X, bodyTop + layout.BodyHeight),
                    new Vector2(available.X, layout.ActionDockHeight),
                    options.Scale,
                    options.SurfaceStyle);
            }
        }
        finally
        {
            ImGui.PopID();
        }

        ImGui.SetCursorScreenPos(origin);
        ImGui.Dummy(available);
    }

    private static void DrawApplicationSurface(
        Vector2 minimum,
        Vector2 maximum,
        float scale,
        SentinelModernAppSurfaceStyle surfaceStyle,
        float opacity)
    {
        var top = surfaceStyle == SentinelModernAppSurfaceStyle.Unified
            ? SentinelModernPaint.Lighten(SentinelThemePalette.Canvas, 0.025f)
            : SentinelThemePalette.Canvas;
        SentinelModernPaint.GradientSurface(
            ImGui.GetWindowDrawList(),
            minimum,
            maximum,
            SentinelModernPaint.WithAlpha(top, top.W * opacity),
            SentinelModernPaint.WithAlpha(SentinelThemePalette.Canvas, SentinelThemePalette.Canvas.W * opacity),
            9f * scale);
    }

    private readonly record struct HeaderLayout(float BaseHeight, float ExtraHeight, float ControlWidth,
        float OpacityWidth, bool StatusBelow, bool ContextBelow)
    {
        public float Height => BaseHeight + ExtraHeight;
    }

    private static HeaderLayout MeasureHeader(SentinelModernAppShellOptions options, float width)
    {
        var scale = options.Scale;
        var buttons = (options.RequestCollapse is null ? 0 : 1) + (options.RequestClose is null ? 0 : 1);
        var opacityWidth = options.WindowOpacity.HasValue
            ? Math.Clamp(width * 0.16f, 58f * scale, 92f * scale) : 0f;
        var controls = buttons * 32f * scale + (opacityWidth > 0 ? opacityWidth + 7f * scale : 0f);
        var title = ImGui.CalcTextSize(options.Title).X;
        var status = options.Status is { } pill ? SentinelModernStatusPill.Measure(pill, scale).X : 0f;
        var context = ImGui.CalcTextSize(options.ContextLabel ?? string.Empty).X;
        var budget = width - controls - 63f * scale;
        var canExpand = options.WindowOpacity.HasValue && !options.IsCollapsed;
        var statusBelow = canExpand && status > 0 && title + status + 8f * scale > budget;
        var contextBelow = canExpand && context > 0
            && (statusBelow || title + status + context + 16f * scale > budget);
        var extra = statusBelow || contextBelow ? ImGui.GetFrameHeight() : 0f;
        if (statusBelow && contextBelow && status + context + 40f * scale > width)
            extra += ImGui.GetTextLineHeightWithSpacing();

        var height = options.Layout.HeaderHeight > 0
            ? options.Layout.HeaderHeight : SentinelModernAppLayoutOptions.Default.HeaderHeight;
        return new HeaderLayout(height * scale, extra, controls, opacityWidth, statusBelow, contextBelow);
    }

    private static void DrawHeaderSurface(SentinelModernAppShellOptions options, Vector2 minimum, Vector2 maximum)
    {
        var drawList = ImGui.GetWindowDrawList();
        var unified = options.SurfaceStyle == SentinelModernAppSurfaceStyle.Unified;
        SentinelModernPaint.GradientSurface(
            drawList, minimum, maximum,
            SentinelModernPaint.WithAlpha(SentinelThemePalette.SurfaceGlassTop,
                (unified ? 0.34f : 0.84f) * options.CanvasOpacity),
            SentinelModernPaint.WithAlpha(SentinelThemePalette.SurfaceGlassBottom,
                (unified ? 0.42f : 0.88f) * options.CanvasOpacity),
            9f * options.Scale);
    }

    private static void DrawHeader(
        SentinelModernAppShellOptions options,
        SentinelModernAppShellState state,
        Vector2 minimum,
        Vector2 size,
        HeaderLayout header)
    {
        var maximum = minimum + size;
        var scale = options.Scale;
        var drawList = ImGui.GetWindowDrawList();
        var unified = options.SurfaceStyle == SentinelModernAppSurfaceStyle.Unified;
        SentinelModernPaint.Hairline(drawList,
            new Vector2(minimum.X, maximum.Y - 0.5f), new Vector2(maximum.X, maximum.Y - 0.5f),
            SentinelModernPaint.WithAlpha(SentinelThemePalette.Border, unified ? 0.38f : 0.62f));

        ImGui.SetCursorScreenPos(minimum);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        try
        {
            var dragging = false;
            var visible = ImGui.BeginChild("##Modern2Header", size, false,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            try
            {
                if (!visible)
                    return;

                var padding = 11f * scale;
                var iconSize = 27f * scale;
                var buttonSize = 27f * scale;
                var centreY = minimum.Y + header.BaseHeight * 0.5f;
                var iconMinimum = new Vector2(minimum.X + padding, centreY - iconSize * 0.5f);
                var iconMaximum = iconMinimum + new Vector2(iconSize);
                SentinelModernPaint.GlassCard(drawList, iconMinimum, iconMaximum, 7f * scale,
                    SentinelThemePalette.Violet, 0.34f);
                if (options.DrawPluginIcon is not null)
                    options.DrawPluginIcon(new SentinelModernIconDrawContext(drawList, iconMinimum, iconMaximum, scale));
                else if (!string.IsNullOrWhiteSpace(options.PluginGlyph))
                    DrawHeaderText(options.PluginGlyph, iconMinimum.X + (iconSize - ImGui.CalcTextSize(options.PluginGlyph).X) * 0.5f,
                        centreY, iconMaximum.X, SentinelThemePalette.Text);

                var titleX = iconMaximum.X + 8f * scale;
                var actionsX = maximum.X - padding - header.ControlWidth;
                var rightLimit = actionsX - 5f * scale;
                var titleWidth = DrawHeaderText(options.Title, titleX, centreY, rightLimit, SentinelThemePalette.Text);
                var nextX = titleX + titleWidth + 8f * scale;
                var nextBelow = minimum.X + padding;
                var secondY = minimum.Y + header.BaseHeight + ImGui.GetFrameHeight() * 0.28f;

                if (options.EnableWindowDragging && rightLimit > titleX)
                {
                    var dragMinimumX = options.WindowOpacity.HasValue ? titleX : MathF.Min(nextX, rightLimit);
                    if (rightLimit - dragMinimumX >= 8f * scale)
                    {
                        ImGui.SetCursorScreenPos(new Vector2(dragMinimumX, minimum.Y));
                        ImGui.InvisibleButton("##Modern2WindowDrag",
                            new Vector2(rightLimit - dragMinimumX, header.BaseHeight));
                        dragging = ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left);
                        if (ImGui.IsItemHovered() && titleWidth < ImGui.CalcTextSize(options.Title).X)
                            SentinelModernNavigationPresentation.Tooltip(options.Title, scale);
                    }
                }

                if (options.Status is { } status)
                {
                    var pillSize = SentinelModernStatusPill.Measure(status, scale);
                    var x = header.StatusBelow ? nextBelow : nextX;
                    var y = header.StatusBelow ? secondY : centreY;
                    if (x + pillSize.X <= (header.StatusBelow ? maximum.X - padding : rightLimit))
                    {
                        ImGui.SetCursorScreenPos(new Vector2(x, y - pillSize.Y * 0.5f));
                        SentinelModernStatusPill.Draw(status, state.Motion, scale);
                        if (header.StatusBelow) nextBelow += pillSize.X + 8f * scale;
                        else nextX += pillSize.X + 8f * scale;
                    }
                }

                if (!string.IsNullOrWhiteSpace(options.ContextLabel))
                {
                    if (header.ContextBelow && nextBelow + ImGui.CalcTextSize(options.ContextLabel).X > maximum.X - padding
                        && nextBelow > minimum.X + padding)
                    {
                        nextBelow = minimum.X + padding;
                        secondY += ImGui.GetTextLineHeightWithSpacing();
                    }

                    DrawHeaderText(options.ContextLabel, header.ContextBelow ? nextBelow : nextX,
                        header.ContextBelow ? secondY : centreY,
                        header.ContextBelow ? maximum.X - padding : rightLimit, SentinelThemePalette.Muted);
                }

                var actionX = actionsX;
                if (options.WindowOpacity is { } opacity)
                {
                    ImGui.SetCursorScreenPos(new Vector2(actionX, centreY - ImGui.GetTextLineHeight() * 0.5f - 2f * scale));
                    opacity.Draw(header.OpacityWidth, scale);
                    actionX += header.OpacityWidth + 7f * scale;
                }
                if (options.RequestCollapse is not null)
                {
                    if (DrawHeaderButton("##Modern2Collapse", options.IsCollapsed ? "up" : "down", options.CollapseTooltip,
                        new Vector2(actionX, centreY - buttonSize * 0.5f), buttonSize, scale, state.Motion))
                        options.RequestCollapse();
                    actionX += 32f * scale;
                }

                if (options.RequestClose is not null && DrawHeaderButton("##Modern2Close", "close", options.CloseTooltip,
                    new Vector2(actionX, centreY - buttonSize * 0.5f), buttonSize, scale, state.Motion))
                    options.RequestClose();
            }
            finally
            {
                ImGui.EndChild();
            }

            if (dragging && ImGui.GetIO().MouseDelta is var delta && delta != Vector2.Zero)
                ImGui.SetWindowPos(ImGui.GetWindowPos() + delta);
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }
    }

    private static float DrawHeaderText(string text, float x, float centreY, float right, Vector4 colour)
    {
        var visible = FitHeaderText(text, MathF.Max(0f, right - x));
        var size = ImGui.CalcTextSize(visible);
        ImGui.GetWindowDrawList().AddText(new Vector2(x, centreY - size.Y * 0.5f), ImGui.GetColorU32(colour), visible);
        return size.X;
    }

    private static string FitHeaderText(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width) return text;
        const string suffix = "...";
        if (ImGui.CalcTextSize(suffix).X > width) return string.Empty;
        var length = text.Length;
        while (length > 0 && ImGui.CalcTextSize(text[..length] + suffix).X > width) length--;
        return text[..length] + suffix;
    }

    private static bool DrawHeaderButton(
        string id, string glyph, string tooltip, Vector2 minimum, float size, float scale,
        SentinelModernMotion motion)
    {
        ImGui.SetCursorScreenPos(minimum);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, size * 0.5f);
        bool clicked;
        try { clicked = ImGui.Button(id, new Vector2(size)); }
        finally { ImGui.PopStyleVar(2); ImGui.PopStyleColor(3); }
        var hovered = ImGui.IsItemHovered();
        var focused = SentinelModernNavigationPresentation.HasVisibleNavigationFocus();
        var hover = motion.Hover(id, hovered || focused);
        var draw = ImGui.GetWindowDrawList();
        var maximum = minimum + new Vector2(size);
        if (hover > 0.001f)
            draw.AddRectFilled(minimum, maximum, ImGui.GetColorU32(
                SentinelModernPaint.WithAlpha(glyph == "close" ? SentinelThemePalette.Error : SentinelThemePalette.Accent,
                    0.22f * hover)), size * 0.5f);
        if (focused)
            draw.AddRect(minimum, maximum, ImGui.GetColorU32(SentinelThemePalette.Accent),
                size * 0.5f, ImDrawFlags.None, 1.5f * scale);
        var center = minimum + new Vector2(size * 0.5f);
        var colour = ImGui.GetColorU32(SentinelThemePalette.Text);
        if (glyph == "close")
        {
            var half = 5f * scale;
            draw.AddLine(center - new Vector2(half), center + new Vector2(half), colour, 1.8f * scale);
            draw.AddLine(center + new Vector2(-half, half), center + new Vector2(half, -half), colour, 1.8f * scale);
        }
        else SentinelModernNavigationPresentation.Chevron(draw, center, 13f * scale, colour, glyph == "up");
        if (hovered) SentinelModernNavigationPresentation.Tooltip(tooltip, scale);
        return clicked;
    }

    private static void DrawRail(
        SentinelModernAppShellOptions options,
        SentinelModernAppShellState state,
        IReadOnlyList<SentinelModernNavItem> navigation,
        Action<string> selectPage,
        Vector2 minimum,
        Vector2 maximum,
        float buttonSize)
    {
        var size = maximum - minimum;
        var unified = options.SurfaceStyle == SentinelModernAppSurfaceStyle.Unified;
        SentinelModernPaint.GradientSurface(
            ImGui.GetWindowDrawList(),
            minimum,
            maximum,
            SentinelWindowOpacity.Background(SentinelModernPaint.WithAlpha(
                SentinelThemePalette.SurfaceRail,
                unified ? 0.34f : 0.94f)),
            SentinelWindowOpacity.Background(SentinelModernPaint.WithAlpha(
                SentinelThemePalette.Canvas,
                unified ? 0.18f : 0.92f)),
            0f);
        SentinelModernPaint.Hairline(
            ImGui.GetWindowDrawList(),
            new Vector2(maximum.X - 0.5f, minimum.Y),
            new Vector2(maximum.X - 0.5f, maximum.Y),
            SentinelModernPaint.WithAlpha(
                SentinelThemePalette.Border,
                unified ? 0.32f : 0.55f));

        ImGui.SetCursorScreenPos(minimum);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        try
        {
            var visible = ImGui.BeginChild(
                "##Modern2Rail",
                size,
                false,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            try
            {
                if (!visible)
                    return;
                var clicked = SentinelModernIconRail.Draw(
                    navigation,
                    options.SelectedPageId,
                    state.Motion,
                    buttonSize,
                    options.Scale);
                if (clicked is not null)
                    selectPage(clicked);
            }
            finally
            {
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }
    }

    private static void DrawSecondarySidebar(
        Action draw,
        Vector2 minimum,
        Vector2 maximum,
        float scale,
        SentinelModernAppSurfaceStyle surfaceStyle)
    {
        if (surfaceStyle == SentinelModernAppSurfaceStyle.Segmented)
        {
            SentinelModernPaint.GlassCard(
                ImGui.GetWindowDrawList(),
                minimum,
                maximum,
                0f,
                SentinelThemePalette.Accent,
                0.03f);
        }
        else
        {
            ImGui.GetWindowDrawList().AddRectFilled(
                minimum,
                maximum,
                ImGui.GetColorU32(SentinelModernPaint.WithAlpha(
                    SentinelThemePalette.SurfaceGlassBottom,
                    0.14f)));
        }

        SentinelModernPaint.Hairline(
            ImGui.GetWindowDrawList(),
            new Vector2(maximum.X - 0.5f, minimum.Y),
            new Vector2(maximum.X - 0.5f, maximum.Y),
            SentinelModernPaint.WithAlpha(
                SentinelThemePalette.Border,
                surfaceStyle == SentinelModernAppSurfaceStyle.Unified ? 0.32f : 0.55f));
        DrawChild(
            "##Modern2Secondary",
            minimum,
            maximum - minimum,
            new Vector2(12f, 14f) * scale,
            draw);
    }

    private static void DrawPage(
        Action draw,
        SentinelModernAppShellState state,
        Vector2 minimum,
        Vector2 size,
        float padding,
        float scale)
    {
        ImGui.SetCursorScreenPos(minimum);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(padding));
        try
        {
            var visible = ImGui.BeginChild(
                "##Modern2Page",
                size,
                false,
                ImGuiWindowFlags.AlwaysUseWindowPadding);
            try
            {
                if (!visible)
                    return;
                using var transition = SentinelModernPageTransition.Begin(
                    state.PageRevealProgress,
                    scale,
                    10f);
                draw();
            }
            finally
            {
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }
    }

    private static void DrawActionDock(
        Action draw,
        Vector2 minimum,
        Vector2 size,
        float scale,
        SentinelModernAppSurfaceStyle surfaceStyle)
    {
        var maximum = minimum + size;
        SentinelModernPaint.GradientSurface(
            ImGui.GetWindowDrawList(),
            minimum,
            maximum,
            SentinelWindowOpacity.Background(SentinelModernPaint.WithAlpha(
                SentinelThemePalette.SurfaceDock,
                surfaceStyle == SentinelModernAppSurfaceStyle.Unified ? 0.58f : 0.98f)),
            SentinelWindowOpacity.Background(SentinelModernPaint.WithAlpha(
                SentinelThemePalette.Canvas,
                surfaceStyle == SentinelModernAppSurfaceStyle.Unified ? 0.52f : 0.98f)),
            9f * scale);
        SentinelModernPaint.Hairline(
            ImGui.GetWindowDrawList(),
            minimum,
            new Vector2(maximum.X, minimum.Y),
            SentinelModernPaint.WithAlpha(SentinelThemePalette.BorderBright, 0.42f));
        DrawChild(
            "##Modern2Dock",
            minimum,
            size,
            new Vector2(16f, 14f) * scale,
            draw);
    }

    private static void DrawChild(
        string id,
        Vector2 minimum,
        Vector2 size,
        Vector2 padding,
        Action draw)
    {
        ImGui.SetCursorScreenPos(minimum);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, padding);
        try
        {
            var visible = ImGui.BeginChild(
                id,
                size,
                false,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.AlwaysUseWindowPadding);
            try
            {
                if (visible)
                    draw();
            }
            finally
            {
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor();
        }
    }

    private static void Validate(SentinelModernAppShellOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Title);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.SelectedPageId);
        if (!float.IsFinite(options.Scale) || options.Scale <= 0f)
            throw new ArgumentOutOfRangeException(nameof(options), "Scale must be finite and positive.");
        if (!float.IsFinite(options.DeltaTime) || options.DeltaTime < 0f)
            throw new ArgumentOutOfRangeException(nameof(options), "Delta time must be finite and non-negative.");
        if (!float.IsFinite(options.AmbientIntensity)
            || options.AmbientIntensity < 0f
            || options.AmbientIntensity > 1f)
            throw new ArgumentOutOfRangeException(nameof(options), "Ambient intensity must be between zero and one.");
        if (!float.IsFinite(options.CanvasOpacity) || options.CanvasOpacity < 0f || options.CanvasOpacity > 1f)
            throw new ArgumentOutOfRangeException(nameof(options), "Canvas opacity must be between zero and one.");
        if (options.DrawPluginIcon is null && string.IsNullOrWhiteSpace(options.PluginGlyph))
            throw new ArgumentException("Provide either PluginGlyph or DrawPluginIcon.", nameof(options));
        if (options.Status is { } status)
            _ = SentinelModernStatusPill.ResolveColour(status);
        if (!Enum.IsDefined(options.SurfaceStyle))
            throw new ArgumentOutOfRangeException(nameof(options), "Surface style is not defined.");
    }
}
