#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using KernelSiege;
using UnityEngine;

// Campaign theme (Part A): the data file (campaign_ui.json) loads, bad files are refused, the projector rule holds;
// every text key the campaign code uses exists; title texts have their glyphs in Orbitron; the briefing layout fits
// 1920x1080 and 1280x720 with its texts in the real fonts; the cut-corner shapes; the intro clouds clear the screen.
// Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeCampaignThemeTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: campaign theme " + label); }

    // keys the code builds at run time (T("enemy." + type + ".name") and so on)
    static IEnumerable<string> DynamicKeys()
    {
        foreach (var e in new[] { "Scout", "Swarm", "Carrier", "Tank", "Boss" }) { yield return "enemy." + e + ".name"; yield return "enemy." + e + ".line"; }
        foreach (var a in new[] { "FCFS", "SJF", "SRTF", "Priority" }) yield return "tower." + a + ".short";
        foreach (var k in new[] { "tower.preemptive", "tower.nonPreemptive", "hud.ganttShow", "hud.ganttHide", "hud.animFull", "hud.animSimple", "tip.waitedOne", "tip.waitedMany" }) yield return k;
        for (int i = 0; i < 4; i++) yield return "results.tab" + i;
    }

    public static int Run()
    {
        assertions = 0;
        var theme = CampaignTheme.FromAssetsFile();
        DataFile(theme);
        Keys(theme);
        var mission = MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
        foreach (var mm in new[] { mission, MissionLoader.FromAssetsFile(MissionLoader.Mission2Path), MissionLoader.FromAssetsFile(MissionLoader.Mission3Path) })
        {
            Layouts(theme, mm);
            Fonts(theme, mm);
        }
        Shapes(theme);
        Clouds(theme);
        return assertions;
    }

    static void Refused(string json, string expect, string label)
    {
        try { CampaignTheme.FromJson(json, "test.json"); }
        catch (ArgumentException e) { Check(e.Message.Contains(expect), label + " names the problem (got: " + e.Message + ")"); return; }
        Check(false, label + " is refused");
    }

    static string Set(string json, string key, string value)
    {
        var re = new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*(\"[^\"]*\"|[-0-9.]+)");
        Check(re.IsMatch(json), "test helper finds " + key);
        return re.Replace(json, "\"" + key + "\": " + value, 1);
    }

    static void DataFile(CampaignTheme t)
    {
        var S = t.Sizes;
        Check(t.Accent.a > 0.9f && t.Text.a > 0.9f && t.Warning.a > 0.9f && t.Danger.a > 0.9f && t.Success.a > 0.9f, "accent, warning, danger, success and text are opaque");
        Check(t.Accent.b > t.Accent.r && t.Warning.r > t.Warning.b && t.Danger.r > t.Danger.g && t.Success.g > t.Success.r, "cyan / amber / red / green accents");
        Check(t.Glass.a > 0.6f && t.Glass.a < 1, "glass is dark and translucent");
        // projector rule: 14 px at 1280x720 for any text, 17.5 px for body text
        Check(S.minText * 720f / 1080f >= CampaignTheme.ProjectorMinPixelsAt720, "smallest text is readable on a projector (" + S.minText * 720f / 1080f + " px at 720p)");
        Check(S.body * 720f / 1080f >= CampaignTheme.ProjectorBodyPixelsAt720, "body text is readable on a projector");
        foreach (var n in new[] { S.small, S.label, S.title, S.screenTitle, S.bigTitle, S.headerText }) Check(n >= S.minText, "role size " + n + " >= minText");
        Check(t.TextSize(10) == S.minText && t.TextSize(12) == S.minText, "tiny legacy sizes clamp to the projector minimum");
        Check(t.TextSize(20) == Mathf.Max(S.minText, Mathf.RoundToInt(20 * S.textScale)), "small legacy sizes grow by textScale");
        Check(t.TextSize(30) == 30 && t.TextSize(84) == 84, "large sizes are kept");
        Check(t.T("no.such.key") == "#no.such.key", "a missing key shows itself");
        Check(t.T("mission.title", 1, "POWER ON").Contains("POWER ON"), "arguments are filled in");

        string j = System.IO.File.ReadAllText(CampaignTheme.AssetsPath);
        Refused("{", "not valid JSON", "broken JSON");
        Refused(Set(j, "format", "2"), "format must be 1", "wrong format");
        Refused(Set(j, "accent", "\"#zz\""), "colors.accent", "bad colour");
        Refused(Set(j, "minText", "12"), "projector rule", "text below the projector minimum");
        Refused(Set(j, "body", "20"), "sizes.body", "body text below the projector rule");
        Refused(Set(j, "small", "15"), "sizes.small is smaller than sizes.minText", "a role size below the minimum");
        Refused(Set(j, "textScale", "3"), "sizes.textScale", "text scale out of range");
        Refused(Set(j, "cloudClearFraction", "0.2"), "timings.cloudClearFraction", "clouds clearing too early");
        int k = j.IndexOf("\"key\": \"top.menu\"", StringComparison.Ordinal);
        Check(k >= 0, "test helper finds the top.menu text");
        int open = j.LastIndexOf('{', k), close = j.IndexOf('}', k);
        string entry = j.Substring(open, close - open + 1);
        Refused(j.Insert(close + 1, ", " + entry), "listed twice", "a text listed twice");
    }

    // Every T("key") in the campaign code (and the keys built at run time) is in the file.
    static void Keys(CampaignTheme t)
    {
        var used = new HashSet<string>();
        foreach (var file in System.IO.Directory.GetFiles("Assets/Scripts/Modes", "KernelSiegeGame.Campaign*.cs"))
            foreach (Match m in new Regex(CampaignTheme.KeyUse + "(\\s*\\+)?").Matches(System.IO.File.ReadAllText(file)))
                if (!m.Groups[2].Success) used.Add(m.Groups[1].Value);      // T("enemy." + type ...): built at run time, listed in DynamicKeys
        Check(used.Count > 60, "the key scan finds the campaign texts (" + used.Count + ")");
        foreach (var key in used.Concat(DynamicKeys())) Check(t.Has(key), "text '" + key + "' is in campaign_ui.json");
        foreach (var key in t.Keys) Check(!string.IsNullOrWhiteSpace(t.T(key)) || key.EndsWith(".empty"), "text '" + key + "' is not blank");
    }

    static bool Inside(Rect outer, Rect r) { return r.xMin >= outer.xMin - 0.01f && r.yMin >= outer.yMin - 0.01f && r.xMax <= outer.xMax + 0.01f && r.yMax <= outer.yMax + 0.01f; }

    static void NoOverlaps(Rect[] rs, string what)
    {
        for (int a = 0; a < rs.Length; a++)
            for (int b = a + 1; b < rs.Length; b++) Check(!rs[a].Overlaps(rs[b]), what + " " + a + " and " + b + " do not overlap");
    }

    static void Layouts(CampaignTheme t, MissionDefinition m)
    {
        var S = t.Sizes;
        int types = m.Stages[0].CountByType().Count();
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
            foreach (int nEnemy in new[] { types, 5 })
            {
                var v = KsGui.VirtualSize(screen.x, screen.y);
                var L = BriefingLayout.Compute(v.x, v.y, nEnemy, m.TowerTypes.Count, S);
                string at = " at " + screen.x + "x" + screen.y + " with " + nEnemy + " enemy types";
                var canvas = new Rect(0, 0, v.x, v.y);
                var top = new[] { L.Title, L.StageNow, L.StageArrow, L.StageNext, L.Menu };
                foreach (var r in top) Check(Inside(canvas, r) && r.yMax <= BriefingLayout.TopBar, "header part inside the top bar" + at);
                NoOverlaps(top, "header parts" + at);
                Check(L.Title.width >= 420, "title has room" + at);
                var main = new[] { L.Enemies, L.Crystal, L.Towers, L.Deploy, L.Hint };
                foreach (var r in main) Check(Inside(canvas, r) && r.y >= BriefingLayout.TopBar, "panel inside the canvas" + at);
                NoOverlaps(main, "panels" + at);
                NoOverlaps(L.EnemyCards, "enemy cards" + at);
                foreach (var c in L.EnemyCards)
                {
                    Check(Inside(L.Enemies, c) && c.y >= L.Enemies.y + S.headerHeight, "enemy card inside its panel, under the header" + at);
                    Check(c.height >= 100, "enemy card tall enough for its model (" + c.height + ")" + at);
                    var P = BriefingLayout.PartsOf(c, S);
                    var parts = new[] { P.Icon, P.Name, P.Count, P.HpLabel, P.HpBar, P.HpValue, P.SpeedLabel, P.SpeedBar, P.SpeedValue };
                    foreach (var p in parts.Concat(new[] { P.Line, P.Gems })) Check(Inside(c, p) && p.width > 0, "enemy card part inside the card" + at);
                    NoOverlaps(parts, "enemy card parts" + at);
                    Check(!P.Line.Overlaps(P.HpBar) && !P.Line.Overlaps(P.Icon), "enemy line clear of the bars and the model" + at);
                    Check(P.HpBar.width >= 60 && P.SpeedBar.width >= 60, "stat bars are visible" + at);
                }
                NoOverlaps(L.TowerCards, "tower cards" + at);
                foreach (var c in L.TowerCards)
                {
                    Check(Inside(L.Towers, c), "tower card inside its panel" + at);
                    var P = BriefingLayout.TowerPartsOf(c, S);
                    foreach (var p in new[] { P.Icon, P.Name, P.Tag, P.Line, P.Lock }) Check(Inside(c, p), "tower card part inside the card" + at);
                    NoOverlaps(new[] { P.Icon, P.Name, P.Line }, "tower card parts" + at);
                    Check(!P.Tag.Overlaps(P.Name) && !P.Tag.Overlaps(P.Line), "tower tag clear of the name and rule" + at);
                    Check(P.Icon.height >= 80, "tower model is visible (" + P.Icon.height + ")" + at);
                }
                foreach (var r in new[] { L.CrystalIcon, L.CrystalCount, L.CrystalLine, L.StarRows }) Check(Inside(L.Crystal, r), "crystal part inside its panel" + at);
                NoOverlaps(new[] { L.CrystalIcon, L.CrystalCount, L.CrystalLine, L.StarRows }, "crystal parts" + at);
                Check(L.StarRows.height >= 4 * 40, "four star rows fit (" + L.StarRows.height + ")" + at);
            }
    }

    // The characters a TrueType font maps (its cmap table, format 4 or 12), read from the file: Unity's
    // Font.HasCharacter answers yes for any character in batch mode.
    static HashSet<int> FontChars(string path)
    {
        var b = System.IO.File.ReadAllBytes(path);
        Func<int, int> u16 = o => (b[o] << 8) | b[o + 1];
        Func<int, long> u32 = o => ((long)b[o] << 24) | ((long)b[o + 1] << 16) | ((long)b[o + 2] << 8) | b[o + 3];
        var set = new HashSet<int>();
        int tables = u16(4), cmap = -1;
        for (int i = 0; i < tables; i++) if (System.Text.Encoding.ASCII.GetString(b, 12 + 16 * i, 4) == "cmap") cmap = (int)u32(12 + 16 * i + 8);
        Check(cmap > 0, path + " has a cmap table");
        int n = u16(cmap + 2);
        for (int i = 0; i < n; i++)
        {
            int platform = u16(cmap + 4 + 8 * i), enc = u16(cmap + 6 + 8 * i), sub = cmap + (int)u32(cmap + 8 + 8 * i);
            if (!(platform == 3 && (enc == 1 || enc == 10)) && platform != 0) continue;
            int format = u16(sub);
            if (format == 4)
            {
                int segs = u16(sub + 6) / 2, ends = sub + 14, starts = ends + 2 * segs + 2, deltas = starts + 2 * segs, offs = deltas + 2 * segs;
                for (int s = 0; s < segs; s++)
                {
                    int end = u16(ends + 2 * s), start = u16(starts + 2 * s), delta = u16(deltas + 2 * s), ro = u16(offs + 2 * s);
                    for (int c = start; c <= end && c != 0xFFFF; c++)
                    {
                        int g = ro == 0 ? (c + delta) & 0xFFFF : u16(offs + 2 * s + ro + 2 * (c - start));
                        if (g != 0 && ro != 0) g = (g + delta) & 0xFFFF;
                        if (g != 0) set.Add(c);
                    }
                }
            }
            else if (format == 12)
            {
                long groups = u32(sub + 12);
                for (int gi = 0; gi < groups; gi++)
                {
                    long start = u32(sub + 16 + 12 * gi), end = u32(sub + 20 + 12 * gi);
                    for (long c = start; c <= end && c < 0x30000; c++) set.Add((int)c);
                }
            }
        }
        return set;
    }

    static int Lines(Font font, string text, int size, float width)
    {
        int lines = 1; float x = 0, space = KsMenuGfx.TextWidth(font, " ", size);
        if (space <= 0) space = size * 0.25f;
        foreach (var word in text.Split(' '))
        {
            float w = KsMenuGfx.TextWidth(font, word, size);
            if (x > 0 && x + space + w > width) { lines++; x = w; }
            else x += (x > 0 ? space : 0) + w;
        }
        return lines;
    }

    // Texts in the real fonts: titles on one line, card lines in their space; Orbitron has the title glyphs.
    static void Fonts(CampaignTheme t, MissionDefinition m)
    {
#if UNITY_EDITOR
        var title = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
        var body = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
        var bold = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-Bold.ttf");
        Check(title != null && body != null && bold != null, "Orbitron and Rajdhani are imported");
        t.TitleFont = title; t.BodyFont = body; t.BoldFont = bold;
        var S = t.Sizes;

        // glyphs: texts drawn as titles (KsTheme.Title / panel headers) must exist in Orbitron, apart from the
        // middle dot that KsTheme.Title draws itself
        var titleChars = FontChars("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
        var bodyChars = FontChars("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
        Check(titleChars.Contains('A') && titleChars.Contains('9') && !titleChars.Contains('·'), "Orbitron character map read (no middle dot, as KsTheme.Title expects)");
        Check(bodyChars.Contains('a') && bodyChars.Contains('%'), "Rajdhani character map read");
        {
            var titleKeys = new HashSet<string>();
            var re = new Regex("(?:Title|Panel|Header)\\([^;]*?\\bT\\(\\s*\"([A-Za-z0-9_.]+)\"(\\s*\\+)?");
            foreach (var file in System.IO.Directory.GetFiles("Assets/Scripts/Modes", "KernelSiegeGame.Campaign*.cs"))
                foreach (Match x in re.Matches(System.IO.File.ReadAllText(file))) if (!x.Groups[2].Success) titleKeys.Add(x.Groups[1].Value);
            foreach (var e in new[] { "Scout", "Swarm", "Carrier", "Tank", "Boss" }) titleKeys.Add("enemy." + e + ".name");
            Check(titleKeys.Count > 15, "title texts found (" + titleKeys.Count + ")");
            foreach (var key in titleKeys)
                foreach (char ch in t.T(key).ToUpperInvariant())
                    if (ch != '·' && ch != '{' && ch != '}' && !char.IsWhiteSpace(ch)) Check(titleChars.Contains(ch), "Orbitron has '" + ch + "' for " + key);
            foreach (var key in t.Keys)
                foreach (char ch in t.T(key))
                    if (!char.IsWhiteSpace(ch)) Check(bodyChars.Contains(ch), "Rajdhani has '" + ch + "' (U+" + ((int)ch).ToString("X4") + ") for " + key);
        }

        if (KsMenuGfx.TextWidth(title, "KERNEL", 40) <= 0) { Debug.Log("Campaign theme tests: glyph metrics unavailable here, text fit skipped"); return; }
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            string at = " at " + screen.x + "x" + screen.y;
            var types = m.Stages[0].CountByType().ToList();
            var L = BriefingLayout.Compute(v.x, v.y, types.Count, m.TowerTypes.Count, S);
            float w = KsTheme.TitleWidth(t, t.T("mission.title", 1, m.Name.ToUpperInvariant()), S.screenTitle);
            Check(w <= L.Title.width, "mission title fits (" + w + " <= " + L.Title.width + ")" + at);
            Check(KsMenuGfx.TextWidth(title, t.T("briefing.stage", 2), S.label) <= 150 - 4, "stage chip label fits" + at);
            at += " (" + m.Id + ")";
            Check(KsMenuGfx.TextWidth(bold, t.T("briefing.stage2Hint"), S.small) <= L.StageNext.width - 188, "stage 2 hint fits" + at);
            Check(KsMenuGfx.TextWidth(bold, t.T("briefing.moreStages", Math.Max(2, m.Stages.Count - 1)), S.small) <= L.StageNext.width - 188, "'more waves' hint fits" + at);
            Check(KsMenuGfx.TextWidth(bold, t.T("briefing.now"), S.label) <= L.StageNow.width - 160, "'now' fits its chip" + at);
            Check(KsMenuGfx.TextWidth(bold, t.T("briefing.nowShort"), S.label) <= L.StageNow.width - 160, "short 'now' fits its chip" + at);
            Check(KsMenuGfx.TextWidth(bold, t.T("briefing.deploy"), S.label) <= L.Deploy.width - 24, "Deploy button text fits" + at);
            Check(KsMenuGfx.TextWidth(body, t.T("briefing.keys"), S.small) <= L.Hint.width, "key hints fit" + at);
            var headers = new[] {
                new KeyValuePair<string, Rect>(KernelSiegeGame.EnemiesHeader(t, m.Stages[0], L.Enemies.width), L.Enemies),
                new KeyValuePair<string, Rect>(t.T("briefing.crystalTower"), L.Crystal),
                new KeyValuePair<string, Rect>(t.T("briefing.towers", m.TowerBudget), L.Towers) };
            foreach (var h in headers)
                Check(KsTheme.TitleWidth(t, h.Key, S.headerText) <= h.Value.width - S.corner - 24, "panel header '" + h.Key + "' fits" + at);
            Check(Lines(body, t.T("briefing.crystalLine", m.CrystalsPerMiss), S.body, L.CrystalLine.width) <= 2, "crystal line fits two lines" + at);
            Check(Lines(body, t.T("briefing.crystalLineCarried", m.CrystalsPerMiss), S.body, L.CrystalLine.width) <= 2, "crystal line (crystals carried) fits two lines" + at);
            foreach (var kv in types)
            {
                var P = BriefingLayout.PartsOf(L.EnemyCards[0], S);
                float nw = KsMenuGfx.TextWidth(title, t.T("enemy." + kv.Key + ".name"), S.title);
                Check(nw <= P.Name.width, "enemy name " + kv.Key + " fits (" + nw + " <= " + P.Name.width + ")" + at);
                float lw = KsMenuGfx.TextWidth(body, t.T("enemy." + kv.Key + ".line"), S.body);
                Check(lw <= P.Line.width, "enemy line " + kv.Key + " fits one line (" + lw + " <= " + P.Line.width + ")" + at);
                Check(KsMenuGfx.TextWidth(bold, t.T("label.perTurn", 2), S.label) <= P.SpeedValue.width + 30, "speed value fits" + at);
            }
            // the "new weapon" card of each tower type that has one
            var I = KernelSiegeGame.WeaponIntroAt(v.x, v.y, S);
            Check(I.Panel.x >= 0 && I.Panel.yMax <= v.y && I.Icon.height >= 160, "weapon intro card on screen" + at);
            foreach (var tt in m.TowerTypes)
            {
                if (!KernelSiegeGame.HasWeaponIntro(t, tt.Algorithm)) continue;
                Check(KsTheme.TitleWidth(t, t.T("intro.kicker"), S.screenTitle) <= I.Kicker.width, "weapon intro kicker fits" + at);
                Check(KsMenuGfx.TextWidth(bold, t.T("intro.subtitle", tt.Name, m.Stages[Math.Max(0, m.UnlockStage(tt.Algorithm))].Name), S.label) <= I.Subtitle.width, "weapon intro subtitle fits (" + tt.Name + ")" + at);
                Check(KsTheme.TitleWidth(t, tt.Name.ToUpperInvariant(), S.title) <= I.Name.width, "weapon intro name fits" + at);
                for (int i = 0; i < 3; i++)
                {
                    string text = t.T("intro." + tt.Algorithm + "." + KernelSiegeGame.WeaponIntroParts[i]);
                    int size = KernelSiegeGame.IntroTextSize(t, body, text, I.Texts[i]);
                    Check(size >= S.small && Lines(body, text, size, I.Texts[i].width) * size * 1.15f <= I.Texts[i].height + 1, "weapon intro '" + tt.Name + "' " + KernelSiegeGame.WeaponIntroParts[i] + " fits (" + size + ")" + at);
                }
            }
            foreach (var tt in m.TowerTypes)
            {
                var P = BriefingLayout.TowerPartsOf(L.TowerCards[0], S);
                float nw = KsMenuGfx.TextWidth(title, tt.Name.ToUpperInvariant(), S.title);
                Check(nw <= P.Name.width, "tower name " + tt.Name + " fits (" + nw + " <= " + P.Name.width + ")" + at);
                int rs = KernelSiegeGame.RuleSize(t, body, tt.Line, P);
                int lines = Lines(body, tt.Line, rs, P.Line.width);
                Check(rs >= S.small && lines * rs * 1.15f <= P.Line.height + 1, "tower rule '" + tt.Name + "' fits its space (" + lines + " lines at " + rs + ")" + at);
                if (P.Compact)
                {
                    int u = Math.Max(1, m.UnlockStage(tt.Algorithm));
                    Check(Lines(bold, t.T("tower.unlocksShort", u), S.label, P.Lock.width) * S.label * 1.15f <= P.Lock.height + 1, "compact lock text fits under the lock" + at);
                }
                Check(KsMenuGfx.TextWidth(bold, TowerInfo.Tag(tt.Algorithm), S.label) <= P.Tag.width - 8, "algorithm tag fits" + at);
            }
        }
#endif
    }

    static void Shapes(CampaignTheme t)
    {
        var poly = KsTheme.CutCorners(200, 100, 20, true, true);
        Check(poly.Length == 6, "cut corners: six points");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(100, 50)) < 0, "cut corners: centre inside");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(3, 3)) > 0, "cut corners: top-left corner is cut");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(197, 97)) > 0, "cut corners: bottom-right corner is cut");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(197, 3)) < 0 && KsMenuGfx.SignedDistance(poly, new Vector2(3, 97)) < 0, "cut corners: the other two are square");
        Check(KsTheme.CutCorners(200, 100, 20, true, false).Length == 5, "header strip: only the top-left cut");
    }

    // The intro clouds: centre covered at the start; by cloudClearFraction of the opening no cloud (its whole size
    // included) is on screen, at every cloud count the data allows and at 4:3 to 21:9; clouds only move outward.
    static void Clouds(CampaignTheme t)
    {
        float clear = t.Timings.cloudClearFraction;
        foreach (int count in new[] { 4, 9, 16, 24, 40, 64 })
            foreach (float aspect in new[] { 4f / 3f, 16f / 9f, 21f / 9f })
            {
                float maxR = 0;
                for (int i = 0; i < count; i++) maxR = Mathf.Max(maxR, CampaignMapView.CloudStart(i, count).magnitude);
                bool centre = false;
                for (int i = 0; i < count; i++)
                {
                    var s = CampaignMapView.CloudStart(i, count);
                    var dir = s.sqrMagnitude > 0.0001f ? s.normalized : Vector2.right;
                    float delay = 0.5f * s.magnitude / maxR, rad = CampaignMapView.CloudReach(CampaignMapView.CloudSpan(i));
                    var p0 = CampaignMapView.CloudPosition(s, dir, delay, rad, 0, clear, aspect);
                    if (new Vector2(p0.x * aspect, p0.y).magnitude < CampaignMapView.CloudSpan(i) / 2) centre = true;
                    float last = -1;
                    for (int k = 0; k <= 20; k++)
                    {
                        var p = CampaignMapView.CloudPosition(s, dir, delay, rad, k / 20f, clear, aspect);
                        float d = Vector2.Dot(p, dir);
                        Check(d >= last - 0.0001f, "cloud " + i + " only moves outward");
                        last = d;
                    }
                    var pe = CampaignMapView.CloudPosition(s, dir, delay, rad, clear, clear, aspect);
                    bool offX = Mathf.Abs(pe.x) - rad / aspect >= 1, offY = Mathf.Abs(pe.y) - rad >= 1;
                    Check(offX || offY, "cloud " + i + "/" + count + " is off screen at " + clear + " of the opening (aspect " + aspect.ToString("0.00") + ", at " + pe + ")");
                }
                if (count >= 16) Check(centre, "the screen centre is covered when the intro starts (" + count + " clouds)");
            }
    }
}
#endif
