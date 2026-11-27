using System;
using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class CampaignSimulator : ICampaignSimulator
    {
        public const int RangeInTiles=6;
        public SimulationReplay Run(IReadOnlyList<ProcessData> wave,IReadOnlyList<TowerRuntimeState> placements,int pathTileCount,int targetCrystals)
        {
            var jobs=WaveValidator.CopyAndValidate(wave);
            if(pathTileCount<4 || pathTileCount>100)throw new ArgumentException("Path length must be 4 to 100 tiles.");
            if(targetCrystals<0 || targetCrystals>20)throw new ArgumentException("Crystal target must be 0 to 20.");
            if(placements==null || placements.Count>4)throw new ArgumentException("Use up to four towers.");
            var towers=new List<TowerRuntimeState>();var usedSlots=new HashSet<int>();var usedIds=new HashSet<int>();
            foreach(var tower in placements)
            {
                if(tower==null || tower.TowerId<1 || !usedIds.Add(tower.TowerId) || tower.SlotIndex<0 || tower.SlotIndex>3 || !usedSlots.Add(tower.SlotIndex) || !Enum.IsDefined(typeof(SchedulingAlgorithm),tower.Algorithm)) throw new ArgumentException("Tower IDs and slots must be unique and valid.");
                towers.Add(new TowerRuntimeState{TowerId=tower.TowerId,Algorithm=tower.Algorithm,SlotIndex=tower.SlotIndex});
            }
            towers.Sort((a,b)=>a.TowerId.CompareTo(b.TowerId));
            var states=new List<EnemyRuntimeState>();
            foreach(var p in jobs)states.Add(new EnemyRuntimeState{ProcessId=p.Id,RemainingHP=p.BurstTime,Status=EnemyStatus.NotArrived});
            var replay=new SimulationReplay{Mode=GameMode.DefenseCampaign};int t=0,finished=0,crystals=20;
            while(finished<jobs.Count)
            {
                bool active=false;int nextArrival=int.MaxValue;
                for(int j=0;j<jobs.Count;j++)
                {
                    var s=states[j];
                    if(s.Status==EnemyStatus.NotArrived && jobs[j].ArrivalTime<=t)s.Status=EnemyStatus.Ready;
                    if(s.Status==EnemyStatus.NotArrived)nextArrival=Math.Min(nextArrival,jobs[j].ArrivalTime);
                    if(s.Status==EnemyStatus.Ready || s.Status==EnemyStatus.Executing){s.Status=EnemyStatus.Ready;active=true;}
                }
                if(!active && nextArrival>t && nextArrival<int.MaxValue)
                {replay.Turns.Add(ReplayFactory.Snapshot(nextArrival,states,new List<TowerAction>(),crystals));t=nextArrival;continue;}
                var reserved=new HashSet<int>();var actions=new List<TowerAction>();
                foreach(var tower in towers)
                {
                    int best=-1;
                    if(tower.Algorithm!=SchedulingAlgorithm.SRTF && tower.LockedTargetId.HasValue)
                    {
                        for(int j=0;j<states.Count;j++)if(states[j].ProcessId==tower.LockedTargetId && Alive(states[j]))best=j;
                        if(best<0)tower.LockedTargetId=null;
                    }
                    if(best<0)
                        for(int j=0;j<jobs.Count;j++)if(Alive(states[j]) && !reserved.Contains(jobs[j].Id) && InRange(states[j],tower,pathTileCount) && (best<0 || SchedulerEngine.Compare(jobs[j],states[j].RemainingHP,jobs[best],states[best].RemainingHP,tower.Algorithm)<0))best=j;
                    if(best>=0 && !reserved.Contains(jobs[best].Id) && InRange(states[best],tower,pathTileCount))
                    {
                        var state=states[best];reserved.Add(state.ProcessId);tower.LockedTargetId=state.ProcessId;
                        if(!state.FirstShotTime.HasValue)state.FirstShotTime=t;
                        state.Status=EnemyStatus.Executing;state.RemainingHP--;
                        actions.Add(new TowerAction{TowerId=tower.TowerId,TargetProcessId=state.ProcessId});
                        if(state.RemainingHP==0){state.Status=EnemyStatus.Destroyed;state.CompletionTime=t+1;finished++;tower.LockedTargetId=null;}
                    }
                    else actions.Add(new TowerAction{TowerId=tower.TowerId});
                }
                foreach(var state in states)if(Alive(state))
                {
                    state.PathTile++;
                    if(state.PathTile>=pathTileCount)
                    {
                        state.Status=EnemyStatus.Escaped;finished++;replay.EscapedProcessIds.Add(state.ProcessId);
                        var p=jobs.Find(x=>x.Id==state.ProcessId);crystals=Math.Max(0,crystals-p.Priority);
                    }
                }
                replay.Turns.Add(ReplayFactory.Snapshot(t+1,states,actions,crystals));t++;
            }
            replay.Won=crystals>=targetCrystals;return replay;
        }
        static bool Alive(EnemyRuntimeState s){return s.Status==EnemyStatus.Ready || s.Status==EnemyStatus.Executing;}
        static bool InRange(EnemyRuntimeState s,TowerRuntimeState tower,int length)
        {int center=(int)Math.Round((tower.SlotIndex+1)*(length-1)/5.0);return Math.Abs(s.PathTile-center)<=RangeInTiles;}
    }
}
