using SentinelCore.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

internal static class ObsidianTests
{
    static void Require(bool ok, string why) { if (!ok) throw new Exception(why); }
    public static void Policy()
    {
        Require(SentinelThemeState<DayOfWeek>.NormalizeTheme(2) == SentinelThemeKind.Obsidian, "Theme");
        foreach (var scale in new[] { 1f, 1.25f, 1.5f, 2f })
            foreach (var w in new[] { 480f, 1084f, 1506f, 480f, 1506f })
            {
                var unit = ObsidianWindow.Unit(w * scale, scale);
                var width = w * scale / unit;
                var content = new ObsidianCanvas(Vector2.Zero, unit, width - ObsidianWindow.Rail(width, false) - 35, 900);
                var grid = new ObsidianDashboard(content, false, false);
                Require(grid.Columns == (w == 480 ? 1 : 2), "Column breakpoint");
                for (int n = 1; n <= 17; n++)
                    for (int i = 0; i < n; i++)
                    {
                        var box = grid.Widget(i, n);
                        Require(box.Origin.X >= 0 && box.Origin.X + box.Width * unit <= content.Width * unit + .1f, "Card overflow");
                        Require(box.Origin.Y >= grid.Banner.Origin.Y + grid.Banner.Height * unit, "Banner overlap");
                    }
            }
        Require(new ObsidianSubject(130).Banner == ObsidianArt.Uldah && new ObsidianSubject(131).Banner == ObsidianArt.Uldah, "City");
        Require(new ObsidianSubject(397, 4374).Banner == ObsidianArt.Kaiser &&
            new ObsidianSubject(146, 2960).Portrait == ObsidianArt.Golem &&
            new ObsidianSubject(135, 2963).Portrait == ObsidianArt.Gigantoad, "Mark keys");
        Require(new ObsidianSubject(1187, 0, ObsidianElite.ArchAethereater) != new ObsidianSubject(1187, 0), "SS key");
        foreach (var art in Enum.GetValues<ObsidianArt>())
            foreach (float ratio in new[] { .9f, 1.25f, 3f, 5f, 8f })
            {
                var uv = ObsidianArtwork.Crop(art, ratio, 16 / 9f);
                Require(uv.Min.X >= 0 && uv.Min.Y >= 0 && uv.Max.X <= 1.0001f && uv.Max.Y <= 1.0001f, "Atlas bounds");
            }
        using var jpeg = typeof(ObsidianWindow).Assembly.GetManifestResourceStream("SentinelCore.UI.Obsidian.jpg");
        Require(jpeg != null && jpeg.Length > 10000 && jpeg.ReadByte() == 255 && jpeg.ReadByte() == 216, "Missing embedded art");
    }
    public static void Preferences()
    {
        var original = new ObsidianOptions { TextScale = 1.25f, IconRail = true };
        var saved = System.Text.Json.JsonSerializer.Serialize(original);
        var roundTrip = System.Text.Json.JsonSerializer.Deserialize<ObsidianOptions>(saved)!;
        Require(roundTrip.TextScale == 1.25f && roundTrip.IconRail, "Reload settings");
        Require(System.Text.Json.JsonSerializer.Deserialize<ObsidianOptions>("{}")!.TextScale == 1, "Upgrade default");
        foreach (var (input, expected) in new[] { (0f, .85f), (float.NaN, 1f), (2f, 1.35f) })
        {
            original.TextScale = input;
            Require(original.TextScale == expected, "Invalid text scale");
        }
        foreach (var name in new[] { "Lato_400Regular.ttf", "Lato_700Bold.ttf", "OFL.txt" })
        {
            using var font = typeof(ObsidianFonts).Assembly.GetManifestResourceStream("SentinelCore.UI.Fonts." + name);
            Require(font?.Length > 1000, "Missing " + name);
        }
    }

    public static unsafe void Input()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            var ctx = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO(); io.IniFilename = null; io.LogFilename = null;
                io.DisplaySize = new(3600, 2300); io.DeltaTime = 1 / 60f;
                io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
                io.FontGlobalScale = scale; io.Fonts.AddFontDefault(); Require(io.Fonts.Build(), "Font");
                var style = new SentinelModernStyleScope();
                var opacity = 1f; int saves = 0, closes = 0, page = 0, content = 0;
                var options = new ObsidianOptions();
                bool collapsed = false;
                ObsidianPage[] pages = [new(0, "Dashboard", ObsidianIcon.Grid), new(1, "A very long navigation page name", ObsidianIcon.Map)];
                var pos = new Vector2(15, 23);
                void Frame()
                {
                    ImGui.NewFrame();
                    var color = ctx.ColorStack.Size;
                    var vars = ctx.StyleVarStack.Size;
                    Require(!ObsidianStyle.Active && SentinelThemePalette.Accent == SentinelModernPalette.Accent, "Legacy palette");
                    using (ObsidianStyle.Push(options))
                    {
                        style.PushAppShell(scale);
                        Require(SentinelThemePalette.Accent == Obsidian.Color(Obsidian.Mint), "Selected palette");
                        Require(ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonHovered] == Obsidian.Color(0x225742), "Nested hover");
                        style.Pop();
                    }
                    Require(!ObsidianStyle.Active && ctx.ColorStack.Size == color && ctx.StyleVarStack.Size == vars, "Style leak");
                    style.PushAppShell(scale);
                    ImGui.SetNextWindowPos(pos, ImGuiCond.Once);
                    ImGui.SetNextWindowSize(new Vector2(1506, collapsed ? 48 : 974) * scale, ImGuiCond.Always);
                    ImGui.Begin("Obsidian input", SentinelModernWindowChrome.UseCustomHeader(ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings));
                    ObsidianWindow.Draw("Sentinel", scale, options, new(opacity, v => opacity = v, () => saves++), collapsed, () => collapsed = !collapsed,
                        () => closes++, "Idle", pages, page, id => page = id, [], c =>
                        {
                            content++;
                            c.Text("Long localized heading including astral characters 🌿", 2, 40, 31, 170);
                            c.Finish();
                        });
                    Require(ImGui.GetWindowPos() == pos, "Input moved window");
                    ImGui.End(); style.Pop();
                    Require(ctx.ColorStack.Size == color && ctx.StyleVarStack.Size == vars, "Unbalanced stacks");
                    ImGui.Render();
                }
                void Point(float x, float y) { io.AddMousePosEvent(pos.X + x * scale, pos.Y + y * scale); Frame(); }
                void Click(float x, float y)
                {
                    Point(x, y); io.AddMouseButtonEvent(0, true); Frame(); io.AddMouseButtonEvent(0, false); Frame();
                }
                Frame(); Frame();
                Click(100, 184); Require(page == 1, "Navigation");
                Click(1292, 33); Require(opacity < 1 && saves == 1, "Slider");
                io.AddKeyEvent(ImGuiKey.ModCtrl, true); Frame(); Click(1292, 33);
                io.AddKeyEvent(ImGuiKey.ModCtrl, false); Frame(); io.AddInputCharacter('3'); io.AddInputCharacter('7'); Frame();
                io.AddKeyEvent(ImGuiKey.Enter, true); Frame(); io.AddKeyEvent(ImGuiKey.Enter, false); Frame();
                Require(opacity == .37f && saves == 2, $"Typed opacity {opacity} saves {saves}");
                for (int i = 0; i < 8; i++)
                {
                    Click(1412, 33); Require(collapsed, "Minimize");
                    var before = content; Frame(); Frame(); Require(content == before, "Hidden body still called");
                    Click(1437, 24); Require(!collapsed, "Restore"); Frame();
                }
                Click(1470, 33); Require(closes == 1, "Close");
                style.Dispose();
            }
            finally { ImGui.DestroyContext(ctx); }
        }
    }
    public static unsafe void Panels()
    {
        ThemeRenderingTests.Run();
        Require(new SentinelSignal(SignalSource.Train, SignalKind.ConfirmedA, 1).Valid, "Known event");
        Require(!new SentinelSignal(0, SignalKind.ConfirmedA).Valid &&
                !new SentinelSignal(SignalSource.Hub, (SignalKind)450).Valid &&
                !new SentinelSignal(SignalSource.Hub, SignalKind.Mounted, -1).Valid &&
                !new SentinelSignal(SignalSource.Hub, SignalKind.Mounted, 100001).Valid, "Untrusted codes");
        var ctx = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null; io.LogFilename = null; io.DeltaTime = 1 / 60f;
            io.Fonts.AddFontDefault(); Require(io.Fonts.Build(), "Font");
            var prefs = new SentinelPreferences { Left = 5000, Top = 4000, Page = 999, Opacity = float.NaN };
            int renders = 0, saved = 0;
            using var panel = new SentinelPanel(prefs, "Sentinel Panel", [new(0, "Overview", ObsidianIcon.Grid)],
                () => saved++, (page, c) =>
                {
                    Require(page == 0 && c.Width > 0, "Invalid content");
                    Require(ObsidianStyle.Active == (prefs.Theme == 2), "Theme scope");
                    renders++;
                }) { Open = true };
            Require(prefs.Page == 1 && prefs.Opacity == 1, "Recovered invalid preferences");
            foreach (var scale in new[] { 1f, 1.25f, 2f })
            {
                io.DisplaySize = new Vector2(1920, 1080) * scale;
                io.FontGlobalScale = scale;
                foreach (var theme in new[] { 2, 1, 2 })
                foreach (var page in new[] { 0, 1 })
                foreach (bool mini in new[] { false, true, false })
                {
                    prefs.Page = page; prefs.Theme = theme; prefs.Minimized = mini;
                    int before = renders;
                    ImGui.NewFrame();
                    var colors = ctx.ColorStack.Size; var vars = ctx.StyleVarStack.Size;
                    panel.Draw();
                    Require(ctx.ColorStack.Size == colors && ctx.StyleVarStack.Size == vars && !ObsidianStyle.Active, "Panel style leak");
                    ImGui.Render();
                    Require(renders - before == (!mini && page == 0 ? 1 : 0), "Page visibility");
                    Require(prefs.Height > 400 && prefs.Left < 1920 && prefs.Top < 1080, "Window restore");
                }
            }
            Require(saved > 0 && renders == 18, "Persistence and render count");
        }
        finally { ImGui.DestroyContext(ctx); }
    }
}
