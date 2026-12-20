#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;
using UnityEngine;

// Phase 3C: the campaign animation data file and the exactness of the animated paths.
// The animations only play the simulation back: at the end of every turn each enemy must stand on the
// tile the simulation recorded, a tank's corner turn and drive must fit inside the turn, and durations
// must shrink with the playback speed. Called from KernelSiegeMissionTests.Run.
public static class KernelSiegeCampaignAnimationTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: animation " + label); }
    static string Error(string json)
    {
        try { CampaignAnimation.FromJson(json, "x.json"); return null; }
        catch (ArgumentException e) { return e.Message; }
    }

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        var anim = DataFile();
        BrokenFiles();
        var motion = RealMotion();
        PathShapes(motion, anim);
        RecordedTilesAtTurnEnds(real, motion, anim);
        SpiderGait(motion, anim);
        SpiderModel(motion, anim, real.EnemyTypes[EnemyPreset.Boss].Scale);
        TankModel(anim);
        FracturedTower();
        DefeatTimeline(anim);
        return assertions;
    }

    // ------------------------------------------------------------------ the data file
    static CampaignAnimation DataFile()
    {
        var a = CampaignAnimation.FromAssetsFile();
        Check(a.Data.format == CampaignAnimation.Format, "file: format");
        Check(a.FullByDefault, "file: Full is the default look");
        foreach (EnemyPreset p in Enum.GetValues(typeof(EnemyPreset))) Check(a.Type(p) != null, "file: tuning for " + p);
        Check(a.Type(EnemyPreset.Tank).pivotTurns && a.Type(EnemyPreset.Boss).pivotTurns && !a.Type(EnemyPreset.Scout).pivotTurns && !a.Type(EnemyPreset.Swarm).pivotTurns && !a.Type(EnemyPreset.Carrier).pivotTurns,
            "file: the Tank and the spider Boss turn in place at corners, the light units round them");
        Check(a.Extras(1) && a.Extras(2) && !a.Extras(4), "speed: extras at 1x and 2x, skipped at 4x");
        Check(Mathf.Abs(CampaignAnimation.Seconds(0.5f, 0.5f, 1) - 0.25f) < 1e-6f && Mathf.Abs(CampaignAnimation.Seconds(0.5f, 0.5f, 4) - 0.0625f) < 1e-6f, "speed: turn fractions shrink with the playback speed");
        var t = a.Data.turn;
        Check(t.chargeTurns + Math.Max(t.boltTurns, t.beamTurns) <= t.shotAt && t.shotAt < t.moveFrom, "file: shots land before the moves start");
        Check(a.Data.theft.startTurns > t.moveFrom && a.Data.theft.startTurns + a.Data.theft.grabTurns < 1, "file: the theft fits in the turn");
        var art = KernelSiegeArt.Load();
        Check(art.CampaignAnimationJson != null && CampaignAnimation.FromJson(art.CampaignAnimationJson.text).FullByDefault == a.FullByDefault, "file: in the art library");
        return a;
    }

    static void BrokenFiles()
    {
        var good = JsonUtility.ToJson(CampaignAnimation.FromAssetsFile().Data);
        Check(Error(good) == null, "broken: the real file round-trips");
        Check(Error("").Contains("empty"), "broken: empty file");
        Check(Error("{ nope").Contains("JSON") || Error("{ nope") != null, "broken: not JSON");
        Func<Action<CampaignAnimationFile>, string> with = change =>
        {
            var f = JsonUtility.FromJson<CampaignAnimationFile>(good);
            change(f);
            return Error(JsonUtility.ToJson(f)) ?? "";
        };
        Check(with(f => f.format = "x").Contains("format"), "broken: format");
        Check(with(f => f.defaultMode = "Fancy").Contains("defaultMode"), "broken: default mode");
        Check(with(f => f.turn.moveFrom = 0.2f).Contains("turn.moveFrom must come after turn.shotAt"), "broken: moves before shots");
        Check(with(f => f.turn.chargeTurns = 0.25f).Contains("land by turn.shotAt"), "broken: projectile lands too late");
        Check(with(f => f.theft.startTurns = 0.35f).Contains("theft.startTurns"), "broken: theft before the move");
        Check(with(f => f.laneWidth = 0.6f).Contains("laneWidth"), "broken: lane wider than a tile allows");
        Check(with(f => f.types = f.types.Where(x => x.type != "Boss").ToArray()).Contains("types: Boss is missing"), "broken: a missing enemy type");
        Check(with(f => f.types[0].type = "Dragon").Contains("unknown enemy type"), "broken: unknown enemy type");
        Check(with(f => f.types[1].type = f.types[0].type).Contains("listed twice"), "broken: duplicate enemy type");
        Check(with(f => f.types[0].ease = 0).Contains("ease"), "broken: ease below 1");
        Check(with(f => f.spider = null).Contains("spider."), "broken: an empty spider block");   // JsonUtility fills an absent block with zeros
        Check(with(f => f.spider.metaAngle = 0).Contains("spider.metaAngle"), "broken: spider leg slope");
        Check(with(f => f.spider.driveBursts = 1).Contains("spider.driveBursts"), "broken: spider bursts per tile");
        Check(with(f => f.tank.wheelRadius = 0).Contains("tank.wheelRadius"), "broken: tank wheel radius");
        Check(with(f => f.defeat = null).Contains("defeat."), "broken: an empty defeat block");
        Check(with(f => f.defeat.breakStart = 0.5f).Contains("defeat.breakStart must come after defeat.crackEnd"), "broken: defeat phases out of order");
        Check(with(f => f.defeat.fadeEnd = f.defeat.collapseStart).Contains("defeat.fadeEnd must come after defeat.collapseStart"), "broken: no time to fade");
        Check(with(f => f.defeat.warnBigStolen = f.defeat.warnSmallStolen).Contains("defeat.warnSmallStolen"), "broken: warning thresholds");
    }

    // ------------------------------------------------------------------ the paths
    static CampaignMotion RealMotion()
    {
        var level = LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
        var centers = level.road.waypoints.Select(w => new Vector3(w.x, 0, w.z)).ToList();
        var last = centers[centers.Count - 1];
        var vault = level.vault.Position; vault.y = 0;
        return new CampaignMotion(centers, Vector3.Lerp(last, vault, 0.7f));
    }

    static void PathShapes(CampaignMotion m, CampaignAnimation a)
    {
        foreach (float p in new[] { 1f, 1.5f, 2.8f })
        {
            Check(CampaignMotion.Ease(0, p) == 0 && Mathf.Abs(CampaignMotion.Ease(1, p) - 1) < 1e-6f && Mathf.Abs(CampaignMotion.Ease(0.5f, p) - 0.5f) < 1e-6f, "ease: ends and middle (power " + p + ")");
            float prev = -1; bool rising = true;
            for (int i = 0; i <= 50; i++) { float e = CampaignMotion.Ease(i / 50f, p); rising &= e >= prev; prev = e; }
            Check(rising, "ease: never goes backwards (power " + p + ")");
        }
        int corners = 0;
        for (int t = 0; t < m.Count; t++)
        {
            if (m.IsCorner(t)) corners++;
            var side = Vector3.Cross(Vector3.up, m.Tangent(t)).normalized * a.Data.laneWidth;
            Check(m.InsideTile(m.Point(t), t, 0.25f) && m.InsideTile(m.Point(t) + side, t, 0.49f) && m.InsideTile(m.Point(t) - side, t, 0.49f), "arc: tile " + t + " (with lanes) stays on its tile");
            if (t + 1 < m.Count) Check(Vector3.Distance(m.Point(t + 0.5f - 1e-4f), m.Point(t + 0.5f + 1e-4f)) < 1e-2f, "arc: no jump between tiles " + t + " and " + (t + 1));
        }
        Check(corners >= 4, "arc: the road has corners (" + corners + ")");
        // a corner on the light path is an arc: its middle is cut inside the corner, not the tile centre
        int c = Enumerable.Range(1, m.Count - 2).First(m.IsCorner);
        Check(Vector3.Distance(m.Point(c), m.Center(c)) > 0.1f, "arc: light units round the corner at tile " + c);
    }

    // ------------------------------------------------------------------ 3C-2: the spider's gait
    // Every move along the real road: the body starts and ends on the recorded tiles (facing along the road),
    // turns in place at corners, and its feet follow the tetrapod plan: per burst exactly one group swings,
    // a planted foot never moves, and every foot ends on its rest spot around the final tile.
    static void SpiderGait(CampaignMotion m, CampaignAnimation a)
    {
        var d = a.Data; float ease = a.Type(EnemyPreset.Boss).ease;
        Check(CampaignSpiderRig.GroupOf(true, 1) == 0 && CampaignSpiderRig.GroupOf(false, 2) == 0 && CampaignSpiderRig.GroupOf(true, 3) == 0 && CampaignSpiderRig.GroupOf(false, 4) == 0
           && CampaignSpiderRig.GroupOf(false, 1) == 1 && CampaignSpiderRig.GroupOf(true, 2) == 1 && CampaignSpiderRig.GroupOf(false, 3) == 1 && CampaignSpiderRig.GroupOf(true, 4) == 1,
            "spider: tetrapod groups L1 R2 L3 R4 and R1 L2 R3 L4");
        var homes = new[] { new Vector3(-0.8f, 0, 0.6f), new Vector3(0.9f, 0, 0.1f), new Vector3(-0.85f, 0, -0.5f), new Vector3(0.8f, 0, -0.7f) };
        int moves = 0, corners = 0;
        for (int from = 0; from < m.Count; from++)
            foreach (int step in new[] { 1, 2 })
            {
                int to = Math.Min(from + step, m.Count);
                if (to == from || (step == 2 && to == from + 1)) continue;
                string tag = "gait " + from + ">" + to + ": ";
                var g = new CampaignGait(m, from, to, d.tank.turnWeight, d.spider, ease);
                moves++;
                Vector3 p; Quaternion r;
                g.Pose(0, out p, out r);
                Check(Vector3.Distance(p, m.Center(from)) < 1e-4f && Quaternion.Angle(r, Quaternion.LookRotation(m.TankRestHeading(from))) < 0.5f, tag + "starts on its tile, facing along the road");
                g.Pose(1, out p, out r);
                Check(Vector3.Distance(p, m.Center(to)) < 1e-4f && Quaternion.Angle(r, Quaternion.LookRotation(m.TankRestHeading(to))) < 0.5f, tag + "ends on the recorded tile, facing along the road");
                Check(g.Bursts.Count >= d.spider.driveBursts * (to - from) && g.Bursts[g.Bursts.Count - 1].U1 == 1, tag + "the bursts cover the whole move");
                if (m.IsCorner(from) && Vector3.Angle(m.TankRestHeading(from), m.DirOut(from)) > 1)
                {
                    corners++;
                    var b0 = g.Bursts[0];
                    Check(b0.Rotate && Vector3.Distance(b0.P0, m.Center(from)) < 1e-4f && Vector3.Distance(b0.P1, m.Center(from)) < 1e-4f, tag + "turns on the spot first, shuffling its legs");
                }
                bool groups = true, planted = true, onRoad = true;
                for (int j = 0; j < g.Bursts.Count; j++)
                {
                    var b = g.Bursts[j];
                    float land = g.LandAt(j), uEnd = b.U0 + (b.U1 - b.U0) * 0.995f;
                    for (int k = 0; k <= 6; k++)
                    {
                        float frac = 0.02f + 0.96f * k / 6f;
                        if (Mathf.Abs(frac - b.Move) < 0.005f) continue;          // not on the landing instant itself
                        float u = b.U0 + (b.U1 - b.U0) * frac;
                        g.Pose(u, out p, out r);
                        if (to < m.Count) onRoad &= Enumerable.Range(from, to - from + 1).Any(x => m.InsideTile(p, x, 0.501f));   // the last step walks into the tower
                        foreach (var home in homes)
                            for (int grp = 0; grp < 2; grp++)
                            {
                                bool sw, sw2;
                                var foot = g.Foot(grp, home, u, 0.1f, d.spider.lead, out sw);
                                groups &= sw == (grp == j % 2 && u < land);
                                if (!sw) planted &= Vector3.Distance(foot, g.Foot(grp, home, uEnd, 0.1f, d.spider.lead, out sw2)) < 1e-4f;
                            }
                    }
                }
                Check(groups, tag + "one leg group swings per burst, the other stands");
                Check(planted, tag + "planted feet do not slide");
                Check(onRoad, tag + "the body stays on the road");
                bool home1 = true;
                foreach (var home in homes) for (int grp = 0; grp < 2; grp++) { bool sw; home1 &= Vector3.Distance(g.Foot(grp, home, 1, 0.1f, d.spider.lead, out sw), g.End + g.EndRot * home) < 1e-4f && !sw; }
                Check(home1, tag + "every foot ends on its rest spot");
            }
        Check(moves > 20 && corners >= 4, "gait coverage: " + moves + " moves, " + corners + " at corners");
    }

    // The real Enemy_Boss_Spider: 8 legs of 3 joints, knees above the body, and the IK puts every foot on its
    // target through a corner turn and a two-tile walk (so planted feet stay exactly where they were put down).
    static void SpiderModel(CampaignMotion m, CampaignAnimation a, float missionScale)
    {
        var art = KernelSiegeArt.Load();
        var prefab = art.MapModel("Enemy_Boss_Spider");
        Check(prefab != null && art.Enemy(EnemyPreset.Boss) != null && art.Enemy(EnemyPreset.Boss) != prefab, "spider: Enemy_Boss_Spider in the art library, the original Boss kept");
        var go = UnityEngine.Object.Instantiate(prefab);
        try
        {
            var root = go.transform; root.localScale *= missionScale;      // as CampaignPlayback spawns it
            var visual = TowerView.Find(root, "VisualRoot");
            var rig = CampaignSpiderRig.TryCreate(root, visual);
            Check(rig != null && rig.Legs.Count == 8, "spider: 8 legs with femur, tibia, metatarsus and foot");
            Check(rig.Legs.Count(l => l.Left) == 4 && rig.Legs.All(l => l.Group == CampaignSpiderRig.GroupOf(l.Left, l.Index)), "spider: 4 legs a side in tetrapod groups");
            Check(rig.Legs.All(l => l.Tibia.position.y > l.Femur.position.y + 0.05f), "spider: knees above the body at rest");
            Check(TowerView.Find(visual, "Abdomen") != null && TowerView.Find(visual, "Palp_L") != null && TowerView.Find(visual, "Palp_R") != null && TowerView.Find(visual, "Crystals") != null,
                "spider: abdomen (with its crystals) and pedipalps");
            var d = a.Data; float ease = a.Type(EnemyPreset.Boss).ease;
            int c = Enumerable.Range(1, m.Count - 2).First(t => m.IsCorner(t) && Vector3.Angle(m.TankRestHeading(t), m.DirOut(t)) > 1);
            foreach (var move in new[] { new { a = c, b = c + 1 }, new { a = 0, b = 2 } })
            {
                var g = new CampaignGait(m, move.a, move.b, d.tank.turnWeight, d.spider, ease);
                float worst = 0, knee = float.MaxValue; string kneeAt = "";
                for (int i = 1; i < 200; i++)
                {
                    float u = i / 200f; Vector3 p; Quaternion r;
                    g.Pose(u, out p, out r);
                    root.SetPositionAndRotation(p, r);
                    rig.Update(new CampaignSpiderRig.Frame { Gait = g, U = u, Moving = true, Time = u, Scale = root.lossyScale.x }, d.spider, 0.01f);
                    foreach (var l in rig.Legs)
                    {
                        worst = Mathf.Max(worst, Vector3.Distance(l.Foot.position, l.Target));
                        float above = l.Tibia.position.y - l.Femur.position.y;
                        if (above < knee) { knee = above; var flat = l.Target - l.Femur.position; flat.y = 0; kneeAt = l.Name + " at u=" + u.ToString("0.00") + ", foot " + flat.magnitude.ToString("0.00") + " out"; }
                    }
                }
                string tag = "spider walk " + move.a + ">" + move.b + ": ";
                Check(worst < 0.01f, tag + "every foot reaches its target (worst " + worst.ToString("0.0000") + ")");
                Check(knee > 0, tag + "knees stay above the body (lowest " + knee.ToString("0.000") + ": " + kneeAt + ")");
            }
            rig.Restore();
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    // ------------------------------------------------------------------ 3C-2: the animated tank
    static void TankModel(CampaignAnimation a)
    {
        Check(CampaignTankRig.TrackDistance(1, 0, -0.3f) == 1 && CampaignTankRig.TrackDistance(1, 0, 0.3f) == 1, "tank: driving straight runs both tracks the same");
        Check(CampaignTankRig.TrackDistance(0, 0.5f, -0.3f) > 0 && CampaignTankRig.TrackDistance(0, 0.5f, 0.3f) < 0, "tank: turning right on the spot runs the left track forward, the right one back");
        var art = KernelSiegeArt.Load();
        var prefab = art.MapModel("Enemy_Tank_Anim");
        Check(prefab != null && art.Enemy(EnemyPreset.Tank) != null && art.Enemy(EnemyPreset.Tank) != prefab, "tank: Enemy_Tank_Anim in the art library, the original kept");
        var go = UnityEngine.Object.Instantiate(prefab);
        try
        {
            var root = go.transform; var visual = TowerView.Find(root, "VisualRoot");
            var rig = CampaignTankRig.TryCreate(root, visual, a.Data.tank);
            Check(rig != null && rig.Hatch != null && rig.Exhausts.Count == 2 && TowerView.Find(visual, "TurretPivot") != null && TowerView.Find(visual, "MuzzlePoint") != null, "tank: tracks, hatch, two exhausts, turret");
            var left = TowerView.Find(visual, "Track_L"); var right = TowerView.Find(visual, "Track_R");
            Check(Vector3.Dot(left.position - root.position, root.right) < 0 && Vector3.Dot(right.position - root.position, root.right) > 0, "tank: Track_L on the left, Track_R on the right");
            int wheels = visual.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Wheel_"));
            Check(wheels >= 8, "tank: road wheels on both tracks (" + wheels + ")");
            var rest = rig.Hatch.localRotation;
            rig.SetHatch(1);
            Check(Quaternion.Angle(rest, rig.Hatch.localRotation) > 60, "tank: the hatch flips open");
            rig.Move(); root.position += root.forward * 0.5f; root.rotation = Quaternion.Euler(0, 20, 0); rig.Move();
            rig.Restore();
            Check(Quaternion.Angle(rest, rig.Hatch.localRotation) < 0.01f, "tank: back to the model's own pose");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    // ------------------------------------------------------------------ 3C-2: the defeat cinematic
    static Bounds RendererBounds(GameObject go, Func<Renderer, bool> keep)
    {
        var rs = go.GetComponentsInChildren<Renderer>().Where(keep).ToList();
        var b = rs.Count > 0 ? rs[0].bounds : new Bounds();
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // Every target model of the three levels (Crystal Tower, the Core) has a fractured and a cracks model in the art
    // library; the pieces fit the intact model and the crack strips lie on it.
    static void FracturedTower()
    {
        var art = KernelSiegeArt.Load();
        var targets = new List<string>();
        foreach (var path in new[] { LevelLoader.Level1Path, LevelLoader.Level2Path, LevelLoader.Level3Path })
        {
            var t = LevelLoader.FromAssetsFile(path).Target;
            string model = t == null || string.IsNullOrEmpty(t.model) ? "DataVault" : t.model;
            if (!targets.Contains(model)) targets.Add(model);
        }
        Check(targets.Contains("DataVault") && targets.Contains("DataVault_Core"), "broken: the levels use the Crystal Tower and the Core (" + string.Join(", ", targets.ToArray()) + ")");
        Check(CampaignMapView.BrokenModels("DataVault")[0] == "CrystalTower_Fractured" && CampaignMapView.BrokenModels(null)[1] == "CrystalTower_Cracks"
            && CampaignMapView.BrokenModels("DataVault_Core")[0] == "DataVault_Core_Fractured" && CampaignMapView.BrokenModels("DataVault_Core")[1] == "DataVault_Core_Cracks", "broken: model names per target");
        foreach (var model in targets)
        {
            var names = CampaignMapView.BrokenModels(model);
            var intact = model == "DataVault" ? art.DataVault : art.MapModel(model);
            BrokenModel(model, intact, art.MapModel(names[0]), art.MapModel(names[1]), model == "DataVault" ? 25 : 40, model == "DataVault" ? 40 : 60);
        }
        var d = new AnimDefeatData { warnSmallStolen = 5, warnBigStolen = 8, warnReferenceCrystals = 10 };
        Check(d.WarnSmall(10) == 5 && d.WarnBig(10) == 8 && d.WarnSmall(20) == 10 && d.WarnBig(20) == 16 && d.WarnSmall(22) == 11 && d.WarnBig(22) == 18,
            "warning cracks scale with the crystal count: 10 -> 5/8, 20 -> 10/16, 22 -> 11/18");
    }

    static void BrokenModel(string label, GameObject intact, GameObject fractured, GameObject cracks, int minPieces, int maxPieces)
    {
        Check(fractured != null && cracks != null && intact != null, label + ": fractured model and crack strips in the art library, the original kept");
        var f = UnityEngine.Object.Instantiate(fractured); var v = UnityEngine.Object.Instantiate(intact); var c = UnityEngine.Object.Instantiate(cracks);
        try
        {
            var pieces = TowerView.Find(f.transform, "Pieces");
            int n = pieces != null ? pieces.childCount : 0;
            Check(n >= minPieces && n <= maxPieces, label + ": pre-fractured into " + n + " pieces");
            var core = TowerView.Find(f.transform, "Core");
            Check(core != null && core.childCount == 4 && TowerView.Find(f.transform, "CoreRing") != null && TowerView.Find(f.transform, "CoreLight") != null, label + ": four core shards, the ring and the light point");
            var slots = TowerView.Find(v.transform, "CrystalSlots");
            Bounds bf = RendererBounds(f, r => true), bv = RendererBounds(v, r => slots == null || !r.transform.IsChildOf(slots));
            float k = Mathf.Max(1, bv.size.y / 2.2f);
            Check(Vector3.Distance(bf.center, bv.center) < 0.08f * k && Vector3.Distance(bf.size, bv.size) < 0.12f * k,
                label + ": the pieces fit together into the original's shape (" + bf.size.ToString("0.00") + " vs " + bv.size.ToString("0.00") + ")");
            var strips = c.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("Crack_")).ToList();
            int crackCount = strips.Select(r => CampaignDefeatCinematic.CrackIndex(r.name)).Distinct().Count();
            Check(strips.Count >= 30 && crackCount >= 12 && strips.All(r => CampaignDefeatCinematic.CrackIndex(r.name) >= 1 && CampaignDefeatCinematic.CrackSegment(r.name) >= 1 && CampaignDefeatCinematic.CrackSegment(r.name) <= 3),
                label + ": " + strips.Count + " crack strips in " + crackCount + " cracks of up to 3 segments");
            int small = strips.Count(r => CampaignMapView.CrackShown(1, CampaignDefeatCinematic.CrackIndex(r.name), CampaignDefeatCinematic.CrackSegment(r.name)));
            int big = strips.Count(r => CampaignMapView.CrackShown(2, CampaignDefeatCinematic.CrackIndex(r.name), CampaignDefeatCinematic.CrackSegment(r.name)));
            Check(small >= 3 && big > small && strips.Count > big, label + ": warning cracks: " + small + " strips, then " + big + ", the rest only at the defeat");
            var bc = RendererBounds(c, r => true); bc.Expand(-0.02f);
            var outer = bv; outer.Expand(0.1f);
            Check(outer.Contains(bc.min) && outer.Contains(bc.max), label + ": the crack strips lie on it");
        }
        finally { UnityEngine.Object.DestroyImmediate(f); UnityEngine.Object.DestroyImmediate(v); UnityEngine.Object.DestroyImmediate(c); }
    }

    // The timeline without a map: no fade before the collapse, dark at fadeEnd, then the text and the panel;
    // a click skips to the end; Stop puts the camera back.
    static void DefeatTimeline(CampaignAnimation a)
    {
        var d = a.Data.defeat;
        Check(d.pushSeconds <= d.crackStart && d.crackEnd <= d.breakStart && d.breakEnd <= d.collapseStart && d.collapseStart < d.fadeEnd, "defeat: phases in order");
        var go = new GameObject("DefeatTest");
        try
        {
            var map = go.AddComponent<CampaignMapView>();
            var cin = go.AddComponent<CampaignDefeatCinematic>();
            map.Zoom = 0.8f;
            cin.Begin(map, a);
            Check(cin.Playing && !cin.Done && cin.Fade == 0 && cin.TextAlpha == 0, "defeat: starts clear");
            float t = 0;
            while (t + 0.05f < d.collapseStart) { cin.Tick(0.05f); t += 0.05f; }
            Check(cin.Fade < 0.01f && cin.TextAlpha == 0 && Mathf.Abs(map.Zoom - d.pushZoom) < 1e-3f, "defeat: camera pushed in, no fade before the collapse");
            while (t < d.fadeEnd + 0.01f) { cin.Tick(0.05f); t += 0.05f; }
            Check(cin.Fade >= d.darkness * 0.98f, "defeat: dark at the end of the collapse");
            for (int i = 0; i < 400 && !cin.Done; i++) cin.Tick(0.05f);
            Check(cin.Done && cin.TextAlpha == 1, "defeat: then the text and the panel");
            cin.Stop();
            Check(!cin.Playing && Mathf.Abs(map.Zoom - 0.8f) < 1e-4f, "defeat: stop puts the camera back");
            cin.Begin(map, a); cin.Tick(0.1f); cin.Skip();
            Check(cin.Done && cin.Fade >= d.darkness * 0.98f && cin.TextAlpha == 1, "defeat: a click skips to the end");
            cin.Stop();
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    // Every turn of real runs: light units and tanks start on the recorded tile and end on the recorded next tile.
    static void RecordedTilesAtTurnEnds(MissionDefinition real, CampaignMotion m, CampaignAnimation a)
    {
        var pads = KernelSiegeMissionTests.ReferencePads;
        var runs = new List<MissionResult>
        {
            MissionSimulator.RunMission(real, pads.Select(p => new TowerPlacement(p, SchedulingAlgorithm.FCFS)).ToList()),
            MissionSimulator.RunMission(real, pads.Select(p => new TowerPlacement(p, SchedulingAlgorithm.FCFS)).ToList(), new TowerPlacement(pads[1], SchedulingAlgorithm.SJF)),
            MissionSimulator.RunMission(real, new[] { 1, 6, 7, 2 }.Select(p => new TowerPlacement(p, SchedulingAlgorithm.FCFS)).ToList()),
        };
        int tankTurns = 0, tankCornerTurns = 0, lightMoves = 0, thefts = 0;
        foreach (var run in runs)
            foreach (var stage in run.Stages)
            {
                var types = real.Stages[stage.StageIndex].Enemies.ToDictionary(e => e.Id, e => e.Type);
                foreach (var turn in stage.Turns)
                    foreach (var e in turn.Enemies)
                    {
                        if (e.State == ProcessState.NotArrived || e.Tile >= m.Count) continue;
                        var td = a.Type(types[e.Id]);
                        bool theft = e.NextTile >= real.RoadLength;
                        int to = theft ? Math.Max(e.NextTile, real.RoadLength) : e.NextTile;
                        if (theft) thefts++;
                        if (td.pivotTurns)
                        {
                            tankTurns++;
                            var start = m.Tank(e.Tile, to, 0, td.ease, a.Data.tank.turnWeight);
                            var end = m.Tank(e.Tile, to, 1, td.ease, a.Data.tank.turnWeight);
                            Check(Vector3.Distance(start.Position, m.Center(e.Tile)) < 1e-4f, "tank E" + e.Id + " t" + turn.Turn + ": starts on tile " + e.Tile);
                            Check(Vector3.Distance(end.Position, m.Center(Math.Min(to, m.Count))) < 1e-4f && !end.Rotating, "tank E" + e.Id + " t" + turn.Turn + ": ends on tile " + to + ", done turning");
                            Check(Vector3.Angle(end.Heading, m.TankRestHeading(Math.Min(to, m.Count))) < 0.5f, "tank E" + e.Id + " t" + turn.Turn + ": ends facing along the road");
                            if (to > e.Tile && m.IsCorner(e.Tile) && Vector3.Angle(m.TankRestHeading(e.Tile), m.DirOut(e.Tile)) > 1)
                            {
                                tankCornerTurns++;
                                var early = m.Tank(e.Tile, to, 0.05f, td.ease, a.Data.tank.turnWeight);
                                Check(early.Rotating && Vector3.Distance(early.Position, m.Center(e.Tile)) < 1e-4f, "tank E" + e.Id + " t" + turn.Turn + ": turns in place on corner tile " + e.Tile + " first");
                            }
                            // every pose in between: either turning in place on a tile centre, or driving along the road
                            for (int i = 0; i <= 40 && !theft; i++)
                            {
                                var p = m.Tank(e.Tile, to, i / 40f, td.ease, a.Data.tank.turnWeight);
                                bool onRoad = Enumerable.Range(e.Tile, Math.Min(to, m.Count) - e.Tile + 1).Any(x => m.InsideTile(p.Position, x, 0.501f));
                                Check(onRoad && (!p.Rotating || Enumerable.Range(e.Tile, Math.Min(to, m.Count) - e.Tile + 1).Any(x => Vector3.Distance(p.Position, m.Center(x)) < 1e-4f)), "tank E" + e.Id + " t" + turn.Turn + ": pose " + i + "/40 on the road");
                            }
                        }
                        else if (!theft)
                        {
                            lightMoves++;
                            float lane = td.centerLane ? 0 : ((e.Id % 3) - 1) * a.Data.laneWidth;
                            foreach (var pair in new[] { new { u = 0f, tile = e.Tile }, new { u = 1f, tile = e.NextTile } })
                            {
                                float tile = m.LightTile(e.Tile, e.NextTile, pair.u, td.ease);
                                var pos = m.Point(tile) + Vector3.Cross(Vector3.up, m.Tangent(tile)).normalized * lane;
                                Check(m.InsideTile(pos, pair.tile), "light E" + e.Id + " t" + turn.Turn + ": on recorded tile " + pair.tile + " at u=" + pair.u);
                            }
                        }
                    }
            }
        Check(tankTurns > 20 && tankCornerTurns > 0 && lightMoves > 200, "coverage: " + tankTurns + " tank turns (" + tankCornerTurns + " at corners), " + lightMoves + " light moves, " + thefts + " thefts");
    }
}
#endif
