using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// Round Robin (Carousel tower), quantum 2. Called from KernelSiegeSelfTests.Run.
// The proposal example worked out by hand (E1 0/6, E2 1/2, E3 2/8, E4 3/3; arrival/burst):
//   0-2 E1 | 2-4 E2 | 4-6 E3 | 6-8 E1 | 8-10 E4 | 10-12 E3 | 12-14 E1 | 14-15 E4 | 15-19 E3
//   CT  E1 14, E2 4, E3 19, E4 15   ->  avg TAT 11.50, WT 6.75, RT 2.00
public static class KernelSiegeRoundRobinTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: " + label); }
    static void Near(double a, double e, string label) { Check(Math.Abs(a - e) < 1e-6, label + " expected " + e + ", got " + a); }
    static SchedulerResult RR(params ProcessData[] wave) { return SchedulerFactory.Create(SchedulingAlgorithm.RoundRobin).Run(wave); }
    static string Gantt(SchedulerResult r) { return string.Join(" ", r.Timeline.Select(s => s.StartTime + "-" + s.EndTime + ":" + (s.ProcessId.HasValue ? "E" + s.ProcessId : "idle")).ToArray()); }

    public static int Run()
    {
        assertions = 0;
        Check(GameRules.RoundRobinQuantum == 2, "quantum is 2");
        Check(SchedulerFactory.Create(SchedulingAlgorithm.RoundRobin).Algorithm == SchedulingAlgorithm.RoundRobin, "factory makes the Round Robin scheduler");
        Check(TowerInfo.Name(SchedulingAlgorithm.RoundRobin) == "Carousel" && TowerInfo.Preemptive(SchedulingAlgorithm.RoundRobin), "the Carousel is preemptive");

        // 1. The hand-checked proposal example.
        var p = RR(WavePresets.Create(0));
        Check(Gantt(p) == "0-2:E1 2-4:E2 4-6:E3 6-8:E1 8-10:E4 10-12:E3 12-14:E1 14-15:E4 15-19:E3", "proposal Gantt, got " + Gantt(p));
        int[] ct = { 14, 4, 19, 15 }, tat = { 14, 3, 17, 12 }, wt = { 8, 1, 9, 9 }, rt = { 0, 1, 2, 5 };
        for (int i = 0; i < 4; i++)
        {
            var e = p.Processes.First(x => x.ProcessId == i + 1);
            Check(e.CompletionTime == ct[i] && e.TurnaroundTime == tat[i] && e.WaitingTime == wt[i] && e.ResponseTime == rt[i],
                "proposal E" + (i + 1) + " CT/TAT/WT/RT expected " + ct[i] + "/" + tat[i] + "/" + wt[i] + "/" + rt[i] + ", got " + e.CompletionTime + "/" + e.TurnaroundTime + "/" + e.WaitingTime + "/" + e.ResponseTime);
        }
        Near(p.AverageTurnaroundTime, 11.5, "proposal avg TAT"); Near(p.AverageWaitingTime, 6.75, "proposal avg WT"); Near(p.AverageResponseTime, 2.0, "proposal avg RT");

        // 2. Arrival at the exact moment a quantum ends goes BEFORE the preempted process.
        //    E1 0/4, E2 2/1: at t=2 E1's quantum ends and E2 arrives -> E2 runs first.
        Check(Gantt(RR(new ProcessData(1, 0, 4, 0), new ProcessData(2, 2, 1, 0))) == "0-2:E1 2-3:E2 3-5:E1", "arrival at quantum end goes first");
        // 3. Alone in the queue: the process keeps the CPU, no switch, one merged segment.
        var alone = RR(new ProcessData(1, 0, 7, 0));
        Check(Gantt(alone) == "0-7:E1" && alone.Processes[0].ResponseTime == 0, "a lone process runs to the end");
        // 4. A process shorter than the quantum gives the CPU back early (no waste).
        Check(Gantt(RR(new ProcessData(1, 0, 1, 0), new ProcessData(2, 0, 3, 0))) == "0-1:E1 1-4:E2", "short burst releases early");
        // 5. Idle gap: time jumps to the next arrival.
        Check(Gantt(RR(new ProcessData(1, 2, 2, 0), new ProcessData(2, 10, 3, 1))) == "0-2:idle 2-4:E1 4-10:idle 10-13:E2", "idle gaps");
        // 6. Equal arrivals: lower ID first, then they alternate in quanta.
        Check(Gantt(RR(WavePresets.Create(6))) == "0-2:E1 2-4:E2 4-6:E3 6-7:E1 7-8:E2 8-9:E3", "equal arrivals alternate by ID");
        // 7. Priority (crystals) is ignored: a carrier waits its turn like everyone else.
        Check(Gantt(RR(new ProcessData(1, 0, 3, 0), new ProcessData(2, 0, 3, 3))) == "0-2:E1 2-4:E2 4-5:E1 5-6:E2", "Round Robin ignores priority");

        // 8. Invariants over many random waves: exact service, no overlap, at most q turns per slice when others wait,
        //    response time never later than (number of processes ahead) * q, and the result is deterministic.
        var rng = new Random(7);
        for (int k = 0; k < 400; k++)
        {
            int n = rng.Next(1, 16);
            var wave = Enumerable.Range(1, n).Select(id => new ProcessData(id, rng.Next(0, 20), rng.Next(1, 12), rng.Next(0, 4))).ToArray();
            var r = RR(wave);
            foreach (var job in wave)
            {
                int service = r.Timeline.Where(s => s.ProcessId == job.Id).Sum(s => s.EndTime - s.StartTime);
                Check(service == job.BurstTime, "random " + k + ": exact service E" + job.Id);
                var res = r.Processes.First(x => x.ProcessId == job.Id);
                Check(res.WaitingTime >= 0 && res.ResponseTime >= 0 && res.ResponseTime <= (n - 1) * GameRules.RoundRobinQuantum, "random " + k + ": bounded response E" + job.Id);
            }
            for (int i = 1; i < r.Timeline.Count; i++) Check(r.Timeline[i].StartTime == r.Timeline[i - 1].EndTime, "random " + k + ": contiguous timeline");
            Check(Gantt(r) == Gantt(RR(wave)), "random " + k + ": deterministic");
            // the CPU is never idle while an arrived process still has work
            for (int t = 0; t < r.Timeline.Last().EndTime; t++)
            {
                var seg = r.Timeline.First(s => s.StartTime <= t && t < s.EndTime);
                if (!seg.ProcessId.HasValue) Check(!r.Processes.Any(x => x.ArrivalTime <= t && x.CompletionTime > t), "random " + k + ": no idle with work waiting t" + t);
            }
            // a slice longer than q only happens when nobody else was waiting
            foreach (var s in r.Timeline.Where(s => s.ProcessId.HasValue && s.EndTime - s.StartTime > GameRules.RoundRobinQuantum))
                for (int t = s.StartTime + GameRules.RoundRobinQuantum; t < s.EndTime; t += GameRules.RoundRobinQuantum)
                    Check(!r.Processes.Any(x => x.ProcessId != s.ProcessId && x.ArrivalTime <= t && x.CompletionTime > t), "random " + k + ": long slice only when alone");
            // QueueAt agrees with the timeline (running process and quantum left)
            int total = r.Timeline.Last().EndTime;
            for (int t = 0; t < total; t++)
            {
                int running, left;
                var queue = RoundRobin.QueueAt(wave, GameRules.RoundRobinQuantum, t, out running, out left);
                var seg = r.Timeline.First(s => s.StartTime <= t && t < s.EndTime);
                Check(seg.ProcessId.HasValue ? running == seg.ProcessId.Value : running == -1, "random " + k + ": QueueAt running t" + t);
                Check(running < 0 ? left == 0 : left >= 1 && left <= GameRules.RoundRobinQuantum, "random " + k + ": quantum left in range t" + t);
                Check(!queue.Contains(running) && queue.Distinct().Count() == queue.Length, "random " + k + ": queue excludes the runner t" + t);
                foreach (var id in queue) Check(wave.First(w => w.Id == id).ArrivalTime <= t, "random " + k + ": only arrived processes queue t" + t);
            }
        }

        // 9. QueueAt on the proposal example at t=4: E3 runs (quantum 2 left), queue E1, E4.
        int run4, left4;
        var q4 = RoundRobin.QueueAt(WavePresets.Create(0), 2, 4, out run4, out left4);
        Check(run4 == 3 && left4 == 2 && string.Join(",", q4.Select(x => x.ToString()).ToArray()) == "1,4", "proposal queue at t=4");
        var q5 = RoundRobin.QueueAt(WavePresets.Create(0), 2, 5, out run4, out left4);
        Check(run4 == 3 && left4 == 1, "proposal quantum left at t=5");

        // 10. Replay and vault rules work unchanged for Round Robin.
        var proposal = WavePresets.Create(0);
        var replay = SingleTowerReplay.Build(proposal, p, 12, GameMode.CustomWaveLab);
        Check(replay.Turns.Count == 20 && replay.Turns.Last().Enemies.All(x => x.Status == EnemyStatus.Destroyed), "Round Robin replay completes");
        for (int t = 0; t < 19; t++) Check(replay.Turns[t].Actions[0].TargetProcessId == p.Timeline.First(s => s.StartTime <= t && t < s.EndTime).ProcessId, "Round Robin replay runner t" + t);
        return assertions;
    }
}
