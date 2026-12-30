using System.Numerics;

namespace SentinelCore.UI;

/// <summary>Theme-aware colors. Outside an Obsidian draw scope each token preserves Modern 2.</summary>
public static class SentinelThemePalette
{
    public static Vector4 Canvas => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x141618) : SentinelModernPalette.Canvas;
    public static Vector4 Surface => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x1b1d1f) : SentinelModernPalette.Surface;
    public static Vector4 SurfaceRaised => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x25282b) : SentinelModernPalette.SurfaceRaised;
    public static Vector4 SurfaceHover => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x254239) : SentinelModernPalette.SurfaceHover;
    public static Vector4 SurfaceActive => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x1b5441) : SentinelModernPalette.SurfaceActive;
    public static Vector4 SurfaceGlassTop => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x2b2e31) : SentinelModernPalette.SurfaceGlassTop;
    public static Vector4 SurfaceGlassBottom => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x1b1d1f) : SentinelModernPalette.SurfaceGlassBottom;
    public static Vector4 SurfaceRail => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x101113) : SentinelModernPalette.SurfaceRail;
    public static Vector4 SurfaceDock => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x171a1c) : SentinelModernPalette.SurfaceDock;
    public static Vector4 NavigationSelected => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x15442f) : SentinelModernPalette.NavigationSelected;
    public static Vector4 NavigationSelectedHover => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x205c44) : SentinelModernPalette.NavigationSelectedHover;
    public static Vector4 Border => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x505459) : SentinelModernPalette.Border;
    public static Vector4 BorderBright => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x42cb99) : SentinelModernPalette.BorderBright;
    public static Vector4 Accent => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x50f1b5) : SentinelModernPalette.Accent;
    public static Vector4 AccentStrong => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x89ffd0) : SentinelModernPalette.AccentStrong;
    public static Vector4 Violet => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x7becc7) : SentinelModernPalette.Violet;
    public static Vector4 Teal => Appearance.Styled ? Obsidian.Direct(Appearance.Current.Success) : ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x50f1b5) : SentinelModernPalette.Teal;
    public static Vector4 Rose => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xff977f) : SentinelModernPalette.Rose;
    public static Vector4 Error => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xff705d) : SentinelModernPalette.Error;
    public static Vector4 Shadow => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x050608, .50f) : SentinelModernPalette.Shadow;
    public static Vector4 Highlight => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xffffff, .10f) : SentinelModernPalette.Highlight;
    public static Vector4 Text => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xf5f6f7) : SentinelModernPalette.Text;
    public static Vector4 Muted => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xa9afb6) : SentinelModernPalette.Muted;
    public static Vector4 Subtle => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x838b92) : SentinelModernPalette.Subtle;
    public static Vector4 ToggleOn => Appearance.Styled ? Obsidian.Direct(Appearance.Current.Toggle) : Accent;
    public static Vector4 ToggleOff => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0x54585c) : SentinelModernPalette.ToggleOff;
    public static Vector4 ToggleKnobOn => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xffffff) : SentinelModernPalette.ToggleKnobOn;
    public static Vector4 ToggleKnobOff => ObsidianStyle.Active || Appearance.Styled ? Obsidian.Color(0xc7ccd0) : SentinelModernPalette.ToggleKnobOff;

    public static Vector4 ForStatus(SentinelModernStatusTone tone) => tone switch
    {
        SentinelModernStatusTone.Accent => Accent,
        SentinelModernStatusTone.Success => Teal,
        SentinelModernStatusTone.Warning => Rose,
        SentinelModernStatusTone.Violet => Violet,
        _ => Muted,
    };
}
