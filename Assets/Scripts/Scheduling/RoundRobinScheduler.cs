using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class RoundRobinScheduler : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.RoundRobin; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return SchedulerEngine.Run(processes, Algorithm); }
    }
}
