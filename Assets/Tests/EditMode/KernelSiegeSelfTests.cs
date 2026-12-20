using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// No external test dependency. Run from Unity's Kernel Siege menu or compile with the pure engine.
public static class KernelSiegeSelfTests
{
    static int assertions;
    static void Check(bool value,string label){assertions++;if(!value)throw new Exception("FAILED: "+label);}
    static void Near(double actual,double expected,string label){Check(Math.Abs(actual-expected)<0.000001,label+" expected "+expected+", got "+actual);}
    static void Reject(Action action,string label){bool failed=false;try{action();}catch(ArgumentException){failed=true;}Check(failed,label);}
    public static string Run()
    {
        assertions=0;
        double[] wt={6,4.75,3.5,7.75,6.75,8.5},tat={10.75,9.5,8.25,12.5,11.5,13.25},rt={6,4.75,2.25,7.75,2,5.75};   // RR: q=2; preemptive Priority: E1 0-2, E3 2-10, E4 10-13, E1 13-17, E2 17-19 (hand-checked)
        var proposal=WavePresets.Create(0);
        foreach(SchedulingAlgorithm algorithm in Enum.GetValues(typeof(SchedulingAlgorithm)))
        {
            var result=SchedulerFactory.Create(algorithm).Run(proposal);int a=(int)algorithm;
            Near(result.AverageWaitingTime,wt[a],algorithm+" WT");Near(result.AverageTurnaroundTime,tat[a],algorithm+" TAT");Near(result.AverageResponseTime,rt[a],algorithm+" RT");
            Check(result.Processes.Count==4,algorithm+" count");
            foreach(var p in result.Processes)
            {
                int service=result.Timeline.Where(s=>s.ProcessId==p.ProcessId).Sum(s=>s.EndTime-s.StartTime);
                Check(service==p.BurstTime,algorithm+" exact service");Check(p.WaitingTime>=0&&p.ResponseTime>=0,algorithm+" nonnegative metrics");
            }
            var idle=SchedulerFactory.Create(algorithm).Run(WavePresets.Create(5));
            Check(idle.Timeline.Count(s=>!s.ProcessId.HasValue)==2,algorithm+" initial and internal idle");Near(idle.AverageWaitingTime,0,algorithm+" idle wait");
            var single=SchedulerFactory.Create(algorithm).Run(new[]{new ProcessData(8,7,1,0)});
            Check(single.Processes[0].CompletionTime==8&&single.Processes[0].ResponseTime==0,algorithm+" boundary");
            var tied=SchedulerFactory.Create(algorithm).Run(WavePresets.Create(6));
            Check(string.Join(",",tied.Timeline.Select(x=>x.ProcessId.ToString()).ToArray())==(algorithm==SchedulingAlgorithm.RoundRobin?"1,2,3,1,2,3":"1,2,3"),algorithm+" tie order");
            var late=SchedulerFactory.Create(algorithm).Run(new[]{new ProcessData(1,1000000,1,1)});
            Check(late.Processes[0].CompletionTime==1000001,algorithm+" sparse arrival");
            var replay=ReplayFactory.FromSchedule(proposal,result,GameMode.CustomWaveLab);
            Check(replay.Turns.Last().Turn==19,algorithm+" replay end");
            Check(replay.Turns.Last().Enemies.All(x=>x.Status==EnemyStatus.Destroyed),algorithm+" replay completes");
        }
        Check(proposal[0].BurstTime==6&&proposal[0].ArrivalTime==0,"inputs unchanged");
        var srtf=SchedulerFactory.Create(SchedulingAlgorithm.SRTF).Run(proposal);
        Check(srtf.Timeline[0].EndTime==1&&srtf.Timeline[1].ProcessId==2,"SRTF preempts at t1");
        var pp=SchedulerFactory.Create(SchedulingAlgorithm.PriorityPreemptive).Run(proposal);
        Check(string.Join(" ",pp.Timeline.Select(s=>s.StartTime+"-"+s.EndTime+":"+s.ProcessId).ToArray())=="0-2:1 2-10:3 10-13:4 13-17:1 17-19:2","preemptive priority: E3 (3 crystals) takes the CPU from E1 at t2");
        var priority=SchedulerFactory.Create(SchedulingAlgorithm.Priority).Run(proposal);
        Check(priority.Timeline[0].EndTime==6&&priority.Timeline[1].ProcessId==3,"priority high number, nonpreemptive");
        Reject(()=>WaveValidator.CopyAndValidate(new ProcessData[0]),"empty rejected");
        Reject(()=>WaveValidator.CopyAndValidate(new[]{new ProcessData(1,-1,1,0)}),"negative arrival");
        Reject(()=>WaveValidator.CopyAndValidate(new[]{new ProcessData(1,0,31,0)}),"burst limit");
        Reject(()=>WaveValidator.CopyAndValidate(new[]{new ProcessData(1,0,1,4)}),"priority limit");
        Reject(()=>WaveValidator.CopyAndValidate(new[]{new ProcessData(1,0,1,0),new ProcessData(1,1,1,0)}),"duplicate IDs");
        Reject(()=>WaveValidator.CopyAndValidate(new[]{new ProcessData(1,int.MaxValue,1,0)}),"clock overflow rejected");
        var campaign=new CampaignSimulator();
        var noTowers=new List<TowerRuntimeState>();
        var lost=campaign.Run(new[]{new ProcessData(1,0,30,3)},noTowers,24,20);
        Check(!lost.Won&&lost.EscapedProcessIds.Count==1&&lost.Turns.Last().CrystalsRemaining==17,"escape steals crystals");
        Check(!lost.Turns.Last().Enemies[0].CompletionTime.HasValue,"escape has no CT");
        var zero=campaign.Run(new[]{new ProcessData(1,0,30,0)},noTowers,24,20);
        Check(zero.Won&&zero.Turns.Last().CrystalsRemaining==20,"zero priority escape costs zero");
        var placements=new List<TowerRuntimeState>{new TowerRuntimeState{TowerId=1,SlotIndex=0,Algorithm=SchedulingAlgorithm.FCFS},new TowerRuntimeState{TowerId=2,SlotIndex=1,Algorithm=SchedulingAlgorithm.SRTF},new TowerRuntimeState{TowerId=3,SlotIndex=2,Algorithm=SchedulingAlgorithm.Priority},new TowerRuntimeState{TowerId=4,SlotIndex=3,Algorithm=SchedulingAlgorithm.SJF}};
        var saved=campaign.Run(proposal,placements,24,1);
        foreach(var frame in saved.Turns)
        {
            var targeted=frame.Actions.Where(x=>x.TargetProcessId.HasValue).ToArray();
            Check(targeted.Select(x=>x.TargetProcessId.Value).Distinct().Count()==targeted.Length,"one CPU per enemy per turn");
            Check(frame.Enemies.All(x=>x.RemainingHP>=0),"no negative HP");
            foreach(var state in frame.Enemies.Where(x=>x.CompletionTime.HasValue))Check(state.FirstShotTime.HasValue&&state.CompletionTime.Value>state.FirstShotTime.Value,"campaign completion boundary");
        }
        Check(placements.All(x=>!x.LockedTargetId.HasValue),"campaign inputs unchanged");
        var again=campaign.Run(proposal,placements,24,1);
        Check(saved.Turns.Count==again.Turns.Count&&saved.Turns.Last().CrystalsRemaining==again.Turns.Last().CrystalsRemaining,"campaign deterministic");
        Check(saved.Turns[0].Enemies[0].RemainingHP==5,"deep copied snapshots");
        var sparse=campaign.Run(new[]{new ProcessData(1,1000000,30,3)},noTowers,24,20);
        Check(sparse.Turns.Count==25,"campaign idle jump stays compact");
        Reject(()=>campaign.Run(proposal,new List<TowerRuntimeState>{placements[0],placements[0]},24,1),"duplicate placement rejected");
        // Mode 1 trials: each trial must teach the behaviour promised in the proposal.
        string[] expectedWinners={"SJF,SRTF,RoundRobin","Priority","SRTF,RoundRobin,PriorityPreemptive","SRTF"};   // Round Robin also beats the convoy and the ambush (it preempts every 2 turns)
        for(int i=0;i<TrialCatalog.All.Length;i++)
        {
            var trial=TrialCatalog.All[i];
            var winners=Enum.GetValues(typeof(SchedulingAlgorithm)).Cast<SchedulingAlgorithm>().Where(a=>TrialCatalog.Run(trial,a).Won).Select(a=>a.ToString()).ToArray();
            Check(string.Join(",",winners)==expectedWinners[i],"trial "+trial.Number+" winners expected "+expectedWinners[i]+", got "+string.Join(",",winners));
        }
        Check(TrialCatalog.Run(TrialCatalog.All[0],SchedulingAlgorithm.FCFS).Vault.CrystalsLost==4,"convoy: four scouts breach under FCFS");
        Check(TrialCatalog.Run(TrialCatalog.All[1],SchedulingAlgorithm.SJF).Vault.Stolen[5]==4,"carrier steals 1 + 3");
        Check(TrialCatalog.Run(TrialCatalog.All[2],SchedulingAlgorithm.SRTF).Result.Timeline[1].ProcessId==2,"ambush: SRTF preempts for the drone");
        // Vault rule: in time  <=>  TAT <= turns to vault.
        foreach(SchedulingAlgorithm algorithm in Enum.GetValues(typeof(SchedulingAlgorithm)))
        {
            var r=SchedulerFactory.Create(algorithm).Run(proposal);var v=VaultRules.Evaluate(proposal,r,6);
            foreach(var p in r.Processes){var job=proposal.First(x=>x.Id==p.ProcessId);Check(v.Breached(p.ProcessId)==(p.TurnaroundTime>EnemyCatalog.TurnsToVault(job,6)),algorithm+" vault rule E"+p.ProcessId);}
            // Single-tower replay: one frame per time unit, exact HP bookkeeping, final frame complete.
            var replay=SingleTowerReplay.Build(proposal,r,12,GameMode.CustomWaveLab);
            Check(replay.Turns.Count==20,algorithm+" replay frames (19 units + final)");
            Check(replay.Turns.Last().Enemies.All(x=>x.Status==EnemyStatus.Destroyed&&x.RemainingHP==0),algorithm+" replay ends cleared");
            for(int t=0;t<19;t++)
            {
                var frame=replay.Turns[t];var shot=frame.Actions[0].TargetProcessId;
                Check(frame.Turn==t,algorithm+" frame turn");
                Check(shot==r.Timeline.First(s=>s.StartTime<=t&&t<s.EndTime).ProcessId,algorithm+" frame runner t"+t);
                Check(frame.Enemies.Count(x=>x.Status==EnemyStatus.Executing||(x.Status==EnemyStatus.Destroyed&&x.CompletionTime==t+1))<=1,algorithm+" one target per turn");
            }
            Check(replay.Turns.Last().CrystalsRemaining==VaultRules.Evaluate(proposal,r,12).CrystalsRemaining,algorithm+" replay crystals");
        }
        var gap=SingleTowerReplay.Build(new[]{new ProcessData(1,1000000,1,0)},SchedulerFactory.Create(SchedulingAlgorithm.FCFS).Run(new[]{new ProcessData(1,1000000,1,0)}),12,GameMode.CustomWaveLab);
        Check(gap.Turns.Count==3,"replay idle gap stays compact");
        Check(EnemyCatalog.Classify(new ProcessData(1,0,2,0))==EnemyPreset.Scout&&EnemyCatalog.Classify(new ProcessData(1,0,15,3))==EnemyPreset.Boss&&EnemyCatalog.TurnsToVault(new ProcessData(1,0,1,0),7)==4,"enemy catalog");
        TowerPromotionTests();
        assertions+=KernelSiegeRoundRobinTests.Run();
        assertions+=KernelSiegeAudioTests.Run();
        assertions+=KernelSiegeMissionTests.Run(MissionLoader.FromAssetsFile(MissionLoader.Mission1Path));
        assertions+=KernelSiegeMission2Tests.Run(MissionLoader.FromAssetsFile(MissionLoader.Mission2Path));
        assertions+=KernelSiegeMission3Tests.Run(MissionLoader.FromAssetsFile(MissionLoader.Mission3Path));
        assertions+=KernelSiegeMenuTests.Run();
        assertions+=KernelSiegeCampaignThemeTests.Run();
        assertions+=KernelSiegeMissionSelectTests.Run();
        assertions+=KernelSiegeWaveIntelTests.Run();
        return "PASS: "+assertions+" assertions covering four schedulers, metrics, replay, validation, determinism, campaign, trials, vault rule, tower promotion Mission 1 (data, simulation, convoy lesson), Missions 2 and 3 (roads, preemption, balance), the main menu (data file, layout, fonts) and the campaign theme (data file, keys, briefing layout, fonts, intro clouds) and mission select (mission list, best results, key-art scene, fly-down, layout and text fit) and wave intel (facts per road, first arrival, timeline lanes, layout and text fit).";
    }

    // Tower promotion is visual only: completed (destroyed) processes per tower are counted from the replay,
    // escaped ones never count, and the tier is 2 from the frame of the UpgradeThreshold-th completion on.
    static void TowerPromotionTests()
    {
        Check(GameRules.UpgradeThreshold==10,"promotion threshold is 10");
        Check(TowerPromotion.Tier(0)==1&&TowerPromotion.Tier(9)==1&&TowerPromotion.Tier(10)==2&&TowerPromotion.Tier(25)==2,"promotion tier rule 9 -> 1, 10 -> 2");
        Check(TowerPromotion.CompletedTimeline(null,1).Length==0&&TowerPromotion.CompletedAt(new SimulationReplay(),1,5)==0,"promotion empty replay");

        // Hand-made replay: credit goes to the tower that fired the kill shot; an escaped enemy never counts.
        var R=EnemyStatus.Ready;var D=EnemyStatus.Destroyed;var X=EnemyStatus.Escaped;
        var hand=new SimulationReplay();
        hand.Turns.Add(PromotionFrame(0,new[]{R,R,R,R},1,2,2,3));        // T1 -> E2, T2 -> E3
        hand.Turns.Add(PromotionFrame(1,new[]{D,D,R,R},1,1,2,2));        // T1 kills E1, T2 kills E2 (hit by T1 before)
        hand.Turns.Add(PromotionFrame(2,new[]{D,D,X,D},1,4));            // E3 escapes (last hit by T2), T1 kills E4
        hand.Turns.Add(PromotionFrame(3,new[]{D,D,X,D}));                // nothing new: no double counting
        Check(TowerPromotion.CompletedTimeline(hand,1).SequenceEqual(new[]{0,1,2,2}),"promotion count tower 1 per frame");
        Check(TowerPromotion.CompletedTimeline(hand,2).SequenceEqual(new[]{0,1,1,1}),"promotion count tower 2 (kill shot wins, escaped not counted)");
        Check(TowerPromotion.CompletedAt(hand,1,-1)==0&&TowerPromotion.CompletedAt(hand,1,99)==2,"promotion count clamps frame index");

        // 12 one-HP tasks at t=0 under FCFS: one completion per turn, promoted exactly at the 10th (frame 9).
        var twelve=Enumerable.Range(1,12).Select(i=>new ProcessData(i,0,1,0)).ToArray();
        var fcfs=SingleTowerReplay.Build(twelve,SchedulerFactory.Create(SchedulingAlgorithm.FCFS).Run(twelve),12,GameMode.CustomWaveLab);
        var line=TowerPromotion.CompletedTimeline(fcfs,1);
        for(int t=0;t<12;t++)Check(line[t]==t+1,"promotion one completion per turn t"+t);
        Check(TowerPromotion.PromotionFrame(fcfs,1)==9,"promotion at the 10th completion");
        Check(TowerPromotion.Tier(line[8])==1&&TowerPromotion.Tier(line[9])==2,"stepping back before the 10th kill shows tier 1");
        Check(TowerPromotion.CompletedTimeline(fcfs,2).All(c=>c==0),"promotion: other tower ids get nothing");

        // Mixed wave (the Lab "Tower promotion" scenario) under every algorithm: visual only, results unchanged.
        var mixed=new[]{new ProcessData(1,0,2,0),new ProcessData(2,0,1,0),new ProcessData(3,1,3,1),new ProcessData(4,1,1,0),new ProcessData(5,2,2,0),new ProcessData(6,3,1,2),
            new ProcessData(7,4,2,0),new ProcessData(8,5,1,0),new ProcessData(9,6,3,1),new ProcessData(10,7,1,0),new ProcessData(11,8,2,3),new ProcessData(12,9,1,0)};
        foreach(SchedulingAlgorithm algorithm in Enum.GetValues(typeof(SchedulingAlgorithm)))
        {
            var before=SchedulerFactory.Create(algorithm).Run(mixed);
            var replay=SingleTowerReplay.Build(mixed,before,12,GameMode.CustomWaveLab);
            string frames=string.Join(";",replay.Turns.Select(f=>f.Turn+":"+string.Join(",",f.Enemies.Select(e=>e.ProcessId+"/"+e.RemainingHP+"/"+e.Status).ToArray())).ToArray());
            var counts=TowerPromotion.CompletedTimeline(replay,1);
            int at=TowerPromotion.PromotionFrame(replay,1);
            Check(counts.Last()==12,algorithm+" promotion counts all 12 completions");
            Check(at>0&&counts[at]==10&&counts[at-1]==9,algorithm+" promotion frame = 10th completion");
            Check(replay.Turns[at].Enemies.Count(e=>e.Status==EnemyStatus.Destroyed&&e.CompletionTime<=replay.Turns[at].Turn+1)==10,algorithm+" promotion frame matches the replay's destroyed count");
            for(int i=1;i<counts.Length;i++)Check(counts[i]-counts[i-1]<=1,algorithm+" at most one completion per turn (1 damage per turn)");
            var after=SchedulerFactory.Create(algorithm).Run(mixed);
            Check(Math.Abs(before.AverageWaitingTime-after.AverageWaitingTime)<1e-9&&Math.Abs(before.AverageTurnaroundTime-after.AverageTurnaroundTime)<1e-9&&Math.Abs(before.AverageResponseTime-after.AverageResponseTime)<1e-9,algorithm+" metrics unchanged by promotion");
            Check(string.Join(";",replay.Turns.Select(f=>f.Turn+":"+string.Join(",",f.Enemies.Select(e=>e.ProcessId+"/"+e.RemainingHP+"/"+e.Status).ToArray())).ToArray())==frames,algorithm+" promotion does not change the replay");
        }

        // Campaign replay with two towers: per-tower counts add up to the destroyed enemies; escaped ones never count.
        var camp=new CampaignSimulator().Run(WavePresets.Create(0),new[]{new TowerRuntimeState{TowerId=1,Algorithm=SchedulingAlgorithm.FCFS,SlotIndex=0},new TowerRuntimeState{TowerId=2,Algorithm=SchedulingAlgorithm.SJF,SlotIndex=3}},12,0);
        int destroyed=camp.Turns.Last().Enemies.Count(e=>e.Status==EnemyStatus.Destroyed);
        Check(TowerPromotion.CompletedTimeline(camp,1).Last()+TowerPromotion.CompletedTimeline(camp,2).Last()==destroyed,"campaign promotion counts = destroyed (escaped excluded)");
    }

    static TurnSnapshot PromotionFrame(int turn,EnemyStatus[] status,params int[] shots)
    {
        var f=new TurnSnapshot{Turn=turn};
        for(int i=0;i<status.Length;i++)f.Enemies.Add(new EnemyRuntimeState{ProcessId=i+1,Status=status[i]});
        for(int i=0;i+1<shots.Length;i+=2)f.Actions.Add(new TowerAction{TowerId=shots[i],TargetProcessId=shots[i+1]});
        return f;
    }
}
