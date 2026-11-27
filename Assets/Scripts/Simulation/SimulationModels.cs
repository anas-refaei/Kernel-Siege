using System;
using System.Collections.Generic;
namespace KernelSiege
{
    // Pure data: no scene references, transforms, or frame time.
    [Serializable]
    public class EnemyRuntimeState
    {
        public int ProcessId;
        public int RemainingHP;
        public int PathTile;
        public EnemyStatus Status;
        public int? FirstShotTime;
        public int? CompletionTime;
    }
    [Serializable]
    public class TowerRuntimeState
    {
        public int TowerId;
        public SchedulingAlgorithm Algorithm;
        public int? LockedTargetId;
        public int SlotIndex;
    }
    public class TowerAction
    {
        public int TowerId;
        public int? TargetProcessId; // null = idle
    }
    public class TurnSnapshot
    {
        public int Turn;
        public List<EnemyRuntimeState> Enemies = new List<EnemyRuntimeState>();
        public List<TowerAction> Actions = new List<TowerAction>();
        public int CrystalsRemaining;
        // Snapshot producers must deep-copy mutable state, never retain live simulation lists.
    }
    public class SimulationReplay
    {
        public GameMode Mode;
        public List<TurnSnapshot> Turns = new List<TurnSnapshot>();
        public List<int> EscapedProcessIds = new List<int>();
        public bool Won;
        // Escaped processes have no CPU completion time; never fabricate CT/WT from escape time.
    }
}
