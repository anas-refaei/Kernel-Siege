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
        return assertions;
    }

    // ------------------------------------------------------------------ the data file
    static CampaignAnimation DataFile()
    {
        var a = CampaignAnimation.FromAssetsFile();
        Check(a.Data.format == CampaignAnimation.Format, "file: format");
        Check(a.FullByDefault, "file: Full is the default look");
        foreach (EnemyPreset p in Enum.GetValues(typeof(EnemyPreset))) Check(a.Type(p) != null, "file: tuning for " + p);
        Check(a.Type(EnemyPreset.Tank).pivotTurns && !a.Type(EnemyPreset.Scout).pivotTurns, "file: only the Tank turns in place");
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
