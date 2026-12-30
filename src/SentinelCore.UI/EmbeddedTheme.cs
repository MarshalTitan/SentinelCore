using Wire = (string Palette, int Layout, bool Styled, bool ReducedMotion, float Scale, float? Surface);

namespace SentinelCore.UI;

/// <summary>
/// Synchronous draw boundary for isolated plugin assemblies. The active ImGui
/// context already owns fonts, colours, padding, alpha and the window stack.
/// Only the matching managed widget state travels here. No plugin objects,
/// callbacks, saved preferences or native pointers may cross this boundary.
/// </summary>
public static class EmbeddedTheme
{
    // The BCL is shared across load contexts. An ordinary ThreadStatic in a
    // plugin DLL cannot carry data into the other copy of SentinelCore.UI.
    private static readonly LocalDataStoreSlot Slot = Thread.GetNamedDataSlot("MarshalTitan.Sentinel.DrawStyle.v1");
    [ThreadStatic] private static ThemeSpec? lastExport;
    [ThreadStatic] private static string? exported;
    [ThreadStatic] private static string? lastImport;
    [ThreadStatic] private static ThemeSpec? imported;
    [ThreadStatic] internal static Frame? Active;

    internal sealed record Frame(Wire Wire, ThemeSpec Theme);

    /// <summary>Wrap only the call to an embedded provider, inside the host's style and opacity scopes.</summary>
    public static Publication Publish(int localLayout, bool reducedMotion = false)
    {
        // For Hub -> Prism -> HUD the outermost host remains authoritative.
        if (Active is {} inherited) return new(inherited.Wire);
        int layout = Appearance.Resolve(localLayout);
        var theme = Appearance.Managed ? Appearance.Current :
            ThemeSpec.BuiltIns[(uint)layout < ThemeSpec.BuiltIns.Count ? layout : Obsidian.Theme];
        // ThemeSpec is editable. Compare with a snapshot to notice live edits
        // in place without serializing a theme for every frame.
        if (lastExport != theme)
        {
            lastExport = theme with { };
            exported = lastExport.Export();
        }
        return new((exported!, layout, Appearance.Styled, reducedMotion || !ObsidianStyle.Motion,
            ObsidianStyle.Scale, SentinelWindowOpacity.SurfaceFactor));
    }

    public readonly struct Publication : IDisposable
    {
        private readonly object? previous;
        private readonly bool pushed;
        internal Publication(Wire wire)
        {
            previous = Thread.GetData(Slot);
            pushed = true;
            Thread.SetData(Slot, wire);
        }
        public void Dispose()
        {
            if (pushed) Thread.SetData(Slot, previous);
        }
    }

    /// <summary>Borrow a published host only for this callback. Older hosts and standalone calls are a no-op.</summary>
    public static Scope Inherit()
    {
        if (Thread.GetData(Slot) is not Wire wire || wire.Layout < 0 ||
            !float.IsFinite(wire.Scale) || wire.Scale <= 0 ||
            wire.Surface is float f && !(f is >= 0 and <= 1)) return default;
        if (imported == null || lastImport != wire.Palette)
        {
            if (!ThemeSpec.TryImport(wire.Palette, out var theme)) return default;
            imported = theme;
            lastImport = wire.Palette;
        }
        return new(new(wire, imported));
    }

    public readonly struct Scope : IDisposable
    {
        private readonly Frame? previous;
        private readonly Frame? current;
        private readonly bool previousCanvas;
        public bool Present => current != null;
        public int Layout => current?.Wire.Layout ?? 0;
        public float Scale => current?.Wire.Scale ?? ObsidianStyle.Scale;
        public bool ReducedMotion => current?.Wire.ReducedMotion ?? !ObsidianStyle.Motion;

        internal Scope(Frame frame)
        {
            previous = Active;
            previousCanvas = Obsidian.ModernCanvas;
            current = Active = frame;
            Obsidian.ModernCanvas = frame.Wire.Layout == (int)SentinelThemeKind.Modern;
        }
        public void Dispose()
        {
            if (!Present) return;
            Obsidian.ModernCanvas = previousCanvas;
            Active = previous;
        }
    }
}
