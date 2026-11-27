using System.Collections.Generic;
namespace KernelSiege
{
    public interface IScheduler
    {
        SchedulingAlgorithm Algorithm { get; }
        SchedulerResult Run(IEnumerable<ProcessData> processes);
    }
}

