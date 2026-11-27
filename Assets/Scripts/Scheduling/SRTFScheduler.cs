using System.Collections.Generic;
namespace KernelSiege
{
    public sealed class SRTFScheduler : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.SRTF; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return SchedulerEngine.Run(processes,Algorithm); }
    }
}
