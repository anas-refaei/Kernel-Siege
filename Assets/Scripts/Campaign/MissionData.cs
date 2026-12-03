using System;
namespace KernelSiege
{
    // The mission file as written on disk (Assets/GameData/Missions/*.json). Field names = JSON keys.
    // Plain data only: MissionValidator turns it into a checked MissionDefinition before anything uses it.
    [Serializable]
    public class MissionFile
    {
        public string format;
        public string id;
        public string name;
        public string campaign;
        public string level;
        public string goal;
        public int roadLength;
        public int crystals;
        public int crystalsPerMiss;
        public int towerBudget;
        public int promotionThreshold;
        public MissionTowerTypeData[] towerTypes;
        public MissionEnemyTypeData[] enemyTypes;
        public MissionStarData[] stars;
        public MissionPadData[] pads;
        public MissionStageData[] stages;
    }

    [Serializable]
    public class MissionTowerTypeData
    {
        public string name;        // "Sentinel"
        public string algorithm;   // "FCFS"
        public string line;        // one-line explanation for the briefing
    }

    [Serializable]
    public class MissionEnemyTypeData
    {
        public string type;        // EnemyPreset name
        public int hp;             // burst time
        public int crystals;       // priority 0-3 (carried, shown); a miss always steals crystalsPerMiss
        public int speed;          // road tiles per turn
    }

    [Serializable]
    public class MissionStarData
    {
        public int maxStolen;      // crystals stolen over the whole mission, inclusive upper bound
        public int stars;
    }

    [Serializable]
    public class MissionPadData
    {
        public int pad;            // platform spot number in the level file (1-based); also the tower order
        public int[] rangeTiles;   // road tile indices (0 = gate end)
    }

    [Serializable]
    public class MissionStageData
    {
        public string name;
        public string workload;
        public string hint;
        public MissionEnemyData[] enemies;
    }

    [Serializable]
    public class MissionEnemyData
    {
        public int id;
        public string type;
        public int spawn;
    }
}
