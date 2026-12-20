using System;
using System.Collections.Generic;
namespace KernelSiege
{
    // Expands an exact single-CPU schedule into one snapshot per time unit for 3D playback.
    // Frame.Turn = t means "time unit [t, t+1)": positions are at the start of t, HP is after this unit's shot.
    // The 3D scene never computes time or damage; it only shows these frames.
    public static class SingleTowerReplay
    {
        public static SimulationReplay Build(IEnumerable<ProcessData> input, SchedulerResult result, int pathLength, GameMode mode)
        {
            var jobs = WaveValidator.CopyAndValidate(input);
            var vault = VaultRules.Evaluate(jobs, result, pathLength);
            var completion = new Dictionary<int, int>();
            var firstShot = new Dictionary<int, int>();
            foreach (var r in result.Processes) { completion[r.ProcessId] = r.CompletionTime; firstShot[r.ProcessId] = r.FirstStartTime; }

            int end = 0;
            foreach (var s in result.Timeline) end = Math.Max(end, s.EndTime);
            var service = new Dictionary<int, int>();
            foreach (var p in jobs) service[p.Id] = 0;

            var replay = new SimulationReplay { Mode = mode };
            int t = 0;
            while (t < end)
            {
                int? runner = RunnerAt(result.Timeline, t);
                bool anyoneOnBoard = false;
                int nextArrival = int.MaxValue;
                foreach (var p in jobs)
                {
                    if (p.ArrivalTime <= t && completion[p.Id] > t) anyoneOnBoard = true;
                    if (p.ArrivalTime > t) nextArrival = Math.Min(nextArrival, p.ArrivalTime);
                }

                var frame = new TurnSnapshot { Turn = t, CrystalsRemaining = VaultRules.CrystalsAt(vault, t) };
                foreach (var p in jobs)
                {
                    int done = service[p.Id] + (runner == p.Id ? 1 : 0);
                    var state = new EnemyRuntimeState { ProcessId = p.Id, RemainingHP = p.BurstTime - done };
                    if (p.ArrivalTime > t) state.Status = EnemyStatus.NotArrived;
                    else if (completion[p.Id] <= t) state.Status = EnemyStatus.Destroyed;
                    else if (state.RemainingHP == 0) state.Status = EnemyStatus.Destroyed;   // killed during this unit
                    else state.Status = runner == p.Id ? EnemyStatus.Executing : EnemyStatus.Ready;
                    if (p.ArrivalTime <= t)
                        state.PathTile = (int)Math.Min(pathLength, (long)(t - p.ArrivalTime) * EnemyCatalog.Speed(p));
                    if (firstShot[p.Id] <= t) state.FirstShotTime = firstShot[p.Id];
                    if (completion[p.Id] <= t + 1) state.CompletionTime = completion[p.Id];
                    frame.Enemies.Add(state);
                }
                frame.Actions.Add(new TowerAction { TowerId = 1, TargetProcessId = runner });
                replay.Turns.Add(frame);
                if (runner.HasValue) service[runner.Value]++;

                // Idle with an empty board: jump straight to the next arrival (keeps huge gaps compact).
                if (!runner.HasValue && !anyoneOnBoard && nextArrival != int.MaxValue && nextArrival > t + 1) t = nextArrival;
                else t++;
            }

            var final = new TurnSnapshot { Turn = end, CrystalsRemaining = vault.CrystalsRemaining };
            foreach (var p in jobs)
                final.Enemies.Add(new EnemyRuntimeState
                {
                    ProcessId = p.Id, RemainingHP = 0, Status = EnemyStatus.Destroyed,
                    PathTile = (int)Math.Min(pathLength, (long)(completion[p.Id] - 1 - p.ArrivalTime) * EnemyCatalog.Speed(p)),
                    FirstShotTime = firstShot[p.Id], CompletionTime = completion[p.Id]
                });
            final.Actions.Add(new TowerAction { TowerId = 1 });
            replay.Turns.Add(final);
            replay.Won = true;
            return replay;
        }

        static int? RunnerAt(IReadOnlyList<ExecutionSegment> timeline, int t)
        {
            foreach (var s in timeline)
                if (s.StartTime <= t && t < s.EndTime) return s.ProcessId;
            return null;
        }
    }
}
