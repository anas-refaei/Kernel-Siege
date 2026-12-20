namespace KernelSiege
{
    public static class GameRules
    {
        public const int StartingCrystals = 20;
        public const int DamagePerTurn = 1;
        public const int MinimumTasks = 1;
        public const int MaximumTasks = 15;
        public const int MaximumBurst = 30;
        public const int MaximumPriority = 3;
        // Tower promotion (visual only): after this many completed (destroyed) processes a tower is
        // shown as its tier-2 model. Never read by a scheduler or simulator; stats stay identical.
        public const int UpgradeThreshold = 10;
        // Round Robin (Carousel tower): a process runs at most this many turns, then goes to the back of the queue.
        public const int RoundRobinQuantum = 2;
        // One turn = one CPU time unit. All simulation times are integers.
        // Higher numeric priority wins; ties: arrival then enemy ID.
    }
}
