using System;
using System.IO;
using UnityEngine;
namespace KernelSiege
{
    // Reads a mission JSON file and validates it (MissionValidator). Any problem throws a
    // MissionDataException whose message lists every error in plain words.
    public static class MissionLoader
    {
        public const string Mission1Path = "GameData/Missions/mission1_power_on.json";   // under Assets/
        public const string Mission2Path = "GameData/Missions/mission2_kernel_core.json";
        public const string Mission3Path = "GameData/Missions/mission3_overclock.json";

        public static MissionDefinition FromJson(string json, string source = "mission")
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new MissionDataException(source, new System.Collections.Generic.List<string> { "the file is empty" });
            MissionFile file;
            try { file = JsonUtility.FromJson<MissionFile>(json); }
            catch (Exception e)
            { throw new MissionDataException(source, new System.Collections.Generic.List<string> { "not valid JSON: " + e.Message }); }
            return MissionValidator.Build(file, source);
        }

        // Editor / tests: read the file straight from the Assets folder.
        public static MissionDefinition FromAssetsFile(string relativePath)
        {
            string path = Path.Combine(Application.dataPath, relativePath);
            if (!File.Exists(path))
                throw new MissionDataException(relativePath, new System.Collections.Generic.List<string> { "file not found: " + path });
            return FromJson(File.ReadAllText(path), relativePath);
        }
    }
}
