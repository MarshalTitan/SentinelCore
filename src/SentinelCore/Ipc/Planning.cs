using System.Text.Json;
using System.Text.Json.Serialization;

namespace SentinelCore.Ipc;

public sealed record ActivityOffer(string Category, string Title, string Reason, string Reward, int Minutes,
    int Urgency=0, int Value=0, int Objectives=1, uint RowId=0, long DeadlineUtc=0,
    uint Territory=0, uint Job=0, int TravelMinutes=0, int GilCost=-1, int Level=0)
{
    public static IReadOnlyList<string> Categories {get;} = Array.AsReadOnly(new[]{
        "Achievement","Mount","Collection","Daily","Craft","Gather","Fishing","Hunt","PvP",
        "Azure","Leve","Map","Gil","Glamour","Duo"});
    private static bool Text(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length<=160 && !s.Any(char.IsControl);
    [JsonIgnore] public bool Valid => Categories.Contains(Category) && Text(Title) && Text(Reason) && Text(Reward)
        && Minutes is >=1 and <=1440 && Urgency is >=0 and <=100 && Value is >=0 and <=100
        && Objectives is >=1 and <=10000 && TravelMinutes is >=0 and <=1440 && GilCost>=-1
        && Level is >=0 and <=150 && DeadlineUtc is >=0 and <=253402300799;
    public static string Encode(IEnumerable<ActivityOffer> offers) =>
        JsonSerializer.Serialize(offers.Take(256).Where(x=>x is {Valid:true}).Distinct().Take(64));
    public static ActivityOffer[] Decode(string? json)
    {
        if (json is not {Length:>0 and <=262144}) return [];
        try { return (JsonSerializer.Deserialize<ActivityOffer[]>(json)??[]).Take(64).Where(x=>x is {Valid:true}).ToArray(); }
        catch (JsonException) {return [];}
    }
}

public sealed record PlanStep(string Plugin, ActivityOffer Offer)
{
    [JsonIgnore] public int Cost => Offer.Minutes+Offer.TravelMinutes;
    [JsonIgnore] public string Key => Plugin+"|"+Offer.Category+"|"+Offer.RowId+"|"+Offer.Title;
    [JsonIgnore] public bool Valid => HubDirectory.Find(Plugin)!=null && Offer is {Valid:true};
}

public static class Agenda
{
    // Prefer the earliest achievable deadline. An unknown deadline or price gives no bonus.
    public static int Score(ActivityOffer o, long now, uint territory, uint job, int minutes)
    {
        var time=o.Minutes+o.TravelMinutes;
        var slack=(o.DeadlineUtc-now)/60-time;
        return o.Urgency*3+o.Value+Math.Min(5,o.Objectives-1)*12
            +(o.DeadlineUtc>0 && slack>=0 ? slack<30 ? 180 : slack<120 ? 95 : slack<720 ? 40 : 0 : 0)
            +(territory!=0 && territory==o.Territory?20:0)+(job!=0 && job==o.Job?15:0)
            -Math.Min(35,o.TravelMinutes)-Math.Clamp(o.GilCost/200,0,20)
            +Math.Clamp((minutes-time)/5,0,12);
    }

    public static List<PlanStep> Build(IEnumerable<PlanStep> evidence, int budget, long now,
        uint territory=0, uint job=0, int level=0, IEnumerable<string>? interests=null,
        IEnumerable<string>? favourites=null, int variation=0, bool surprise=false)
    {
        int remaining=budget==0?int.MaxValue:Math.Max(0,budget);
        var wanted=interests?.ToHashSet()??[];
        var liked=favourites?.ToHashSet()??[];
        var rng=new Random(variation);
        var plan=new List<PlanStep>();
        var choices=evidence.Where(x=>x is {Valid:true} && (wanted.Count==0 || wanted.Contains(x.Offer.Category)) &&
            (level==0 || x.Offer.Job!=job || x.Offer.Level<=level)).DistinctBy(x=>x.Key).Take(1500)
            .Select(x=>(Step:x,Bonus:(liked.Contains(x.Offer.Category)?45:0)+
                (surprise?rng.Next(260):variation==0?0:rng.Next(50)))).ToList();
        while(plan.Count<24)
        {
            var feasible=choices.Where(x=>x.Step.Cost<=remaining &&
                    (x.Step.Offer.DeadlineUtc==0 || now+x.Step.Cost*60L<=x.Step.Offer.DeadlineUtc)).ToArray();
            if(feasible.Length==0)break;
            var best=feasible.MaxBy(x=>Score(x.Step.Offer,now,territory,job,remaining)+x.Bonus
                    -plan.Count(p=>p.Plugin==x.Step.Plugin)*35).Step;
            if(best==null)break;
            plan.Add(best);
            remaining-=best.Cost;
            now+=best.Cost*60L;
            if(best.Offer.Territory!=0)territory=best.Offer.Territory;
            choices.RemoveAll(x=>x.Step==best);
        }
        return plan;
    }
}

// Provider-owned, explicitly projected preferences only. Never enumerate a configuration file.
public sealed record PreferencePart(string Plugin, string Version, string Json)
{
    public static bool Safe(string? json)
    {
        if(json is not {Length:>=2 and <=32768})return false;
        try
        {
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=5});
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)return false;
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in doc.RootElement.EnumerateObject())
            {
                if(keys.Count>=100 || !keys.Add(p.Name) || p.Name.Length is <1 or >64 ||
                   !p.Name.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))return false;
                string[] sensitive=["token","webhook","secret","pass","friend","character","account","address",
                    "credential","chat","url","contentid","channel","key","identity","name","auth","discord"];
                if(sensitive.Any(s=>p.Name.Contains(s,StringComparison.OrdinalIgnoreCase)))return false;
                if(p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)continue;
                if(p.Value.ValueKind==JsonValueKind.Number && p.Value.TryGetDouble(out var d)
                    && double.IsFinite(d) && Math.Abs(d)<=uint.MaxValue)continue;
                return false;
            }
            return keys.Count>0;
        }
        catch(JsonException){return false;}
    }
    [JsonIgnore] public bool Valid=>HubDirectory.Find(Plugin)!=null && System.Version.TryParse(Version,out _) && Safe(Json);
    public bool Compatible(string installed)=>Valid && Version==installed;
}

public sealed record RestorePoint(int Schema, string Label, long Created, PreferencePart[] Parts)
{
    [JsonIgnore] public bool Valid=>Schema==1 && Label is {Length:>0 and <=48} && !Label.Any(char.IsControl)
        && Created is >=1 and <=253402300799 && Parts is {Length:>0 and <=64} &&
        Parts.All(p=>p is {Valid:true}) && Parts.DistinctBy(x=>x.Plugin).Count()==Parts.Length;
    public string Portable()=>Valid?JsonSerializer.Serialize(this with{Label="Imported preferences"}):"";
    public static RestorePoint? Import(string? data)
    {
        if(data is not {Length:>0 and <=1048576})return null;
        try{return JsonSerializer.Deserialize<RestorePoint>(data) is {Valid:true} r?r:null;}
        catch(JsonException){return null;}
    }
}
