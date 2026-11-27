using System.Collections.Generic;

// All time intervals include StartTime and exclude EndTime: [start, end).
public class ExecutionSegment
{
    // A null process ID means the CPU is idle.
    public int? ProcessId { get; private set; }
    public int StartTime { get; private set; }
    public int EndTime { get; private set; }

    public ExecutionSegment(int? processId, int startTime, int endTime)
    {
        ProcessId = processId;
        StartTime = startTime;
        EndTime = endTime;
    }
}

public class ProcessResult
{
    public int ProcessId { get; private set; }
    public int ArrivalTime { get; private set; }
    public int BurstTime { get; private set; }
    public int FirstStartTime { get; private set; }
    public int CompletionTime { get; private set; }
    public int TurnaroundTime { get { return CompletionTime - ArrivalTime; } }
    public int WaitingTime { get { return TurnaroundTime - BurstTime; } }
    public int ResponseTime { get { return FirstStartTime - ArrivalTime; } }

    public ProcessResult(ProcessData process, int firstStartTime, int completionTime)
    {
        ProcessId = process.Id;
        ArrivalTime = process.ArrivalTime;
        BurstTime = process.BurstTime;
        FirstStartTime = firstStartTime;
        CompletionTime = completionTime;
    }
}

public class SchedulerResult
{
    public IReadOnlyList<ProcessResult> Processes { get; private set; }
    public IReadOnlyList<ExecutionSegment> Timeline { get; private set; }
    public double AverageWaitingTime { get; private set; }
    public double AverageTurnaroundTime { get; private set; }
    public double AverageResponseTime { get; private set; }

    public SchedulerResult(List<ProcessResult> processes, List<ExecutionSegment> timeline)
    {
        Processes = new List<ProcessResult>(processes).AsReadOnly();
        Timeline = new List<ExecutionSegment>(timeline).AsReadOnly();
        if (Processes.Count == 0) return;

        foreach (ProcessResult process in Processes)
        {
            AverageWaitingTime += process.WaitingTime;
            AverageTurnaroundTime += process.TurnaroundTime;
            AverageResponseTime += process.ResponseTime;
        }
        AverageWaitingTime /= Processes.Count;
        AverageTurnaroundTime /= Processes.Count;
        AverageResponseTime /= Processes.Count;
    }
}
