using System.Numerics;
using Dalamud.Bindings.ImGui;
using SentinelCore.UI;

internal static class ThemeRenderingTests
{
    private static void Check(bool ok,string failure)
    {
        if (!ok) throw new InvalidOperationException(failure);
    }

    // No plugin host, swap chain or device is needed. Draw twice in one frame so
    // scope cleanup and the floating title bar are exercised after every switch.
    public static unsafe void Run()
    {
        var context=ImGui.CreateContext();
        try
        {
            var io=ImGui.GetIO();
            io.IniFilename=null;
            io.LogFilename=null;
            io.DeltaTime=1f/60;
            io.DisplaySize=new(3840,2160);
            io.Fonts.AddFontDefault();
            Check(io.Fonts.Build(),"Font setup");
            var saved=Appearance.Current;
            var settings=new ObsidianOptions();
            var opacity=new SentinelWindowOpacity(1,_=>{},()=>{});
            ObsidianPage[] pages=[new(0,"Home",ObsidianIcon.Grid),new(1,"Settings",ObsidianIcon.Tune,true)];
            int draws=0;
            void Render(ObsidianCanvas c)
            {
                draws++;
                Check(c.Width>0 && c.Height>0,"Positive content bounds");
                var card=c.At(4,4,c.Width-8,180);
                card.Card("Status",ObsidianIcon.Grid);
                card.Button("preview","Details",15,73,128,38);
                card.Toggle(card.Width-68,94,draws%2==0);
                card.Meter(16,142,card.Width-32,draws%4/4f,Obsidian.Mint);
                card.Finish();
            }
            int Frame(ThemeSpec theme,bool mini)
            {
                int before=draws;
                ImGui.NewFrame();
                int colors=context.ColorStack.Size, vars=context.StyleVarStack.Size;
                using (Appearance.Preview(theme))
                using (ObsidianStyle.Push(settings))
                {
                    Check(Appearance.Map(Obsidian.Mint)==theme.Accent,"Accent mapping");
                    Check(Appearance.Map(Obsidian.Panel)==theme.Card,"Surface mapping");
                    Check(Appearance.Map(Obsidian.Rule)==theme.Border,"Edge mapping");
                    Check(ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderHovered]==Obsidian.Color(0x254239),"Hover palette");
                    Check(ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderActive]==Obsidian.Color(0x15442f),"Selected palette");
                    Check(theme.Effects || !theme.Motion,"Performance fallback");
                    var flags=ImGuiWindowFlags.NoSavedSettings|ImGuiWindowFlags.NoTitleBar|ImGuiWindowFlags.NoBackground;
                    var scale=io.FontGlobalScale;
                    ImGui.SetNextWindowPos(new Vector2(5)*scale);
                    ImGui.SetNextWindowSize(new Vector2(1310,mini?48:680)*scale);
                    ImGui.Begin("Themed main",flags);
                    try
                    {
                        ObsidianWindow.Draw("Sentinel",scale,settings,opacity,mini,()=>{},()=>{},"Active",
                            pages,1,_=>{},[],Render);
                    }
                    finally { ImGui.End(); }
                    ImGui.SetNextWindowPos(new Vector2(1330,5)*scale);
                    ImGui.SetNextWindowSize(new Vector2(410,mini?42:280)*scale);
                    ImGui.Begin("Themed tracker",flags);
                    try { SentinelFloating.Draw("Status",ObsidianIcon.Clock,scale,opacity,mini,()=>{},()=>{},Render); }
                    finally { ImGui.End(); }
                }
                Check(context.ColorStack.Size==colors && context.StyleVarStack.Size==vars,"Leaked appearance styles");
                Check(!ObsidianStyle.Active && ReferenceEquals(Appearance.Current,saved),"Leaked preset");
                Check(draws-before==(mini?0:2),"Unexpected visible content count");
                ImGui.Render();
                return ImGui.GetDrawData().TotalVtxCount;
            }

            foreach (float scale in new[] {1f,1.25f,2f})
            {
                io.FontGlobalScale=scale;
                foreach (var theme in ThemeSpec.BuiltIns)
                {
                    Check(Frame(theme,false)>0,"Empty theme");
                    Check(Frame(theme,true)>0,"Empty minimized title");
                }
                foreach(int index in new[]{3,4,ThemeSpec.LiquidCrystalIndex})
                {
                    var current=ThemeSpec.BuiltIns[index] with {ReducedMotion=true,SidebarScale=1.3f,Spacing=.8f};
                    int solid=Frame(current with {Quality=ThemeQuality.Performance},false);
                    int full=Frame(current with {Quality=ThemeQuality.Ultra},false);
                    Check(full>solid,"Missing material detail or unnecessary work in Performance");
                }
            }
            Console.WriteLine($"PASS {ThemeSpec.BuiltIns.Count} appearances at 100%, 125% and 200%, two windows, minimize and quality fallback");
        }
        finally { ImGui.DestroyContext(context); }
    }
}
