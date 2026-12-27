using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentinelCore.UI;

public enum HudMode { Automatic, Native, Prism, Hud, Combined }

/// <summary>Null fields inherit the renderer's original settings. Colors are packed ImGui ABGR.</summary>
public sealed record HudLook
{
    public HudMode Mode { get; init; }
    public bool? Enabled { get; init; }
    public bool FollowTheme { get; init; }
    public uint? Background { get; init; }
    public uint? Foreground { get; init; }
    public uint? Border { get; init; }
    public uint? Text { get; init; }
    public float? Opacity { get; init; }
    public float? Thickness { get; init; }
    public float? Rounding { get; init; }
    public float? TextScale { get; init; }
    public float? IconScale { get; init; }
    public float? Glass { get; init; }
    public float? Frost { get; init; }
    public float? Gradient { get; init; }
    public float? Glow { get; init; }

    private static bool Range(float? v, float min=0, float max=1) =>
        v is not float f || float.IsFinite(f) && f >= min && f <= max;
    internal bool Valid => Enum.IsDefined(Mode) && Range(Opacity) && Range(Thickness,0,6) &&
        Range(Rounding,0,20) && Range(TextScale,.5f,2) && Range(IconScale,.5f,2) &&
        Range(Glass) && Range(Frost) && Range(Gradient) && Range(Glow);

    // Per-element overrides win over any live or saved palette.
    internal HudLook Over(HudLook source) => this with
    {
        Background=Background??source.Background, Foreground=Foreground??source.Foreground,
        Text=Text??source.Text, Border=Border??source.Border, Opacity=Opacity??source.Opacity,
        Thickness=Thickness??source.Thickness, Rounding=Rounding??source.Rounding,
        TextScale=TextScale??source.TextScale, IconScale=IconScale??source.IconScale,
        Glass=Glass??source.Glass, Frost=Frost??source.Frost, Gradient=Gradient??source.Gradient,
        Glow=Glow??source.Glow
    };
    internal static HudLook Palette(ThemeSpec t)
    {
        static uint Pack(uint color) => 0xff000000u | (color & 255) << 16 | (color & 0xff00) | color >> 16;
        return new()
        {
            Background=Pack(t.Background), Foreground=Pack(t.Progress), Border=Pack(t.Accent), Text=Pack(t.Text),
            Opacity=t.BackgroundOpacity??t.CardOpacity, Thickness=t.BorderWidth, Rounding=Math.Min(20,t.Radius),
            TextScale=t.TextScale, IconScale=t.IconScale, Glass=t.Glass, Frost=t.Blur, Glow=t.Glow
        };
    }
}

public readonly record struct HudDecision(HudMode Mode, bool AllowHud, bool UsePrism, HudLook Look, string Status);

public static partial class HudStudio
{
    private static readonly Dictionary<string,string> Labels = new()
    {
        ["parameters"]="HP, MP, CP and GP borders", ["experience"]="Experience border",
        ["casts"]="Cast bar borders", ["target"]="Target borders", ["focus"]="Focus target borders",
        ["party"]="Party background", ["alliance"]="Alliance frames", ["tracker"]="Quest and duty tracker plates",
        ["limit"]="Limit Break border", ["hotbars"]="Hotbar plates", ["cross"]="Cross hotbar plates",
        ["chat"]="Chat backgrounds, input and tabs", ["map"]="Minimap trim and controls", ["notify"]="Notification plates"
    };
    public static IReadOnlyList<string> Ids { get; } = Array.AsReadOnly(Labels.Keys.ToArray());
    public static string Name(string id) => Labels.GetValueOrDefault(id,id);
    public static bool SupportsHud(string id) => id is "parameters" or "experience" or "casts" or "target" or "focus";
    private static readonly HudLook Default = new();
    private static readonly HudDecision Original = new(HudMode.Automatic,true,false,Default,"Native FFXIV");

    public static HudDecision Resolve(HudLook look, bool hudActive, bool prismReady, bool prismSelected, HudLook? theme=null)
    {
        if (!prismReady) theme=null;
        bool allow = look.Mode is HudMode.Hud or HudMode.Combined or HudMode.Automatic;
        bool replacement = allow && hudActive;
        bool selected = look.Enabled ?? prismSelected;
        bool native = !replacement && look.Mode != HudMode.Native && selected && prismReady;
        bool combined = look.Mode == HudMode.Combined && replacement;
        var effective = (look.FollowTheme || combined) && theme != null ? look.Over(theme) : look;
        string status = look.Mode switch
        {
            HudMode.Native => "Native FFXIV",
            HudMode.Combined when replacement && theme != null => "Shared",
            HudMode.Combined when replacement => "Managed by Sentinel HUD · Prism unavailable",
            HudMode.Hud or HudMode.Combined when !replacement =>
                native ? "HUD unavailable · Managed by Prism" : "HUD unavailable · Native FFXIV",
            _ when replacement => "Managed by Sentinel HUD",
            _ when native => "Managed by Prism",
            _ when selected => "Prism unavailable · Native FFXIV",
            _ when look.Enabled == false => "Styling disabled · Native FFXIV",
            _ => "Native FFXIV"
        };
        return new(look.Mode,allow,native,effective,status);
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties=false, DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, MaxDepth=12
    };
    private sealed record Snapshot(int Schema, Dictionary<string,HudLook> Elements)
    {
        public static Snapshot Empty() => new(1,new());
        internal bool Valid => Schema==1 && Elements != null && Elements.Count<=Labels.Count &&
            Elements.All(x=>Labels.ContainsKey(x.Key) && x.Value?.Valid==true &&
                (SupportsHud(x.Key) || x.Value.Mode is not (HudMode.Hud or HudMode.Combined)));
        internal HudLook Get(string id) => Elements.GetValueOrDefault(id,Default);
        internal Snapshot With(string id,HudLook look)
        {
            Dictionary<string,HudLook> copy=new(Elements);
            if (look==Default) copy.Remove(id); else copy[id]=look;
            return new(1,copy);
        }
        internal bool Same(Snapshot other) => Ids.All(id=>Get(id)==other.Get(id));
    }

    private static bool GoodName(string name) => name.Length is >0 and <=32 && name.Trim()==name &&
        name.All(c=>char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.');
    private sealed record Book(int Schema,Guid Revision,Snapshot Current,Snapshot? Previous,Dictionary<string,Snapshot> Presets)
    {
        internal static Book Empty() => new(1,Guid.Empty,Snapshot.Empty(),null,new());
        internal bool Valid => Schema==1 && Current?.Valid==true && Previous?.Valid!=false &&
            Presets is {Count:<=24} && Presets.All(p=>GoodName(p.Key) && p.Value?.Valid==true);
        internal Book Replace(Snapshot next) => Current.Same(next) ? this : this with { Current=next, Previous=Current };
    }

    public static HudLook Get(string id) => session?.Data.Current.Get(id)??Default;
    public static HudDecision For(string id) => session?.Decisions.GetValueOrDefault(id,Original)??Original;
    public static bool Selected(string id,bool saved) => Get(id).Enabled??saved;
    public static bool Set(string id,HudLook value) => Labels.ContainsKey(id) && value.Valid &&
        session is {} s && s.Change(s.Data.Replace(s.Data.Current.With(id,value)));
    public static bool SetEnabled(string id,bool? enabled) => Set(id,Get(id) with { Enabled=enabled });
    public static bool DisablePrismStyling()
    {
        if (session is not {} s) return false;
        return s.Change(s.Data.Replace(new(1,Ids.ToDictionary(id=>id,id=>Get(id) with {Enabled=false}))));
    }

    // Profiles receive only cosmetic choices, never the character key, renderer capabilities,
    // previous snapshot, saved presets, native consent or underlying HUD layout.
    public static string Export() => session is {} s && s.IsCurrent() ? JsonSerializer.Serialize(s.Data.Current,Json) : "";
    public static bool Import(string payload,bool apply)
    {
        if (payload is not { Length:>0 and <=16384 }) return false;
        try
        {
            var next=JsonSerializer.Deserialize<Snapshot>(payload,Json);
            return next?.Valid==true && (!apply || session is {} s && s.Change(s.Data.Replace(next)));
        }
        catch (JsonException) { return false; }
    }
}
