using System.Collections.Generic;
namespace KernelSiege
{
    // Preemptive Priority (the Warden tower): at every arrival the most crystals (highest priority) runs;
    // a more urgent arrival takes the CPU at once. Ties: earlier arrival, then lower ID.
    public sealed class PreemptivePriorityScheduler : IScheduler
    {
        public SchedulingAlgorithm Algorithm { get { return SchedulingAlgorithm.PriorityPreemptive; } }
        public SchedulerResult Run(IEnumerable<ProcessData> processes) { return SchedulerEngine.Run(processes, Algorithm); }
    }
}
