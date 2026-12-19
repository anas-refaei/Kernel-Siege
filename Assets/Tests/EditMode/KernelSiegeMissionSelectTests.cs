#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KernelSiege;
using UnityEngine;

// Mission select (Part B): the mission list (campaign_missions.json) loads and bad files are refused; best results
// save and load; the key-art scene file loads, its models exist, the city stays below the islands, the fly-down
// ends above Mission 1's island with the clouds closed; the screen layout fits 1920x1080 and 1280x720 with the middle
// left open for the battle; every card, details and hint text fits in the real fonts; the details come from the
// mission file (Mission 1 lists only its own towers). Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeMissionSelectTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: mission select " + label); }

    public static int Run()
    {
        assertions = 0;
        var theme = CampaignTheme.FromAssetsFile();
        var catalog = CampaignCatalog.FromAssetsFile();
        var mission = MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
        Catalog(catalog, mission);
        Progress(catalog);
        Scene();
        ThemeFile();
        Layout(theme, catalog, mission);
        return assertions;
    }

    static void Refused(Func<string, object> load, string json, string expect, string label)
    {
        try { load(json); }
        catch (ArgumentException e) { Check(e.Message.Contains(expect), label + " names the problem (got: " + e.Message + ")"); return; }
        Check(false, label + " is refused");
    }

    static string Swap(string json, string from, string to)
    {
        Check(json.Contains(from), "test helper finds '" + from + "'");
        int i = json.IndexOf(from, StringComparison.Ordinal);
        return json.Substring(0, i) + to + json.Substring(i + from.Length);
    }

    // ------------------------------------------------------------------ mission list
    static void Catalog(CampaignCatalog c, MissionDefinition mission)
    {
        Check(c.Missions.Count == 3, "three missions listed");
        var m1 = c.Missions[0]; var m2 = c.Missions[1]; var m3 = c.Missions[2];
        Check(m1.playable && m1.id == mission.Id && m1.thumbnail == CampaignCatalog.LiveThumbnail, "Mission 1 is playable, is the mission file's mission and shows its live map");
        Check(m2.playable && m3.playable, "Missions 2 and 3 are playable");
        Check(m2.unlockAfter == m1.id && m3.unlockAfter == m2.id && !m3.silhouette, "Mission 2 unlocks after Mission 1, Mission 3 after Mission 2");
        foreach (var m in c.Missions.Where(m => m.thumbnail != CampaignCatalog.LiveThumbnail))
            Check(File.Exists("Assets/Art/Textures/Campaign/" + m.thumbnail + ".png"), "thumbnail " + m.thumbnail + " exists");
        Check(c.IsOpen(m1, null) && !c.IsOpen(m2, null) && !c.IsOpen(m3, null), "with no progress only Mission 1 is open");
        Check(c.CanPlay(m1, null) && !c.CanPlay(m2, null), "with no progress only Mission 1 can be played");

        string json = File.ReadAllText(CampaignCatalog.AssetsPath);
        Func<string, object> load = j => CampaignCatalog.FromJson(j, "test.json");
        Refused(load, "{ not json", "test.json", "broken JSON");
        Refused(load, Swap(json, "\"format\": 1", "\"format\": 2"), "format must be 1", "a wrong format");
        Refused(load, Swap(json, "\"campaign_progress.json\"", "\"../x.json\""), "saveFile", "a save path outside persistentDataPath");
        Refused(load, Swap(json, "\"id\": \"mission2_kernel_core\"", "\"id\": \"mission1_power_on\""), "listed twice", "a repeated id");
        Refused(load, Swap(json, "\"number\": 3", "\"number\": 4"), "number must be 3", "a gap in the numbers");
        Refused(load, Swap(json, "\"unlockAfter\": \"mission1_power_on\"", "\"unlockAfter\": \"mission3_overclock\""), "earlier mission", "unlocking after a later mission");
        Refused(load, json.Replace("\"playable\": true", "\"playable\": false"), "at least one must be playable", "no playable mission");
        Refused(load, Swap(json, "\"Keep the Crystal Tower safe\"", "\"\""), "tagline is missing", "a missing tagline");
    }

    // ------------------------------------------------------------------ best results
    static void Progress(CampaignCatalog c)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ks_progress_test_" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "campaign_progress.json");
        try
        {
            var p = CampaignProgress.Load(path);
            Check(p.LoadProblem == null && p.Data.missions.Count == 0, "no save file = empty progress");
            string id = c.Missions[0].id;
            Check(!p.Record(id, false, 0, 10) && p.Find(id).plays == 1 && !p.Won(id), "a defeat counts as a play, not a win");
            Check(!c.IsOpen(c.Missions[1], p), "a defeat does not unlock Mission 2");
            Check(p.Record(id, true, 2, 4) && p.BestStars(id) == 2 && p.Find(id).fewestStolen == 4, "the first win is the best");
            Check(c.IsOpen(c.Missions[1], p) && c.CanPlay(c.Missions[1], p) && !c.IsOpen(c.Missions[2], p), "a win opens Mission 2 (playable), not Mission 3");
            Check(!p.Record(id, true, 2, 6) && p.Find(id).fewestStolen == 4, "same stars with more stolen is not a new best");
            Check(p.Record(id, true, 2, 3) && p.Find(id).fewestStolen == 3, "same stars with fewer stolen is a new best");
            Check(!p.Record(id, true, 1, 0) && p.BestStars(id) == 2, "fewer stars is not a new best");
            Check(p.Record(id, true, 3, 5) && p.BestStars(id) == 3, "more stars is a new best");
            Check(p.Save() && File.Exists(path) && !File.Exists(path + ".tmp"), "progress saved (no temp file left)");
            var q = CampaignProgress.Load(path);
            var b = q.Find(id);
            Check(q.LoadProblem == null && b != null && b.bestStars == 3 && b.fewestStolen == 5 && b.victories == 5 && b.plays == 6, "progress reads back the same");
            File.WriteAllText(path, "{ broken");
            var r = CampaignProgress.Load(path);
            Check(r.LoadProblem != null && r.Data.missions.Count == 0, "a broken save file is ignored, not a crash");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // ------------------------------------------------------------------ key-art scene
    static void Scene()
    {
        var d = MissionSelectSceneData.FromAssetsFile();
        var art = KernelSiegeArt.Load();
        foreach (var name in d.ModelNames().Distinct()) Check(art.AnyModel(name) != null, "scene model " + name + " is in the art library");
        // player-build lesson: the glass cards, beams and bolts copy shipped material assets, so their transparent variant is in the build
        foreach (var m in new[] { art.KeyArtAlpha, art.KeyArtAdditive })
            Check(m != null && m.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") && m.renderQueue >= 3000, "the key-art transparent material " + (m != null ? m.name : "(missing)") + " ships with the art library");
        Check(d.File.city.top <= 0, "the city's tallest towers stay below the islands");
        Check(d.File.farIslands.Count(i => i.mission == 1) == 1, "one far island is Mission 1");

        Vector3 p0, p1, pm; Quaternion r0, r1, rm;
        d.FlyPose(0, out p0, out r0); d.FlyPose(1, out p1, out r1); d.FlyPose(0.5f, out pm, out rm);
        var island = d.MissionIsland(1);
        Check((p0 - d.CameraPosition).magnitude < 0.01f && Quaternion.Angle(r0, d.CameraRotation) < 0.1f, "the fly-down starts at the key-art camera");
        Check(p1.y > island.y + 1 && Vector3.Dot(r1 * Vector3.forward, (island - p1).normalized) > 0.99f, "the fly-down ends above Mission 1's island, looking at it");
        Check(pm.y > Mathf.Min(p0.y, p1.y), "the fly-down arcs over the battle");
        Check(d.FlyClouds(0) == 0 && d.FlyClouds(0.5f) == 0 && Mathf.Approximately(d.FlyClouds(1), 1), "clouds open at the start, closed at the end");
        float last = 0; bool rising = true;
        for (int i = 0; i <= 20; i++) { float v = d.FlyClouds(i / 20f); rising &= v >= last - 1e-5f; last = v; }
        Check(rising, "the clouds only close during the fly-down");

        string json = File.ReadAllText(MissionSelectSceneData.AssetsPath);
        Func<string, object> load = j => MissionSelectSceneData.FromJson(j, "test.json");
        Refused(load, Swap(json, "\"top\": -6", "\"top\": 4"), "city.top must stay below the islands", "a city above the islands");
        Refused(load, Swap(json, "\"beamAlpha\": 0.45, \"mission\": 2", "\"beamAlpha\": 0.45, \"mission\": 1"), "exactly one must be mission 1", "two Mission 1 islands");
        Refused(load, Swap(json, "\"format\": 1", "\"format\": 3"), "format must be 1", "a wrong format");
    }

    static void ThemeFile()
    {
        string json = File.ReadAllText(CampaignTheme.AssetsPath);
        var m = Regex.Match(json, "\"cardGlass\"\\s*:\\s*\"#([0-9A-Fa-f]{6})[0-9A-Fa-f]{2}\"");
        Check(m.Success, "cardGlass colour found");
        Refused(j => CampaignTheme.FromJson(j, "test.json"), json.Replace(m.Value, "\"cardGlass\": \"#" + m.Groups[1].Value + "FF\""), "cardGlass", "an opaque card glass");
    }

    // ------------------------------------------------------------------ layout and text fit
    static bool Inside(Rect outer, Rect r) { return r.xMin >= outer.xMin - 0.01f && r.yMin >= outer.yMin - 0.01f && r.xMax <= outer.xMax + 0.01f && r.yMax <= outer.yMax + 0.01f; }

    static void NoOverlaps(Rect[] rs, string what)
    {
        for (int i = 0; i < rs.Length; i++) for (int j = i + 1; j < rs.Length; j++) Check(!rs[i].Overlaps(rs[j]), what + ": parts " + i + " and " + j + " do not overlap");
    }

    static void Layout(CampaignTheme t, CampaignCatalog c, MissionDefinition mission)
    {
        var S = t.Sizes; var L = t.Select;
        Check(L != null, "campaign_ui.json has the select block");
#if UNITY_EDITOR
        t.TitleFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
        t.BodyFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
        t.BoldFont = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-Bold.ttf");
#else
        var art = KernelSiegeArt.Load();
        t.TitleFont = art.LogoFont; t.BodyFont = art.BodyFont; t.BoldFont = art.BodyBoldFont;
#endif

        // the details come from the mission file: Mission 1's towers are its own, nothing else
        var rows = KernelSiegeGame.MissionDetailRows(t, c, null, c.Missions[0], mission);
        var towers = rows.First(r => r.Key == t.T("select.towers")).Value;
        foreach (var tt in mission.TowerTypes) Check(towers.Contains(tt.Name), "Mission 1 details list " + tt.Name);
        foreach (var other in new[] { "Carousel", "Guardian", "Finisher" })
            if (!mission.TowerTypes.Any(tt => tt.Name == other)) Check(!towers.Contains(other), "Mission 1 details do not list " + other);
        var enemies = rows.First(r => r.Key == t.T("select.enemies")).Value;
        foreach (var e in mission.EnemyTypes.Keys) Check(enemies.Contains(t.T("enemy." + e + ".name")), "Mission 1 details list the " + e);
        Check(rows.Any(r => r.Key == t.T("select.stages") && r.Value.Contains(mission.Stages[0].Name)), "Mission 1 details list its stages");
        // Mission 2: locked before a Mission 1 win; with its own mission file the details list its four waves and four towers
        var winP = CampaignProgress.Load(null); winP.Record(c.Missions[0].id, true, 2, 3);
        Func<CampaignProgress, string> status2 = p => KernelSiegeGame.MissionDetailRows(t, c, p, c.Missions[1], mission).First(r => r.Key == t.T("select.status")).Value;
        Check(status2(null) == t.T("select.statusLocked", 1), "Mission 2 status before a win: locked");
        var mission2 = MissionLoader.FromAssetsFile(MissionLoader.Mission2Path);
        var mission3 = MissionLoader.FromAssetsFile(MissionLoader.Mission3Path);
        Check(c.Missions[1].id == mission2.Id && c.Missions[1].playable && c.CanPlay(c.Missions[1], winP), "Mission 2 is playable after a Mission 1 win");
        var rows2 = KernelSiegeGame.MissionDetailRows(t, c, winP, c.Missions[1], mission2);
        foreach (var tt in mission2.TowerTypes) Check(rows2.First(r => r.Key == t.T("select.towers")).Value.Contains(tt.Name), "Mission 2 details list " + tt.Name);
        foreach (var st in mission2.Stages) Check(rows2.First(r => r.Key == t.T("select.stages")).Value.Contains(st.Name.Substring(st.Name.IndexOf(" - ") + 3)), "Mission 2 details list " + st.Name);

        // progress states to measure: none, a defeat, a win
        var states = new List<CampaignProgress> { null };
        var lost = CampaignProgress.Load(null); lost.Record(c.Missions[0].id, false, 0, 10); states.Add(lost);
        var won = CampaignProgress.Load(null); won.Record(c.Missions[0].id, true, 3, 12); states.Add(won);
        foreach (var p in states)
            foreach (var m in c.Missions)
            {
                foreach (var r in KernelSiegeGame.MissionDetailRows(t, c, p, m, mission)) Check(!r.Key.Contains("#") && !r.Value.Contains("#select"), "details text for " + m.id + " has no missing key");
                Check(!KernelSiegeGame.CardLine(t, c, p, m).Contains("#"), "card line for " + m.id + " has no missing key");
            }

        bool metrics = KsMenuGfx.TextWidth(t.TitleFont, "KERNEL", 40) > 0;
        if (!metrics) Debug.Log("Mission select tests: glyph metrics unavailable here, text fit skipped");
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            string at = " at " + screen.x + "x" + screen.y;
            var lay = MissionSelectLayout.Compute(v.x, v.y, c.Missions.Count, S, L);
            var canvas = new Rect(0, 0, v.x, v.y);
            var parts = new List<Rect> { lay.Campaign, lay.Title, lay.Details, lay.Back, lay.Play, lay.HintArea };
            parts.AddRange(lay.Cards);
            foreach (var r in parts) Check(Inside(canvas, r), "select screen part inside the screen" + at);
            NoOverlaps(parts.ToArray(), "select screen" + at);
            Check(lay.Campaign.yMax <= lay.Title.y + 0.01f && lay.Title.yMax <= lay.Cards[0].y + 0.01f, "header above the cards" + at);
            Check(lay.Cards.Last().yMax <= lay.Back.y - 20, "cards end above the Back button" + at);
            Check(lay.Details.yMax <= lay.Play.y - 20, "details end above PLAY MISSION" + at);
            float gap = lay.Details.x - lay.Cards[0].xMax;
            Check(gap >= v.x * 0.25f, "the middle stays open for the battle (" + gap + " px)" + at);
            Check(Inside(lay.Details, lay.DetailsName) && Inside(lay.Details, lay.DetailsBody) && lay.DetailsBody.height > 300, "details name and body inside the panel" + at);
            foreach (var card in lay.Cards)
            {
                var q = MissionSelectLayout.PartsOf(card, S, L);
                var cps = new[] { q.Thumb, q.Number, q.Tag, q.Name, q.Line, q.Best };
                foreach (var r in cps) Check(Inside(card, r), "card part inside its card" + at);
                NoOverlaps(cps, "card" + at);
            }
            if (!metrics) continue;

            var cp = MissionSelectLayout.PartsOf(lay.Cards[0], S, L);
            Check(KsMenuGfx.TextWidth(t.BoldFont, t.T("select.campaign"), S.label) <= lay.Campaign.width, "'" + t.T("select.campaign") + "' fits" + at);
            Check(KsTheme.TitleWidth(t, t.T("select.title"), S.bigTitle) <= lay.Title.width, "'" + t.T("select.title") + "' fits" + at);
            foreach (var key in new[] { "select.locked", "select.comingSoon" })
                Check(KsMenuGfx.TextWidth(t.BoldFont, t.T(key), S.small) + 16 <= cp.Tag.width, "tag '" + t.T(key) + "' fits" + at);
            foreach (var p in states)
                foreach (var m in c.Missions)
                {
                    string who = " (" + m.id + ", " + (p == null ? "no progress" : p == lost ? "lost" : "won") + ")" + at;
                    Check(KsTheme.TitleWidth(t, t.T("select.mission", m.number), S.label) <= cp.Number.width, "card number fits" + who);
                    Check(KsTheme.TitleWidth(t, m.name.ToUpperInvariant(), S.title) <= cp.Name.width, "card name fits" + who);
                    string line = KernelSiegeGame.CardLine(t, c, p, m);
                    Check(KsMenuGfx.TextWidth(t.BodyFont, line, S.body) <= cp.Line.width, "card line '" + line + "' fits" + who);
                    string best = KernelSiegeGame.CardBest(t, p, m);
                    if (best != null) Check(KsMenuGfx.TextWidth(t.BodyFont, best, S.label) <= cp.Best.width, "card result '" + best + "' fits" + who);
                    else if (m.playable) Check(KsMenuGfx.TextWidth(t.BoldFont, t.T("select.best"), S.label) + 14 + 3 * (L.starSize + 6) <= cp.Best.width, "card best stars fit" + who);
                    Check(KsTheme.TitleWidth(t, m.name.ToUpperInvariant(), S.bigTitle) <= lay.DetailsName.width, "details name fits" + who);
                    var dr = KernelSiegeGame.MissionDetailRows(t, c, p, m, m.id == mission2.Id ? mission2 : m.id == mission3.Id ? mission3 : mission);
                    float h = KernelSiegeGame.DetailRowsHeight(t, dr, lay.DetailsBody.width);
                    Check(h <= lay.DetailsBody.height, "details fit the panel (" + Mathf.RoundToInt(h) + " of " + Mathf.RoundToInt(lay.DetailsBody.height) + " px)" + who);
                    foreach (var r in dr)
                        foreach (var l in KernelSiegeGame.Wrap(t.BodyFont, r.Value, S.body, lay.DetailsBody.width))
                            Check(KsMenuGfx.TextWidth(t.BodyFont, l, S.body) <= lay.DetailsBody.width || !l.Contains(" "), "details line fits its width" + who);
                }
            Check(KsMenuGfx.TextWidth(t.BodyFont, t.T("select.keys"), S.small) + 56 <= lay.HintArea.width, "key hint fits its glass strip" + at);
            Check(KsMenuGfx.TextWidth(t.BoldFont, t.T("select.play"), S.label) + 2 * S.buttonSlant + 16 <= lay.Play.width, "PLAY MISSION fits its button" + at);
            Check(KsMenuGfx.TextWidth(t.BoldFont, t.T("select.back"), S.label) + 2 * S.buttonSlant + 16 <= lay.Back.width, "BACK fits its button" + at);
        }

        // projector rule: every select text size is at least the minimum
        foreach (int size in new[] { S.small, S.label, S.body, S.title, S.bigTitle }) Check(size >= S.minText, "select text size " + size + " is projector-readable");
    }
}
#endif
