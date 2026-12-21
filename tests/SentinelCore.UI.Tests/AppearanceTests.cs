using SentinelCore.UI;
using System.Text.Json;

internal static class AppearanceTests
{
    private static void Verify(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }
    public static void Run()
    {
        Verify(Appearance.Plugins.Contains("SentinelHub") && Appearance.Plugins.Contains("SentinelRewind"),"IPC directory");
        Verify(Appearance.Resolve(1)==1 && Appearance.Resolve(0)==0 && !Appearance.Managed,"Prior plugin preferences");
        var looks=ThemeSpec.BuiltIns;
        Verify(looks.Count==14 && looks.Select(x=>x.Name).Distinct().Count()==14,"Default looks");
        for (int n=0;n<5;n++) Verify((int)looks[n].Kind==n,"Numeric keys");
        foreach (var look in looks)
        {
            Verify(ThemeSpec.TryImport(look.Export(),out var copy) && copy==look,"Round trip "+look.Name);
            Verify(ThemeSpec.Contrast(copy.Text,copy.Card)>=4.5 && ThemeSpec.Contrast(copy.Text,copy.Background)>=4.5,"Contrast "+look.Name);
            using var outer=Appearance.Preview(copy);
            Verify(Appearance.Caption==look.Name && Appearance.Resolve(2)==Math.Min(2,(int)copy.Kind),"Shell");
            Verify(Appearance.Map(Obsidian.Mint)==look.Accent && Appearance.Map(Obsidian.Panel)==look.Card,"Semantic colors");
            using (Appearance.Preview(looks[4])) Verify(Appearance.Current.Kind==SentinelThemeKind.Imperial,"Nested preview");
            Verify(ThemeSpec.TryImport(Appearance.Capture(),out var saved) && saved==copy,"Preview unwind");
            foreach(var quality in Enum.GetValues<ThemeQuality>())
            {
                var a=look with { Quality=quality, ReducedMotion=true };
                Verify(!a.Motion && a.Effects==(quality!=ThemeQuality.Performance),"Motion and fallback");
            }
        }
        Verify(!Appearance.Managed && Appearance.Current.Kind==SentinelThemeKind.Obsidian,"Preview leak");
        foreach(var bad in new[]{"{}", "null", new string('x',8193), "{\"Schema\":1,\"Name\":\"a\",\"Kind\":3,\"Path\":\"data\"}",
            "{\"Schema\":1,\"Name\":\"a\",\"Kind\":2,\"Kind\":4}", "{\"Schema\":1,\"Name\":\"a\",\"Kind\":9}",
            JsonSerializer.Serialize(looks[2] with {TextScale=999}),JsonSerializer.Serialize(looks[3] with {Accent=0xff123456})})
            Verify(!ThemeSpec.TryImport(bad,out _),"Reject unsafe imports");
        Verify(!Appearance.RestoreProfile("bad") && !Appearance.Managed,"Profile fail closed");
        Verify(Math.Abs(ThemeSpec.Contrast(0xffffff,0)-21)<.001,"Black to white");
    }
}
