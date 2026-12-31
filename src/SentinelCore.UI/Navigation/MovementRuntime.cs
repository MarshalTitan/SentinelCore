using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using static Dalamud.Game.ClientState.Conditions.ConditionFlag;

namespace SentinelCore.Navigation;

internal sealed class MovementRuntime(ICondition conditions, IObjectTable objects, IClientState client,
    IFramework framework, IKeyState keys, IGamepadState pad, IPlayerState player)
{
    private long nextBuff;
    private const uint SprintId=4, PelotonId=7557;
    private static readonly int[] MovementKeys=[0x57,0x41,0x53,0x44,0x51,0x45];
    private static readonly Dalamud.Game.ClientState.Conditions.ConditionFlag[] Holds=[
        Occupied, OccupiedInEvent, OccupiedInQuestEvent, OccupiedInCutSceneEvent, Casting,
        BetweenAreas, BetweenAreas51, LoggingOut, WatchingCutscene, Gathering, Crafting,
        ExecutingCraftingAction, ExecutingGatheringAction, Fishing, Unconscious, InCombat,
        MountOrOrnamentTransition, Mounting, BeingMoved, UsingChocoboTaxi, OccupiedSummoningBell];
    internal bool Manual
    {
        get
        {
            if (!framework.IsInFrameworkUpdateThread || !client.IsLoggedIn) return false;
            foreach (int key in MovementKeys) if (keys.IsVirtualKeyValid(key) && keys[key]) return true;
            return pad.LeftStick.LengthSquared() > 18*18;
        }
    }
    internal bool Restricted => !framework.IsInFrameworkUpdateThread || !client.IsLoggedIn ||
        objects.LocalPlayer is not { IsDead:false, IsCasting:false } || conditions.Any(Holds);

    // Call only after the movement owner and caller-specific MTR path have been confirmed.
    internal unsafe string Buff(MtrPreferences travel, MovementPreferences policy, float remaining, long now)
    {
        if (now<nextBuff || remaining<Math.Min(policy.SprintDistance,policy.PelotonDistance)) return "";
        nextBuff=now+750;
        if (!policy.Enabled || Restricted || Manual || client.IsPvP || !player.IsLoaded ||
            conditions[Mounted] || conditions[InFlight] || conditions[Swimming] || conditions[Diving] ||
            conditions[BoundByDuty] || conditions[BoundByDuty56] || conditions[BoundByDuty95] ||
            conditions[Stealthed] || conditions[CarryingObject] || conditions[Transformed] ||
            objects.LocalPlayer is not {} actor) return "";
        bool jog=false;
        foreach (var status in actor.StatusList)
        {
            if (status.StatusId is 50 or 481 or 1342 or 1548 or 1938 or 4520 or 1199 or 1985) return "";
            jog |= status.StatusId==4209;
        }
        var am=ActionManager.Instance();
        if (am==null || am->AnimationLock>0 || am->ActionQueued) return "";
        var chosen=TravelPolicy.Choose(policy,new(remaining,true,true,false,false,false,jog,false,
            travel.UseSprint!=false && policy.AutomaticSprint && !policy.ReserveSprint &&
                am->GetActionStatus(ActionType.GeneralAction,SprintId)==0,
            policy.AutomaticPeloton && player.ClassJob.RowId is 5 or 23 or 31 or 38 &&
                am->GetActionStatus(ActionType.Action,PelotonId)==0));
        if (chosen==TravelBuff.None) return "";
        if (!MtrLease.TryBuff(now)) return "";
        bool sprint=chosen==TravelBuff.Sprint;
        bool accepted=sprint ? am->UseAction(ActionType.GeneralAction,SprintId) :
            am->UseAction(ActionType.Action,PelotonId);
        nextBuff=now+(accepted ? 3500 : 2000);
        return accepted ? (sprint ? "SprintRequested" : "PelotonRequested") : "BuffRejected";
    }
}

public sealed partial class MtrNavigation
{
    public MovementPreferences Optimization { get; private set; } = new();
    public MtrPreferences TravelPreferences => preferences;
    private MovementRuntime? runtime;
    private readonly PathProgress tracker=new();
    private long routeSequence,nextManual,nextAbility;
    private int recoveries;
    private string decision="";
    private float? pathDistance;
    private bool input;

    private bool ManualInput(long now)
    {
        if (previewOnly || runtime==null || !Optimization.RespectManual) return false;
        if (now<nextManual) return input;
        nextManual=now+40;
        try { input=runtime.Manual; }
        catch { input=false; }
        return input;
    }

    private string MotionState => Paused?"Paused":IsRecovering?"Recovering":stopping!=null?"Stopping":
        route==null ? reserved?"Reserved":"Idle" : finding?"Planning":moving?"Navigating":"Awaiting acknowledgement";

    private void Track(long now, System.Numerics.Vector3 current, float d)
    {
        var prefs=Optimization;
        if (!prefs.Enabled || route==null) return;
        bool restricted=false;
        try { restricted=runtime?.Restricted==true; } catch { restricted=true; }
        bool hold=finding || restricted;
        var issue=tracker.Sample(now,current,d,hold);
        if (hold) { if (restricted) lastProgress=now; return; }
        if (issue!=MotionIssue.None && prefs.StuckRecovery && route.Replay && !finding)
        {
            Report(issue.ToString());
            Recover(issue==MotionIssue.Stalled ? "Route stalled" : "No progress towards destination", stalled:true);
            return;
        }
        if (now>=nextAbility && now-started>=750 && moving && route.Mode=="Ground" && runtime!=null &&
            lease.Held && !Paused && (prefs.AutomaticSprint || prefs.AutomaticPeloton))
        {
            try
            {
                nextAbility=now+750;
                if (Read<bool>("IsPathingForCaller"))
                {
                    var code=runtime.Buff(preferences,prefs,d,now);
                    if (code.Length!=0) Report(code);
                }
            }
            catch { /* optional ability services must not stop a verified route */ }
        }
    }
}
