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
        // One turn = one CPU time unit. All simulation times are integers.
        // Higher numeric priority wins; ties: arrival then enemy ID.
    }
}
