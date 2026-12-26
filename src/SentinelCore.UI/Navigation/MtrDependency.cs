using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using SentinelCore.UI;

namespace SentinelCore.Navigation;

/// <summary>UI-only view of the installed provider. Mesh and IPC readiness never determine installation.</summary>
public readonly record struct MtrDependency
{
    private const string Id = "MappingTheRealm";
    private static readonly ConditionalWeakTable<IDalamudPluginInterface, Inventory> Inventories = new();

    public bool Known { get; private init; }
    public bool Installed { get; private init; }
    public bool Loaded { get; private init; }
    public Version? Version { get; private init; }
    public bool NeedsUpdate { get; private init; }
    public bool ShowRepository => Known && !Installed;
    public bool Current => Loaded && !NeedsUpdate && Version != null;
    public string? ActionLabel => ShowRepository ? "Copy Puni.sh repository" : Installed ? "Open Settings" : null;
    public string Status => !Known ? "Status unavailable" : !Installed ? "Not installed" :
        NeedsUpdate ? "Incompatible version" : !Loaded ? "Installed but disabled" :
        Version == null ? "Version unavailable" : "Loaded";
    public string Guidance => !Known ? "" : !Installed ? "Install MappingTheRealm 2.0 or later from Puni.sh." :
        NeedsUpdate ? Loaded ? "Update MappingTheRealm through Dalamud." :
            "Update MappingTheRealm through Dalamud, then enable it." :
        !Loaded ? "Enable MappingTheRealm in Dalamud." : "";

    public static MtrDependency Evaluate(bool inventoryKnown, bool installed, bool loaded, Version? version)
        => !inventoryKnown ? default : new()
        {
            Known = true, Installed = installed, Loaded = installed && loaded,
            Version = installed ? version : null, NeedsUpdate = installed && version is { Major: < 2 }
        };

    /// <summary>Only use null with a successful scan of the complete installed list.</summary>
    public static MtrDependency From(IExposedPlugin? plugin, bool inventoryKnown = true)
    {
        if (!inventoryKnown) return default;
        if (plugin == null) return Evaluate(true, false, false, null);
        try
        {
            if (!string.Equals(plugin.InternalName, Id, StringComparison.OrdinalIgnoreCase)) return default;
            var result = Evaluate(true, true, plugin.IsLoaded, plugin.Version);
            return plugin.IsOutdated ? result with { NeedsUpdate = true } : result;
        }
        catch { return default; }
    }

    // Keep values only. Never retain a live plugin handle across reloads.
    private sealed class Inventory
    {
        private long expires;
        private MtrDependency snapshot;

        internal Inventory(IDalamudPluginInterface pi)
        {
            try { pi.ActivePluginsChanged += _ => Interlocked.Exchange(ref expires, 0); }
            catch { /* The periodic scan is also used for disabled installs and removals. */ }
        }

        internal MtrDependency Read(IDalamudPluginInterface pi)
        {
            long now = Environment.TickCount64;
            if (now < Interlocked.Read(ref expires)) return snapshot;
            Interlocked.Exchange(ref expires, now + 750);
            try { snapshot = From(Find(pi)); }
            catch { snapshot = default; }
            return snapshot;
        }
    }

    private static IExposedPlugin? Find(IDalamudPluginInterface pi)
    {
        IExposedPlugin? result = null;
        foreach (var item in pi.InstalledPlugins)
        {
            if (!string.Equals(item.InternalName, Id, StringComparison.OrdinalIgnoreCase)) continue;
            if (item.IsLoaded) return item;
            if (result == null || item.Version > result.Version) result = item;
        }
        return result;
    }

    public static MtrDependency Inspect(IDalamudPluginInterface? pi) =>
        pi == null ? default : Inventories.GetValue(pi, static p => new Inventory(p)).Read(pi);

    public static bool OpenSettings(IDalamudPluginInterface? pi)
    {
        if (pi == null) return false;
        try
        {
            var provider = Find(pi);
            if (provider == null) return false;
            if (provider.IsLoaded && provider.HasConfigUi) provider.OpenConfigUi();
            else if (provider.IsLoaded && provider.HasMainUi) provider.OpenMainUi();
            else return pi.OpenPluginInstallerTo(searchText: Id);
            return true;
        }
        catch { return false; }
    }

    public static bool CopyRepository(IDalamudPluginInterface? pi)
    {
        if (pi == null) return false;
        try
        {
            // The inventory may have changed since layout or since a popup opened.
            if (Find(pi) != null) return false;
            ImGui.SetClipboardText(MtrNavigation.Repository);
            return true;
        }
        catch { return false; }
    }

    public static void Draw(IDalamudPluginInterface? pi, float scale, string description,
        bool required = false, MtrNavigation? nav = null)
    {
        var state = Inspect(pi);
        var status = state.Status;
        if (state.Current && nav is { Enabled: true } && nav.Version == state.Version?.ToString())
        {
            status = nav.Status;
            if (nav.ApiVersion > 0) description += $" IPC {nav.ApiVersion}.";
            if (nav.Snapshot.Building) description += $" Mesh {nav.Progress:P0}.";
            if (nav.Error.Length > 0) description += " " + nav.Error;
        }
        if (state.Version != null) status += " · " + state.Version;
        if (state.Guidance.Length > 0) description += " " + state.Guidance;
        SentinelCardAction? action = state.ActionLabel is { } label
            ? new(label, true, () =>
            {
                if (state.ShowRepository) CopyRepository(pi);
                else OpenSettings(pi);
            }) : null;
        SentinelCardAction? test = state.Current && nav != null ? new("Test MTR", true, nav.Refresh) : null;
        SentinelStatusCard.DrawPlugin(Id, Id, status, state.Current, required, scale, description,
            primary: action, secondary: test);
    }
}
