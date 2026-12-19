using System;
using System.Collections.Generic;
namespace KernelSiege
{
    public static class SchedulerEngine
    {
        public static int Compare(ProcessData a, int remainingA, ProcessData b, int remainingB, SchedulingAlgorithm algorithm)
        {
            int c=0;
            switch(algorithm)
            {
                case SchedulingAlgorithm.SJF: c=a.BurstTime.CompareTo(b.BurstTime); break;
                case SchedulingAlgorithm.SRTF: c=remainingA.CompareTo(remainingB); break;
                case SchedulingAlgorithm.Priority: case SchedulingAlgorithm.PriorityPreemptive: c=b.Priority.CompareTo(a.Priority); break;
            }
            if(c==0) c=a.ArrivalTime.CompareTo(b.ArrivalTime);
            return c==0 ? a.Id.CompareTo(b.Id) : c;
        }
        public static SchedulerResult Run(IEnumerable<ProcessData> input, SchedulingAlgorithm algorithm)
        {
            if(!Enum.IsDefined(typeof(SchedulingAlgorithm),algorithm)) throw new ArgumentException("Unknown algorithm.");
            var jobs=WaveValidator.CopyAndValidate(input); int n=jobs.Count;
            if(algorithm==SchedulingAlgorithm.RoundRobin) return RoundRobin.Run(jobs,GameRules.RoundRobinQuantum);
            var remaining=new int[n]; var first=new int[n]; var end=new int[n];
            for(int j=0;j<n;j++){remaining[j]=jobs[j].BurstTime;first[j]=-1;}
            int t=0,done=0,locked=-1;var segments=new List<ExecutionSegment>();
            bool preemptive=algorithm==SchedulingAlgorithm.SRTF||algorithm==SchedulingAlgorithm.PriorityPreemptive;   // re-pick at every arrival
            while(done<n)
            {
                int selected=locked;
                if(preemptive || selected<0 || remaining[selected]==0)
                {
                    selected=-1;
                    for(int j=0;j<n;j++)
                        if(remaining[j]>0 && jobs[j].ArrivalTime<=t && (selected<0 || Compare(jobs[j],remaining[j],jobs[selected],remaining[selected],algorithm)<0)) selected=j;
                }
                if(selected<0)
                {
                    int next=int.MaxValue;
                    for(int j=0;j<n;j++) if(remaining[j]>0) next=Math.Min(next,jobs[j].ArrivalTime);
                    Append(segments,null,t,next);t=next;locked=-1;continue;
                }
                if(first[selected]<0) first[selected]=t;
                int duration=remaining[selected];
                if(preemptive)
                    for(int j=0;j<n;j++) if(remaining[j]>0 && jobs[j].ArrivalTime>t) duration=Math.Min(duration,jobs[j].ArrivalTime-t);
                int finish=checked(t+duration);Append(segments,jobs[selected].Id,t,finish);
                remaining[selected]-=duration;t=finish;locked=selected;
                if(remaining[selected]==0){end[selected]=t;done++;locked=-1;}
            }
            var results=new List<ProcessResult>();
            for(int j=0;j<n;j++)results.Add(new ProcessResult(jobs[j],first[j],end[j]));
            results.Sort((a,b)=>a.ProcessId.CompareTo(b.ProcessId));
            return new SchedulerResult(results,segments);
        }
        public static void Append(List<ExecutionSegment> timeline,int? id,int start,int end)
        {
            if(end<=start)return;
            if(timeline.Count>0){var last=timeline[timeline.Count-1];if(last.ProcessId==id && last.EndTime==start){timeline[timeline.Count-1]=new ExecutionSegment(id,last.StartTime,end);return;}}
            timeline.Add(new ExecutionSegment(id,start,end));
        }
    }
}
