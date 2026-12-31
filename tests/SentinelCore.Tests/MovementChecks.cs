using SentinelCore.Navigation;
using System.Numerics;
using System.Text.Json;

internal static class MovementChecks
{
    public static void Run()
    {
        int count=0;
        void Test(bool ok,string label) { if (!ok) throw new Exception(label); count++; }
        var old=JsonSerializer.Deserialize<MtrPreferences>("""{"MaximumCost":0,"UseSprint":false}""")!;
        var p=old.Effective("SentinelTrain");
        Test(!p.ShowMonitor && p.Enabled && old.MaximumCost==0 && old.UseSprint==false,"migration");
        old.Overrides["SentinelTrain"]=p with { SprintDistance=50000,MountDistance=-1 };
        var profile=JsonSerializer.Deserialize<MtrPreferences>(JsonSerializer.Serialize(old))!;
        Test(profile.Effective("SentinelTrain") is {SprintDistance:500,MountDistance:3},"bounds");
        Test(profile.Effective("SentinelLeves")==p,"plugin scope");
        var foot=new BuffConditions(27,true,true,false,false,false,false,false,true,true);
        Test(TravelPolicy.Choose(p,foot)==TravelBuff.Sprint,"sprint");
        Test(TravelPolicy.Choose(p with {ReserveSprint=true},foot)==TravelBuff.Peloton,"reserve");
        Test(TravelPolicy.Choose(p,foot with {Jog=true,PelotonReady=false})==TravelBuff.None,"jog");
        foreach(var state in new[]{foot with {Distance=2},foot with {Distance=float.NaN},foot with {Blocked=true},
            foot with {Moving=false},foot with {Owned=false},foot with {MountOrTeleportPending=true},
            foot with {Sprint=true},foot with {Peloton=true},foot with {SprintReady=false,PelotonReady=false}})
            Test(TravelPolicy.Choose(p,state)==TravelBuff.None,"restricted");
        Test(TravelPolicy.Choose(p with {Enabled=false},foot)==TravelBuff.None,"disabled");
        Test(!p.ShouldMount(6,false) && p.ShouldMount(90,true),"mount threshold");
        Test(!(p with {ResumeAfterInteraction=false}).ShouldMount(80,true,false,true),"interaction");
        double air=TravelPolicy.Estimate(130,true,true,p);
        Test(!TravelPolicy.PreferTeleport(p,air,3,7,100,800,2000,1000),"keep flight");
        Test(TravelPolicy.PreferTeleport(p,90,3,7,100,800,2000,1000),"valid teleport");
        Test(!TravelPolicy.PreferTeleport(p,90,3,7,100,99,2000,1000) &&
             !TravelPolicy.PreferTeleport(p,90,3,7,100,800,1000,1000),"limits");
        var noStall=p with {StuckRecovery=false};
        Test(!TravelPolicy.CanReplay(noStall,old,true,true,0),"late stalled route respects opt-out");
        Test(TravelPolicy.CanReplay(noStall,old,true,false,0),"separate path failure retry");
        Test(!TravelPolicy.CanReplay(p with {PathRecovery=false},old,true,true,0),"path recovery off");
        Test(!TravelPolicy.CanReplay(p,old,false,true,0),"no specialist path replay");
        Test(TravelPolicy.CanReplay(p,old,true,true,1),"permitted second retry");
        Test(!TravelPolicy.CanReplay(p,old,true,true,2),"cap includes both fault classes");
        Test(!TravelPolicy.CanReplay(p,old with {AutomaticRecovery=false},true,true,0),"honor legacy opt-out");
        var track=new PathProgress();
        foreach(int fps in new[]{10,17,30,60,144})
        {
            track.Reset(0,Vector3.Zero,120);
            for(int f=1;f<=fps*14;f++)
                Test(track.Sample(f*1000/fps,new(f*6f/fps,0,0),120-f*6f/fps,false)==MotionIssue.None,"normal");
            Test(Math.Abs(track.Speed-6)<.1,"speed estimate");
        }
        track.Reset(0,Vector3.Zero,35);
        MotionIssue issue=default;
        for(int i=1;i<=18;i++) issue=track.Sample(i*500,Vector3.Zero,35,false);
        Test(issue==MotionIssue.Stalled,"stationary");
        for(int i=19;i<=60;i++) Test(track.Sample(i*500,Vector3.Zero,35,true)==MotionIssue.None,"crafting hold");
        Test(track.Sample(32000,new(500,0,0),100,false)==MotionIssue.None && track.Speed==0,"zone discontinuity");
        track.Reset(0,Vector3.Zero,45);
        for(int i=1;i<=25;i++) issue=track.Sample(i*500,new(i%2*2,0,0),45,false);
        Test(issue==MotionIssue.LoopDetected,"loop");
        track.Reset(0,Vector3.Zero,2);
        for(int i=1;i<=15;i++) issue=track.Sample(i*500,new(i,0,0),i+2,false);
        Test(issue==MotionIssue.Overshoot,"overshoot");
        using (var lease=new MtrLease("SentinelTest",40))
            Test(lease.Acquire() && MtrLease.TryBuff(5000) && !MtrLease.TryBuff(5001),"cross-plugin request interval");
        Console.WriteLine($"PASS {count} movement policy and simulated route samples");
    }
}
