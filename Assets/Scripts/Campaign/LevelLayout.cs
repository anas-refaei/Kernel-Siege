using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace KernelSiege
{
    // The level map file made by ArtSource/blender/level_map_v2.py ("kernel-siege-level/2"), copied to
    // Assets/GameData/Levels/. Field names = JSON keys. Only the parts the game uses are read.
    [Serializable] public class LevelFile
    {
        public string format;
        public LevelInfo level;
        public LevelGrid grid;
        public LevelRoad road;
        public LevelPlaced gate, vault;
        public LevelPlatform[] platforms;
        public LevelPlaced[] decorations, ground, island_edges;
        public LevelCamera camera;
        public LevelBackground background;
        // format 3 (Level 2 on): one road per gate into the core
        public LevelPath[] paths;
        public LevelGate[] gates;
        public LevelPlaced core;
        public LevelRoadRules road_rules;

        // The roads in order (format 2: the one road; format 3: paths[]). Filled by LevelLoader.
        [NonSerialized] public List<LevelRoad> Roads = new List<LevelRoad>();
        [NonSerialized] public List<string> RoadIds = new List<string>();
        // Open gates per road (same order as Roads) and any sealed gates (shown closed).
        [NonSerialized] public List<LevelPlaced> RoadGates = new List<LevelPlaced>();
        [NonSerialized] public List<LevelPlaced> SealedGates = new List<LevelPlaced>();
        // The Crystal Tower (format 2: vault) or the Core (format 3).
        public LevelPlaced Target { get { return core != null && core.position != null && core.position.Length == 3 ? core : vault; } }
    }
    [Serializable] public class LevelPath { public string id, gate; public int length; public LevelWaypoint[] waypoints; }
    [Serializable] public class LevelGate : LevelPlaced { public string id, state, path; }
    [Serializable] public class LevelRoadRules { public float tile_y; }
    [Serializable] public class LevelInfo { public int episode; public string episode_name; public int level; public string name; public string id; }
    [Serializable] public class LevelGrid { public int width, height; public LevelRect island_rect; }
    [Serializable] public class LevelRect { public float x_min, x_max, z_min, z_max; }
    [Serializable] public class LevelRoad { public int length; public float tile_y; public LevelWaypoint[] waypoints; }
    [Serializable] public class LevelWaypoint { public int i, x, z; public int[] dir_in, dir_out; public string piece; public float yaw; }
    [Serializable] public class LevelPlaced
    {
        public string model; public float[] position; public float yaw; public float scale; public string group;
        public Vector3 Position { get { return position != null && position.Length == 3 ? new Vector3(position[0], position[1], position[2]) : Vector3.zero; } }
        public float Scale { get { return scale > 0 ? scale : 1; } }
    }
    [Serializable] public class LevelPlatform
    {
        public int spot; public string rock; public float[] position; public float yaw; public float build_anchor_y;
        public Vector3 Position { get { return position != null && position.Length == 3 ? new Vector3(position[0], position[1], position[2]) : Vector3.zero; } }
    }
    [Serializable] public class LevelCamera { public float[] rotation; public LevelCameraView start, overview; public LevelZoom zoom_limits; }
    [Serializable] public class LevelCameraView { public float orthographic_size; public float[] look_at; public float[] bounds_min, bounds_max; }
    [Serializable] public class LevelZoom { public float min_orthographic_size, max_orthographic_size; }
    [Serializable] public class LevelBackground { public string sky_texture, fog_overlay; public LevelDrift drift; public LevelPlaced[] items; }
    [Serializable] public class LevelDrift { public float[] direction; public float suggested_speed; }

    public static class LevelLoader
    {
        public const string Format = "kernel-siege-level/2";
        public const string Format3 = "kernel-siege-level/3";   // several roads (paths[]) into a core
        public const string Level2Path = "GameData/Levels/level2_kernel_core.json";   // under Assets/
        public const string Level3Path = "GameData/Levels/level3_overclock.json";
        public const string Level1Path = "GameData/Levels/level1_power_on_v2.json";   // under Assets/

        public static LevelFile FromJson(string json, string source = "level")
        {
            var errors = new List<string>();
            LevelFile f = null;
            if (string.IsNullOrWhiteSpace(json)) errors.Add("the file is empty");
            else
            {
                try { f = JsonUtility.FromJson<LevelFile>(json); }
                catch (Exception e) { errors.Add("not valid JSON: " + e.Message); }
            }
            if (f != null) Validate(f, errors);
            if (errors.Count > 0) throw new MissionDataException(source, errors);
            return f;
        }

        public static LevelFile FromAssetsFile(string relativePath)
        {
            string path = Path.Combine(Application.dataPath, relativePath);
            if (!File.Exists(path)) throw new MissionDataException(relativePath, new List<string> { "file not found: " + path });
            return FromJson(File.ReadAllText(path), relativePath);
        }

        static void Validate(LevelFile f, List<string> errors)
        {
            if (f.format != Format && f.format != Format3) errors.Add("format must be \"" + Format + "\" or \"" + Format3 + "\" (found \"" + f.format + "\")");
            if (f.grid == null || f.grid.island_rect == null) errors.Add("grid.island_rect is missing");
            f.Roads = new List<LevelRoad>(); f.RoadIds = new List<string>(); f.RoadGates = new List<LevelPlaced>(); f.SealedGates = new List<LevelPlaced>();
            if (f.format == Format3)
            {
                float tileY = f.road_rules != null && f.road_rules.tile_y > 0 ? f.road_rules.tile_y : 0.04f;
                if (f.paths == null || f.paths.Length == 0) { errors.Add("paths: at least one road is needed"); return; }
                foreach (var p in f.paths)
                {
                    if (p == null || string.IsNullOrEmpty(p.id)) { errors.Add("paths: a road has no id"); continue; }
                    var road = new LevelRoad { length = p.length, tile_y = tileY, waypoints = p.waypoints };
                    CheckRoad(road, "path " + p.id, errors);
                    var gate = f.gates == null ? null : Array.Find(f.gates, g => g != null && g.path == p.id && g.state != "sealed");
                    if (gate == null || gate.position == null || gate.position.Length != 3) errors.Add("path " + p.id + ": its open gate is missing");
                    f.Roads.Add(road); f.RoadIds.Add(p.id); f.RoadGates.Add(gate);
                }
                if (f.gates != null) foreach (var g in f.gates) if (g != null && g.state == "sealed") f.SealedGates.Add(g);
                if (f.core == null || f.core.position == null || f.core.position.Length != 3) errors.Add("core position is missing");
                // (JsonUtility fills missing blocks with empty objects, never null: always point these at road A)
                if (f.Roads.Count > 0) f.road = f.Roads[0];
                if (f.RoadGates.Count > 0 && f.RoadGates[0] != null) f.gate = f.RoadGates[0];
                if (f.vault == null || f.vault.position == null || f.vault.position.Length != 3) f.vault = f.core;
            }
            else
            {
                if (f.road == null || f.road.waypoints == null || f.road.waypoints.Length < 2) { errors.Add("road.waypoints: at least 2 road tiles are needed"); return; }
                CheckRoad(f.road, "road", errors);
                if (f.gate == null || f.gate.position == null || f.gate.position.Length != 3) errors.Add("gate position is missing");
                if (f.vault == null || f.vault.position == null || f.vault.position.Length != 3) errors.Add("vault position is missing");
                f.Roads.Add(f.road); f.RoadIds.Add("A"); f.RoadGates.Add(f.gate);
            }
            if (f.platforms == null || f.platforms.Length == 0) errors.Add("platforms: none defined");
            else
            {
                var spots = new HashSet<int>();
                foreach (var p in f.platforms)
                {
                    if (p == null || p.position == null || p.position.Length != 3) { errors.Add("a platform has no position"); continue; }
                    if (!spots.Add(p.spot)) errors.Add("platform spot " + p.spot + " is listed twice");
                    if (string.IsNullOrEmpty(p.rock)) errors.Add("platform " + p.spot + ": rock model is missing");
                }
            }
        }

        static void CheckRoad(LevelRoad road, string name, List<string> errors)
        {
            if (road.waypoints == null || road.waypoints.Length < 2) { errors.Add(name + ": at least 2 road tiles are needed"); return; }
            if (road.length != road.waypoints.Length) errors.Add(name + ": length " + road.length + " does not match the " + road.waypoints.Length + " waypoints");
            for (int i = 0; i < road.waypoints.Length; i++)
            {
                var w = road.waypoints[i];
                if (w == null || w.i != i) { errors.Add(name + ".waypoints[" + i + "]: index must be " + i); continue; }
                if (string.IsNullOrEmpty(w.piece)) errors.Add(name + " tile " + i + ": piece is missing");
                if (i > 0 && Math.Abs(w.x - road.waypoints[i - 1].x) + Math.Abs(w.z - road.waypoints[i - 1].z) != 1) errors.Add(name + " tile " + i + " is not next to tile " + (i - 1));
            }
        }

        // The level and the mission must describe the same roads and pads.
        public static void CheckAgainst(LevelFile level, MissionDefinition mission, string source = "level / mission")
        {
            var errors = new List<string>();
            if (level.Roads.Count != mission.Roads.Count) errors.Add("mission has " + mission.Roads.Count + " road(s) but the level has " + level.Roads.Count);
            else
                for (int i = 0; i < level.Roads.Count; i++)
                {
                    if (level.Roads[i].length != mission.Roads[i].Length) errors.Add("mission road " + mission.Roads[i].Id + " has " + mission.Roads[i].Length + " tiles but the level road has " + level.Roads[i].length);
                    if (mission.MultiRoad && level.RoadIds[i] != mission.Roads[i].Id) errors.Add("mission road " + (i + 1) + " is " + mission.Roads[i].Id + " but the level's is " + level.RoadIds[i]);
                }
            foreach (var pad in mission.Pads)
                if (Array.Find(level.platforms, p => p != null && p.spot == pad.Number) == null) errors.Add("mission pad " + pad.Number + " has no platform spot in the level");
            if (errors.Count > 0) throw new MissionDataException(source, errors);
        }
    }
}
