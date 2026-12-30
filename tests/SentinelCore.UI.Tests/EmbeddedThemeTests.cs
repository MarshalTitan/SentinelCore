using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

internal static class EmbeddedThemeTests
{
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException(why);
    }

    // Load a real second UI library, not a second object using the host statics.
    private sealed class Provider
    {
        private readonly Assembly assembly = Assembly.Load(File.ReadAllBytes(typeof(EmbeddedTheme).Assembly.Location));
        Type Copy(Type original) => assembly.GetType(original.FullName!, true)!;
        public IDisposable Enter() => (IDisposable)Copy(typeof(EmbeddedTheme)).GetMethod("Inherit")!.Invoke(null,null)!;
        public IDisposable Forward() => (IDisposable)Copy(typeof(EmbeddedTheme)).GetMethod("Publish")!.Invoke(null,[1,false])!;
        public bool Active => (bool)Copy(typeof(ObsidianStyle)).GetProperty("Active")!.GetValue(null)!;
        public string Capture() => (string)Copy(typeof(Appearance)).GetMethod("Capture")!.Invoke(null,[1])!;
        public void Draw(int layout, float scale, uint track, Vector4 expectedSurface)
        {
            using var scope = Enter();
            Check(Active == (layout >= 2), "Wrong widget family");
            Check((float)Copy(typeof(ObsidianStyle)).GetProperty("Scale")!.GetValue(null)! == scale, "Scale applied twice");
            var actual = Copy(typeof(SentinelWindowOpacity)).GetMethod("Background")!.Invoke(null,[Vector4.One]);
            Check(expectedSurface.Equals(actual), "Lost host opacity");
            using var motion = (IDisposable)Activator.CreateInstance(Copy(typeof(SentinelModernMotion)))!;
            motion.GetType().GetMethod("BeginFrame")!.Invoke(motion,[1f/60,true]);
            var draw = ImGui.GetWindowDrawList();
            int first = draw.VtxBuffer.Size;
            Copy(typeof(SentinelModernSwitch)).GetMethod("Draw")!.Invoke(null,["enabled","Enable",true,motion,scale,225f]);
            int matches = 0;
            for (int i = first; i < draw.VtxBuffer.Size; ++i)
                if (draw.VtxBuffer[i].Col == track) matches++;
            Check(matches >= 3, "Switch emitted the wrong palette");
        }
    }

    public static unsafe void Run()
    {
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.LogFilename = null;
            io.DisplaySize = new(1920,1080);
            io.DeltaTime = 1f/60;
            io.Fonts.AddFontDefault();
            Check(io.Fonts.Build(), "Font atlas");
            var hud = new Provider();
            var prism = new Provider();
            var initial = hud.Capture();
            void Frame(int layout, ThemeSpec? palette, bool nest)
            {
                ImGui.NewFrame();
                int colours = context.ColorStack.Size, vars = context.StyleVarStack.Size;
                using (palette != null ? Appearance.Preview(palette) : default)
                using (layout >= 2 ? ObsidianStyle.Push(new() { TextScale = 1.15f },null,.86f) : default)
                using (var modern = new SentinelModernStyleScope())
                {
                    if (layout == 1) modern.PushAppShell();
                    ImGui.SetNextWindowSize(new Vector2(800,500));
                    ImGui.Begin("Host");
                    try
                    {
                        using var opacity = SentinelWindowOpacity.PushForeground(.65f);
                        using var publish = EmbeddedTheme.Publish(layout,true);
                        using var inherited = nest ? prism.Enter() : null;
                        using var forward = nest ? prism.Forward() : null;
                        var scale = ObsidianStyle.Scale;
                        var expected = palette == null ? (layout >= 2 ? Obsidian.Color(Obsidian.Mint) : SentinelModernPalette.Accent)
                            : new Vector4((palette.Toggle>>16)/255f,(palette.Toggle>>8&255)/255f,(palette.Toggle&255)/255f,1);
                        hud.Draw(layout,scale,ImGui.GetColorU32(expected),SentinelWindowOpacity.Background(Vector4.One));
                        Check(!hud.Active && hud.Capture() == initial,"Leaked host state");
                        try { using var fail = hud.Enter(); throw new OperationCanceledException(); }
                        catch (OperationCanceledException) { Check(!hud.Active,"Failed draw leaked state"); }
                    }
                    finally { ImGui.End(); }
                }
                using var absent = EmbeddedTheme.Inherit();
                Check(!absent.Present && !prism.Active && context.ColorStack.Size == colours && context.StyleVarStack.Size == vars,
                    "Unbalanced host state");
                ImGui.Render();
            }
            Frame(2,null,false); // Prism first, HUD never opened
            Frame(1,null,false); // intentionally selected Modern 2
            Frame(2,null,true);  // Hub -> Prism -> HUD
            foreach (var theme in ThemeSpec.BuiltIns)
                Frame(Math.Min((int)theme.Kind,2),theme,true);
            var custom = ThemeSpec.LiquidCrystal with { Toggle=0xeca124, BackgroundOpacity=.35f, CompactNavigation=true };
            Frame(2,custom,true);
            custom.Toggle = 0xba45f8;
            Frame(2,custom,false);
            Frame(1,null,true);
            Frame(2,null,false);
        }
        finally { ImGui.DestroyContext(context); }
    }
}
