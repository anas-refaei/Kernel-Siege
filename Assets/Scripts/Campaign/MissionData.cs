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
        // Format 2 (Mission 2 on): several roads into the Crystal Tower / Core, the carried crystals stolen too,
        // and more than one tower change between stages. All optional: Mission 1 (format 1) leaves them out.
        public MissionRoadData[] roads;        // missing = one road of roadLength tiles
        public bool stealCarried;              // a miss steals crystalsPerMiss + the crystals the enemy carries
        public int changesPerStage;            // towers that may change algorithm between stages (0 / missing = 1)
        public bool allowMoves;                // a change may also move a tower to another (free) pad
        public int bestStolen;                 // display only: fewest crystals stolen found by the balance search (0 = not given)
        public MissionTowerTypeData[] towerTypes;
        public MissionEnemyTypeData[] enemyTypes;
        public MissionStarData[] stars;
        public MissionPadData[] pads;
        public MissionStageData[] stages;
        public MissionPresentationData presentation;   // intro and deployment camera (display only)
    }

    // How the mission is shown (not used by the simulation). Seconds, zoom factors and camera angles in degrees.
    [Serializable]
    public class MissionPresentationData
    {
        public float introCloudsOpenSeconds;   // clouds part from the centre outward
        public float introCameraSeconds;       // camera descends to the deployment view
        public float introStartZoom;           // view size at the start of the intro, times the deployment view
        public float introStartYaw;            // extra camera turn at the start of the intro
        public int introCloudCount;
        public float introTowerLightSeconds;   // the Crystal Tower lights up (after the camera lands)
        public float introTitleFadeSeconds;
        public float introTitleHoldSeconds;
        public float[] deployCameraRotation;   // pitch, yaw, roll: 90 = straight down
        public float playbackSecondsPerTurn;   // stage playback at 1x
        public float playbackMinZoom;          // closest zoom of the angled game camera (1 = whole island)
        public int hintConvoyMinHp;            // analysis hint: a target this long (HP) ...
        public int hintConvoyMinWaiting;       // ... with at least this many short processes (HP <= half) waiting = convoy
        public int hintStarveTurns;            // an enemy waiting this many turns in a row = starvation
        public float hintIdleUtilization;      // a tower busy less than this share of the turns = idle CPU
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
        public float scale;        // model size on the map (display only; 0 / missing = 1)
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
        public int[] rangeTiles;   // road tile indices (0 = gate end) on the first road
        public MissionPadRangeData[] ranges;   // format 2: range tiles per road id (replaces rangeTiles)
    }

    [Serializable]
    public class MissionPadRangeData
    {
        public string road;        // road id, e.g. "A"
        public int[] tiles;        // tile indices on that road (may be empty)
    }

    [Serializable]
    public class MissionRoadData
    {
        public string id;          // "A", "B": matches the level's path / gate id
        public int length;         // tiles; reaching this index = the Core
    }

    [Serializable]
    public class MissionStageData
    {
        public string name;
        public string workload;
        public string hint;
        public string[] allowedTowers;   // algorithms that may be deployed (stage 1) or switched to (later stages); never shrinks
        public MissionEnemyData[] enemies;
    }

    [Serializable]
    public class MissionEnemyData
    {
        public int id;
        public string type;
        public int spawn;
        public string road;        // road id (format 2); missing = the first road
    }
}
