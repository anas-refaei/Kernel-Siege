using System;
using System.Collections.Generic;
namespace KernelSiege
{
    // Enemy type is derived from HP (burst), so any wave typed into the Lab gets a model and a speed.
    public static class EnemyCatalog
    {
        public static EnemyPreset Classify(ProcessData p)
        {
            if (p.BurstTime >= 12) return EnemyPreset.Boss;
            if (p.BurstTime >= 6) return EnemyPreset.Tank;
            if (p.BurstTime >= 3) return EnemyPreset.Carrier;
            if (p.BurstTime == 2) return EnemyPreset.Scout;
            return EnemyPreset.Swarm;
        }

        // Tiles moved per turn. Small enemies (HP 1-2) are fast: "scouts slip past".
        public static int Speed(EnemyPreset type)
        {
            return type == EnemyPreset.Scout || type == EnemyPreset.Swarm ? 2 : 1;
        }

        public static int Speed(ProcessData p) { return Speed(Classify(p)); }

        // Turns an enemy needs to walk from the spawn tile to the vault.
        public static int TurnsToVault(ProcessData p, int pathLength)
        {
            int speed = Speed(p);
            return (pathLength + speed - 1) / speed;
        }

        public static string Name(EnemyPreset type) { return type.ToString(); }
    }

    // Crystal cost of waiting. Applied on top of an exact single-CPU schedule, so CT/TAT/WT/RT stay valid:
    // an enemy that is still alive when it reaches the vault steals 1 + carried crystals ONCE,
    // then stays at the vault (still in the ready queue) until the tower destroys it.
    // Equivalent rule: an enemy is "in time" when its turnaround time <= its turns to the vault.
    public sealed class VaultReport
    {
        public int PathLength;
        public int CrystalsLost;
        public int CrystalsRemaining { get { return GameRules.StartingCrystals - CrystalsLost; } }
        public readonly Dictionary<int, int> ReachTurn = new Dictionary<int, int>();   // id -> turn it reaches the vault (if alive)
        public readonly Dictionary<int, int> Stolen = new Dictionary<int, int>();      // id -> crystals stolen (breaching enemies only)
        public bool Breached(int id) { return Stolen.ContainsKey(id); }
    }

    public static class VaultRules
    {
        public static int StealAmount(ProcessData p) { return 1 + p.Priority; }

        public static VaultReport Evaluate(IEnumerable<ProcessData> wave, SchedulerResult result, int pathLength)
        {
            if (pathLength < 2 || pathLength > 60) throw new ArgumentException("Path length must be 2 to 60 tiles.");
            var report = new VaultReport { PathLength = pathLength };
            var completion = new Dictionary<int, int>();
            foreach (var r in result.Processes) completion[r.ProcessId] = r.CompletionTime;
            int lost = 0;
            foreach (var p in WaveValidator.CopyAndValidate(wave))
            {
                int reach = p.ArrivalTime + EnemyCatalog.TurnsToVault(p, pathLength);
                report.ReachTurn[p.Id] = reach;
                int ct;
                if (completion.TryGetValue(p.Id, out ct) && ct > reach)
                {
                    int steal = StealAmount(p);
                    report.Stolen[p.Id] = steal;
                    lost += steal;
                }
            }
            report.CrystalsLost = Math.Min(GameRules.StartingCrystals, lost);
            return report;
        }

        // Crystals left at the START of time unit t (enemies that reached the vault at or before t have stolen).
        public static int CrystalsAt(VaultReport report, int t)
        {
            int lost = 0;
            foreach (var pair in report.Stolen)
                if (report.ReachTurn[pair.Key] <= t) lost += pair.Value;
            return Math.Max(0, GameRules.StartingCrystals - lost);
        }
    }
}
