using Dalamud.Plugin;
using Dalamud.Bindings.ImGui;
using SentinelCore.Ipc;

namespace SentinelCore.UI;

public sealed class PlanningPort : IDisposable
{
    private readonly Stack<Action> cleanup=new();
    private bool restoring;
    private static string Key(string id,string op)=>SentinelIpcContract.Endpoint(id,op);
    public PlanningPort(IDalamudPluginInterface pi, string id, Func<IEnumerable<ActivityOffer>> offers,
        Func<uint,bool>? item=null, Func<string>? snapshot=null, Func<string,bool,bool>? restore=null)
    {
        if(HubDirectory.Find(id)==null)return;
        void Add(Action register){try{register();}catch{/* Optional services remain independent. */}}
        Add(()=>{
            var provider=pi.GetIpcProvider<string>(Key(id,"Offers"));
            provider.RegisterFunc(()=>{try{return ActivityOffer.Encode(offers());}catch{return "[]";}});
            cleanup.Push(provider.UnregisterFunc);
        });
        if(item!=null)Add(()=>{
            var provider=pi.GetIpcProvider<uint,bool>(Key(id,"Item"));
            provider.RegisterFunc(row=>row>0 && item(row));
            cleanup.Push(provider.UnregisterFunc);
        });
        if(snapshot!=null && restore!=null)Add(()=>{
            var provider=pi.GetIpcProvider<string>(Key(id,"Preferences"));
            provider.RegisterFunc(()=>{var json=snapshot();return PreferencePart.Safe(json)?json:"";});
            cleanup.Push(provider.UnregisterFunc);
            var apply=pi.GetIpcProvider<string,bool,bool>(Key(id,"Restore"));
            apply.RegisterFunc((json,execute)=>{
                if(restoring || !PreferencePart.Safe(json))return false;
                restoring=true;
                try{return restore(json,false) && (!execute || restore(json,true));}
                finally{restoring=false;}
            });
            cleanup.Push(apply.UnregisterFunc);
        });
    }

    public static ActivityOffer[] Read(IDalamudPluginInterface pi,string id)
    {
        if(HubDirectory.Find(id)==null)return [];
        try{
            var s=pi.GetIpcSubscriber<string>(Key(id,"Offers"));
            return s.HasFunction?ActivityOffer.Decode(s.InvokeFunc()):[];
        }catch{return [];}
    }
    public static bool Find(IDalamudPluginInterface pi,string id,uint item)
    {
        if(item==0 || HubDirectory.Find(id)==null)return false;
        try{
            var s=pi.GetIpcSubscriber<uint,bool>(Key(id,"Item"));
            return s.HasFunction && s.InvokeFunc(item);
        }catch{return false;}
    }
    public static bool Report(IDalamudPluginInterface pi,string id)
    {
        if(id!="" && HubDirectory.Find(id)==null)return false;
        try{
            var s=pi.GetIpcSubscriber<string,bool>("SentinelRewind.Report.v1");
            return s.HasFunction && s.InvokeFunc(id);
        }catch{return false;}
    }
    public static bool Private(IDalamudPluginInterface pi)
    {
        try{
            var s=pi.GetIpcSubscriber<bool>(Key("SentinelHub","Private"));
            return s.HasFunction && s.InvokeFunc();
        }catch{return true;}
    }

    public static PreferencePart? Capture(IDalamudPluginInterface pi,string id,string version)
    {
        if(HubDirectory.Find(id)==null)return null;
        try{
            var s=pi.GetIpcSubscriber<string>(Key(id,"Preferences"));
            if(s.HasFunction && new PreferencePart(id,version,s.InvokeFunc()) is {Valid:true} part)return part;
        }catch{}
        return null;
    }
    public static bool Restore(IDalamudPluginInterface pi,PreferencePart part,string version,bool apply)
    {
        if(!part.Compatible(version))return false;
        try{
            var s=pi.GetIpcSubscriber<string,bool,bool>(Key(part.Plugin,"Restore"));
            return s.HasFunction && s.InvokeFunc(part.Json,apply);
        }catch{return false;}
    }

    public void Dispose()
    {
        while(cleanup.TryPop(out var action))try{action();}catch{}
    }
}

public sealed record ItemFacts(uint RowId,string Name,string Description,int Nq=-1,int Hq=-1,
    string Storage="",string Acquisition="",string Recipes="",string Vendors="",string Costs="",
    string Achievements="",int Reserved=-1,int MarketEstimate=-1);

public static class ItemInspector
{
    public static void Tooltip(GameIcons icons, ItemFacts item, bool enabled=true)
    {
        if(!enabled || !ImGui.IsItemHovered())return;
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize()*31);
        try
        {
            icons.Draw(GameIconKind.Item,item.RowId,new System.Numerics.Vector2(ImGui.GetFontSize()*2));
            ImGui.SameLine();
            ImGui.TextUnformatted(item.Name);
            void Line(string label,string value){if(value.Length>0)ImGui.TextUnformatted(label+" · "+value);}
            ImGui.TextUnformatted(item.Description);
            if(item.Nq>=0 && item.Hq>=0)Line("Owned",$"{(long)item.Nq+item.Hq} ({item.Nq} NQ, {item.Hq} HQ)");
            Line("Storage",item.Storage);Line("Sources",item.Acquisition);Line("Recipes",item.Recipes);
            Line("Vendors",item.Vendors);Line("Exchange",item.Costs);Line("Achievements",item.Achievements);
            if(item.Reserved>=0)Line("Reserved",item.Reserved.ToString());
            if(item.MarketEstimate>=0)Line("Estimated value",item.MarketEstimate+" gil");
        }
        finally{ImGui.PopTextWrapPos();ImGui.EndTooltip();}
    }
}

public static class Accessibility
{
    public static ThemeSpec Accessible(ThemeSpec current,int palette,float text,float icons,bool reduce)
    {
        var s=current with{ReducedMotion=reduce,TextScale=Math.Clamp(text,.85f,1.3f),IconScale=Math.Clamp(icons,.8f,1.3f)};
        return palette switch {
            1=>s with {Success=0x56b4e9,Warning=0xf0e442,Error=0xe69f00,Accent=0x56b4e9,Progress=0x56b4e9,Toggle=0x56b4e9},
            2=>s with {Success=0x00cbaa,Warning=0xffd582,Error=0xf297c5,Accent=0x00cbaa,Progress=0x00cbaa,Toggle=0x00cbaa},
            3=>s with {Background=0,Card=0,Sidebar=0,Text=0xffffff,Subtext=0xffffff,Header=0xffffff,Border=0xffffff,
                Selected=0x003040,Hover=0x103040,Accent=0xffea00,WindowOpacity=1,CardOpacity=1},
            _=>s
        };
    }
    public static int Move(int current,int total,bool previous,bool next)
    {
        if(total<=0)return -1;
        var index=Math.Clamp(current,0,total-1);
        return (index+total+(previous==next?0:previous?-1:1))%total;
    }
}
