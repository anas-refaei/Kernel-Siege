using System;
namespace KernelSiege
{
    public static class SchedulerFactory
    {
        public static IScheduler Create(SchedulingAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case SchedulingAlgorithm.FCFS: return new FCFSAdapter();
                case SchedulingAlgorithm.SJF: return new SJFScheduler();
                case SchedulingAlgorithm.SRTF: return new SRTFScheduler();
                case SchedulingAlgorithm.Priority: return new PriorityScheduler();
                default: throw new ArgumentOutOfRangeException("algorithm");
            }
        }
    }
}
