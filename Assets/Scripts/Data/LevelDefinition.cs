using UnityEngine;
namespace KernelSiege
{
    [CreateAssetMenu(menuName = "Kernel Siege/Level", fileName = "Level")]
    public class LevelDefinition : ScriptableObject
    {
        public GameMode Mode;
        public WaveDefinition Wave;
        [Range(0, 20)] public int TargetCrystals = 1;
        [Min(1)] public int PathTileCount = 24;
        [Min(1)] public int TowerBudget = 4;
        // Trials/Lab must allow every process to complete; escape cannot truncate comparison results.
    }
}
