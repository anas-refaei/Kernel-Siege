using System;
using System.Collections.Generic;

// Pure C#: scheduling does not depend on Unity objects, frames, or animation.
public static class FCFSScheduler
{
    public static SchedulerResult Run(IEnumerable<ProcessData> processes)
    {
        if (processes == null) throw new ArgumentNullException("processes");

        var ordered = new List<ProcessData>();
        var ids = new HashSet<int>();
        foreach (ProcessData process in processes)
        {
            if (process == null) throw new ArgumentException("A process cannot be null.", "processes");
            if (process.Id < 1 || !ids.Add(process.Id))
                throw new ArgumentException("Process IDs must be positive and unique.", "processes");
            if (process.ArrivalTime < 0)
                throw new ArgumentException("Arrival time must be zero or greater.", "processes");
            if (process.BurstTime < 1 || process.BurstTime > 30)
                throw new ArgumentException("Burst time must be between 1 and 30.", "processes");
            if (process.Priority < 0 || process.Priority > 3)
                throw new ArgumentException("Priority must be between 0 and 3.", "processes");

            // Copy inputs so sorting and simulation never change the user's wave.
            ordered.Add(new ProcessData(process.Id, process.ArrivalTime, process.BurstTime, process.Priority));
        }
        if (ordered.Count < 1 || ordered.Count > 15)
            throw new ArgumentException("A wave must contain between 1 and 15 processes.", "processes");

        ordered.Sort((a, b) =>
        {
            int arrivalComparison = a.ArrivalTime.CompareTo(b.ArrivalTime);
            return arrivalComparison != 0 ? arrivalComparison : a.Id.CompareTo(b.Id);
        });

        var results = new List<ProcessResult>();
        var timeline = new List<ExecutionSegment>();
        int currentTime = 0;
        foreach (ProcessData process in ordered)
        {
            if (currentTime < process.ArrivalTime)
            {
                timeline.Add(new ExecutionSegment(null, currentTime, process.ArrivalTime));
                currentTime = process.ArrivalTime;
            }

            int startTime = currentTime;
            // Execution at t=0 with burst=1 completes at t=1, not t=0.
            currentTime = checked(startTime + process.BurstTime);
            timeline.Add(new ExecutionSegment(process.Id, startTime, currentTime));
            results.Add(new ProcessResult(process, startTime, currentTime));
        }
        return new SchedulerResult(results, timeline);
    }
}

