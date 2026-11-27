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
        double[] wt={6,4.75,3.5,7.75},tat={10.75,9.5,8.25,12.5},rt={6,4.75,2.25,7.75};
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
            Check(string.Join(",",tied.Timeline.Select(x=>x.ProcessId.ToString()).ToArray())=="1,2,3",algorithm+" tie order");
            var late=SchedulerFactory.Create(algorithm).Run(new[]{new ProcessData(1,1000000,1,1)});
            Check(late.Processes[0].CompletionTime==1000001,algorithm+" sparse arrival");
            var replay=ReplayFactory.FromSchedule(proposal,result,GameMode.CustomWaveLab);
            Check(replay.Turns.Last().Turn==19,algorithm+" replay end");
            Check(replay.Turns.Last().Enemies.All(x=>x.Status==EnemyStatus.Destroyed),algorithm+" replay completes");
        }
        Check(proposal[0].BurstTime==6&&proposal[0].ArrivalTime==0,"inputs unchanged");
        var srtf=SchedulerFactory.Create(SchedulingAlgorithm.SRTF).Run(proposal);
        Check(srtf.Timeline[0].EndTime==1&&srtf.Timeline[1].ProcessId==2,"SRTF preempts at t1");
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
        return "PASS: "+assertions+" assertions covering four schedulers, metrics, replay, validation, determinism and campaign.";
    }
}
