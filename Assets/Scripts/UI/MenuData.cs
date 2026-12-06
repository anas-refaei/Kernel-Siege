using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace KernelSiege
{
    // The main menu's tuning file (Assets/GameData/Menu/menu.json): colours, sizes, texts and timings.
    // Parsed with JsonUtility, then checked: a bad file lists every problem, one per line.
    [Serializable]
    public class MenuFile
    {
        public int format;
        public string version;
        public MenuColorsData colors;
        public MenuLayoutData layout;
        public MenuTimingData timing;
        public MenuTextsData texts;
        public MenuCardData[] cards;
        public MenuBootLineData[] boot;
        public MenuAboutData about;
        public MenuBackgroundData background;
        public string[] resolutions;
    }

    [Serializable]
    public class MenuColorsData
    {
        public string accent, text, muted, dim, ready, running, locked, panel, panelHover, border, leftShade, grid, circuit, scanline, statusBar, bootBackground, bootText, bootOk, previewPanel;
    }

    [Serializable]
    public class MenuLayoutData
    {
        public float left, columnWidth, logoY;
        public int logoSize, subtitleSize, algorithmsSize;
        public float cardsY, cardWidth, cardHeight, cardGap, cardSlant, hoverSlide;
        public int pidSize, numberSize, titleSize, lineSize, tagSize, badgeSize;
        public float thumbWidth, thumbHeight, lockedHeight, buttonWidth, buttonHeight, buttonGap;
        public int buttonSize;
        public float statusBarHeight;
        public int statusSize, captionSize;
        public float previewLeft;
        public int screenTitleSize, rowSize;
        public float rowHeight, border, glow;
    }

    [Serializable]
    public class MenuTimingData
    {
        public float bootSeconds, bootLineSeconds, fadeSeconds, launchSeconds, hoverSlideSpeed;
        public float orbitDegreesPerSecond, orbitPitch, stillPanSeconds, cpuSampleSeconds, loopPauseSeconds, ganttUnitsPerSecond;
    }

    [Serializable]
    public class MenuTextsData
    {
        public string title, subtitle, algorithms, ready, running, locked, launching, bootSkip, statusLoaded, statusUptime, statusBuild, previewIsland;
        public string settings, about, quit, back, backHint;
    }

    [Serializable]
    public class MenuCardData
    {
        public string pid, title, line, tag, mode, process, preview;   // mode: trials, lab, campaign or locked
    }

    [Serializable]
    public class MenuBootLineData { public string text; public bool ok, dim; }

    [Serializable]
    public class MenuAboutData { public string title, course, teamTitle, mapping, credits; public string[] team; }

    [Serializable]
    public class MenuPlacementData { public int pad; public string algorithm; }

    [Serializable]
    public class MenuProcessData { public int id, arrival, burst, priority; }

    [Serializable]
    public class MenuBackgroundData
    {
        public int stage;
        public MenuPlacementData[] placements;
        public bool fullAnimation;
        public MenuProcessData[] labWave;
    }

    public sealed class MenuColors
    {
        public Color Accent, Text, Muted, Dim, Ready, Running, Locked, Panel, PanelHover, Border, LeftShade, Grid, Circuit, Scanline, StatusBar, BootBackground, BootText, BootOk, PreviewPanel;
    }

    public sealed class MenuData
    {
        public const string AssetsPath = "Assets/GameData/Menu/menu.json";
        public static readonly string[] Modes = { "trials", "lab", "campaign", "locked" };

        public MenuFile File { get; private set; }
        public MenuColors Colors { get; private set; }
        public MenuLayoutData Layout { get { return File.layout; } }
        public MenuTimingData Timing { get { return File.timing; } }
        public MenuTextsData Texts { get { return File.texts; } }
        public MenuCardData[] Cards { get { return File.cards; } }
        public List<Vector2Int> Resolutions { get; private set; }

        public static MenuData FromAssetsFile() { return FromJson(System.IO.File.ReadAllText(AssetsPath), "menu.json"); }

        public static MenuData FromJson(string json, string source = "menu.json")
        {
            MenuFile f;
            try { f = JsonUtility.FromJson<MenuFile>(json); }
            catch (Exception e) { throw new ArgumentException(source + ": not valid JSON (" + e.Message + ")"); }
            var errors = new List<string>();
            if (f == null) throw new ArgumentException(source + ": empty file");
            if (f.format != 1) errors.Add("format must be 1 (found " + f.format + ")");
            if (string.IsNullOrWhiteSpace(f.version)) errors.Add("version is missing");

            var colors = new MenuColors();
            if (f.colors == null) errors.Add("colors block is missing");
            else
                foreach (var field in typeof(MenuColorsData).GetFields())
                {
                    var hex = field.GetValue(f.colors) as string;
                    Color c;
                    if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex, out c)) { errors.Add("colors." + field.Name + " must be #RRGGBB or #RRGGBBAA (found '" + hex + "')"); continue; }
                    var target = typeof(MenuColors).GetField(char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1));
                    if (target != null) target.SetValue(colors, c);
                }

            Action<string, float, float, float> range = (name, v, lo, hi) => { if (!(v >= lo && v <= hi)) errors.Add(name + " must be " + lo + " to " + hi + " (found " + v + ")"); };
            var L = f.layout;
            if (L == null) errors.Add("layout block is missing");
            else
            {
                foreach (var field in typeof(MenuLayoutData).GetFields())
                {
                    float v = Convert.ToSingle(field.GetValue(L));
                    if (field.Name == "previewLeft") range("layout.previewLeft", v, 0.3f, 0.6f);
                    else if (field.FieldType == typeof(int)) range("layout." + field.Name, v, 10, 200);
                    else if (field.Name != "logoY") range("layout." + field.Name, v, 1, 1200);
                    else range("layout.logoY", v, 0, 300);
                }
                if (L.thumbWidth + L.numberSize + 160 > L.cardWidth) errors.Add("layout: thumbWidth leaves no room for the card text");
                if (L.thumbHeight > L.cardHeight - 20) errors.Add("layout: thumbHeight must be at least 20 less than cardHeight");
                if (L.cardWidth + L.hoverSlide + L.glow > L.columnWidth + 60) errors.Add("layout: cardWidth + hoverSlide is wider than the column");
            }
            var T = f.timing;
            if (T == null) errors.Add("timing block is missing");
            else
            {
                range("timing.bootSeconds", T.bootSeconds, 0, 10); range("timing.bootLineSeconds", T.bootLineSeconds, 0.01f, 2);
                range("timing.fadeSeconds", T.fadeSeconds, 0.05f, 3); range("timing.launchSeconds", T.launchSeconds, 0.1f, 3);
                range("timing.hoverSlideSpeed", T.hoverSlideSpeed, 1, 60); range("timing.orbitDegreesPerSecond", T.orbitDegreesPerSecond, 0, 60);
                range("timing.orbitPitch", T.orbitPitch, 15, 89); range("timing.stillPanSeconds", T.stillPanSeconds, 5, 600);
                range("timing.cpuSampleSeconds", T.cpuSampleSeconds, 0.02f, 2); range("timing.loopPauseSeconds", T.loopPauseSeconds, 0, 10);
                range("timing.ganttUnitsPerSecond", T.ganttUnitsPerSecond, 0.5f, 20);
            }
            if (f.texts == null) errors.Add("texts block is missing");
            else foreach (var field in typeof(MenuTextsData).GetFields())
                    if (string.IsNullOrWhiteSpace(field.GetValue(f.texts) as string)) errors.Add("texts." + field.Name + " is missing");

            if (f.cards == null || f.cards.Length == 0) errors.Add("cards: at least one card");
            else
            {
                var seen = new HashSet<string>();
                for (int i = 0; i < f.cards.Length; i++)
                {
                    var c = f.cards[i];
                    if (c == null) { errors.Add("cards[" + i + "] is empty"); continue; }
                    if (string.IsNullOrWhiteSpace(c.title)) errors.Add("cards[" + i + "].title is missing");
                    if (Array.IndexOf(Modes, c.mode) < 0) errors.Add("cards[" + i + "].mode must be trials, lab, campaign or locked (found '" + c.mode + "')");
                    else if (c.mode != "locked" && !seen.Add(c.mode)) errors.Add("cards: mode '" + c.mode + "' is used twice");
                    if (c.mode != "locked" && string.IsNullOrWhiteSpace(c.preview)) errors.Add("cards[" + i + "].preview is missing");
                }
                foreach (var m in new[] { "trials", "lab", "campaign" }) if (!seen.Contains(m)) errors.Add("cards: no card opens '" + m + "'");
            }
            if (f.boot == null) errors.Add("boot lines are missing");
            if (f.about == null || string.IsNullOrWhiteSpace(f.about.title) || f.about.team == null) errors.Add("about block is incomplete (title, course, team, mapping, credits)");

            var b = f.background;
            if (b == null || b.placements == null || b.placements.Length == 0) errors.Add("background.placements: at least one tower");
            else foreach (var p in b.placements)
                {
                    SchedulingAlgorithm a;
                    if (p == null || !Enum.TryParse(p.algorithm, out a)) errors.Add("background.placements: unknown algorithm '" + (p != null ? p.algorithm : "") + "'");
                }
            if (b == null || b.labWave == null || b.labWave.Length < 2) errors.Add("background.labWave: at least two processes");
            else foreach (var p in b.labWave) if (p.burst < 1 || p.arrival < 0 || p.priority < 0 || p.id < 1) errors.Add("background.labWave: E" + p.id + " needs id >= 1, arrival >= 0, burst >= 1, priority >= 0");

            var res = new List<Vector2Int>();
            if (f.resolutions == null || f.resolutions.Length == 0) errors.Add("resolutions: at least one, like \"1920x1080\"");
            else foreach (var r in f.resolutions)
                {
                    var parts = (r ?? "").Split('x');
                    int w, h;
                    if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h) || w < 640 || h < 360) errors.Add("resolutions: '" + r + "' must look like 1920x1080");
                    else res.Add(new Vector2Int(w, h));
                }

            if (errors.Count > 0) throw new ArgumentException(source + " has problems:\n" + string.Join("\n", errors));
            return new MenuData { File = f, Colors = colors, Resolutions = res };
        }

        public List<TowerPlacement> BackgroundPlacements()
        {
            var list = new List<TowerPlacement>();
            foreach (var p in File.background.placements) list.Add(new TowerPlacement(p.pad, (SchedulingAlgorithm)Enum.Parse(typeof(SchedulingAlgorithm), p.algorithm)));
            return list;
        }

        public ProcessData[] LabWave()
        {
            var w = new ProcessData[File.background.labWave.Length];
            for (int i = 0; i < w.Length; i++) { var p = File.background.labWave[i]; w[i] = new ProcessData(p.id, p.arrival, p.burst, p.priority); }
            return w;
        }
    }
}
