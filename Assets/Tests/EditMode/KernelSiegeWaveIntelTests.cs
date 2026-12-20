#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;
using UnityEngine;

// WAVE INTEL (between waves): the facts on a small hand-made mission; the real Mission 1, 2 and 3 files (counts add
// up, crystals at risk = the sum of StealOf, roads exist in the level, first arrival = the simulator's miss turn with
// no towers); the timeline lanes (no overlap, inside the row); the panel layout and its texts in the real fonts at
// 1920x1080 and 1280x720 for every wave. Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeWaveIntelTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: wave intel " + label); }

    public static int Run()
    {
        assertions = 0;
        HandMade();
        var theme = CampaignTheme.FromAssetsFile();
        var missions = new[] { MissionLoader.FromAssetsFile(MissionLoader.Mission1Path), MissionLoader.FromAssetsFile(MissionLoader.Mission2Path), MissionLoader.FromAssetsFile(MissionLoader.Mission3Path) };
        foreach (var m in missions)
        {
            RealMission(m, theme);
            ArrivalMatchesSimulator(m);
            Lanes(m, theme);
            Layouts(m, theme);
        }
        LaneStress(theme);
        Fonts(missions, theme);
        return assertions;
    }

    // ------------------------------------------------------------------ a small mission with known answers
    const string Small = @"{
 ""format"": ""kernel-siege-mission/2"", ""id"": ""intel_test"", ""name"": ""Intel Test"", ""campaign"": ""Test"", ""level"": ""none"", ""goal"": ""test"",
 ""roads"": [ {""id"": ""A"", ""length"": 10}, {""id"": ""B"", ""length"": 5} ],
 ""crystals"": 20, ""crystalsPerMiss"": 1, ""stealCarried"": true, ""changesPerStage"": 1, ""allowMoves"": false,
 ""towerBudget"": 1, ""promotionThreshold"": 10,
 ""towerTypes"": [ {""name"": ""Sentinel"", ""algorithm"": ""FCFS"", ""line"": ""a""}, {""name"": ""Sniper"", ""algorithm"": ""SJF"", ""line"": ""b""} ],
 ""enemyTypes"": [ {""type"": ""Scout"", ""hp"": 2, ""crystals"": 0, ""speed"": 2, ""scale"": 1}, {""type"": ""Carrier"", ""hp"": 4, ""crystals"": 3, ""speed"": 1, ""scale"": 1},
                  {""type"": ""Tank"", ""hp"": 8, ""crystals"": 1, ""speed"": 1, ""scale"": 1} ],
 ""stars"": [ {""maxStolen"": 5, ""stars"": 3}, {""maxStolen"": 10, ""stars"": 2}, {""maxStolen"": 19, ""stars"": 1} ],
 ""pads"": [ {""pad"": 1, ""ranges"": [ {""road"": ""A"", ""tiles"": [3]} ]} ],
 ""stages"": [
  {""name"": ""Wave 1 - One"", ""workload"": ""w1"", ""hint"": ""h1"", ""allowedTowers"": [""FCFS""], ""enemies"": [
    {""id"": 1, ""type"": ""Scout"", ""spawn"": 0, ""road"": ""A""}, {""id"": 2, ""type"": ""Scout"", ""spawn"": 4, ""road"": ""A""} ]},
  {""name"": ""Wave 2 - Two"", ""workload"": ""w2"", ""hint"": ""h2"", ""allowedTowers"": [""FCFS"", ""SJF""], ""enemies"": [
    {""id"": 3, ""type"": ""Tank"", ""spawn"": 0, ""road"": ""A""}, {""id"": 4, ""type"": ""Scout"", ""spawn"": 2, ""road"": ""B""},
    {""id"": 5, ""type"": ""Carrier"", ""spawn"": 3, ""road"": ""B""}, {""id"": 6, ""type"": ""Scout"", ""spawn"": 3, ""road"": ""B""},
    {""id"": 7, ""type"": ""Scout"", ""spawn"": 4, ""road"": ""A""}, {""id"": 8, ""type"": ""Tank"", ""spawn"": 9, ""road"": ""A""} ]}
 ]
}";

    static void HandMade()
    {
        var m = MissionLoader.FromJson(Small, "intel_test.json");
        var w = WaveIntel.For(m, 1, 3);
        Check(w.Roads.Count == 2 && w.Roads[0].Id == "A" && w.Roads[0].Length == 10 && w.Roads[1].Id == "B" && w.Roads[1].Length == 5, "small: both roads with their lengths");
        var a = w.Roads[0]; var b = w.Roads[1];
        Check(string.Join(",", a.Enemies.Select(e => e.Id).ToArray()) == "3,7,8" && string.Join(",", b.Enemies.Select(e => e.Id).ToArray()) == "4,5,6", "small: enemies per road in spawn order");
        Check(Count(a, EnemyPreset.Tank) == 2 && Count(a, EnemyPreset.Scout) == 1 && Count(b, EnemyPreset.Scout) == 2 && Count(b, EnemyPreset.Carrier) == 1, "small: counts per type");
        Check(a.TotalHP == 18 && b.TotalHP == 8 && a.Carried == 2 && b.Carried == 3, "small: HP and crystals carried per road");
        Check(a.AtRisk == 5 && b.AtRisk == 6, "small: crystals at risk per road (1 per miss + carried)");
        Check(a.FirstSpawn == 0 && a.LastSpawn == 9 && b.FirstSpawn == 2 && b.LastSpawn == 3, "small: first and last spawn");
        Check(a.Enemies[0].Arrival == 9 && a.Enemies[1].Arrival == 8 && a.Enemies[2].Arrival == 18 && b.Enemies[0].Arrival == 4 && b.Enemies[1].Arrival == 7 && b.Enemies[2].Arrival == 5,
            "small: arrival = spawn + ceil(length / speed) - 1");
        Check(a.FirstArrival == 8 && b.FirstArrival == 4, "small: first arrival per road (" + a.FirstArrival + ", " + b.FirstArrival + ")");
        Check(w.EnemyCount == 6 && w.TotalHP == 26 && w.AtRisk == 11 && w.Carried == 5, "small: wave totals");
        Check(w.BusyStart == 2 && w.BusyEnd == 4 && w.BusyCount == 4, "small: busiest window turns 2 to 4 with 4 spawns (" + w.BusyStart + ".." + w.BusyEnd + ": " + w.BusyCount + ")");
        Check(w.UsedRoads.Count() == 2 && w.LastSpawn == 9 && w.LongestRoadTime == 10 && w.TimelineEnd == 19, "small: timeline 0 to last spawn + longest road time");
        Check(w.NewTypes.SequenceEqual(new[] { EnemyPreset.Carrier, EnemyPreset.Tank }) && w.NewTowers.Count == 1 && w.NewTowers[0].Algorithm == SchedulingAlgorithm.SJF, "small: new enemy types and the newly unlocked tower");
        var tank = w.Types.First(t => t.Type == EnemyPreset.Tank);
        Check(w.Types.Count == 3 && tank.Count == 2 && tank.HP == 8 && tank.Speed == 1 && tank.Crystals == 1 && tank.Steal == 2 && tank.New && !w.Types.First(t => t.Type == EnemyPreset.Scout).New, "small: legend per type");
        var w0 = WaveIntel.For(m, 0, 3);
        Check(w0.NewTypes.Count == 1 && w0.NewTowers.Count == 0 && w0.Roads[1].FirstArrival == -1 && !w0.Roads[1].Used, "small: first wave, an unused road");
        Check(WaveIntel.For(m, 1, 1).BusyCount == 2 && WaveIntel.For(m, 1, 1).BusyStart == 3, "small: a one-turn window");
    }

    static int Count(WaveIntel.Road r, EnemyPreset t) { foreach (var kv in r.Counts) if (kv.Key == t) return kv.Value; return 0; }

    // ------------------------------------------------------------------ the real missions
    static void RealMission(MissionDefinition m, CampaignTheme th)
    {
        var level = LevelLoader.FromAssetsFile("GameData/Levels/" + m.Level + ".json");
        for (int s = 0; s < m.Stages.Count; s++)
        {
            var st = m.Stages[s]; var w = WaveIntel.For(m, s, th.Intel.busyTurns);
            string at = " (" + m.Id + " " + st.Name + ")";
            Check(w.Roads.Sum(r => r.Enemies.Count) == st.Enemies.Count && w.EnemyCount == st.Enemies.Count, "per-road counts add up to the wave" + at);
            Check(w.Roads.All(r => r.Counts.Sum(kv => kv.Value) == r.Enemies.Count), "counts per type add up per road" + at);
            Check(w.AtRisk == st.Enemies.Sum(e => m.StealOf(e)) && w.Roads.Sum(r => r.AtRisk) == w.AtRisk, "crystals at risk = sum of StealOf" + at);
            Check(w.TotalHP == st.Enemies.Sum(e => e.HP), "total HP" + at);
            foreach (var r in w.UsedRoads) Check(level.RoadIds.Contains(r.Id), "road " + r.Id + " exists in the level" + at);
            Check(w.BusyCount >= 1 && w.BusyCount <= st.Enemies.Count && w.BusyEnd - w.BusyStart + 1 == th.Intel.busyTurns, "busiest window" + at);
            Check(w.Roads.All(r => !r.Used || (r.FirstArrival >= r.FirstSpawn && r.FirstArrival <= w.TimelineEnd)), "first arrival on the timeline" + at);
        }
    }

    // With no towers every enemy gets through; the Core is given more crystals than the wave can steal so the run
    // never ends in a defeat before the last enemy is through (restored after).
    static void ArrivalMatchesSimulator(MissionDefinition m)
    {
        // the simulator needs one tower: it stands on a pad whose range is emptied for the run (no tower in effect)
        int crystals = m.Crystals; var pad = m.Pads[0]; var tiles = pad.RangeTiles; var ranges = pad.Ranges;
        try
        {
            m.Crystals = 100000;
            pad.RangeTiles = new int[0];
            if (ranges != null) pad.Ranges = ranges.Select(r => (IReadOnlyList<int>)new int[0]).ToList();
            ArrivalChecks(m, new[] { new TowerPlacement(pad.Number, m.TowerTypes.First(t => m.Allows(t.Algorithm, 0)).Algorithm) });
        }
        finally { m.Crystals = crystals; pad.RangeTiles = tiles; pad.Ranges = ranges; }
    }

    static void ArrivalChecks(MissionDefinition m, TowerPlacement[] idle)
    {
        for (int s = 0; s < m.Stages.Count; s++)
        {
            var tower = m.Allows(idle[0].Algorithm, s) ? idle : new[] { new TowerPlacement(idle[0].Pad, m.Stages[s].AllowedTowers[0]) };
            var stage = MissionSimulator.RunStage(m, s, tower, m.Crystals);
            Check(stage.Enemies.All(e => e.Missed), "no enemy is stopped by the idle tower" + " (" + m.Id + " " + m.Stages[s].Name + ")");
            var w = WaveIntel.For(m, s);
            string at = " (" + m.Id + " " + m.Stages[s].Name + ")";
            foreach (var r in w.UsedRoads)
            {
                foreach (var e in r.Enemies)
                {
                    var met = stage.Enemies.First(x => x.Id == e.Id);
                    Check(met.Missed && met.MissedTurn == e.Arrival, "enemy " + e.Id + " gets through on turn " + e.Arrival + " with no towers (simulator: " + met.MissedTurn + ")" + at);
                }
                int first = stage.Enemies.Where(x => x.Road == r.Index).Min(x => x.MissedTurn.Value);
                Check(first == r.FirstArrival, "road " + r.Id + ": first arrival " + r.FirstArrival + " = simulator " + first + at);
            }
        }
    }

    // ------------------------------------------------------------------ timeline lanes
    static void Lanes(MissionDefinition m, CampaignTheme th)
    {
        var S = th.Sizes; var I = th.Intel;
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            for (int s = 1; s < m.Stages.Count; s++)
            {
                var w = WaveIntel.For(m, s, I.busyTurns);
                var L = WaveIntelLayout.Compute(v.x, v.y, w.Roads.Count, w.Types.Count, S, I);
                for (int i = 0; i < w.Roads.Count; i++)
                    CheckLanes(w.Roads[i], w.TimelineEnd, L.Rows[i], I, " (" + m.Id + " " + m.Stages[s].Name + " road " + w.Roads[i].Id + " at " + screen.x + "x" + screen.y + ")");
            }
        }
    }

    static void CheckLanes(WaveIntel.Road road, int end, WaveIntelLayout.RoadRow R, CampaignUiIntel I, string at, bool real = true)
    {
        var res = WaveIntelTimeline.Layout(road, end, R.Timeline.width, R.Timeline.height, I.iconMax, I.iconMin, I.iconGap);
        if (real) Check(!res.Mixed && res.Bin == 1, "real waves: one icon per type and turn (bin " + res.Bin + ")" + at);
        Check(res.Icons.Sum(c => c.Count) == road.Enemies.Count, "every enemy is in an icon" + at);
        Check(!road.Used || res.Size >= I.iconMin, "icons at least the smallest size (" + res.Size + ")" + at);
        var rects = res.Icons.Select(c => new Rect(R.Timeline.x + c.X, R.Timeline.y + c.Y, c.Size, c.Size)).ToArray();
        foreach (var r in rects) Check(Inside(R.Timeline, r) && Inside(R.Row, r), "icon inside its road row" + at);
        for (int a = 0; a < rects.Length; a++)
            for (int b = a + 1; b < rects.Length; b++) Check(!rects[a].Overlaps(rects[b]), "icons " + a + " and " + b + " do not overlap" + at);
    }

    // many spawns on few turns: grouping and shrinking still give no overlap inside the row
    static void LaneStress(CampaignTheme th)
    {
        var I = th.Intel;
        var road = new WaveIntel.Road { Id = "A", Length = 20 };
        var types = new[] { EnemyPreset.Scout, EnemyPreset.Swarm, EnemyPreset.Carrier, EnemyPreset.Tank, EnemyPreset.Boss };
        for (int i = 0; i < 40; i++) road.Enemies.Add(new WaveIntel.Enemy { Id = i + 1, Type = types[i % 5], Spawn = i / 3, Speed = 1, HP = 1 });
        var row = new WaveIntelLayout.RoadRow { Row = new Rect(0, 0, 900, 110), Timeline = new Rect(160, 6, 380, 70) };
        CheckLanes(road, 33, row, I, " (stress: 40 enemies in 14 turns)", false);
        var res = WaveIntelTimeline.Layout(road, 33, 380, 70, I.iconMax, I.iconMin, I.iconGap);
        Check(res.Icons.Length > 0 && res.Icons.Length < 40, "stress: spawns grouped (" + res.Icons.Length + " icons, bin " + res.Bin + (res.Mixed ? ", types mixed" : "") + ")");
        var same = new WaveIntel.Road { Id = "B", Length = 10 };
        for (int i = 0; i < 6; i++) same.Enemies.Add(new WaveIntel.Enemy { Id = i + 1, Type = EnemyPreset.Swarm, Spawn = 4, Speed = 2, HP = 1 });
        var one = WaveIntelTimeline.Layout(same, 10, 400, 80, I.iconMax, I.iconMin, I.iconGap);
        Check(one.Icons.Length == 1 && one.Icons[0].Count == 6 && one.Size == I.iconMax, "same type on the same turn: one icon x6 at full size");
    }

    // ------------------------------------------------------------------ the panel layout
    static bool Inside(Rect outer, Rect r) { return r.xMin >= outer.xMin - 0.01f && r.yMin >= outer.yMin - 0.01f && r.xMax <= outer.xMax + 0.01f && r.yMax <= outer.yMax + 0.01f; }

    static void NoOverlaps(Rect[] rs, string what)
    {
        for (int a = 0; a < rs.Length; a++)
            for (int b = a + 1; b < rs.Length; b++) Check(!rs[a].Overlaps(rs[b]), what + " " + a + " and " + b + " do not overlap");
    }

    static void Layouts(MissionDefinition m, CampaignTheme th)
    {
        var S = th.Sizes; var I = th.Intel;
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            var canvas = new Rect(0, WaveIntelLayout.TopBar, v.x, v.y - WaveIntelLayout.TopBar);
            for (int s = 1; s < m.Stages.Count; s++)
            {
                var w = WaveIntel.For(m, s, I.busyTurns);
                var L = WaveIntelLayout.Compute(v.x, v.y, w.Roads.Count, w.Types.Count, S, I);
                string at = " (" + m.Id + " " + m.Stages[s].Name + " at " + screen.x + "x" + screen.y + ")";
                Check(L.Fits, "road rows fit (" + (L.Rows.Length > 0 ? L.Rows[0].Row.height : 0) + " >= " + I.rowMin + ")" + at);
                Check(Inside(canvas, L.Panel) && Inside(canvas, L.MapArea) && !L.Panel.Overlaps(L.MapArea), "panel and map side on screen, under the top bar" + at);
                Check(L.MapArea.width >= I.mapMinWidth - 0.01f && L.MapFocus.height >= 200, "the map keeps room for the gates" + at);
                var parts = new[] { L.Title, L.Workload, L.Hint, L.Roads, L.Totals, L.Legend };
                foreach (var p in parts) Check(Inside(L.Panel, p) && p.height > 0, "panel part inside the panel" + at);
                NoOverlaps(parts, "panel parts" + at);
                NoOverlaps(L.Rows.Select(r => r.Row).ToArray(), "road rows" + at);
                foreach (var R in L.Rows)
                {
                    Check(Inside(L.Roads, R.Row), "road row inside the roads box" + at);
                    var inner = new[] { R.Name, R.Length, R.Spawns, R.Timeline, R.Axis, R.Info };
                    foreach (var p in inner.Concat(new[] { R.Counts, R.Risk, R.Arrival })) Check(Inside(R.Row, p) && p.width > 0, "row part inside the row" + at);
                    NoOverlaps(new[] { R.Name, R.Timeline, R.Info }, "row columns" + at);
                    NoOverlaps(new[] { R.Name, R.Length, R.Spawns }, "road label lines" + at);
                    NoOverlaps(new[] { R.Timeline, R.Axis }, "timeline and axis" + at);
                    NoOverlaps(new[] { R.Counts, R.Risk, R.Arrival }, "info lines" + at);
                }
                NoOverlaps(L.Cards, "enemy cards" + at);
                foreach (var c in L.Cards)
                {
                    Check(Inside(L.Legend, c), "enemy card inside the legend" + at);
                    var P = BriefingLayout.PartsOf(c, S);
                    foreach (var p in new[] { P.Icon, P.Name, P.Count, P.Line, P.Gems, P.HpLabel, P.HpBar, P.HpValue, P.SpeedLabel, P.SpeedBar, P.SpeedValue }) Check(Inside(c, p) && p.width > 0, "enemy card part inside the card" + at);
                    NoOverlaps(new[] { P.Line, new Rect(P.HpLabel.x, P.HpLabel.y, P.SpeedValue.xMax - P.HpLabel.x, P.HpLabel.height) }, "card line and bars" + at);
                }
                Check(Inside(L.MapArea, L.Plan) && Inside(L.MapArea, L.KeyHint) && Inside(L.MapArea, L.MapFocus) && Inside(L.MapArea, L.ChangedBox), "button, key hint, what changed and map focus on the map side" + at);
                Check(Inside(L.ChangedBox, L.ChangedTitle) && Inside(L.ChangedBox, L.Changed) && !L.ChangedTitle.Overlaps(L.Changed), "what changed inside its box" + at);
                NoOverlaps(new[] { L.MapFocus, L.ChangedBox, L.KeyHint, L.Plan }, "map side parts" + at);
                var ib = KernelSiegeGame.IntelButtonRect(v.x);
                Check(ib.x > 28 + v.x - 520 && ib.xMax < v.x - 24 - 150 && ib.yMax < WaveIntelLayout.TopBar, "INTEL button in the top bar between the title and the menu button" + at);
            }
        }
    }

    // ------------------------------------------------------------------ texts in the real fonts
    static int Lines(Font f, string text, int size, float width) { return KsTheme.WrappedLines(f, text, size, width); }

    static void Fonts(MissionDefinition[] missions, CampaignTheme t)
    {
#if UNITY_EDITOR
        var title = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
        var body = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
        var bold = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-Bold.ttf");
        Check(title != null && body != null && bold != null, "Orbitron and Rajdhani are imported");
        t.TitleFont = title; t.BodyFont = body; t.BoldFont = bold;
        if (KsMenuGfx.TextWidth(title, "KERNEL", 40) <= 0) { Debug.Log("Wave intel tests: glyph metrics unavailable here, text fit skipped"); return; }
        var S = t.Sizes;
        // texts drawn in Orbitron (titles, road names, gate counts): capitals, digits and simple signs only
        Func<string, bool> orbitronSafe = x => x.All(ch => char.IsWhiteSpace(ch) || (ch >= 'A' && ch <= 'Z') || char.IsDigit(ch) || ":-()>".IndexOf(ch) >= 0);
        foreach (var key in new[] { "intel.title", "intel.changedLabel" }) Check(orbitronSafe(t.T(key)), "title text " + key + " is Orbitron-safe");
        foreach (var m in missions)
        {
            bool multi = m.Stages.Count > 2 || m.ChangesPerStage > 1;
            var lt = LevelLoader.FromAssetsFile("GameData/Levels/" + m.Level + ".json").Target;
            string target = KernelSiegeGame.TargetName(t, lt != null ? lt.model : null);
            foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
            {
                var vs = KsGui.VirtualSize(screen.x, screen.y);
                for (int s = 1; s < m.Stages.Count; s++)
                    foreach (int left in new[] { m.Crystals, 1 })
                    {
                        var w = WaveIntel.For(m, s, t.Intel.busyTurns);
                        var v = KernelSiegeGame.BuildIntelView(t, w, vs.x, vs.y, left, multi, target);
                        var L = v.L;
                        string at = " (" + m.Id + " " + m.Stages[s].Name + ", " + left + " crystals left, at " + screen.x + "x" + screen.y + ")";
                        Check(KsTheme.TitleWidth(t, v.Title, S.title) <= L.Title.width && orbitronSafe(v.Title), "wave title fits, in Orbitron glyphs (" + v.Title + ")" + at);
                        Check(v.Badge.All(x => orbitronSafe(x)) && v.RoadName.All(x => orbitronSafe(x)), "gate counts and road names in Orbitron glyphs" + at);
                        Check(v.WorkloadSize >= S.minText && Lines(body, v.Workload, v.WorkloadSize, L.Workload.width) * v.WorkloadSize * 1.2f <= L.Workload.height + 0.5f, "workload fits (" + v.WorkloadSize + ")" + at);
                        Check(v.HintSize >= S.minText && Lines(bold, v.Hint, v.HintSize, L.Hint.width) * v.HintSize * 1.2f <= L.Hint.height + 0.5f, "hint fits (" + v.HintSize + ")" + at);
                        Check(v.TotalsSize >= S.minText && v.TotalsW.Sum() + 2 * v.TotalsSize * 1.5f <= L.Totals.width, "totals fit on one line (" + v.TotalsSize + ")" + at);
                        Check((w.AtRisk >= left) == (v.RiskColor == t.Danger) && v.Totals[1].Contains(left.ToString()), "crystals at risk against what the target holds now, red when they reach it (" + v.Totals[1] + ")" + at);
                        Check(KsTheme.TitleWidth(t, v.ChangedLabel, S.label) <= L.ChangedTitle.width, "WHAT CHANGED fits" + at);
                        Check(v.ChangedSize >= S.minText && Lines(body, v.Changed, v.ChangedSize, L.Changed.width) * v.ChangedSize * 1.2f <= L.Changed.height + 0.5f, "what changed fits (" + v.ChangedSize + ")" + at);
                        for (int i = 0; i < w.Roads.Count; i++)
                        {
                            var R = L.Rows[i];
                            Check(KsTheme.TitleWidth(t, v.RoadName[i], S.bigTitle) <= R.Name.width, "road name fits" + at);
                            Check(KsMenuGfx.TextWidth(body, v.RoadLength[i], S.small) <= R.Length.width && KsMenuGfx.TextWidth(body, v.RoadSpawns[i], S.small) <= R.Spawns.width, "road length and spawn turns fit (" + v.RoadSpawns[i] + ")" + at);
                            Check(KsMenuGfx.TextWidth(bold, v.RoadRisk[i], S.label) <= R.Risk.width && KsMenuGfx.TextWidth(bold, v.RoadArrival[i], S.label) <= R.Arrival.width, "crystals at risk and first arrival fit (" + v.RoadArrival[i] + ")" + at);
                            float slot = Mathf.Min(70, R.Counts.width / Mathf.Max(1, w.Roads[i].Counts.Count)), ic = Mathf.Min(R.Counts.height, 30);
                            foreach (var c in v.RoadCounts[i]) Check(KsMenuGfx.TextWidth(bold, c, S.label) <= slot - ic - 2, "count per type fits its slot" + at);
                            Check(R.Risk.height >= S.label * 1.15f, "info lines tall enough for their text" + at);
                            Check(KsTheme.TitleWidth(t, v.Badge[i], S.label) + 28 <= L.MapArea.width, "gate badge fits the map side" + at);
                            for (int k = 0; k < v.IconCounts[i].Length; k++)
                                if (v.IconCounts[i][k] != null) Check(KsMenuGfx.TextWidth(bold, v.IconCounts[i][k], S.minText) <= v.Lanes[i].Size + 4, "icon count fits on its icon" + at);
                        }
                        Check(KsMenuGfx.TextWidth(bold, "99", S.minText) <= 60 && R0(L).Axis.height >= S.minText * 1.15f, "axis numbers fit" + at);
                        for (int i = 0; i < w.Types.Count; i++)
                        {
                            var P = BriefingLayout.PartsOf(L.Cards[i], S);
                            Check(KsMenuGfx.TextWidth(title, t.T("enemy." + w.Types[i].Type + ".name"), S.title) <= P.Name.width, "enemy name fits its card" + at);
                            Check(v.CardLineSize[i] >= S.minText && Lines(body, v.CardLine[i], v.CardLineSize[i], P.Line.width) * v.CardLineSize[i] * 1.2f <= P.Line.height + 0.5f, "card line fits (" + v.CardLineSize[i] + ")" + at);
                            Check(KsMenuGfx.TextWidth(bold, t.T("label.perTurn", 2), S.label) <= P.SpeedValue.width + 30, "speed value fits" + at);
                        }
                        Check(KsMenuGfx.TextWidth(body, v.Keys, S.small) <= L.KeyHint.width, "key hint fits" + at);
                        Check(KsMenuGfx.TextWidth(bold, v.Plan, t.TextSize(24)) <= L.Plan.width - 24, "PLAN CHANGES fits its button" + at);
                        Check(KsMenuGfx.TextWidth(bold, t.T("intel.open"), S.label) <= KernelSiegeGame.IntelButtonRect(vs.x).width - 24, "INTEL button text fits" + at);
                        Check(KsMenuGfx.TextWidth(body, v.Subtitle, S.small) <= vs.x - 520, "subtitle fits the top bar" + at);
                        Check(KsMenuGfx.TextWidth(bold, KernelSiegeGame.NextWaveLine(t, w), S.small) <= KernelSiegeGame.AnalysisRightWidth(vs.x), "NEXT WAVE line fits the analysis column" + at);
                    }
            }
        }
#endif
    }

    static WaveIntelLayout.RoadRow R0(WaveIntelLayout L) { return L.Rows[0]; }
}
#endif
