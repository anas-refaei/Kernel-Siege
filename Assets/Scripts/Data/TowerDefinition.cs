using UnityEngine;
namespace KernelSiege
{
    [CreateAssetMenu(menuName = "Kernel Siege/Tower", fileName = "Tower")]
    public class TowerDefinition : ScriptableObject
    {
        public string DisplayName;
        public SchedulingAlgorithm Algorithm;
        [Min(1)] public int Cost = 1;
        [Min(1)] public int RangeInTiles = 10;
        public Color AccentColor = Color.cyan;
        // Damage is fixed by GameRules. Keep cost/range identical across all four types.
    }
}
