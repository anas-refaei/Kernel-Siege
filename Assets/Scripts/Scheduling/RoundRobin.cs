using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // Round Robin with a time quantum (the Carousel tower). Preemptive, one CPU, 1 time unit = 1 turn.
    // Rules (checked by the self tests against the hand-calculated proposal example, q = 2):
    //  * The ready queue is FIFO. Processes join it in arrival order (ties: lower ID first).
    //  * The process at the front runs for min(quantum, remaining) turns.
    //  * When its quantum ends and it still has work left, every process that arrived up to and
    //    INCLUDING that moment joins the queue first; then the preempted process goes to the back.
    //  * If the queue is empty the preempted process simply keeps running (a new quantum, no switch).
    //  * Idle CPU: time jumps to the next arrival.
    public static class RoundRobin
    {
        public static SchedulerResult Run(List<ProcessData> jobs, int quantum)
        {
            var segments = new List<ExecutionSegment>();
            var trace = Simulate(jobs, quantum, segments, int.MaxValue, null);
            var results = new List<ProcessResult>();
            for (int j = 0; j < jobs.Count; j++) results.Add(new ProcessResult(jobs[j], trace.First[j], trace.End[j]));
            results.Sort((a, b) => a.ProcessId.CompareTo(b.ProcessId));
            return new SchedulerResult(results, segments);
        }

        // The ready queue (process IDs, front first) at the START of time unit t, running process excluded,
        // plus how many turns are left in the running process's quantum (0 when the CPU is idle).
        // Used by the 3D playback's ready-queue panel and the Carousel's quantum pips.
        public static int[] QueueAt(IEnumerable<ProcessData> wave, int quantum, int t, out int runningId, out int quantumLeft)
        {
            var jobs = wave.OrderBy(p => p.ArrivalTime).ThenBy(p => p.Id).ToList();
            var snap = new Snapshot();
            Simulate(jobs, quantum, null, t, snap);
            runningId = snap.Running; quantumLeft = snap.QuantumLeft;
            return snap.Queue.ToArray();
        }

        sealed class Trace { public int[] First, End; }
        sealed class Snapshot { public int Running = -1, QuantumLeft; public List<int> Queue = new List<int>(); }

        static Trace Simulate(List<ProcessData> jobs, int quantum, List<ExecutionSegment> segments, int stopAt, Snapshot snap)
        {
            if (quantum < 1) throw new ArgumentException("Quantum must be at least 1.");
            int n = jobs.Count;
            var order = Enumerable.Range(0, n).OrderBy(j => jobs[j].ArrivalTime).ThenBy(j => jobs[j].Id).ToArray();
            var remaining = new int[n]; var first = new int[n]; var end = new int[n];
            for (int j = 0; j < n; j++) { remaining[j] = jobs[j].BurstTime; first[j] = -1; }
            var queue = new Queue<int>();
            int next = 0, t = 0, done = 0, current = -1, used = 0;
            Action<int> admit = time => { while (next < n && jobs[order[next]].ArrivalTime <= time) queue.Enqueue(order[next++]); };
            while (done < n)
            {
                admit(t);
                if (current < 0)
                {
                    if (queue.Count == 0)
                    {
                        int arrival = jobs[order[next]].ArrivalTime;
                        if (snap != null && stopAt < arrival) { Fill(snap, jobs, queue, -1, 0); return null; }
                        if (segments != null) SchedulerEngine.Append(segments, null, t, arrival);
                        t = arrival; continue;
                    }
                    current = queue.Dequeue(); used = 0;
                    if (first[current] < 0) first[current] = t;
                }
                if (snap != null && t == stopAt) { Fill(snap, jobs, queue, current, quantum - used); return null; }
                // run one time unit
                if (segments != null) SchedulerEngine.Append(segments, jobs[current].Id, t, t + 1);
                remaining[current]--; used++; t = checked(t + 1);
                if (remaining[current] == 0) { end[current] = t; done++; current = -1; continue; }
                if (used == quantum)
                {
                    admit(t);                       // arrivals up to and including t go first
                    if (queue.Count > 0) { queue.Enqueue(current); current = -1; }
                    else used = 0;                  // nobody waiting: keep running, new quantum
                }
            }
            if (snap != null) { Fill(snap, jobs, queue, -1, 0); return null; }
            return new Trace { First = first, End = end };
        }

        static void Fill(Snapshot snap, List<ProcessData> jobs, Queue<int> queue, int current, int left)
        {
            snap.Running = current >= 0 ? jobs[current].Id : -1;
            snap.QuantumLeft = current >= 0 ? left : 0;
            snap.Queue = queue.Select(j => jobs[j].Id).ToList();
        }
    }
}
