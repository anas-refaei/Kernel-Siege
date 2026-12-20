#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;
using UnityEngine;

// Main menu: the data file (menu.json) loads and bad files are refused with clear messages; the layout fits
// 1920x1080 and 1280x720 (no overlaps, inside the left column); the card texts fit their space in the real
// fonts; the slanted card shapes; the settings default; the background stage and the Lab Gantt.
// Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeMenuTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: menu " + label); }

    public static int Run()
    {
        assertions = 0;
        var data = MenuData.FromAssetsFile();
        DataFile(data);
        Layouts(data);
        Fonts(data);
        Shapes();
        Settings();
        Background(data);
        return assertions;
    }

    static string Json() { return System.IO.File.ReadAllText(MenuData.AssetsPath); }

    static void Refused(string json, string expect, string label)
    {
        try { MenuData.FromJson(json, "test.json"); }
        catch (ArgumentException e) { Check(e.Message.Contains(expect), label + " names the problem (got: " + e.Message + ")"); return; }
        Check(false, label + " is refused");
    }

    static void DataFile(MenuData d)
    {
        Check(d.Cards.Length >= 3, "has at least three cards");
        foreach (var m in new[] { "trials", "lab", "campaign" }) Check(d.Cards.Count(c => c.mode == m) == 1, "one card opens " + m);
        Check(d.Colors.Accent.a > 0.5f && d.Colors.Text.a > 0.5f, "accent and text colours are opaque");
        Check(d.Resolutions.Count > 0 && d.Resolutions.All(r => r.x >= 640 && r.y >= 360), "resolutions parsed");
        Check(d.File.boot.Length > 0 && d.File.about.team.Length > 0, "boot lines and team list");
        string j = Json();
        Refused("{", "not valid JSON", "broken JSON");
        Refused(j.Replace("\"format\": 1", "\"format\": 2"), "format must be 1", "wrong format");
        Refused(Replace(j, "\"accent\"", "\"#zzzzzz\""), "colors.accent", "bad colour");
        Refused(Replace(j, "\"cardHeight\"", "5000"), "layout.cardHeight", "card height out of range");
        Refused(Replace(j, "\"bootSeconds\"", "99"), "timing.bootSeconds", "boot too long");
        Refused(Replace(j, "\"launching\"", "\"\""), "texts.launching", "missing text");
        Refused(j.Replace("\"mode\": \"lab\"", "\"mode\": \"trials\""), "used twice", "two cards open the same mode");
        Refused(j.Replace("\"algorithm\": \"FCFS\"", "\"algorithm\": \"LIFO\""), "unknown algorithm", "unknown tower algorithm");
        Refused(j.Replace("\"1280x720\"", "\"big\""), "must look like 1920x1080", "bad resolution");
    }

    // Replaces the value after "key": in the JSON (string, number or bool).
    static string Replace(string json, string key, string value)
    {
        int k = json.IndexOf(key + ":", StringComparison.Ordinal);
        if (k < 0) k = json.IndexOf(key + " :", StringComparison.Ordinal);
        Check(k >= 0, "test helper finds " + key);
        int s = json.IndexOf(':', k) + 1;
        while (json[s] == ' ') s++;
        int e = s;
        if (json[s] == '"') { e = json.IndexOf('"', s + 1) + 1; }
        else while (e < json.Length && ",}\n\r".IndexOf(json[e]) < 0) e++;
        return json.Substring(0, s) + value + json.Substring(e);
    }

    static bool Overlap(Rect a, Rect b) { return a.Overlaps(b); }
    static bool Inside(Rect outer, Rect r) { return r.xMin >= outer.xMin - 0.01f && r.yMin >= outer.yMin - 0.01f && r.xMax <= outer.xMax + 0.01f && r.yMax <= outer.yMax + 0.01f; }

    static void Layouts(MenuData data)
    {
        var D = data.Layout;
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            string at = screen.x + "x" + screen.y + ": ";
            var L = MenuLayout.Compute(v.x, v.y, data);
            var canvas = new Rect(0, 0, v.x, v.y);
            var left = new Rect(0, 0, L.Column.xMax + 1, L.StatusBar.y);
            var all = new List<KeyValuePair<string, Rect>>();
            for (int i = 0; i < L.Cards.Length; i++) all.Add(new KeyValuePair<string, Rect>("card " + (i + 1), L.Cards[i]));
            for (int i = 0; i < 3; i++) all.Add(new KeyValuePair<string, Rect>("button " + (i + 1), L.Buttons[i]));
            all.Add(new KeyValuePair<string, Rect>("logo", L.Logo));
            all.Add(new KeyValuePair<string, Rect>("subtitle", L.Subtitle));
            all.Add(new KeyValuePair<string, Rect>("algorithms", L.Algorithms));
            foreach (var p in all)
            {
                Check(Inside(left, p.Value), at + p.Key + " inside the left column above the status bar");
                if (!p.Key.StartsWith("card")) continue;
                var slid = p.Value; slid.x += D.hoverSlide + D.glow;
                Check(slid.xMax <= v.x * D.previewLeft + 80, at + p.Key + " slid on hover stays left of the preview");
            }
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    Check(!Overlap(all[i].Value, all[j].Value), at + all[i].Key + " and " + all[j].Key + " do not overlap");
            Check(Inside(canvas, L.StatusBar) && Mathf.Abs(L.StatusBar.yMax - v.y) < 0.01f, at + "status bar at the bottom");
            Check(Inside(canvas, L.Preview) && L.Preview.yMax <= L.StatusBar.y, at + "preview inside the screen, above the status bar");
            Check(L.Preview.width >= v.x * 0.45f, at + "preview takes about 60% of the width");
            Check(Inside(canvas, L.Caption) && !Overlap(L.Caption, L.StatusBar), at + "caption above the status bar");
            Check(Inside(left, L.Screen), at + "settings / about panel inside the column");
            float rows = 8 * D.rowHeight + D.screenTitleSize * 2.5f + D.rowHeight;
            Check(rows <= L.Screen.height + 1, at + "eight settings rows, the title and Back fit the panel (" + rows + " <= " + L.Screen.height + ")");
            Check(L.CardAt(L.Cards[0].center, null) == 0 && L.CardAt(new Vector2(v.x - 10, 10), null) == -1, at + "card hit test");
            var f = L.FocusFraction();
            Check(f.xMin > 0.3f && f.xMax <= 1 && f.yMin >= 0 && f.yMax <= 1, at + "3D focus region on the right");
            // the inside of each card
            for (int i = 0; i < data.Cards.Length; i++)
            {
                if (data.Cards[i].mode == "locked") continue;
                var r = L.Cards[i];
                var P = MenuLayout.PartsOf(r, D);
                string c = at + "card " + (i + 1) + " ";
                Check(Inside(r, P.Thumb) && Inside(r, P.Title) && Inside(r, P.Line) && Inside(r, P.Number), c + "parts inside the card");
                Check(!Overlap(P.Title, P.Thumb) && !Overlap(P.Line, P.Thumb) && !Overlap(P.Number, P.Title), c + "text clear of the thumbnail and number");
                Check(P.Line.yMax <= P.TagY + 2, c + "description ends above the tag row");
                Check(P.TagY + 36 <= r.yMax - 8, c + "tag row inside the card");
                Check(P.Title.width >= 300, c + "title space at least 300 wide (" + P.Title.width + ")");
            }
            // projector readability: card text at least 18 screen pixels at 720p
            float px = v.y > 0 ? screen.y / v.y : 1;
            Check(D.lineSize * px >= 17.5f && D.tagSize * px >= 14 && D.titleSize * px >= 19, at + "card text readable (description " + D.lineSize * px + " px)");
        }
    }

    // Texts in the real fonts: titles on one line, descriptions in two lines, the logo in the column.
    static void Fonts(MenuData data)
    {
#if UNITY_EDITOR
        var logo = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Orbitron/Orbitron[wght].ttf");
        var body = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-SemiBold.ttf");
        var bold = UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Rajdhani/Rajdhani-Bold.ttf");
        Check(logo != null && body != null && bold != null, "Orbitron and Rajdhani fonts are imported");
        var D = data.Layout;
        float probe = KsMenuGfx.TextWidth(logo, "KERNEL", 40);
        if (probe <= 0) { Debug.Log("Menu tests: glyph metrics unavailable here, text widths estimated"); logo = body = bold = null; }
        var L = MenuLayout.Compute(1920, 1080, data);
        float logoW = KsMenuGfx.TextWidth(logo, data.Texts.title, D.logoSize);
        Check(logoW > 0 && logoW <= L.Logo.width, "logo fits the column (" + logoW + " <= " + L.Logo.width + ")");
        Check(KsMenuGfx.TextWidth(body, data.Texts.subtitle, D.subtitleSize) <= L.Subtitle.width, "subtitle fits");
        for (int i = 0; i < data.Cards.Length; i++)
        {
            var c = data.Cards[i];
            if (c.mode == "locked") continue;
            var P = MenuLayout.PartsOf(L.Cards[i], D);
            float tw = KsMenuGfx.TextWidth(logo, c.title, D.titleSize);
            Check(tw <= P.Title.width, "card " + (i + 1) + " title '" + c.title + "' fits one line (" + tw + " <= " + P.Title.width + ")");
            int lines = Lines(body, c.line, D.lineSize, P.Line.width);
            Check(lines <= 2, "card " + (i + 1) + " description fits two lines (" + lines + ")");
            float tagW = KsMenuGfx.TextWidth(bold, c.tag, D.tagSize) + 28;
            Check(P.Line.x + tagW + 12 + 132 <= P.Thumb.x, "card " + (i + 1) + " tag and badge clear of the thumbnail");
        }
        foreach (var label in new[] { data.Texts.settings, data.Texts.about, data.Texts.quit })
            Check(KsMenuGfx.TextWidth(bold, label, D.buttonSize) <= D.buttonWidth - 24, "button '" + label + "' fits");
#endif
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

    static void Shapes()
    {
        var poly = KsMenuGfx.SlantCorners(200, 100, 30);
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(50, 50)) < 0, "slant: inside point");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(195, 95)) > 0, "slant: the cut corner is outside");
        Check(KsMenuGfx.SignedDistance(poly, new Vector2(195, 5)) < 0, "slant: top right corner is inside");
        var s = KsMenuGfx.Slant(200, 100, 30, 2, 10, 1);
        Check(s.Fill.width == Mathf.CeilToInt(200 + 2 * s.Margin) && s.Fill.height == Mathf.CeilToInt(100 + 2 * s.Margin), "slant texture size includes the glow margin");
        int mx = Mathf.RoundToInt(s.Margin);
        Check(s.Fill.GetPixel(mx + 50, s.Fill.height - mx - 50).a > 0.99f, "slant fill is solid inside");
        Check(s.Fill.GetPixel(mx + 196, s.Fill.height - mx - 96).a < 0.01f, "slant fill is empty past the slant");
        Check(s.Glow.GetPixel(mx - 4, s.Fill.height / 2).a > 0.05f, "glow outside the edge");
        Check(s.Line.GetPixel(mx, s.Fill.height / 2).a > 0.3f, "border on the edge");
        Check(ReferenceEquals(s, KsMenuGfx.Slant(200, 100, 30, 2, 10, 1)), "slant textures are cached");
        UnityEngine.Object.DestroyImmediate(s.Fill); UnityEngine.Object.DestroyImmediate(s.Line); UnityEngine.Object.DestroyImmediate(s.Glow);
    }

    static void Settings()
    {
        int saved = MenuSettings.AnimationChoice; bool live = MenuSettings.LiveBackground;
        try
        {
            MenuSettings.AnimationChoice = -1;
            Check(MenuSettings.AnimationFull(true) && !MenuSettings.AnimationFull(false), "default animation follows the data file");
            MenuSettings.AnimationChoice = 0;
            Check(!MenuSettings.AnimationFull(true), "Simple overrides the data file");
            MenuSettings.AnimationChoice = 1;
            Check(MenuSettings.AnimationFull(false), "Full overrides the data file");
            MenuSettings.LiveBackground = false; Check(!MenuSettings.LiveBackground, "menu background Still is kept");
            MenuSettings.LiveBackground = true; Check(MenuSettings.LiveBackground, "menu background Live is kept");
        }
        finally { MenuSettings.AnimationChoice = saved; MenuSettings.LiveBackground = live; }
        string cue = null;
        Action<string> h = c => cue = c;
        MenuSounds.Cue += h; MenuSounds.Play("hover"); MenuSounds.Cue -= h;
        Check(cue == "hover", "sound hook fires");
    }

    // The menu's background replay: a real Mission 1 stage, not lost, same every time; the Lab Gantt.
    static void Background(MenuData data)
    {
        var m = MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
        int stage = data.File.background.stage;
        Check(stage >= 0 && stage < m.Stages.Count, "background stage exists");
        var place = data.BackgroundPlacements();
        Check(place.Count <= m.TowerBudget, "background towers within the budget");
        var a = MissionSimulator.RunStage(m, stage, place, m.Crystals);
        var b = MissionSimulator.RunStage(m, stage, place, m.Crystals);
        Check(!a.Defeated, "background stage is not a defeat");
        Check(a.Turns.Count == b.Turns.Count && a.Turns.Count >= 6, "background replay is the same every time and long enough");
        var wave = data.LabWave();
        int span = 0;
        foreach (var alg in new[] { SchedulingAlgorithm.FCFS, SchedulingAlgorithm.SJF, SchedulingAlgorithm.SRTF, SchedulingAlgorithm.Priority })
        {
            var r = SchedulerFactory.Create(alg).Run(wave);
            Check(r.Processes.Count == wave.Length, "lab preview " + alg + " finishes every process");
            span = Math.Max(span, r.Timeline.Max(s => s.EndTime));
        }
        Check(span >= wave.Sum(p => p.BurstTime), "lab preview span covers the bursts");
        Check(span <= 40, "lab preview short enough to read (" + span + " units)");
    }
}
#endif
