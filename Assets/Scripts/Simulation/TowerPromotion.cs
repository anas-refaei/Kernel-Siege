using System.Collections.Generic;
namespace KernelSiege
{
    // Tower promotion is VISUAL ONLY. These helpers read a finished replay and never change it;
    // no scheduler or simulator calls them, so damage (1 per turn), stats and metrics are unchanged.
    // Pure C#: no UnityEngine, covered by KernelSiegeSelfTests.
    public static class TowerPromotion
    {
        public const int MaxTier = 2;

        // Tier shown for a tower that has completed this many processes.
        public static int Tier(int completed)
        {
            return completed >= GameRules.UpgradeThreshold ? 2 : 1;
        }

        // completed[i] = processes destroyed by towerId in frames 0..i of the replay.
        // A process counts once, the first frame it shows as Destroyed, and is credited to the tower that
        // shot it last (the kill shot). Escaped processes never count. Works for every replay builder
        // (SingleTowerReplay, ReplayFactory, CampaignSimulator), whatever their frame/turn convention.
        public static int[] CompletedTimeline(SimulationReplay replay, int towerId)
        {
            if (replay == null) return new int[0];
            var result = new int[replay.Turns.Count];
            var lastShooter = new Dictionary<int, int>();
            var counted = new HashSet<int>();
            int count = 0;
            for (int i = 0; i < replay.Turns.Count; i++)
            {
                var frame = replay.Turns[i];
                foreach (var a in frame.Actions)
                    if (a.TargetProcessId.HasValue) lastShooter[a.TargetProcessId.Value] = a.TowerId;
                foreach (var s in frame.Enemies)
                {
                    int shooter;
                    if (s.Status != EnemyStatus.Destroyed || !counted.Add(s.ProcessId)) continue;
                    if (lastShooter.TryGetValue(s.ProcessId, out shooter) && shooter == towerId) count++;
                }
                result[i] = count;
            }
            return result;
        }

        // Completed processes per tower up to and including frame index (-1 = before the first frame).
        public static int CompletedAt(SimulationReplay replay, int towerId, int frameIndex)
        {
            var timeline = CompletedTimeline(replay, towerId);
            if (frameIndex < 0 || timeline.Length == 0) return 0;
            return timeline[System.Math.Min(frameIndex, timeline.Length - 1)];
        }

        // First frame index at which the tower is promoted, or -1 if it never is.
        public static int PromotionFrame(SimulationReplay replay, int towerId)
        {
            var timeline = CompletedTimeline(replay, towerId);
            for (int i = 0; i < timeline.Length; i++) if (Tier(timeline[i]) >= 2) return i;
            return -1;
        }
    }
}
