using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class FCFSAdapter : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.FCFS; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return FCFSScheduler.Run(processes); }
    }
}
