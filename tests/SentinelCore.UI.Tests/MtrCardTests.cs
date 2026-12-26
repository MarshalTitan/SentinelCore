using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using SentinelCore.Navigation;
using SentinelCore.UI;

// Exercise the real public inventory and card via a fake Dalamud plugin host.
public class MtrCardTests : DispatchProxy
{
    private IExposedPlugin[] plugins = [];
    private Delegate? changed;
    private bool unavailable, enabled, oldApi, config, main;
    private string id = "MappingTheRealm";
    private Version? version = new(2,0,0,0);
    private int opened, installer;

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method!.Name)
        {
            case "get_InstalledPlugins": return unavailable ? throw new InvalidOperationException("Reloading") : plugins;
            case "add_ActivePluginsChanged": changed = Delegate.Combine(changed, (Delegate)args![0]!); return null;
            case "get_IsLoaded": return enabled;
            case "get_InternalName": return id;
            case "get_Version": return version;
            case "get_IsOutdated": return oldApi;
            case "get_HasConfigUi": return config;
            case "get_HasMainUi": return main;
            case "OpenConfigUi": opened++; return null;
            case "OpenMainUi": opened+=10; return null;
            case "OpenPluginInstallerTo": installer++; return args![1] as string == "MappingTheRealm";
            default: throw new InvalidOperationException(method.Name);
        }
    }

    private static void Check(bool ok,string context)
    {
        if (!ok) throw new Exception(context);
    }

    public static unsafe void Run()
    {
        var pi = Create<IDalamudPluginInterface,MtrCardTests>();
        var host = (MtrCardTests)pi;
        var mtr = Create<IExposedPlugin,MtrCardTests>();
        var provider = (MtrCardTests)mtr;
        var second = Create<IExposedPlugin,MtrCardTests>();
        var existing = (MtrCardTests)second;
        existing.id = "OtherPlugin";
        host.plugins = [second];
        MtrDependency Refresh()
        {
            host.changed?.DynamicInvoke(new object?[] { null });
            return MtrDependency.Inspect(pi);
        }
        var missing = Refresh();
        Check(missing.ShowRepository && missing.ActionLabel == "Copy Puni.sh repository" &&
            MtrNavigation.Repository == "https://love.puni.sh/ment.json","genuine absence");
        host.plugins = [second,mtr];
        Check(!MtrDependency.CopyRepository(pi),"revalidate before copying");
        var disabled = Refresh();
        Check(disabled.Installed && !disabled.Loaded && disabled.Guidance.Contains("Enable") &&
            !disabled.ShowRepository && disabled.ActionLabel=="Open Settings","disabled");
        Check(MtrDependency.OpenSettings(pi) && host.installer==1,"open disabled provider in Dalamud");
        provider.version=new(1,8);
        Check(Refresh().NeedsUpdate && Refresh().Guidance.Contains("enable"),"old and disabled");
        provider.enabled=true;
        provider.config=provider.main=true;
        var old = Refresh();
        Check(!old.ShowRepository && old.NeedsUpdate && old.Guidance.Contains("Update"),"outdated");
        provider.version=new(2,0);
        provider.oldApi=true;
        Check(Refresh().NeedsUpdate,"outdated API");
        provider.oldApi=false;
        provider.version=null;
        Check(!Refresh().ShowRepository && !Refresh().Current,"version unavailable");
        provider.version=new(2,0,0,0);
        existing.id="MappingTheRealm";
        var current = Refresh();
        Check(current.Current && current.ActionLabel=="Open Settings" && !current.ShowRepository &&
            current.Guidance.Length==0,"prefer loaded copy and remove installation text");
        Check(MtrDependency.OpenSettings(pi) && provider.opened==1,"prefer configuration");
        provider.config=false;
        Check(MtrDependency.OpenSettings(pi) && provider.opened==11,"main UI fallback");
        host.unavailable=true;
        var unknown=Refresh();
        Check(!unknown.ShowRepository && unknown.ActionLabel==null && !MtrDependency.CopyRepository(pi) &&
            !MtrDependency.Inspect(null).ShowRepository && !MtrDependency.From(null,false).ShowRepository,"inventory unavailable");
        host.unavailable=false;
        existing.id="OtherPlugin";
        host.plugins=[second];
        Check(Refresh().ShowRepository && !MtrDependency.OpenSettings(pi),"removed without reload");

        var context=ImGui.CreateContext();
        try
        {
            var io=ImGui.GetIO();
            io.IniFilename=null;
            io.LogFilename=null;
            io.DisplaySize=new(3840,2160);
            io.DeltaTime=1/60f;
            io.Fonts.AddFontDefault();
            Check(io.Fonts.Build(),"card fonts");
            int frames=0;
            foreach (var theme in ThemeSpec.BuiltIns)
            foreach (float scale in new[]{1f,1.25f,2f})
            foreach (var width in new[]{310,820})
            foreach (var sample in new[]{missing,disabled,old,current,unknown})
            {
                host.plugins=sample.Installed ? [mtr] : [second];
                host.unavailable=!sample.Known;
                provider.enabled=sample.Loaded;
                provider.version=sample.Version;
                Check(Refresh()==sample,"state refresh");
                io.FontGlobalScale=scale;
                ImGui.NewFrame();
                var colors=context.ColorStack.Size;
                var vars=context.StyleVarStack.Size;
                using (Appearance.Preview(theme))
                using (var modern=new SentinelModernStyleScope())
                using (theme.Kind==SentinelThemeKind.Classic ? SentinelStyleScope.PushWindow(scale) : null)
                using (theme.Kind is not (SentinelThemeKind.Classic or SentinelThemeKind.Modern) ? ObsidianStyle.Push(new()) : default)
                {
                    if (theme.Kind==SentinelThemeKind.Modern) modern.Push(scale);
                    ImGui.SetNextWindowPos(new Vector2(12));
                    ImGui.SetNextWindowSize(new Vector2(width,640)*scale);
                    ImGui.Begin("MTR requirements", ImGuiWindowFlags.NoSavedSettings|ImGuiWindowFlags.NoTitleBar);
                    try
                    {
                        if (theme.Name=="Arctic")
                            Check(SentinelStatusCard.PluginBackground(sample.Current,true).Y>.8f,"light theme contrast");
                        var y=ImGui.GetCursorScreenPos().Y;
                        MtrDependency.Draw(pi,scale,"Optional route previews.");
                        float height=ImGui.GetCursorScreenPos().Y-y;
                        Check(height>0 && height < 265*scale,"card geometry "+theme.Name);
                        Check(ImGui.GetWindowDrawList().VtxBuffer.Size>0,"empty card");
                    }
                    finally { ImGui.End(); }
                }
                Check(context.ColorStack.Size==colors && context.StyleVarStack.Size==vars,"style imbalance");
                ImGui.Render();
                frames++;
            }
            Console.WriteLine($"PASS {frames} MTR dependency card renders across {ThemeSpec.BuiltIns.Count} themes");
        }
        finally { ImGui.DestroyContext(context); }
    }
}
