using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentinelCore.UI;

public enum ThemeQuality { Performance, Balanced, Quality, Ultra }

/// <summary>Portable cosmetics only. Preset names are labels, never keys for file paths or IPC calls.</summary>
public sealed record ThemeSpec
{
    public int Schema { get; init; } = 1;
    public string Name { get; set; } = "Modern 3 / Obsidian";
    public SentinelThemeKind Kind { get; set; } = SentinelThemeKind.Obsidian;
    public ThemeQuality Quality { get; set; } = ThemeQuality.Balanced;
    public uint Accent { get; set; } = 0x50f1b5;
    public uint Secondary { get; set; } = 0x65bffd;
    public uint Background { get; set; } = 0x141618;
    public uint Card { get; set; } = 0x1b1d1f;
    public uint Sidebar { get; set; } = 0x101113;
    public uint Text { get; set; } = 0xf5f6f7;
    public uint Subtext { get; set; } = 0xcbd0d4;
    public uint Header { get; set; } = 0xffffff;
    public uint Border { get; set; } = 0x53575b;
    public uint Hover { get; set; } = 0x254239;
    public uint Selected { get; set; } = 0x15442f;
    public uint Progress { get; set; } = 0x50f1b5;
    public uint Toggle { get; set; } = 0x50f1b5;
    public uint Success { get; set; } = 0x79eeb1;
    public uint Warning { get; set; } = 0xffc65c;
    public uint Error { get; set; } = 0xff8e78;
    public bool? CompactNavigation { get; set; }
    public float? BackgroundOpacity { get; set; }
    public float InterfaceScale { get; set; } = 1;
    public bool AbsoluteText { get; set; }
    public bool LocalTheme { get; set; }
    public float WindowOpacity { get; set; } = 1;
    public float CardOpacity { get; set; } = 1;
    public float Dimming { get; set; } = .25f;
    public float Glass { get; set; }
    public float Blur { get; set; }
    public float Radius { get; set; } = 10;
    public float BorderWidth { get; set; } = 1;
    public float Shadow { get; set; } = .4f;
    public float Glow { get; set; } = .22f;
    public float IconScale { get; set; } = 1;
    public float TextScale { get; set; } = 1;
    public float HeaderScale { get; set; } = 1;
    public float SidebarScale { get; set; } = 1;
    public float Spacing { get; set; } = 1;
    public float Speed { get; set; } = 1;
    public bool Compact { get; set; }
    public bool Animations { get; set; } = true;
    public bool HoverMotion { get; set; } = true;
    public bool SidebarMotion { get; set; } = true;
    public bool ToggleMotion { get; set; } = true;
    public bool ProgressMotion { get; set; } = true;
    public bool ReducedMotion { get; set; }
    [JsonIgnore] public bool Effects => Quality != ThemeQuality.Performance;
    [JsonIgnore] public bool Motion => Effects && Animations && !ReducedMotion;
    [JsonIgnore] public string Id => Kind switch
    {
        SentinelThemeKind.Classic => "classic", SentinelThemeKind.Modern => "modern-2",
        SentinelThemeKind.Crystal => "crystal", SentinelThemeKind.Imperial => "imperial", _ => "obsidian"
    };

    private static readonly JsonSerializerOptions Format = new()
    {
        MaxDepth=8, AllowDuplicateProperties=false, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    internal bool Valid()
    {
        static bool Within(float f,float min=0,float max=1) => f>=min && f<=max;
        return Schema==1 && !string.IsNullOrWhiteSpace(Name) && Name.Length<=48 && !Name.Contains("##",StringComparison.Ordinal)
            && !Name.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)
            && Enum.IsDefined(Kind) && Enum.IsDefined(Quality)
            && (Accent|Secondary|Background|Card|Sidebar|Text|Subtext|Header|Border|Hover|Selected|Progress|Toggle|Success|Warning|Error)<=0xffffff
            && Within(InterfaceScale,.8f,1.3f) && (BackgroundOpacity is null || Within(BackgroundOpacity.Value,.2f))
            && Within(WindowOpacity,.35f) && Within(CardOpacity,.35f) && Within(Dimming) && Within(Glass) && Within(Blur)
            && Within(Radius,0,24) && Within(BorderWidth,.5f,4) && Within(Shadow) && Within(Glow)
            && Within(IconScale,.8f,1.3f) && Within(TextScale,.8f,1.3f) && Within(HeaderScale,.8f,1.3f)
            && Within(SidebarScale,.8f,1.3f) && Within(Spacing,.8f,1.3f) && Within(Speed,.25f,3);
    }

    public string Export() => Valid() ? JsonSerializer.Serialize(this,Format) : "";
    public static bool TryImport(string? json,out ThemeSpec spec)
    {
        spec=new();
        if (json is not { Length: > 0 and <= 8192 }) return false;
        try
        {
            using var doc=JsonDocument.Parse(json,new() { MaxDepth=4,AllowDuplicateProperties=false });
            var root=doc.RootElement;
            if (root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("Schema",out _) ||
                !root.TryGetProperty("Name",out _) || !root.TryGetProperty("Kind",out _)) return false;
            if (root.Deserialize<ThemeSpec>(Format) is not {} result || !result.Valid()) return false;
            spec=result;
            return true;
        }
        catch (JsonException) { return false; }
    }

    public static double Contrast(uint a,uint b)
    {
        static double Linear(uint c)
        {
            double x=(c&255)/255d;
            return x<=.04045 ? x/12.92 : Math.Pow((x+.055)/1.055,2.4);
        }
        static double L(uint x)=>.2126*Linear(x>>16)+.7152*Linear(x>>8)+.0722*Linear(x)+.05;
        double x=L(a),y=L(b);
        return Math.Max(x,y)/Math.Min(x,y);
    }

    // Use the v1 Crystal renderer so older clients can also receive the full palette from Hub.
    public const string LiquidCrystalName = "Prism / Liquid Crystal";
    public const int LiquidCrystalIndex = 14;
    public static ThemeSpec LiquidCrystal => BuiltIns[LiquidCrystalIndex] with { };

    public static IReadOnlyList<ThemeSpec> BuiltIns { get; } = Create();
    private static IReadOnlyList<ThemeSpec> Create()
    {
        var obsidian=new ThemeSpec();
        var classic=new ThemeSpec { Name="Classic",Kind=SentinelThemeKind.Classic,Background=0x202127,Card=0x2b2e35,
            Sidebar=0x22242c,Accent=0xc3d4f8,Secondary=0xb0c5e6,Hover=0x3f526a,Selected=0x354567,
            Progress=0xadc9e9,Toggle=0xaccbe9,Radius=3,Shadow=0,Glow=0,Animations=false };
        var modern=new ThemeSpec { Name="Modern 2",Kind=SentinelThemeKind.Modern,Background=0x070913,Card=0x0c101e,
            Sidebar=0x080b17,Accent=0x5ca6ff,Secondary=0xb888ff,Hover=0x26365b,Selected=0x1d3e77,
            Progress=0x40daca,Toggle=0x5ca6ff,Border=0x344976 };
        var crystal=new ThemeSpec { Name="Modern 4 / Crystal",Kind=SentinelThemeKind.Crystal,Background=0x07142b,
            Sidebar=0x081931,Card=0x12304e,Text=0xf1faff,Subtext=0xb5d7ee,Header=0xe1faff,
            Accent=0x62eaff,Secondary=0x9cbfff,Border=0x477f9f,Hover=0x225273,Selected=0x134664,
            Progress=0x52d7ff,Toggle=0x70efff,WindowOpacity=.94f,CardOpacity=.85f,Glass=.78f,
            Blur=.55f,Dimming=.22f,Glow=.5f,Shadow=.52f,Radius=14 };
        var imperial=new ThemeSpec { Name="Modern 5 / Imperial",Kind=SentinelThemeKind.Imperial,Background=0x11141e,
            Sidebar=0x131721,Card=0x23232a,Text=0xfff2d9,Subtext=0xd8c8ae,Header=0xffe6a8,
            Accent=0xf3ce87,Secondary=0xe9b47a,Border=0x967149,Hover=0x493929,Selected=0x453322,
            Progress=0xe7b86a,Toggle=0xf5d393,Radius=6,Glow=.29f,Shadow=.65f,BorderWidth=1.25f };
        // Keep the blue-violet glass of Prism's native panels. Lift the accent for small
        // labels and use a deeper active blue behind white text, including on bright maps.
        var liquid=crystal with
        {
            Name=LiquidCrystalName, Background=0x283567, Sidebar=0x1a2550, Card=0x354581,
            Text=0xf8fbff, Subtext=0xdce7ff, Header=0xffffff, Accent=0x83ddff, Secondary=0xb6caff,
            Border=0x91aeea, Hover=0x395b98, Selected=0x185e9e, Progress=0x55caff, Toggle=0x71ddff,
            Success=0x95ffda, Warning=0xffdc8e, Error=0xffb7bc, WindowOpacity=.94f, CardOpacity=.87f,
            Glass=.84f, Blur=.63f, Dimming=.16f, Glow=.68f, Shadow=.47f, Radius=13, BorderWidth=1.1f
        };
        ThemeSpec Shade(ThemeSpec src,string name,uint bg,uint panel,uint edge,uint accent,uint second,uint active) =>
            src with {Name=name,Background=bg,Sidebar=bg,Card=panel,Border=edge,Accent=accent,Progress=accent,
                Toggle=accent,Secondary=second,Selected=active,Hover=Appearance.Mix(active,accent,.13f)};
        return Array.AsReadOnly<ThemeSpec>([classic,modern,obsidian,crystal,imperial,
            Shade(crystal,"Amethyst",0x140d26,0x291c44,0x805fba,0xd1a6ff,0xeaabf6,0x493464),
            Shade(obsidian,"Crimson",0x100a0f,0x230f1a,0x93394c,0xff6786,0xffac99,0x572237),
            Shade(crystal,"Sakura",0x281824,0x392431,0xbb748f,0xffbbda,0xf6b4bc,0x66344e),
            Shade(crystal,"Arctic",0xd6e7f4,0xf4faff,0x6c91af,0x00538a,0x135395,0xadcfec) with
                {Text=0x11243a,Subtext=0x294662,Header=0x092445,Success=0x086344,Warning=0x814000,Error=0x9c1a37,
                 Glass=.3f,WindowOpacity=1,CardOpacity=1},
            Shade(crystal,"Midnight",0x050b1c,0x101f3c,0x335b9c,0x69afff,0x8edbff,0x183a68),
            Shade(imperial,"Copper",0x161619,0x282427,0x986146,0xffaf82,0xffd299,0x4a3029),
            Shade(imperial,"Emerald",0x081910,0x112e20,0x8b8750,0xffd974,0x89efba,0x1d4734),
            Shade(obsidian,"Eclipse",0,0x0f0f12,0x71717b,0xe5e6ed,0xbbbcc6,0x383942),
            Shade(obsidian,"High Contrast",0,0,0xffffff,0xffff00,0x71ffff,0x23344f) with
                {Text=0xffffff,Subtext=0xffffff,Success=0x79ff93,Error=0xff9494,Warning=0xffee77,
                 Quality=ThemeQuality.Performance,ReducedMotion=true,BorderWidth=2,TextScale=1.08f},
            liquid]);
    }
}
