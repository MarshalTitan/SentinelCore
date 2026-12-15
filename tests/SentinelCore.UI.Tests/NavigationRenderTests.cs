using System.Numerics;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

internal static class NavigationRenderTests
{
    public static void Run()
    {
        foreach (var scale in new[] { 0.8f, 1f, 1.5f, 2f })
        foreach (var fontScale in new[] { 1f, 1.4f })
        foreach (var logicalSize in new[] { new Vector2(480, 520), new Vector2(680, 720), new Vector2(1100, 1000) })
            Render(scale, fontScale, logicalSize);
    }

    public static unsafe void Compact()
    {
        foreach (var scale in new[] { .8f, 1f, 1.2f, 1.5f, 2f })
        foreach (var logicalWidth in new[] { 300f, 420f })
        {
            var context = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO(); io.IniFilename = null; io.LogFilename = null;
                io.DisplaySize = new(1600, 1200); io.DeltaTime = 1f / 60;
                io.Fonts.AddFontDefault(); if (!io.Fonts.Build()) throw new Exception("Font atlas failed.");
                using var style = new SentinelModernStyleScope();
                using var state = new SentinelModernAppShellState();
                var collapsed = false; var closes = 0; var selects = 0; var reads = 0;
                var root = new Vector2(20); var size = new Vector2(logicalWidth, 220) * scale;
                void Frame()
                {
                    ImGui.NewFrame(); var ctx = ImGui.GetCurrentContext();
                    var vars = ctx.StyleVarStack.Size; var colors = ctx.ColorStack.Size; var fonts = ctx.FontStack.Size;
                    style.PushAppShell(scale);
                    ImGui.SetNextWindowPos(root, ImGuiCond.Always); ImGui.SetNextWindowSize(size, ImGuiCond.Always);
                    ImGui.Begin("Compact rendering", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoSavedSettings));
                    try
                    {
                        SentinelModernAppShell.Draw(new("compact", "Treasure Maps", "Queue") {
                            Scale = scale, PluginGlyph = "M", ReducedMotion = true, IsCollapsed = collapsed,
                            Layout = SentinelModernAppLayoutOptions.Default with { HidePrimaryNavigation = true, ContentPadding = 12, MinimumContentWidth = 220, MinimumContentHeight = 120 },
                            RequestCollapse = () => collapsed = !collapsed, RequestClose = () => closes++,
                        }, state, Array.Empty<SentinelModernNavItem>(), _ => selects++, () => {
                            reads++;
                            for (var i = 0; i < 24; i++) ImGui.TextUnformatted("Map row");
                        });
                    }
                    finally { ImGui.End(); style.Pop(); }
                    if (ctx.StyleVarStack.Size != vars || ctx.ColorStack.Size != colors || ctx.FontStack.Size != fonts)
                        throw new Exception("Compact shell leaked style/font state.");
                    ImGui.Render();
                }
                Frame(); Frame();
                var windows = ImGui.GetCurrentContext().Windows; var pageFound = false;
                for (var i = 0; i < windows.Size; i++)
                {
                    var w = windows[i]; var name = System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)w.Name)!;
                    if (!w.Active || !name.StartsWith("Compact rendering/")) continue;
                    if (name.Contains("##Modern2Rail")) throw new Exception("Hidden rail was created.");
                    if (!name.Contains("##Modern2Page")) continue;
                    pageFound = true;
                    if (Math.Abs(w.Pos.X - root.X) > 1 || Math.Abs(w.Size.X - size.X) > 1 || w.ScrollMax.Y <= 0 || w.ScrollbarX)
                        throw new Exception("Compact page did not reclaim rail width or preserve scrolling.");
                }
                if (!pageFound || reads == 0 || selects != 0) throw new Exception("Compact page unavailable or invoked navigation.");
                void Click(Vector2 point)
                {
                    io.AddMousePosEvent(point.X, point.Y); Frame(); io.AddMouseButtonEvent(0, true); Frame();
                    io.AddMouseButtonEvent(0, false); Frame();
                }
                Click(root + new Vector2(size.X - 65 * scale, 28 * scale));
                if (!collapsed) throw new Exception("Compact minimize unavailable.");
                Click(root + new Vector2(size.X - 65 * scale, 28 * scale));
                if (collapsed) throw new Exception("Compact expand unavailable.");
                Click(root + new Vector2(size.X - 29 * scale, 28 * scale));
                if (closes != 1 || selects != 0) throw new Exception("Compact close unavailable.");
            }
            finally { ImGui.DestroyContext(context); }
        }
    }

    public static unsafe void MainWindowControls()
    {
        foreach (var scale in new[] { 0.8f, 1f, 1.5f, 2f })
        foreach (var logicalWidth in new[] { 340f, 680f })
        {
            var context = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO();
                io.IniFilename = null;
                io.LogFilename = null;
                io.DisplaySize = new(1600, 1200);
                io.DeltaTime = 1f / 60f;
                io.Fonts.AddFontDefault();
                if (!io.Fonts.Build()) throw new Exception("Font atlas failed.");

                using var style = new SentinelModernStyleScope();
                using var state = new SentinelModernAppShellState();
                var opacity = 1f;
                var saved = 0;
                var position = new Vector2(30f);
                var actual = position;
                var size = new Vector2(logicalWidth, 360f) * scale;
                var settingsClicked = 0;
                void Frame()
                {
                    ImGui.NewFrame();
                    style.PushAppShell(scale);
                    SentinelWindowOpacity.Prepare(opacity, customCanvas: true);
                    ImGui.SetNextWindowPos(position, ImGuiCond.Once);
                    ImGui.SetNextWindowSize(size, ImGuiCond.Always);
                    ImGui.Begin("Main controls", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoSavedSettings));
                    try
                    {
                        actual = ImGui.GetWindowPos();
                        SentinelModernAppShell.Draw(new("main", "Sentinel Profiles", "profiles")
                        {
                            Scale = scale, PluginGlyph = "P", Layout = SentinelModernAppLayoutOptions.Compact
                                with { HidePrimaryNavigation = true },
                            IsCollapsed = false, EnableWindowDragging = true,
                            RequestCollapse = () => { }, RequestClose = () => { },
                            ContextLabel = "Profiles and Configuration",
                            Status = new("STATUS AVAILABLE"),
                            CanvasOpacity = opacity,
                            WindowOpacity = new(opacity, value => opacity = value, () => saved++),
                        }, state, [], _ => { }, () =>
                        {
                            SentinelStatusCard.Draw("one", "Long companion plugin name", "LOADED", SentinelCardTone.Enabled,
                                scale, "A description which can wrap.", ["Installed version: 1.0"],
                                new("Open settings", true, () => settingsClicked++));
                            SentinelStatusCard.Draw("two", "Another companion plugin", "NOT INSTALLED", SentinelCardTone.Neutral, scale);
                        });
                    }
                    finally { ImGui.End(); style.Pop(); }
                    ImGui.Render();
                    if (ImGui.GetDrawData().TotalVtxCount == 0)
                        throw new Exception("Header or status cards produced no geometry.");
                }

                Frame();
                var slider = position + new Vector2(size.X - 117f * scale, 24f * scale);
                io.AddMousePosEvent(slider.X, slider.Y);
                Frame();
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMousePosEvent(slider.X - 20f * scale, slider.Y);
                Frame();
                io.AddMouseButtonEvent(0, false);
                Frame();
                if (opacity < SentinelWindowOpacity.Minimum || opacity >= 1f || saved != 1)
                    throw new Exception($"Opacity slider failed to change and save once: {opacity}, {saved}.");
                if (actual != position || settingsClicked != 0)
                    throw new Exception("Changing opacity dragged the main window or triggered a card action.");

                void TypePercent(string digits)
                {
                    io.AddKeyEvent(ImGuiKey.ModCtrl, true);
                    Frame();
                    io.AddMouseButtonEvent(0, true);
                    Frame();
                    io.AddMouseButtonEvent(0, false);
                    io.AddKeyEvent(ImGuiKey.ModCtrl, false);
                    Frame();
                    foreach (var digit in digits) io.AddInputCharacter(digit);
                    Frame();
                    io.AddKeyEvent(ImGuiKey.Enter, true);
                    Frame();
                    io.AddKeyEvent(ImGuiKey.Enter, false);
                    Frame();
                }
                TypePercent("37");
                if (opacity != 0.37f || saved != 2 || actual != position || settingsClicked != 0)
                    throw new Exception($"Ctrl+click did not commit 37% exactly once: {opacity}, {saved}.");
                TypePercent("9");
                if (opacity != SentinelWindowOpacity.Minimum || saved != 3)
                    throw new Exception($"Typed opacity bypassed minimum: {opacity}, {saved}.");
                TypePercent("110");
                if (opacity != 1f || saved != 4)
                    throw new Exception($"Typed opacity bypassed maximum: {opacity}, {saved}.");
            }
            finally { ImGui.DestroyContext(context); }
        }

        if (SentinelWindowOpacity.Normalize(float.NaN) != 1f
            || SentinelWindowOpacity.Normalize(0f) != SentinelWindowOpacity.Minimum)
            throw new Exception("Invalid opacity did not recover to a visible window.");
    }

    public static unsafe void Opacity()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO(); io.IniFilename = null; io.LogFilename = null;
            io.DisplaySize = new(1000, 760); io.DeltaTime = 1f / 60;
            io.Fonts.AddFontDefault(); if (!io.Fonts.Build()) throw new Exception("Font atlas failed.");
            using var style = new SentinelModernStyleScope();
            using var state = new SentinelModernAppShellState();
            foreach (var opacity in new[] { 1f, .5f, .2f })
            for (var frame = 0; frame < 3; frame++)
            {
                ImGui.NewFrame(); style.PushAppShell();
                ImGui.SetNextWindowPos(new(20, 20), ImGuiCond.Always);
                ImGui.SetNextWindowSize(new(420, 440), ImGuiCond.Always);
                ImGui.SetNextWindowBgAlpha(0f);
                ImGui.Begin("Canvas opacity", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoSavedSettings));
                try
                {
                    var draw = ImGui.GetWindowDrawList(); var start = draw.VtxBuffer.Size;
                    var foreground = false;
                    SentinelModernAppShell.Draw(new("opacity", "Treasure Maps", "Queue") {
                        PluginGlyph = "M", CanvasOpacity = opacity, DrawAmbientBackground = false, ReducedMotion = true,
                        Layout = SentinelModernAppLayoutOptions.Default with { HidePrimaryNavigation = true },
                    }, state, Array.Empty<SentinelModernNavItem>(), _ => { }, () => {
                        ImGui.TextUnformatted("Readable foreground");
                        var vertices = ImGui.GetWindowDrawList().VtxBuffer;
                        var colour = ImGui.ColorConvertFloat4ToU32(SentinelModernPalette.Text);
                        for (var i = 0; i < vertices.Size; i++) foreground |= vertices[i].Col == colour;
                    });
                    var alpha = (uint)MathF.Round(opacity * SentinelModernPalette.Canvas.W * 255f); var painted = false;
                    for (var i = start; i < draw.VtxBuffer.Size; i++)
                    {
                        var v = draw.VtxBuffer[i];
                        if (v.Pos.Y < 350) continue;
                        var actual = v.Col >> 24;
                        if (actual > alpha + 1) throw new Exception("Opaque layer covers translucent canvas.");
                        painted |= actual > 0 && Math.Abs((int)actual - (int)alpha) <= 1;
                    }
                    if (frame == 2 && (!painted || !foreground)) throw new Exception($"Canvas opacity or foreground contrast was not rendered (opacity={opacity}, painted={painted}, foreground={foreground}).");
                }
                finally { ImGui.End(); style.Pop(); }
                ImGui.Render();
            }
        }
        finally { ImGui.DestroyContext(context); }
    }

    public static unsafe void ForegroundOpacity()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.LogFilename = null;
            io.DisplaySize = new Vector2(800, 600);
            io.DeltaTime = 1f / 60f;
            io.Fonts.AddFontDefault();
            if (!io.Fonts.Build()) throw new Exception("Font atlas failed.");
            using var style = new SentinelModernStyleScope();
            using var state = new SentinelModernAppShellState();
            using var motion = new SentinelModernMotion();
            var combo = Vector2.Zero;
            var popupRendered = false;
            const float opacity = SentinelWindowOpacity.Minimum;
            const float expected = 0.60f;

            void Frame()
            {
                ImGui.NewFrame();
                style.PushAppShell();
                SentinelWindowOpacity.Prepare(opacity, customCanvas: true);
                ImGui.SetNextWindowPos(new Vector2(20), ImGuiCond.Always);
                ImGui.SetNextWindowSize(new Vector2(420, 340), ImGuiCond.Always);
                ImGui.Begin("Foreground opacity", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoSavedSettings));
                try
                {
                    SentinelModernAppShell.Draw(new("main", "Sentinel", "settings")
                    {
                        PluginGlyph = "S",
                        CanvasOpacity = opacity,
                        WindowOpacity = new(opacity, _ => { }, () => { }),
                        DrawAmbientBackground = false,
                        ReducedMotion = true,
                        Layout = SentinelModernAppLayoutOptions.Compact with { HidePrimaryNavigation = true },
                    }, state, [], _ => { }, () =>
                    {
                        if (MathF.Abs(ImGui.GetStyle().Alpha - expected) > 0.001f)
                            throw new Exception("Controls were not drawn at 60% opacity.");
                        var draw = ImGui.GetWindowDrawList();
                        var start = draw.VtxBuffer.Size;
                        var position = ImGui.GetCursorScreenPos();
                        var passive = SentinelWindowOpacity.Background(Vector4.One);
                        if (ImGui.GetColorU32(passive) != ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, opacity)))
                            throw new Exception("Settings surfaces must fade at the full rate.");
                        SentinelModernPaint.GlassCard(draw, position, position + new Vector2(180, 32), 5f);
                        var surfaceAlpha = MathF.Max(SentinelModernPalette.SurfaceGlassTop.W, SentinelModernPalette.SurfaceGlassBottom.W);
                        var alpha = ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, surfaceAlpha * opacity)) >> 24;
                        var foundSurface = false;
                        for (var i = start; i < draw.VtxBuffer.Size; i++)
                            foundSurface |= (draw.VtxBuffer[i].Col >> 24) == alpha;
                        if (!foundSurface) throw new Exception("Settings row did not use background opacity.");

                        motion.BeginFrame(io.DeltaTime, true);
                        foreach (var enabled in new[] { false, true })
                        {
                            start = draw.VtxBuffer.Size;
                            var toggle = enabled;
                            SentinelModernSwitch.Draw(enabled ? "on" : "off", "Enabled", ref toggle, motion);
                            if (!HasColour(draw, start, ImGui.GetColorU32(enabled ? SentinelModernPalette.Accent : SentinelModernPalette.ToggleOff)))
                                throw new Exception("Switch track lost foreground opacity.");
                        }
                        start = draw.VtxBuffer.Size;
                        ImGui.Button("Enable");
                        if (!HasColour(draw, start, ImGui.GetColorU32(ImGuiCol.Button)))
                            throw new Exception("Action button lost foreground opacity.");
                        start = draw.VtxBuffer.Size;
                        position = ImGui.GetCursorScreenPos();
                        SentinelModernPaint.Pill(draw, position, position + new Vector2(30, 14), Vector4.One, Vector4.One);
                        ImGui.Dummy(new Vector2(30, 14));
                        if (!HasColour(draw, start, ImGui.GetColorU32(Vector4.One)))
                            throw new Exception("Custom pill ignored foreground alpha.");

                        ImGui.SetNextItemWidth(180);
                        var open = ImGui.BeginCombo("##dropdown", "Choose a mode");
                        if (!open)
                        {
                            combo = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
                            return;
                        }
                        try
                        {
                            if (MathF.Abs(ImGui.GetStyle().Alpha - expected) > 0.001f)
                                throw new Exception("Dropdown lost the main window opacity scope.");
                            ImGui.Selectable("Default");
                            var popup = ImGui.GetWindowDrawList();
                            var colour = ImGui.GetColorU32(ImGuiCol.PopupBg);
                            popupRendered |= HasColour(popup, 0, colour);
                        }
                        finally { ImGui.EndCombo(); }
                    });
                    if (ImGui.GetStyle().Alpha != 1f || SentinelWindowOpacity.Background(Vector4.One) != Vector4.One)
                        throw new Exception("Foreground opacity leaked beyond the main shell.");
                }
                finally { ImGui.End(); style.Pop(); }
                ImGui.Render();
            }

            Frame();
            io.AddMousePosEvent(combo.X, combo.Y);
            Frame();
            io.AddMouseButtonEvent(0, true);
            Frame();
            io.AddMouseButtonEvent(0, false);
            Frame();
            Frame();
            if (!popupRendered)
                throw new Exception("Dropdown background was not drawn with foreground opacity.");

            ImGui.NewFrame();
            using (SentinelWindowOpacity.PushForeground(opacity))
            {
                SentinelWindowOpacity.Prepare(opacity, customCanvas: false);
                ImGui.SetNextWindowSize(new Vector2(320, 240), ImGuiCond.Always);
                ImGui.Begin("Classic main opacity", ImGuiWindowFlags.NoSavedSettings);
                try
                {
                    if (MathF.Abs(ImGui.GetStyle().Alpha - expected) > 0.001f)
                        throw new Exception("Classic controls were not drawn at 60% opacity.");
                    var background = ImGui.ColorConvertFloat4ToU32(
                        SentinelModernPaint.WithAlpha(ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg], opacity));
                    if (!HasColour(ImGui.GetWindowDrawList(), 0, background))
                        throw new Exception("Classic window background was not drawn at 20% opacity.");
                }
                finally { ImGui.End(); }
            }
            ImGui.Render();
        }
        finally { ImGui.DestroyContext(context); }

        static bool HasColour(ImDrawListPtr draw, int start, uint colour)
        {
            for (var i = start; i < draw.VtxBuffer.Size; i++)
                if (draw.VtxBuffer[i].Col == colour) return true;
            return false;
        }
    }

    private static unsafe void Render(float scale, float fontScale, Vector2 logicalSize)
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.LogFilename = null;
            io.DisplaySize = new Vector2(3200, 2400);
            io.DeltaTime = 1f / 60f;
            io.Fonts.AddFontDefault();
            if (!io.Fonts.Build()) throw new Exception("Font atlas failed.");
            io.FontGlobalScale = fontScale * scale;
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard | ImGuiConfigFlags.NavEnableGamepad;
            io.BackendFlags |= ImGuiBackendFlags.HasGamepad;
            using var style = new SentinelModernStyleScope();
            using var state = new SentinelModernAppShellState();
            var selected = "Main";
            var minimized = false;
            var closes = 0;
            SentinelModernNavItem[] items = [new("Main", "M", "Main"), new("Plugins", "P", "Plugins"), new("Distances", "D", "Distance Profiles")];
            void Frame()
            {
                ImGui.NewFrame();
                style.PushAppShell(scale);
                ImGui.SetNextWindowPos(new Vector2(20), ImGuiCond.Always);
                ImGui.SetNextWindowSize(logicalSize * scale, ImGuiCond.Always);
                ImGui.Begin("Navigation rendering", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoSavedSettings));
                try
                {
                    SentinelModernAppShell.Draw(new("render", "S Rank Sentinel", selected) {
                        Scale = scale, PluginGlyph = "S", ReducedMotion = true, IsCollapsed = minimized,
                        Status = new("ENABLED", SentinelModernPillTone.Enabled),
                        RequestCollapse = () => minimized = !minimized, RequestClose = () => closes++,
                    }, state, items, id => selected = id, () => ImGui.TextUnformatted("Content"));
                }
                finally { ImGui.End(); style.Pop(); }
                ImGui.Render();
                if (ImGui.GetDrawData().TotalVtxCount == 0) throw new Exception("Empty navigation geometry.");
            }
            Frame(); Frame();
            var origin = new Vector2(20);
            var header = SentinelModernAppLayoutOptions.Default.HeaderHeight * scale;
            var rail = SentinelModernAppLayoutOptions.Default.RailWidth * scale;
            var button = SentinelModernAppLayoutOptions.Default.RailButtonSize * scale;
            var pluginsCenter = origin + new Vector2(rail * 0.5f, header + 10f * scale + button * 1.5f + 8f * scale);
            io.AddMousePosEvent(pluginsCenter.X, pluginsCenter.Y); Frame(); Frame();
            io.AddMouseButtonEvent(0, true); Frame();
            io.AddMouseButtonEvent(0, false); Frame();
            if (selected != "Plugins") throw new Exception("Rail click did not select Plugins.");
            io.AddMousePosEvent(-100, -100); Frame();
            if (selected != "Plugins") throw new Exception("Selection depended on hover.");
            var closeCenter = origin + new Vector2(logicalSize.X * scale - 29f * scale, header * 0.5f);
            var minimizeCenter = closeCenter - new Vector2(36f * scale, 0);
            var controlMin = minimizeCenter - new Vector2(15f * scale);
            var controlMax = minimizeCenter + new Vector2(15f * scale);
            var idleGeometry = CountVertices(controlMin, controlMax);
            void Click(Vector2 point)
            {
                io.AddMousePosEvent(point.X, point.Y); Frame();
                io.AddMouseButtonEvent(0, true); Frame();
                io.AddMouseButtonEvent(0, false); Frame();
            }
            Click(minimizeCenter);
            if (!minimized || closes != 0) throw new Exception("Minimize action changed.");
            io.AddMousePosEvent(-100, -100); Frame();
            if (CountVertices(controlMin, controlMax) != idleGeometry)
                throw new Exception("Mouse activation retained a focus bubble after pointer exit.");
            Click(minimizeCenter);
            if (minimized) throw new Exception("Restore action changed.");
            Click(closeCenter);
            if (closes != 1) throw new Exception("Close action changed.");
            // The same public bubble renderer must clamp a long label at the viewport edge.
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(new Vector2(3070, 2320));
            ImGui.SetNextWindowSize(new Vector2(120, 70));
            ImGui.Begin("Tooltip edge");
            ImGui.Button("P");
            SentinelModernNavigationPresentation.Tooltip("Plugins - Distance Profiles", scale, true);
            ImGui.End();
            ImGui.Render();
            var ctx = ImGui.GetCurrentContext();
            for (var i = 0; i < ctx.Windows.Size; i++)
            {
                var window = ctx.Windows[i];
                if (!window.Active || !window.Flags.HasFlag(ImGuiWindowFlags.Tooltip)) continue;
                if (window.Pos.X < 0 || window.Pos.Y < 0 ||
                    window.Pos.X + window.Size.X > io.DisplaySize.X + 1 ||
                    window.Pos.Y + window.Size.Y > io.DisplaySize.Y + 1)
                    throw new Exception("Tooltip extends beyond the viewport.");
            }
        }
        finally { ImGui.DestroyContext(context); }
    }

    private static unsafe int CountVertices(Vector2 minimum, Vector2 maximum)
    {
        var data = ImGui.GetDrawData();
        var count = 0;
        for (var listIndex = 0; listIndex < data.CmdListsCount; listIndex++)
        {
            var list = new ImDrawListPtr(data.CmdLists[listIndex]);
            foreach (var vertex in list.VtxBuffer)
                if (vertex.Pos.X >= minimum.X && vertex.Pos.X <= maximum.X &&
                    vertex.Pos.Y >= minimum.Y && vertex.Pos.Y <= maximum.Y) count++;
        }
        return count;
    }
}
