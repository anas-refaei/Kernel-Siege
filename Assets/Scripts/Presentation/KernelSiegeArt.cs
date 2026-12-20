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
        // Defense Campaign map: every model in Assets/Art/Models/Map/** (found by file name), the data-sky textures
        // and the campaign data files (so builds can read them without the Assets folder).
        public GameObject[] MapModels = new GameObject[0];
        public Texture2D SkyTexture, FogTexture;
        public TextAsset Mission1, Level1;
        public TextAsset Mission2, Level2;        // Mission 2 "Kernel Core" (two roads, four waves)
        public TextAsset Mission3, Level3;        // Mission 3 "Overclock" (three roads, the Warden)
        // Recorded sound effects in Assets/Audio/SFX (KsAudio synthesises everything else; a missing clip is synthesised too).
        public AudioClip SfxLaser, SfxBomb, SfxCrystal, SfxMinigun;
        public TextAsset CampaignAnimationJson;   // GameData/Animation/campaign_animation.json
        public TextAsset MenuJson;                // GameData/Menu/menu.json
        public TextAsset CampaignUiJson;          // GameData/UI/campaign_ui.json (the campaign screens' look and texts)
        public Font LogoFont, BodyFont, BodyBoldFont;   // Orbitron (logo, titles), Rajdhani SemiBold / Bold (menu text)
        public Shader UnlitShader;                // URP Unlit: referenced here so player builds include it (map sky/fog, campaign fx use Shader.Find)
        // Mission select: every model in Assets/Art/Models/Tiers/** (Carousel, tier-2 enemies), the mission thumbnails
        // (Assets/Art/Textures/Campaign), the mission list and the key-art scene file.
        public GameObject[] TierModels = new GameObject[0];
        public Texture2D[] CampaignTextures = new Texture2D[0];
        public TextAsset CampaignMissionsJson;    // GameData/Missions/campaign_missions.json
        public TextAsset MissionSelectSceneJson;  // GameData/UI/mission_select_scene.json
        // URP Unlit transparent templates (alpha, additive) for the key-art scene's glass cards, beams and bolts:
        // a material made only at run time has its transparent shader variant stripped from player builds.
        public Material KeyArtAlpha, KeyArtAdditive;
        public const string KeyArtAlphaPath = "Assets/Art/Materials/KeyArt/KA_Unlit_Alpha.mat", KeyArtAdditivePath = "Assets/Art/Materials/KeyArt/KA_Unlit_Additive.mat";

        public const string ResourceName = "KernelSiegeArt";

        public GameObject Tower(SchedulingAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case SchedulingAlgorithm.FCFS: return Sentinel;
                case SchedulingAlgorithm.SJF: return Sniper;
                case SchedulingAlgorithm.SRTF: return Finisher;
                case SchedulingAlgorithm.RoundRobin: return Carousel(1) ?? Guardian;
                case SchedulingAlgorithm.PriorityPreemptive: return TierModel("Tower_Warden_T1") ?? TierModel("Tower_Guardian_T3") ?? Guardian;   // the Warden (ArtSource/blender/tower_warden.py)
                default: return Guardian;
            }
        }

        GameObject TierModel(string name)
        {
            if (TierModels != null) foreach (var t in TierModels) if (t != null && t.name == name) return t;
            return null;
        }

        // The Carousel (Round Robin) lives with the tier models: Tiers/Towers/Tower_Carousel_T1 / _T2.
        GameObject Carousel(int tier)
        {
            if (TierModels == null) return null;
            GameObject t1 = null, t2 = null;
            foreach (var t in TierModels)
            {
                if (t == null) continue;
                if (t.name == "Tower_Carousel_T1") t1 = t; else if (t.name == "Tower_Carousel_T2") t2 = t;
            }
            return tier >= 2 && t2 != null ? t2 : t1;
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
                    case SchedulingAlgorithm.RoundRobin: t2 = Carousel(2); break;
                    case SchedulingAlgorithm.PriorityPreemptive: t2 = TierModel("Tower_Warden_T2"); break;
                    default: t2 = GuardianT2; break;
                }
                if (t2 != null) return t2;
            }
            return Tower(algorithm);
        }

        // The projectile model each tower fires (Assets/Art/Models/Map/FX or Tiers/FX).
        public static string ProjectileName(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.SJF: return "FX_Beam_Sniper";
                case SchedulingAlgorithm.SRTF: return "FX_Tracer_Finisher";
                case SchedulingAlgorithm.Priority: case SchedulingAlgorithm.PriorityPreemptive: return "FX_Shard_Guardian";
                case SchedulingAlgorithm.RoundRobin: return "FX_Bomb";
                default: return "FX_Bolt_Sentinel";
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

        // A map model by file name (e.g. "PathTile_Corner_L"), or null.
        public GameObject MapModel(string name)
        {
            if (MapModels == null || string.IsNullOrEmpty(name)) return null;
            foreach (var m in MapModels) if (m != null && m.name == name) return m;
            return null;
        }

        // Any model by file name: map models, tier models, then the named towers and enemies (e.g. "Tower_Sentinel").
        public GameObject AnyModel(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            var m = MapModel(name);
            if (m != null) return m;
            if (TierModels != null) foreach (var t in TierModels) if (t != null && t.name == name) return t;
            foreach (var g in new[] { Sentinel, Sniper, Finisher, Guardian, Scout, Swarm, Carrier, Tank, Boss, SentinelT2, SniperT2, FinisherT2, GuardianT2, DataVault, SpawnPortal, TowerSlot, Crystal, Bolt })
                if (g != null && g.name == name) return g;
            return null;
        }

        public Texture2D CampaignTexture(string name)
        {
            if (CampaignTextures == null || string.IsNullOrEmpty(name)) return null;
            foreach (var t in CampaignTextures) if (t != null && t.name == name) return t;
            return null;
        }

        public static KernelSiegeArt Load()
        {
            var art = Resources.Load<KernelSiegeArt>(ResourceName);
#if UNITY_EDITOR
            // missing or older than the campaign fields: fill a fresh copy from the Assets folder
            if (art == null || art.MapModels == null || art.MapModels.Length == 0 || art.Mission1 == null || art.Mission2 == null || art.Level2 == null || art.Mission3 == null || art.Level3 == null || art.CampaignAnimationJson == null || art.MenuJson == null || art.LogoFont == null || art.CampaignUiJson == null || art.MissionSelectSceneJson == null || art.CampaignMissionsJson == null || art.TierModels == null || art.TierModels.Length == 0 || art.KeyArtAlpha == null || art.KeyArtAdditive == null) art = EditorFill(CreateInstance<KernelSiegeArt>());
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
            var map = new System.Collections.Generic.List<GameObject>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models/Map" }))
            {
                var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (go != null) map.Add(go);
            }
            map.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            art.MapModels = map.ToArray();
            var tiers = new System.Collections.Generic.List<GameObject>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Models/Tiers" }))
            {
                var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (go != null) tiers.Add(go);
            }
            tiers.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            art.TierModels = tiers.ToArray();
            var tex = new System.Collections.Generic.List<Texture2D>();
            foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art/Textures/Campaign" }))
            {
                var t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (t != null) tex.Add(t);
            }
            tex.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            art.CampaignTextures = tex.ToArray();
            art.CampaignMissionsJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Missions/campaign_missions.json");
            art.MissionSelectSceneJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/UI/mission_select_scene.json");
            art.KeyArtAlpha = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(KeyArtAlphaPath);
            art.KeyArtAdditive = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(KeyArtAdditivePath);
            art.SkyTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/Map/Sky_DataNight.png");
            art.FogTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/Map/Fog_Vignette_Playback.png");
            art.Mission1 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Missions/mission1_power_on.json");
            art.Level1 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Levels/level1_power_on_v2.json");
            art.Mission2 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Missions/mission2_kernel_core.json");
            art.SfxLaser = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/laser.mp3");
            art.SfxBomb = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/bomb.mp3");
            art.SfxCrystal = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Crystal.mp3");
            art.SfxMinigun = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/SFX/Minigun.mp3");
            art.Level2 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Levels/level2_kernel_core.json");
            art.Mission3 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Missions/mission3_overclock.json");
            art.Level3 = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Levels/level3_overclock.json");
            art.CampaignAnimationJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Animation/campaign_animation.json");
            art.MenuJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/Menu/menu.json");
            art.CampaignUiJson = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/GameData/UI/campaign_ui.json");
            art.UnlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            art.LogoFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
            art.BodyFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
            art.BodyBoldFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-Bold.ttf");
            return art;
        }
#endif
    }
}
