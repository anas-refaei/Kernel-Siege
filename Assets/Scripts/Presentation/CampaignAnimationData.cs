using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace KernelSiege
{
    // Tuning of the campaign animations (Assets/GameData/Animation/campaign_animation.json). Display only:
    // nothing here changes the simulation. Field names = JSON keys. Times in "turns" are fractions of one
    // playback turn (so they scale with the playback speed); "seconds" are real seconds at 1x (divided by the speed).
    [Serializable] public class CampaignAnimationFile
    {
        public string format, defaultMode;
        public float extrasMaxSpeed;          // smoke, dust, sparks, lights, shake and the Boss focus only at speeds <= this
        public float laneWidth;
        public AnimTurnData turn;
        public AnimHitData hit;
        public AnimShakeData shake;
        public AnimBossData boss;
        public AnimTowerData tower;
        public AnimTankData tank;
        public AnimTheftData theft;
        public AnimTypeData[] types;
    }
    [Serializable] public class AnimTurnData { public float shotAt, moveFrom, chargeTurns, boltTurns, beamTurns, anticipationTurns, spawnTurns; }
    [Serializable] public class AnimHitData { public float flashSeconds, squash; public int sparks; }
    [Serializable] public class AnimShakeData { public float bossStep, bossEntrance, explosion, seconds; }
    [Serializable] public class AnimBossData { public float focusSeconds, focusZoom, bannerSeconds, rearDegrees; }
    [Serializable] public class AnimTowerData { public float chargeScale, recoilDistance, overshoot, springFrequency, idleScanDegrees, idleScanSeconds, muzzleFlashSize; }
    [Serializable] public class AnimTankData { public float turnWeight, suspensionPitch, suspensionRoll, turretSpeed, dustEveryTurns, exhaustSeconds; }
    [Serializable] public class AnimTheftData { public float startTurns, grabTurns; }
    [Serializable] public class AnimTypeData
    {
        public string type;
        public float ease;            // 1 = linear; higher = heavier slow-in / slow-out between tiles
        public float lean;            // degrees leaned into turns
        public float anticipation;    // degrees leaned back just before a move
        public float hopHeight, landSquash, hover, bob, bobSpeed;
        public float deathSeconds;
        public bool dust, pivotTurns, centerLane;
    }

    // The checked tuning.
    public sealed class CampaignAnimation
    {
        public CampaignAnimationFile Data { get; private set; }
        readonly Dictionary<EnemyPreset, AnimTypeData> types = new Dictionary<EnemyPreset, AnimTypeData>();
        public bool FullByDefault { get { return Data.defaultMode == "Full"; } }
        public AnimTypeData Type(EnemyPreset p) { return types[p]; }
        // Extras (smoke, dust, sparks, lights, shake, the Boss camera focus) are skipped above this speed.
        public bool Extras(float speed) { return speed <= Data.extrasMaxSpeed + 0.001f; }
        // Real seconds for a duration given in turns.
        public static float Seconds(float turns, float secondsPerTurn, float speed) { return turns * secondsPerTurn / Mathf.Max(0.01f, speed); }

        public const string Format = "kernel-siege-animation/1";
        public const string DefaultPath = "GameData/Animation/campaign_animation.json";   // under Assets/

        public static CampaignAnimation FromJson(string json, string source = "campaign_animation.json")
        {
            var errors = new List<string>();
            CampaignAnimationFile f = null;
            if (string.IsNullOrWhiteSpace(json)) errors.Add("the file is empty");
            else
            {
                try { f = JsonUtility.FromJson<CampaignAnimationFile>(json); }
                catch (Exception e) { errors.Add("not valid JSON: " + e.Message); }
            }
            var a = new CampaignAnimation { Data = f };
            if (f != null) a.Validate(errors);
            if (errors.Count > 0) throw new MissionDataException(source, errors);
            return a;
        }

        public static CampaignAnimation FromAssetsFile(string relativePath = DefaultPath)
        {
            string path = Path.Combine(Application.dataPath, relativePath);
            if (!File.Exists(path)) throw new MissionDataException(relativePath, new List<string> { "file not found: " + path });
            return FromJson(File.ReadAllText(path), relativePath);
        }

        void Validate(List<string> e)
        {
            var f = Data;
            Action<string, float, float, float> range = (name, v, lo, hi) => { if (!(v >= lo && v <= hi)) e.Add(name + " must be " + lo + " to " + hi + " (found " + v + ")"); };
            if (f.format != Format) e.Add("format must be \"" + Format + "\" (found \"" + f.format + "\")");
            if (f.defaultMode != "Full" && f.defaultMode != "Simple") e.Add("defaultMode must be \"Full\" or \"Simple\" (found \"" + f.defaultMode + "\")");
            range("extrasMaxSpeed", f.extrasMaxSpeed, 0, 16);
            range("laneWidth", f.laneWidth, 0, 0.3f);
            if (f.turn == null) e.Add("turn block is missing");
            else
            {
                var t = f.turn;
                range("turn.shotAt", t.shotAt, 0.05f, 0.9f);
                range("turn.moveFrom", t.moveFrom, 0.05f, 0.95f);
                if (t.moveFrom <= t.shotAt) e.Add("turn.moveFrom must come after turn.shotAt (shots land, then enemies move)");
                range("turn.chargeTurns", t.chargeTurns, 0, 0.5f);
                range("turn.boltTurns", t.boltTurns, 0.01f, 0.5f);
                range("turn.beamTurns", t.beamTurns, 0.01f, 0.5f);
                if (t.chargeTurns + Math.Max(t.boltTurns, t.beamTurns) > t.shotAt) e.Add("turn.chargeTurns + the slower projectile must land by turn.shotAt (" + t.shotAt + ")");
                range("turn.anticipationTurns", t.anticipationTurns, 0, t.moveFrom);
                range("turn.spawnTurns", t.spawnTurns, 0, 1);
            }
            if (f.hit == null) e.Add("hit block is missing"); else { range("hit.flashSeconds", f.hit.flashSeconds, 0, 2); range("hit.squash", f.hit.squash, 0, 0.6f); range("hit.sparks", f.hit.sparks, 0, 40); }
            if (f.shake == null) e.Add("shake block is missing"); else { range("shake.bossStep", f.shake.bossStep, 0, 1); range("shake.bossEntrance", f.shake.bossEntrance, 0, 1); range("shake.explosion", f.shake.explosion, 0, 1); range("shake.seconds", f.shake.seconds, 0, 3); }
            if (f.boss == null) e.Add("boss block is missing"); else { range("boss.focusSeconds", f.boss.focusSeconds, 0, 6); range("boss.focusZoom", f.boss.focusZoom, 0.2f, 1); range("boss.bannerSeconds", f.boss.bannerSeconds, 0, 8); range("boss.rearDegrees", f.boss.rearDegrees, 0, 60); }
            if (f.tower == null) e.Add("tower block is missing");
            else
            {
                range("tower.chargeScale", f.tower.chargeScale, 0.5f, 1); range("tower.recoilDistance", f.tower.recoilDistance, 0, 0.5f);
                range("tower.overshoot", f.tower.overshoot, 0, 0.9f); range("tower.springFrequency", f.tower.springFrequency, 0.2f, 10);
                range("tower.idleScanDegrees", f.tower.idleScanDegrees, 0, 180); range("tower.idleScanSeconds", f.tower.idleScanSeconds, 0.5f, 30);
                range("tower.muzzleFlashSize", f.tower.muzzleFlashSize, 0, 2);
            }
            if (f.tank == null) e.Add("tank block is missing");
            else
            {
                range("tank.turnWeight", f.tank.turnWeight, 0.05f, 3); range("tank.suspensionPitch", f.tank.suspensionPitch, 0, 20); range("tank.suspensionRoll", f.tank.suspensionRoll, 0, 20);
                range("tank.turretSpeed", f.tank.turretSpeed, 0.1f, 30); range("tank.dustEveryTurns", f.tank.dustEveryTurns, 0.02f, 1); range("tank.exhaustSeconds", f.tank.exhaustSeconds, 0.05f, 5);
            }
            if (f.theft == null) e.Add("theft block is missing");
            else
            {
                range("theft.startTurns", f.theft.startTurns, 0.5f, 0.95f); range("theft.grabTurns", f.theft.grabTurns, 0.01f, 0.4f);
                if (f.turn != null && f.theft.startTurns <= f.turn.moveFrom) e.Add("theft.startTurns must come after turn.moveFrom (the thief walks to the tower first)");
                if (f.theft.startTurns + f.theft.grabTurns >= 1) e.Add("theft.startTurns + theft.grabTurns must end before the turn ends (then it warps out)");
            }
            if (f.types == null) { e.Add("types: the per-enemy table is missing"); return; }
            foreach (var t in f.types)
            {
                EnemyPreset p;
                if (t == null || !Enum.TryParse(t.type, out p)) { e.Add("types: unknown enemy type \"" + (t != null ? t.type : "") + "\""); continue; }
                if (types.ContainsKey(p)) { e.Add("types: " + p + " is listed twice"); continue; }
                string at = "types." + p + ".";
                range(at + "ease", t.ease, 1, 6); range(at + "lean", t.lean, 0, 45); range(at + "anticipation", t.anticipation, 0, 30);
                range(at + "hopHeight", t.hopHeight, 0, 1); range(at + "landSquash", t.landSquash, 0, 0.6f); range(at + "hover", t.hover, 0, 1);
                range(at + "bob", t.bob, 0, 0.5f); range(at + "bobSpeed", t.bobSpeed, 0, 20); range(at + "deathSeconds", t.deathSeconds, 0.1f, 8);
                types[p] = t;
            }
            foreach (EnemyPreset p in Enum.GetValues(typeof(EnemyPreset)))
                if (!types.ContainsKey(p)) e.Add("types: " + p + " is missing");
        }
    }
}
