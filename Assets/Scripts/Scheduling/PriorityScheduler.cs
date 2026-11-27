using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class PriorityScheduler : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.Priority; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return SchedulerEngine.Run(processes,Algorithm); }
    }
}
