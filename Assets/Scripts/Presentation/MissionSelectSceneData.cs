using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // The mission select key-art scene (Assets/GameData/UI/mission_select_scene.json): where every model, card, beam
    // and light goes, the camera, its drift, the idle loops, the cloud opening and the fly-down. Display only.
    // Parsed with JsonUtility, then checked: a bad file lists every problem, one per line.
    [Serializable] public class KaCamera { public float[] position; public float pitch, yaw, fov, far; public string background; public float[] driftAmplitude; public float driftYawDegrees, driftSeconds; }
    [Serializable] public class KaPost { public float bloomIntensity, bloomThreshold, bloomScatter, vignette; }
    [Serializable] public class KaAmbient { public string sky, equator, ground; }
    [Serializable] public class KaLight { public string color; public float intensity; public float[] direction; }
    [Serializable] public class KaFog { public string color; public float density, maxDistance, lift; }
    [Serializable] public class KaSky { public string tint; public float distance; }
    [Serializable] public class KaStrip { public float[] origin, direction; }
    [Serializable] public class KaIsland { public float fromU, toU, edgeV, endU, tile; public float[] v; }
    [Serializable] public class KaLedge { public float fromU, toU, height, roadEdgeV, backEdgeV, endU; public float[] v; }
    [Serializable] public class KaRoad { public float fromU, toU, tileY; }
    [Serializable] public class KaTower { public string model, rock, shot, color; public float u, v; public int target; }
    [Serializable] public class KaEnemy { public string model; public float u, v, height, scale, aimHeight; }
    [Serializable] public class KaBoss { public string ring, glow; public float glowIntensity, glowRange; }
    [Serializable]
    public class KaShots
    {
        public int boltsPerTower; public float boltSeconds, coreLength, coreWidth, coreIntensity, tailLength, tailWidth, tailTaper, tailIntensity;
        public string beamModel; public float beamWidth, beamPulseSeconds, muzzleSize, muzzleIntensity, muzzleLight, muzzleRange;
    }
    [Serializable] public class KaFarIsland { public float angle, distance, height, scale, beamAlpha; public string beam; public int mission; }
    [Serializable] public class KaBeam { public float @base, height, bottomWidth, topWidth, intensity, alpha; }
    [Serializable] public class KaCity { public string model, windows; public int count; public float[] x, z, width; public float @base, top, topSpread, modelHeight, windowsIntensity; }
    [Serializable] public class KaMonument { public string model; public float angle, distance, scale, @base; }
    [Serializable] public class KaMonumentLook { public float body, glowIntensity, turn; public string glow; }
    [Serializable]
    public class KaCards
    {
        public string name, color, accent, space; public int count, accentEvery; public float intensity, alpha, accentAlpha;
        public float[] x, y, z, width, height, tilt;
    }
    [Serializable] public class KaHorizon { public float[] position, size; public string color; public float intensity, alpha; }
    [Serializable] public class KaSkyBeam { public float u, v, bottomWidth, topWidth, intensity, alpha; public float[] to; public string color; }
    [Serializable] public class KaMotes { public string model; public int count; public float[] u, v, height, scale; public float rise; }
    [Serializable] public class KaStreaks { public string model; public int count; public float[] u, v, height; public float rise; }
    [Serializable] public class KaAnimation { public float turretScanDegrees, turretScanSeconds, breathe, breatheSeconds, bob, bobSeconds, cardDrift, top; }
    [Serializable] public class KaIntro { public int clouds; public float seconds, distance; }
    [Serializable] public class KaFlyDown { public float seconds, endHeight, endBack, cloudsFrom, ease; }

    [Serializable]
    public class MissionSelectSceneFile
    {
        public int format, seed, layer;
        public KaCamera camera; public KaPost post; public KaAmbient ambient; public KaLight[] lights; public KaFog fog; public KaSky sky;
        public float glowBoost;
        public KaStrip strip; public KaIsland island; public KaLedge ledge; public KaRoad road;
        public string[] groundModels; public string edgeModel, roadModel, islandModel;
        public KaTower[] towers; public KaEnemy[] enemies; public KaBoss boss; public KaShots shots;
        public KaFarIsland[] farIslands; public KaBeam missionBeam; public KaCity city;
        public KaMonument[] monuments; public KaMonumentLook monumentLook;
        public KaCards[] cards; public KaHorizon[] horizon; public KaSkyBeam[] skyBeams;
        public KaMotes motes; public KaStreaks streaks; public KaAnimation animation; public KaIntro intro; public KaFlyDown flyDown;
    }

    public sealed class MissionSelectSceneData
    {
        public const string AssetsPath = "Assets/GameData/UI/mission_select_scene.json";
        public MissionSelectSceneFile File { get; private set; }

        public static MissionSelectSceneData FromAssetsFile() { return FromJson(System.IO.File.ReadAllText(AssetsPath), "mission_select_scene.json"); }

        public static MissionSelectSceneData FromJson(string json, string source = "mission_select_scene.json")
        {
            MissionSelectSceneFile f;
            try { f = JsonUtility.FromJson<MissionSelectSceneFile>(json); }
            catch (Exception e) { throw new ArgumentException(source + ": not valid JSON (" + e.Message + ")"); }
            if (f == null) throw new ArgumentException(source + ": empty file");
            var errors = new List<string>();
            Action<string, float, float, float> range = (name, v, lo, hi) => { if (!(v >= lo && v <= hi)) errors.Add(name + " must be " + lo + " to " + hi + " (found " + v + ")"); };
            Action<string, float[], int> vec = (name, v, n) => { if (v == null || v.Length != n) errors.Add(name + " must have " + n + " numbers"); };
            Action<string, float[]> span = (name, v) => { if (v == null || v.Length != 2) errors.Add(name + " must be [min, max]"); else if (v[0] > v[1]) errors.Add(name + " min is above max"); };
            Action<string, string> color = (name, hex) => { Color c; if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex, out c)) errors.Add(name + " must be #RRGGBB or #RRGGBBAA (found '" + hex + "')"); };
            Action<string, object> need = (name, o) => { if (o == null) errors.Add(name + " is missing"); };
            Action<string, string> model = (name, m) => { if (string.IsNullOrWhiteSpace(m)) errors.Add(name + " (model) is missing"); };

            if (f.format != 1) errors.Add("format must be 1 (found " + f.format + ")");
            range("layer", f.layer, 8, 31);
            range("glowBoost", f.glowBoost, 0, 10);
            need("camera", f.camera);
            if (f.camera != null)
            {
                vec("camera.position", f.camera.position, 3); range("camera.pitch", f.camera.pitch, -30, 60); range("camera.yaw", f.camera.yaw, -180, 180);
                range("camera.fov", f.camera.fov, 15, 90); range("camera.far", f.camera.far, 50, 2000); color("camera.background", f.camera.background);
                vec("camera.driftAmplitude", f.camera.driftAmplitude, 3); range("camera.driftSeconds", f.camera.driftSeconds, 2, 300); range("camera.driftYawDegrees", f.camera.driftYawDegrees, 0, 10);
            }
            need("post", f.post);
            if (f.post != null) { range("post.bloomIntensity", f.post.bloomIntensity, 0, 5); range("post.bloomThreshold", f.post.bloomThreshold, 0, 5); range("post.bloomScatter", f.post.bloomScatter, 0, 1); range("post.vignette", f.post.vignette, 0, 1); }
            need("ambient", f.ambient);
            if (f.ambient != null) { color("ambient.sky", f.ambient.sky); color("ambient.equator", f.ambient.equator); color("ambient.ground", f.ambient.ground); }
            if (f.lights == null || f.lights.Length == 0 || f.lights.Length > 4) errors.Add("lights: 1 to 4 directional lights");
            else for (int i = 0; i < f.lights.Length; i++) { color("lights[" + i + "].color", f.lights[i].color); range("lights[" + i + "].intensity", f.lights[i].intensity, 0, 8); vec("lights[" + i + "].direction", f.lights[i].direction, 3); }
            need("fog", f.fog);
            if (f.fog != null) { color("fog.color", f.fog.color); range("fog.density", f.fog.density, 0, 0.2f); range("fog.maxDistance", f.fog.maxDistance, 1, 2000); range("fog.lift", f.fog.lift, 0, 4); }
            need("sky", f.sky);
            if (f.sky != null) { color("sky.tint", f.sky.tint); if (f.camera != null) range("sky.distance", f.sky.distance, 1, f.camera.far * 0.99f); }
            need("strip", f.strip);
            if (f.strip != null) { vec("strip.origin", f.strip.origin, 2); vec("strip.direction", f.strip.direction, 2); if (f.strip.direction != null && f.strip.direction.Length == 2 && new Vector2(f.strip.direction[0], f.strip.direction[1]).sqrMagnitude < 1e-6f) errors.Add("strip.direction must not be zero"); }
            need("island", f.island); need("ledge", f.ledge); need("road", f.road);
            if (f.island != null) { range("island.tile", f.island.tile, 0.5f, 8); if (f.island.v == null || f.island.v.Length == 0) errors.Add("island.v: no rows"); if (f.island.toU <= f.island.fromU) errors.Add("island.toU must be above fromU"); }
            if (f.ledge != null) { if (f.ledge.v == null || f.ledge.v.Length == 0) errors.Add("ledge.v: no rows"); range("ledge.height", f.ledge.height, 0, 10); if (f.ledge.toU <= f.ledge.fromU) errors.Add("ledge.toU must be above fromU"); }
            if (f.road != null) { range("road.tileY", f.road.tileY, 0, 1); if (f.road.toU <= f.road.fromU) errors.Add("road.toU must be above fromU"); }
            if (f.groundModels == null || f.groundModels.Length == 0) errors.Add("groundModels: none");
            model("edgeModel", f.edgeModel); model("roadModel", f.roadModel); model("islandModel", f.islandModel);

            int nEnemies = f.enemies != null ? f.enemies.Length : 0;
            if (nEnemies == 0) errors.Add("enemies: none");
            else for (int i = 0; i < nEnemies; i++) { var e = f.enemies[i]; model("enemies[" + i + "]", e.model); range("enemies[" + i + "].scale", e.scale, 0.1f, 10); range("enemies[" + i + "].height", e.height, -5, 20); }
            if (f.towers == null || f.towers.Length == 0) errors.Add("towers: none");
            else for (int i = 0; i < f.towers.Length; i++)
                {
                    var t = f.towers[i]; string at = "towers[" + i + "]";
                    model(at, t.model); model(at + ".rock", t.rock); color(at + ".color", t.color);
                    if (t.target < 0 || t.target >= nEnemies) errors.Add(at + ".target must be an enemy index 0 to " + (nEnemies - 1) + " (found " + t.target + ")");
                    if (t.shot != "bolts" && t.shot != "beam") errors.Add(at + ".shot must be 'bolts' or 'beam' (found '" + t.shot + "')");
                }
            need("boss", f.boss);
            if (f.boss != null) { model("boss.ring", f.boss.ring); color("boss.glow", f.boss.glow); range("boss.glowIntensity", f.boss.glowIntensity, 0, 50); range("boss.glowRange", f.boss.glowRange, 0, 50); }
            need("shots", f.shots);
            if (f.shots != null)
            {
                var s = f.shots;
                range("shots.boltsPerTower", s.boltsPerTower, 0, 8); range("shots.boltSeconds", s.boltSeconds, 0.1f, 10);
                range("shots.coreLength", s.coreLength, 0.05f, 5); range("shots.coreWidth", s.coreWidth, 0.01f, 2); range("shots.coreIntensity", s.coreIntensity, 0, 50);
                range("shots.tailLength", s.tailLength, 0.05f, 10); range("shots.tailWidth", s.tailWidth, 0.01f, 3); range("shots.tailTaper", s.tailTaper, 0, 1); range("shots.tailIntensity", s.tailIntensity, 0, 50);
                model("shots.beamModel", s.beamModel); range("shots.beamWidth", s.beamWidth, 0.1f, 10); range("shots.beamPulseSeconds", s.beamPulseSeconds, 0.1f, 20);
                range("shots.muzzleSize", s.muzzleSize, 0.01f, 2); range("shots.muzzleIntensity", s.muzzleIntensity, 0, 50); range("shots.muzzleLight", s.muzzleLight, 0, 20); range("shots.muzzleRange", s.muzzleRange, 0, 20);
            }
            if (f.farIslands == null || f.farIslands.Length == 0) errors.Add("farIslands: none");
            else
            {
                for (int i = 0; i < f.farIslands.Length; i++) { color("farIslands[" + i + "].beam", f.farIslands[i].beam); range("farIslands[" + i + "].beamAlpha", f.farIslands[i].beamAlpha, 0, 1); range("farIslands[" + i + "].distance", f.farIslands[i].distance, 5, 1000); }
                if (f.farIslands.Count(x => x.mission == 1) != 1) errors.Add("farIslands: exactly one must be mission 1 (the fly-down goes there)");
            }
            need("missionBeam", f.missionBeam);
            if (f.missionBeam != null) { range("missionBeam.alpha", f.missionBeam.alpha, 0, 1); range("missionBeam.height", f.missionBeam.height, 1, 500); }
            need("city", f.city);
            if (f.city != null)
            {
                var c = f.city; model("city", c.model); range("city.count", c.count, 0, 600); span("city.x", c.x); span("city.z", c.z); span("city.width", c.width);
                range("city.modelHeight", c.modelHeight, 0.1f, 100); color("city.windows", c.windows); range("city.windowsIntensity", c.windowsIntensity, 0, 5);
                if (c.top > 0) errors.Add("city.top must stay below the islands (0 or lower, found " + c.top + ")");
                if (c.@base >= c.top - c.topSpread) errors.Add("city.base must be below the lowest top (top - topSpread)");
            }
            if (f.monuments == null) errors.Add("monuments is missing");
            else for (int i = 0; i < f.monuments.Length; i++) { model("monuments[" + i + "]", f.monuments[i].model); range("monuments[" + i + "].scale", f.monuments[i].scale, 1, 200); }
            need("monumentLook", f.monumentLook);
            if (f.monumentLook != null) { range("monumentLook.body", f.monumentLook.body, 0, 1); color("monumentLook.glow", f.monumentLook.glow); }
            if (f.cards == null) errors.Add("cards is missing");
            else for (int i = 0; i < f.cards.Length; i++)
                {
                    var c = f.cards[i]; string at = "cards[" + i + "]";
                    range(at + ".count", c.count, 0, 200); color(at + ".color", c.color); color(at + ".accent", c.accent); range(at + ".alpha", c.alpha, 0, 1); range(at + ".accentAlpha", c.accentAlpha, 0, 1);
                    span(at + ".x", c.x); span(at + ".y", c.y); span(at + ".z", c.z); span(at + ".width", c.width); span(at + ".height", c.height); span(at + ".tilt", c.tilt);
                    if (c.space != "world" && c.space != "strip") errors.Add(at + ".space must be 'world' or 'strip'");
                }
            if (f.horizon == null) errors.Add("horizon is missing");
            else for (int i = 0; i < f.horizon.Length; i++) { vec("horizon[" + i + "].position", f.horizon[i].position, 3); vec("horizon[" + i + "].size", f.horizon[i].size, 2); color("horizon[" + i + "].color", f.horizon[i].color); }
            if (f.skyBeams == null) errors.Add("skyBeams is missing");
            else for (int i = 0; i < f.skyBeams.Length; i++) { vec("skyBeams[" + i + "].to", f.skyBeams[i].to, 3); color("skyBeams[" + i + "].color", f.skyBeams[i].color); range("skyBeams[" + i + "].alpha", f.skyBeams[i].alpha, 0, 1); }
            need("motes", f.motes);
            if (f.motes != null) { model("motes", f.motes.model); range("motes.count", f.motes.count, 0, 1000); span("motes.u", f.motes.u); span("motes.v", f.motes.v); span("motes.height", f.motes.height); span("motes.scale", f.motes.scale); }
            need("streaks", f.streaks);
            if (f.streaks != null) { model("streaks", f.streaks.model); range("streaks.count", f.streaks.count, 0, 200); span("streaks.u", f.streaks.u); span("streaks.v", f.streaks.v); span("streaks.height", f.streaks.height); }
            need("animation", f.animation);
            if (f.animation != null)
            {
                var a = f.animation;
                range("animation.turretScanDegrees", a.turretScanDegrees, 0, 45); range("animation.turretScanSeconds", a.turretScanSeconds, 0.2f, 60);
                range("animation.breathe", a.breathe, 0, 0.2f); range("animation.breatheSeconds", a.breatheSeconds, 0.2f, 60);
                range("animation.bob", a.bob, 0, 2); range("animation.bobSeconds", a.bobSeconds, 0.2f, 60); range("animation.cardDrift", a.cardDrift, 0, 5); range("animation.top", a.top, 1, 50);
            }
            need("intro", f.intro);
            if (f.intro != null) { range("intro.clouds", f.intro.clouds, 4, 64); range("intro.seconds", f.intro.seconds, 0.3f, 10); range("intro.distance", f.intro.distance, 0.5f, 20); }
            need("flyDown", f.flyDown);
            if (f.flyDown != null)
            {
                range("flyDown.seconds", f.flyDown.seconds, 0.3f, 10); range("flyDown.endHeight", f.flyDown.endHeight, 0.5f, 100); range("flyDown.endBack", f.flyDown.endBack, 0, 100);
                range("flyDown.cloudsFrom", f.flyDown.cloudsFrom, 0, 0.95f); range("flyDown.ease", f.flyDown.ease, 1, 6);
            }
            if (errors.Count > 0) throw new ArgumentException(source + " has problems:\n" + string.Join("\n", errors));
            return new MissionSelectSceneData { File = f };
        }

        // Every model name the scene asks for (the self tests check each one is in the art library).
        public IEnumerable<string> ModelNames()
        {
            var f = File;
            foreach (var g in f.groundModels) yield return g;
            yield return f.edgeModel; yield return f.roadModel; yield return f.islandModel;
            foreach (var t in f.towers) { yield return t.model; yield return t.rock; }
            foreach (var e in f.enemies) yield return e.model;
            yield return f.boss.ring; yield return f.shots.beamModel; yield return f.city.model;
            foreach (var m in f.monuments) yield return m.model;
            yield return f.motes.model; yield return f.streaks.model;
        }

        // ------------------------------------------------------------------ geometry shared by the scene and the self tests
        public Vector3 StripDirection { get { var d = File.strip.direction; return new Vector3(d[0], 0, d[1]).normalized; } }
        public Vector3 StripRight { get { var d = StripDirection; return new Vector3(d.z, 0, -d.x); } }
        public float StripYaw { get { var d = StripDirection; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; } }
        public Vector3 Strip(float u, float v, float y = 0)
        {
            var o = File.strip.origin;
            return new Vector3(o[0], y, o[1]) + StripDirection * u + StripRight * v;
        }

        public Vector3 CameraPosition { get { var p = File.camera.position; return new Vector3(p[0], p[1], p[2]); } }
        public Quaternion CameraRotation { get { return Quaternion.Euler(File.camera.pitch, File.camera.yaw, 0); } }

        // A point seen 'angle' degrees to the right of the camera's heading, 'distance' away (horizontally), at height y.
        public Vector3 Ahead(float angle, float distance, float y)
        {
            float a = (File.camera.yaw + angle) * Mathf.Deg2Rad; var c = CameraPosition;
            return new Vector3(c.x + Mathf.Sin(a) * distance, y, c.z + Mathf.Cos(a) * distance);
        }

        public Vector3 MissionIsland(int mission)
        {
            var i = File.farIslands.FirstOrDefault(x => x.mission == mission) ?? File.farIslands[0];
            return Ahead(i.angle, i.distance, i.height);
        }

        // The camera during the fly-down (t 0..1): from the key-art pose over and down to the Mission 1 island.
        public void FlyPose(float t, out Vector3 position, out Quaternion rotation)
        {
            var fd = File.flyDown;
            t = Mathf.Clamp01(t);
            // ease in and out: slow start, fast middle, a gentle arrival (ease = the curve's power)
            float e = t < 0.5f ? 0.5f * Mathf.Pow(2 * t, fd.ease) : 1 - 0.5f * Mathf.Pow(2 * (1 - t), fd.ease);
            var island = MissionIsland(1);
            Vector3 start = CameraPosition, flat = island - start; flat.y = 0;
            Vector3 end = island - flat.normalized * fd.endBack + Vector3.up * fd.endHeight;
            Vector3 mid = Vector3.Lerp(start, end, 0.5f) + Vector3.up * fd.endHeight;     // arc over the battle
            position = Vector3.Lerp(Vector3.Lerp(start, mid, e), Vector3.Lerp(mid, end, e), e);
            var endRot = Quaternion.LookRotation((island - end).normalized, Vector3.up);
            rotation = Quaternion.Slerp(CameraRotation, endRot, e);
        }

        // How closed the fly-down's clouds are (0 open .. 1 closed) at t.
        public float FlyClouds(float t)
        {
            float from = File.flyDown.cloudsFrom;
            float x = Mathf.Clamp01((t - from) / Mathf.Max(0.01f, 1 - from));
            return x * x * (3 - 2 * x);
        }

        // Exponential fog factor (0 clear .. 1 fog colour) at a distance, as the scene bakes it into each model.
        public float FogAt(float distance)
        {
            return 1 - Mathf.Exp(-File.fog.density * Mathf.Min(Mathf.Max(0, distance), File.fog.maxDistance));
        }

        public static Color ParseColor(string hex) { Color c; return ColorUtility.TryParseHtmlString(hex, out c) ? c : Color.magenta; }
    }
}
