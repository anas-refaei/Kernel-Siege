using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class SJFScheduler : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.SJF; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return SchedulerEngine.Run(processes,Algorithm); }
    }
}
