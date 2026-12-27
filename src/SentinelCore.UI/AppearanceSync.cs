namespace SentinelCore.UI;

[Flags]
public enum LookField
{
    Theme=1, Text=2, Headers=4, Icons=8, Interface=16, Sidebar=32, Navigation=64,
    Spacing=128, Background=256, Window=512, Cards=1024, Accents=2048, Glass=4096,
    Motion=8192, All=16383
}

public static partial class Appearance
{
    public sealed record Selection(ThemeSpec Values, LookField Fields)
    {
        internal bool Valid() => Fields!=0 && (Fields & ~LookField.All)==0 && Values?.Valid()==true;
        internal ThemeSpec Merge(ThemeSpec? previous)
        {
            var s=Values;
            var v=previous is null ? new ThemeSpec { LocalTheme=true } : previous with {};
            bool Has(LookField flag)=>(Fields & flag)!=0;
            if (Has(LookField.Theme))
            {
                v.LocalTheme=false;
                v.Name=s.Name; v.Kind=s.Kind; v.Background=s.Background; v.Sidebar=s.Sidebar;
                v.Card=s.Card; v.Text=s.Text; v.Subtext=s.Subtext; v.Header=s.Header;
                v.Border=s.Border; v.Success=s.Success; v.Warning=s.Warning; v.Error=s.Error;
            }
            if (Has(LookField.Text)) { v.TextScale=s.TextScale; v.AbsoluteText=true; }
            if (Has(LookField.Headers)) v.HeaderScale=s.HeaderScale;
            if (Has(LookField.Icons)) v.IconScale=s.IconScale;
            if (Has(LookField.Interface)) v.InterfaceScale=s.InterfaceScale;
            if (Has(LookField.Sidebar)) v.SidebarScale=s.SidebarScale;
            if (Has(LookField.Navigation)) v.CompactNavigation=s.CompactNavigation??false;
            if (Has(LookField.Spacing)) {v.Spacing=s.Spacing; v.Compact=s.Compact;}
            if (Has(LookField.Background)) v.BackgroundOpacity=s.BackgroundOpacity??1;
            if (Has(LookField.Window)) v.WindowOpacity=s.WindowOpacity;
            if (Has(LookField.Cards)) v.CardOpacity=s.CardOpacity;
            if (Has(LookField.Accents))
            {
                v.Accent=s.Accent; v.Secondary=s.Secondary; v.Hover=s.Hover;
                v.Selected=s.Selected; v.Progress=s.Progress; v.Toggle=s.Toggle;
            }
            if (Has(LookField.Glass))
            {
                v.Quality=s.Quality; v.Glass=s.Glass; v.Blur=s.Blur; v.Dimming=s.Dimming;
                v.Radius=s.Radius; v.BorderWidth=s.BorderWidth; v.Shadow=s.Shadow; v.Glow=s.Glow;
            }
            if (Has(LookField.Motion))
            {
                v.Animations=s.Animations; v.ReducedMotion=s.ReducedMotion; v.Speed=s.Speed;
                v.HoverMotion=s.HoverMotion; v.ToggleMotion=s.ToggleMotion;
                v.ProgressMotion=s.ProgressMotion; v.SidebarMotion=s.SidebarMotion;
            }
            return v;
        }
    }

    public static Selection? Shared => active?.Settings.Shared;
    public static bool Continuous => active?.Settings.Continuous??true;
    public static IReadOnlyDictionary<string,Selection> Individual => (active?.Settings??Empty).Individual;
    public static ThemeSpec? ForPlugin(string id)=>active?.Settings.For(id);
    public static bool Sync(ThemeSpec values,LookField fields,bool continuous,string[]? targets=null)
    {
        var patch=new Selection(values with {},fields);
        if (!patch.Valid()) return false;
        var ids=targets?.Distinct().Where(Plugins.Contains).ToArray()??Plugins.ToArray();
        if(ids.Length==0)return false;
        return Change(x=>
        {
            if(targets==null)
            {
                x.Continuous=continuous;
                x.Shared=Combine(x.Shared,patch);
                foreach(var id in ids)
                    if(x.Individual.TryGetValue(id,out var old))
                    {
                        var keep=old.Fields & ~fields;
                        if(keep==0)x.Individual.Remove(id);
                        else x.Individual[id]=old with {Fields=keep};
                    }
            }
            else foreach(var id in ids)
                x.Individual[id]=Combine(x.Individual.GetValueOrDefault(id),patch);
        },ids);
    }

    private static Selection Combine(Selection? old,Selection next) => old==null?next:
        new(next.Merge(old.Values),old.Fields|next.Fields);
    public static bool ClearSync() => Change(x=>{x.Shared=null; x.Individual.Clear(); x.Continuous=true;},Plugins);

    // Query only while the Hub editor is visible. A loaded pre-sync client can still accept old themes.
    public static string Delivery(string id)
    {
        if(active is not { IsHub:true } h || !Plugins.Contains(id))return "Waiting";
        if(id==h.Id)return "Applied";
        return h.Status(id);
    }

    public static float LayoutScale(float local) => Effective is {} t ?
        t.InterfaceScale * (t.AbsoluteText?1:local) : local;
    public static bool Navigation(bool local) => Effective?.CompactNavigation??local;
    public static float Backdrop(float local) => Effective?.BackgroundOpacity??local;
}
