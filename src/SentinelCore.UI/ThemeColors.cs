using System.Numerics;
using static SentinelCore.UI.Obsidian;

namespace SentinelCore.UI;

public static partial class Appearance
{
    internal static uint Mix(uint a,uint b,float f)
    {
        uint Channel(int shift) => (uint)MathF.Round(((a>>shift)&255)*(1-f)+((b>>shift)&255)*f);
        return Channel(16)<<16 | Channel(8)<<8 | Channel(0);
    }

    // Accept the original canvas tokens at the boundary so existing callers and binary
    // plugins keep working. Texture tint, role colours and user-supplied HUD colours stay intact.
    public static uint Map(uint rgb)
    {
        if (!Styled) return rgb;
        var t=Current;
        return rgb switch
        {
            Ink => t.Text, Silver or Muted or 0xc7ccd0 or 0xa3a6a8 or 0x919597 => t.Subtext,
            0x838b92 => Mix(t.Subtext,t.Card,.16f),
            Mint or 0x5ca6ff or 0x42cb99 or 0x89ffd0 or 0x9dffd9 or 0x35bc8b or 0x48bc8f => t.Accent,
            Blue or 0x7becc7 => t.Secondary, Gold or 0xff977f => t.Warning, Danger or 0xff705d => t.Error,
            Rule or 0x626569 or 0x505459 or 0x344976 or 0x606368 or 0x476b60 or 0x397763 or 0x315783 or 0x4c5554 or 0x437962 => t.Border,
            0x141618 or 0x121516 or 0x0c101e or 0x151719 or 0x111214 => t.Background,
            0x0e0f11 or 0x101113 or 0x171a1c => t.Sidebar,
            Panel or 0x191b1d or 0x1c1e20 or 0x1b1d20 or 0x191b1e => t.Card,
            0x25282b or 0x292c2f or 0x24282b or 0x272a2d or 0x2b3031 or 0x2b2e31 => Mix(t.Card,t.Text,.065f),
            0x414648 or 0x3c4042 or 0x414947 or 0x3c3f41 or 0x40464a or 0x35383b or 0x293857 => Mix(t.Card,t.Border,.58f),
            0x54585c => Mix(t.Border,t.Card,.25f),
            0x254239 or 0x204b3a or 0x225742 or 0x1c5141 or 0x24352f or 0x205c44 or 0x296449 => t.Hover,
            0x15442f or 0x196347 or 0x1b5441 or 0x17604a or 0x224f40 or 0x235f49 or 0x135342 or 0x15345a or 0x1b3866 or
            0x14533e or 0x143a30 or 0x14305a or 0x1e2825 or 0x21342e => t.Selected,
            0x564727 or 0x61513e => Mix(t.Card,t.Warning,.27f),
            _ => rgb
        };
    }
    public static Vector4 Tint(Vector4 color)
    {
        if(!Styled) return color;
        uint rgb=(uint)Math.Clamp(MathF.Round(color.X*255),0,255)<<16 |
            (uint)Math.Clamp(MathF.Round(color.Y*255),0,255)<<8 | (uint)Math.Clamp(MathF.Round(color.Z*255),0,255);
        uint mapped=Map(rgb);
        if (mapped!=rgb) return Direct(mapped,color.W);
        var t=Current;
        if (color.Z>color.X+.16f && color.Z>color.Y+.04f) return Direct(color.Z>.68f?t.Accent:t.Selected,color.W);
        if (color.Y>color.X+.15f && color.Y>color.Z) return Direct(color.Y>.66f?t.Success:t.Hover,color.W);
        if (color.X>color.Y+.12f && color.X>color.Z) return Direct(color.Y>.55f?t.Warning:t.Error,color.W);
        return Direct(color.X switch { <.08f=>t.Background,<.19f=>t.Card,<.35f=>t.Hover,<.56f=>t.Border,<.8f=>t.Subtext,_=>t.Text },color.W);
    }
}
