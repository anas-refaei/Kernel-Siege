using System;
using System.Collections.Generic;
namespace KernelSiege
{
    public static class WaveValidator
    {
        public static List<ProcessData> CopyAndValidate(IEnumerable<ProcessData> input)
        {
            if(input==null) throw new ArgumentNullException("input");
            var result=new List<ProcessData>(); var ids=new HashSet<int>();
            long maxArrival=0, totalBurst=0;
            foreach(var p in input)
            {
                if(p==null) throw new ArgumentException("An enemy row is missing.");
                if(p.Id<1 || !ids.Add(p.Id)) throw new ArgumentException("Enemy IDs must be positive and unique.");
                if(p.ArrivalTime<0) throw new ArgumentException("E"+p.Id+": arrival must be zero or greater.");
                if(p.BurstTime<1 || p.BurstTime>30) throw new ArgumentException("E"+p.Id+": HP must be 1 to 30.");
                if(p.Priority<0 || p.Priority>3) throw new ArgumentException("E"+p.Id+": priority must be 0 to 3.");
                result.Add(new ProcessData(p.Id,p.ArrivalTime,p.BurstTime,p.Priority));
                maxArrival=Math.Max(maxArrival,p.ArrivalTime); totalBurst+=p.BurstTime;
            }
            if(result.Count<1 || result.Count>15) throw new ArgumentException("A wave needs 1 to 15 enemies.");
            if(maxArrival+totalBurst+100>int.MaxValue) throw new ArgumentException("Arrival time is too large for the simulation clock.");
            return result;
        }
    }
}
