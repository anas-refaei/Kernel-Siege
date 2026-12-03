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
    }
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
            if (f.format != Format) errors.Add("format must be \"" + Format + "\" (found \"" + f.format + "\")");
            if (f.grid == null || f.grid.island_rect == null) errors.Add("grid.island_rect is missing");
            if (f.road == null || f.road.waypoints == null || f.road.waypoints.Length < 2) { errors.Add("road.waypoints: at least 2 road tiles are needed"); return; }
            if (f.road.length != f.road.waypoints.Length) errors.Add("road.length " + f.road.length + " does not match the " + f.road.waypoints.Length + " waypoints");
            for (int i = 0; i < f.road.waypoints.Length; i++)
            {
                var w = f.road.waypoints[i];
                if (w == null || w.i != i) { errors.Add("road.waypoints[" + i + "]: index must be " + i); continue; }
                if (string.IsNullOrEmpty(w.piece)) errors.Add("road tile " + i + ": piece is missing");
                if (i > 0 && Math.Abs(w.x - f.road.waypoints[i - 1].x) + Math.Abs(w.z - f.road.waypoints[i - 1].z) != 1) errors.Add("road tile " + i + " is not next to tile " + (i - 1));
            }
            if (f.gate == null || f.gate.position == null || f.gate.position.Length != 3) errors.Add("gate position is missing");
            if (f.vault == null || f.vault.position == null || f.vault.position.Length != 3) errors.Add("vault position is missing");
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

        // The level and the mission must describe the same road and pads.
        public static void CheckAgainst(LevelFile level, MissionDefinition mission, string source = "level / mission")
        {
            var errors = new List<string>();
            if (level.road.length != mission.RoadLength) errors.Add("mission roadLength " + mission.RoadLength + " but the level road has " + level.road.length + " tiles");
            foreach (var pad in mission.Pads)
                if (Array.Find(level.platforms, p => p != null && p.spot == pad.Number) == null) errors.Add("mission pad " + pad.Number + " has no platform spot in the level");
            if (errors.Count > 0) throw new MissionDataException(source, errors);
        }
    }
}
