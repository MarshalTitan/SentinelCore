using System.Numerics;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

internal static class FloatingTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static unsafe void DependencyCards()
    {
        foreach (var scale in new[] { 1f, 1.25f, 2f })
        {
            var context = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO();
                io.IniFilename = null; io.LogFilename = null; io.DeltaTime = 1 / 60f;
                io.DisplaySize = new Vector2(1920, 1080) * scale;
                io.FontGlobalScale = scale; io.Fonts.AddFontDefault();
                Check(io.Fonts.Build(), "Fonts");
                foreach (var width in new[] { 310, 820 })
                {
                    ImGui.NewFrame();
                    using (ObsidianStyle.Push(new()))
                    {
                        ImGui.SetNextWindowPos(new Vector2(24));
                        ImGui.SetNextWindowSize(new Vector2(width, 1000) * scale);
                        ImGui.Begin("Plugin status rows", ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoTitleBar);
                        try
                        {
                            var colors = context.ColorStack.Size;
                            var vars = context.StyleVarStack.Size;
                            var draw = ImGui.GetWindowDrawList();
                            void Card(string id, bool loaded, bool required, SentinelCardTone tone, uint color)
                            {
                                Check(SentinelStatusCard.PluginTone(loaded, required) == tone, "Presence classification");
                                var background = SentinelStatusCard.PluginBackground(loaded, required);
                                Check(background == Obsidian.Color(color), "Table and card fill");
                                Check(background != SentinelStatusCard.PluginBackground(loaded, required, true) &&
                                    background != SentinelStatusCard.PluginBackground(loaded, required, selected: true), "Interaction colors");
                                var start = draw.VtxBuffer.Size;
                                var origin = ImGui.GetCursorScreenPos();
                                var w = ImGui.GetContentRegionAvail().X;
                                SentinelStatusCard.DrawPlugin(id, "Announcement provider", loaded ? "LOADED" : "DISABLED",
                                    loaded, required, scale, "Activity and configuration remain separate from plugin presence.",
                                    ["A hint"], new("Settings", true, () => { }), new("Installer", true, () => { }));
                                var min = new Vector2(float.PositiveInfinity);
                                var max = new Vector2(float.NegativeInfinity);
                                for (int i = start; i < draw.VtxBuffer.Size; i++)
                                {
                                    var v = draw.VtxBuffer[i];
                                    if (v.Col != Obsidian.Paint(color)) continue;
                                    min = Vector2.Min(min, v.Pos); max = Vector2.Max(max, v.Pos);
                                }
                                Check(min.X <= origin.X + 2 && max.X >= origin.X + w - 2 &&
                                    min.Y <= origin.Y + 2 && max.Y - min.Y > ImGui.GetTextLineHeight() * 2,
                                    $"Full width {tone} at {scale}x");
                                Check(context.ColorStack.Size == colors && context.StyleVarStack.Size == vars, "Row scope");
                            }
                            Card("required", true, true, SentinelCardTone.Enabled, 0x12362c);
                            Card("optional", true, false, SentinelCardTone.Enabled, 0x12362c);
                            Card("missing", false, true, SentinelCardTone.Error, 0x3b1e23);
                            Card("alternative", false, false, SentinelCardTone.Neutral, 0x1b1d1f);
                        }
                        finally { ImGui.End(); }
                    }
                    ImGui.Render();
                }
            }
            finally { ImGui.DestroyContext(context); }
        }
    }

    public static unsafe void Header()
    {
        foreach (var (resolution, dpi) in new[] { (new Vector2(1920, 1080), 1f), (new Vector2(2560, 1440), 1.25f),
            (new Vector2(3840, 2160), 2f) })
        {
            var context = ImGui.CreateContext();
            try
            {
                var io = ImGui.GetIO();
                io.IniFilename = null; io.LogFilename = null; io.DeltaTime = 1 / 60f;
                io.DisplaySize = resolution;
                io.FontGlobalScale = dpi; io.Fonts.AddFontDefault();
                Check(io.Fonts.Build(), "Fonts");
                var titleStart = new Vector2(24);
                foreach (var text in new[] { .85f, 1f, 1.35f })
                foreach (var independent in new[] { true, false })
                {
                    var width = independent ? 300f : 502f;
                    var unit = dpi * text;
                    var options = new ObsidianOptions { TextScale = text };
                    bool mini = false;
                    float opacity = 1;
                    int saves = 0, closes = 0, draws = 0;
                    void Frame()
                    {
                        ImGui.NewFrame();
                        var colors = context.ColorStack.Size;
                        var vars = context.StyleVarStack.Size;
                        using (ObsidianStyle.Push(options))
                        {
                            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
                            ImGui.SetNextWindowPos(titleStart, ImGuiCond.Once);
                            ImGui.SetNextWindowSize(new Vector2(width, mini ? SentinelFloating.HeaderHeight : 327) * unit);
                            ImGui.Begin("Floating input", SentinelModernWindowChrome.UseCustomHeader(
                                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoSavedSettings));
                            try
                            {
                                var prev = opacity;
                                SentinelFloating.Draw("Countdown", ObsidianIcon.Calendar, unit,
                                    new(opacity, v => opacity = v, () => saves++), mini, () => mini = !mini, () => closes++, c =>
                                    {
                                        draws++;
                                        Check(c.Width > 230 && c.Height > 250, "Content dimensions");
                                        var alpha = independent ? 1f : SentinelWindowOpacity.ForegroundOpacity(prev);
                                        Check(Math.Abs(ImGui.GetStyle().Alpha - alpha) < .001f, "Content opacity");
                                        c.Text("Pending", 12, 23, 16, c.Width - 24);
                                        c.Finish();
                                    }, obsidian: !independent, independentContent: independent, padding: 8);
                                Check(ImGui.GetWindowPos() == titleStart, "A title bar control moved the window");
                            }
                            finally { ImGui.End(); ImGui.PopStyleVar(); }
                        }
                        Check(context.ColorStack.Size == colors && context.StyleVarStack.Size == vars && !ObsidianStyle.Active,
                            "Floating style leak");
                        ImGui.Render();
                    }
                    void Click(float fromRight)
                    {
                        io.AddMousePosEvent(titleStart.X + (width - fromRight) * unit, titleStart.Y + 21 * unit);
                        Frame(); io.AddMouseButtonEvent(0, true); Frame(); io.AddMouseButtonEvent(0, false); Frame();
                    }
                    Frame(); Frame();
                    Click(132); Check(opacity is >= .2f and < 1f && saves == 1, "Floating opacity");
                    Click(60); Check(mini, "Minimize");
                    int count = draws; Frame(); Frame(); Check(draws == count, "Minimized body");
                    Click(60); Check(!mini, "Restore"); Frame();
                    Check(draws > count, "Restore content");
                    Click(23); Check(closes == 1, "Close");
                }
            }
            finally { ImGui.DestroyContext(context); }
        }
    }
}
