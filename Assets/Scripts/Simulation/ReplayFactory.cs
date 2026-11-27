using System;
using System.Collections.Generic;
namespace KernelSiege
{
    public static class ReplayFactory
    {
        public static SimulationReplay FromSchedule(IEnumerable<ProcessData> input,SchedulerResult result,GameMode mode)
        {
            var jobs=WaveValidator.CopyAndValidate(input); var states=new List<EnemyRuntimeState>();
            foreach(var p in jobs)states.Add(new EnemyRuntimeState{ProcessId=p.Id,RemainingHP=p.BurstTime,Status=EnemyStatus.NotArrived});
            var replay=new SimulationReplay{Mode=mode,Won=true};
            foreach(var segment in result.Timeline)
            {
                if(!segment.ProcessId.HasValue)
                {
                    replay.Turns.Add(Snapshot(segment.EndTime,states,new List<TowerAction>(),20));continue;
                }
                for(int t=segment.StartTime;t<segment.EndTime;t++)
                {
                    for(int i=0;i<jobs.Count;i++)
                    {
                        var s=states[i];var p=jobs[i];
                        if(p.ArrivalTime>t || s.RemainingHP==0)continue;
                        s.Status=EnemyStatus.Ready;s.PathTile=Math.Min(21,t-p.ArrivalTime);
                        if(p.Id==segment.ProcessId.Value)
                        {
                            if(!s.FirstShotTime.HasValue)s.FirstShotTime=t;
                            s.RemainingHP--;s.Status=s.RemainingHP==0?EnemyStatus.Destroyed:EnemyStatus.Executing;
                            if(s.RemainingHP==0)s.CompletionTime=t+1;
                        }
                    }
                    replay.Turns.Add(Snapshot(t+1,states,new List<TowerAction>{new TowerAction{TowerId=1,TargetProcessId=segment.ProcessId}},20));
                }
            }
            return replay;
        }
        public static TurnSnapshot Snapshot(int endTime,List<EnemyRuntimeState> states,List<TowerAction> actions,int crystals)
        {
            var snap=new TurnSnapshot{Turn=endTime,CrystalsRemaining=crystals};
            foreach(var s in states)snap.Enemies.Add(new EnemyRuntimeState{ProcessId=s.ProcessId,RemainingHP=s.RemainingHP,PathTile=s.PathTile,Status=s.Status,FirstShotTime=s.FirstShotTime,CompletionTime=s.CompletionTime});
            foreach(var a in actions)snap.Actions.Add(new TowerAction{TowerId=a.TowerId,TargetProcessId=a.TargetProcessId});
            return snap;
        }
    }
}
