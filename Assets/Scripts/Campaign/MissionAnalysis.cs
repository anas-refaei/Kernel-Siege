using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // Read-only analysis of simulated stages: per-tower served waiting time, automatic OS hints and the
    // fair comparison of two runs. Pure C#, deterministic; thresholds come from the mission file.
    public static class MissionAnalysis
    {
        public static string TowerName(MissionDefinition m, int pad, SchedulingAlgorithm a)
        {
            var t = m.TowerType(a);
            return (t != null ? t.Name : a.ToString()) + "-" + pad;
        }

        // Average WT of the enemies this pad completed in the stage (null = it completed none).
        public static double? ServedWaiting(StageResult s, int pad)
        {
            var served = s.Enemies.Where(e => e.Completed && e.KilledBy == pad).ToList();
            if (served.Count == 0) return null;
            return served.Average(e => (double)e.Waiting.Value);
        }

        public static List<string> Hints(MissionDefinition m, StageResult s)
        {
            var look = m.Presentation;
            int convoyHp = look != null ? look.ConvoyMinHp : 4, convoyWait = look != null ? look.ConvoyMinWaiting : 2;
            int starve = look != null ? look.StarveTurns : 5;
            double idle = look != null ? look.IdleUtilization : 0.3;
            var hints = new List<string>();
            var info = m.Stages[s.StageIndex].Enemies.ToDictionary(e => e.Id);

            // Convoy effect: a tower runs a long job while several short ones wait in its ready queue.
            int bestWait = 0; TowerTurn bestTower = null; int bestTurn = 0;
            foreach (var turn in s.Turns)
                foreach (var tt in turn.Towers)
                {
                    if (!tt.Target.HasValue || info[tt.Target.Value].HP < convoyHp) continue;
                    int burst = info[tt.Target.Value].HP;
                    int shortWaiting = tt.ReadyQueue.Count(id => info[id].HP * 2 <= burst);
                    if (shortWaiting >= convoyWait && shortWaiting > bestWait) { bestWait = shortWaiting; bestTower = tt; bestTurn = turn.Turn; }
                }
            if (bestTower != null)
            {
                var big = info[bestTower.Target.Value];
                hints.Add("Convoy effect: at t=" + bestTurn + ", " + TowerName(m, bestTower.Pad, bestTower.Algorithm) + " was busy with E" + big.Id + " (" + big.Type + ", " + big.HP + " HP) while " + bestWait + " short processes waited.");
            }

            // Starvation: the longest run of consecutive turns an enemy sat in a ready queue without being served.
            int worstRun = 0, worstId = 0, worstPad = 0;
            var run = new Dictionary<int, int>();
            foreach (var turn in s.Turns)
            {
                var waitingNow = new Dictionary<int, int>();
                foreach (var tt in turn.Towers) foreach (var id in tt.ReadyQueue) if (!waitingNow.ContainsKey(id)) waitingNow[id] = tt.Pad;
                var served = new HashSet<int>(turn.Towers.Where(t => t.Target.HasValue).Select(t => t.Target.Value));
                foreach (var id in run.Keys.ToList()) if (!waitingNow.ContainsKey(id) || served.Contains(id)) run.Remove(id);
                foreach (var kv in waitingNow)
                {
                    if (served.Contains(kv.Key)) continue;
                    int r; run[kv.Key] = r = (run.TryGetValue(kv.Key, out r) ? r : 0) + 1;
                    if (r > worstRun) { worstRun = r; worstId = kv.Key; worstPad = kv.Value; }
                }
            }
            if (worstRun >= starve)
            {
                var e = s.Enemies.First(x => x.Id == worstId);
                hints.Add("Starvation: E" + worstId + " (" + e.Type + ") waited " + worstRun + " turns in a row in the ready queue of pad " + worstPad + (e.Missed ? " and then missed its deadline." : "."));
            }

            // Idle towers: CPU time wasted where traffic is light.
            foreach (var t in s.Towers.Where(t => t.Utilization < idle).OrderBy(t => t.Utilization))
                hints.Add("Idle CPU: " + TowerName(m, t.Pad, t.Algorithm) + " was busy only " + Math.Round(t.Utilization * 100) + "% of the time; few processes pass its range.");

            if (hints.Count == 0) hints.Add("No convoy, starvation or idle tower detected in this stage.");
            return hints;
        }

        public sealed class Fair
        {
            public int Count;                      // enemies destroyed in both runs
            public double WaitA, WaitB, TurnaroundA, TurnaroundB, ResponseA, ResponseB;
        }

        // Averages over only the enemies destroyed in BOTH runs (plain averages cover different sets).
        public static Fair FairComparison(MissionResult a, MissionResult b)
        {
            var ea = a.Stages.SelectMany(s => s.Enemies).Where(e => e.Completed).ToDictionary(e => e.Id);
            var eb = b.Stages.SelectMany(s => s.Enemies).Where(e => e.Completed).ToDictionary(e => e.Id);
            var both = ea.Keys.Where(eb.ContainsKey).ToList();
            var f = new Fair { Count = both.Count };
            if (both.Count == 0) return f;
            f.WaitA = both.Average(id => (double)ea[id].Waiting.Value); f.WaitB = both.Average(id => (double)eb[id].Waiting.Value);
            f.TurnaroundA = both.Average(id => (double)ea[id].Turnaround.Value); f.TurnaroundB = both.Average(id => (double)eb[id].Turnaround.Value);
            f.ResponseA = both.Average(id => (double)ea[id].Response.Value); f.ResponseB = both.Average(id => (double)eb[id].Response.Value);
            return f;
        }

        public const string FairNote = "Averages only count destroyed enemies, so two runs that destroy different enemies are not comparable; the fair line uses only the enemies destroyed in both runs.";

        public static int Missed(MissionResult r) { return r.Stages.Sum(s => s.MissedCount); }
    }
}
