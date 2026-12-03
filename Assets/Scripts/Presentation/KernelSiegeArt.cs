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
        // Tier 2 (promoted) towers: Assets/Art/Models/Tiers/Towers/Tower_<Name>_T2.fbx. Tier 1 = the fields above.
        public GameObject SentinelT2, SniperT2, FinisherT2, GuardianT2;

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

        // The model for a tower tier; falls back to tier 1 when a tier model is missing.
        public GameObject Tower(SchedulingAlgorithm algorithm, int tier)
        {
            if (tier >= 2)
            {
                GameObject t2;
                switch (algorithm)
                {
                    case SchedulingAlgorithm.FCFS: t2 = SentinelT2; break;
                    case SchedulingAlgorithm.SJF: t2 = SniperT2; break;
                    case SchedulingAlgorithm.SRTF: t2 = FinisherT2; break;
                    default: t2 = GuardianT2; break;
                }
                if (t2 != null) return t2;
            }
            return Tower(algorithm);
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
            art.SentinelT2 = m("Tiers/Towers/Tower_Sentinel_T2"); art.SniperT2 = m("Tiers/Towers/Tower_Sniper_T2");
            art.FinisherT2 = m("Tiers/Towers/Tower_Finisher_T2"); art.GuardianT2 = m("Tiers/Towers/Tower_Guardian_T2");
            return art;
        }
#endif
    }
}
