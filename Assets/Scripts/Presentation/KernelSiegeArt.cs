using UnityEngine;
namespace KernelSiege
{
    // References to the Blender models in Assets/Art/Models.
    // Kept up to date automatically by Editor/KernelSiege/KernelSiegeArtLibraryBuilder.cs
    // and stored in Assets/Resources/KernelSiegeArt.asset so builds can load it.
    public class KernelSiegeArt : ScriptableObject
    {
        public GameObject Sentinel, Sniper, Finisher, Guardian;
        public GameObject Scout, Swarm, Carrier, Tank, Boss;
        public GameObject DataVault, SpawnPortal, TowerSlot, PathTile, GroundTile, Rocks, Pylon;
        public GameObject Crystal, Bolt, RangeRing;

        public const string ResourceName = "KernelSiegeArt";

        public GameObject Tower(SchedulingAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case SchedulingAlgorithm.FCFS: return Sentinel;
                case SchedulingAlgorithm.SJF: return Sniper;
                case SchedulingAlgorithm.SRTF: return Finisher;
                default: return Guardian;
            }
        }

        public GameObject Enemy(EnemyPreset type)
        {
            switch (type)
            {
                case EnemyPreset.Scout: return Scout;
                case EnemyPreset.Swarm: return Swarm;
                case EnemyPreset.Carrier: return Carrier;
                case EnemyPreset.Tank: return Tank;
                default: return Boss;
            }
        }

        public static KernelSiegeArt Load()
        {
            var art = Resources.Load<KernelSiegeArt>(ResourceName);
#if UNITY_EDITOR
            if (art == null) art = EditorFill(CreateInstance<KernelSiegeArt>());
#endif
            return art;
        }

#if UNITY_EDITOR
        public static KernelSiegeArt EditorFill(KernelSiegeArt art)
        {
            System.Func<string, GameObject> m = p => UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + p + ".fbx");
            art.Sentinel = m("Towers/Tower_Sentinel"); art.Sniper = m("Towers/Tower_Sniper");
            art.Finisher = m("Towers/Tower_Finisher"); art.Guardian = m("Towers/Tower_Guardian");
            art.Scout = m("Enemies/Enemy_Scout"); art.Swarm = m("Enemies/Enemy_Swarm"); art.Carrier = m("Enemies/Enemy_Carrier");
            art.Tank = m("Enemies/Enemy_Tank"); art.Boss = m("Enemies/Enemy_Boss");
            art.DataVault = m("World/DataVault"); art.SpawnPortal = m("World/SpawnPortal"); art.TowerSlot = m("World/TowerSlot");
            art.PathTile = m("World/PathTile"); art.GroundTile = m("World/GroundTile"); art.Rocks = m("World/Deco_Rocks"); art.Pylon = m("World/Deco_Pylon");
            art.Crystal = m("Items/Crystal"); art.Bolt = m("FX/FX_Bolt"); art.RangeRing = m("FX/FX_RangeRing");
            return art;
        }
#endif
    }
}
