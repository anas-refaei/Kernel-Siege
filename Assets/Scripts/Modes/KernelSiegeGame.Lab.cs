using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
namespace KernelSiege
{
    // Mode 2 - Custom Wave Lab: the analysis mode used for testing and grading.
    public partial class KernelSiegeGame
    {
        sealed class LabRow { public string Arrival = "0", HP = "1", Crystals = "0"; }

        readonly List<LabRow> labRows = new List<LabRow>();
        readonly Dictionary<SchedulingAlgorithm, SchedulerResult> labResults = new Dictionary<SchedulingAlgorithm, SchedulerResult>();
        readonly Dictionary<SchedulingAlgorithm, VaultReport> labVaults = new Dictionary<SchedulingAlgorithm, VaultReport>();
        readonly List<string> labErrors = new List<string>();
        ProcessData[] labWave;
        int labPath = 12, labTab, labRunPath = 12;
        string labSaveName = "my_wave", labMessage = "";
        Color labMessageColor = KsColors.Muted;
        string[] labSaved = new string[0];
        JsonWaveStorage labStorage;
        Vector2 labSavedScroll;

        static readonly string[] ScenarioNames =
        {
            "Simultaneous arrivals", "Staggered arrivals", "SRTF preemption (worked example)", "Idle CPU (gap between arrivals)",
            "Ties (equal burst and priority)", "Convoy effect", "Single task", "Tower promotion (12 enemies)"
        };

        static ProcessData[] Scenario(int i)
        {
            switch (i)
            {
                case 0: return new[] { new ProcessData(1, 0, 5, 1), new ProcessData(2, 0, 3, 0), new ProcessData(3, 0, 8, 2), new ProcessData(4, 0, 2, 3) };
                case 1: return new[] { new ProcessData(1, 0, 4, 0), new ProcessData(2, 2, 3, 1), new ProcessData(3, 4, 1, 2), new ProcessData(4, 6, 2, 0), new ProcessData(5, 8, 5, 3) };
                case 2: return WavePresets.Create(0);
                case 3: return WavePresets.Create(5);
                case 4: return new[] { new ProcessData(1, 0, 3, 2), new ProcessData(2, 0, 3, 2), new ProcessData(3, 0, 3, 2) };
                case 5: return WavePresets.Create(1);
                case 7:   // 12 short tasks: the tower completes its 10th process mid-wave and is promoted to Mk II
                    return new[]
                    {
                        new ProcessData(1, 0, 2, 0), new ProcessData(2, 0, 1, 0), new ProcessData(3, 1, 3, 1), new ProcessData(4, 1, 1, 0),
                        new ProcessData(5, 2, 2, 0), new ProcessData(6, 3, 1, 2), new ProcessData(7, 4, 2, 0), new ProcessData(8, 5, 1, 0),
                        new ProcessData(9, 6, 3, 1), new ProcessData(10, 7, 1, 0), new ProcessData(11, 8, 2, 3), new ProcessData(12, 9, 1, 0)
                    };
                default: return new[] { new ProcessData(1, 0, 5, 2) };
            }
        }

        void LabInit()
        {
            labStorage = new JsonWaveStorage(Path.Combine(Application.persistentDataPath, "Waves"));
            LoadScenario(2);
            RefreshSaved();
        }

        void LoadScenario(int i) { SetLabRows(Scenario(i)); labMessage = "Loaded scenario: " + ScenarioNames[i]; labMessageColor = KsColors.Accent; }

        void SetLabRows(IEnumerable<ProcessData> wave)
        {
            labRows.Clear();
            foreach (var p in wave.OrderBy(p => p.Id))
                labRows.Add(new LabRow { Arrival = p.ArrivalTime.ToString(Inv), HP = p.BurstTime.ToString(Inv), Crystals = p.Priority.ToString(Inv) });
        }

        void RefreshSaved() { try { labSaved = labStorage.ListNames(); } catch (Exception) { labSaved = new string[0]; } }

        void OpenLabEditor()
        {
            if (run != null || player.Replay == null) ResetAttract();
            view = View.LabEditor;
            EndGuiPass();
        }

        static bool ParseCell(string s, int min, int max, out int value)
        {
            return int.TryParse((s ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
        }

        // Proposal rules: whole numbers only, arrival >= 0, HP 1-30, crystals 0-3, 1-15 tasks.
        ProcessData[] ValidateLab()
        {
            labErrors.Clear();
            var wave = new List<ProcessData>();
            for (int i = 0; i < labRows.Count; i++)
            {
                int a, h, c; var r = labRows[i]; string id = "E" + (i + 1);
                bool okA = ParseCell(r.Arrival, 0, 9999, out a), okH = ParseCell(r.HP, 1, GameRules.MaximumBurst, out h), okC = ParseCell(r.Crystals, 0, GameRules.MaximumPriority, out c);
                if (!okA) labErrors.Add(id + ": arrival turn must be a whole number from 0 to 9999.");
                if (!okH) labErrors.Add(id + ": HP (burst) must be a whole number from 1 to 30.");
                if (!okC) labErrors.Add(id + ": crystals (priority) must be a whole number from 0 to 3.");
                if (okA && okH && okC) wave.Add(new ProcessData(i + 1, a, h, c));
            }
            if (labRows.Count < GameRules.MinimumTasks) labErrors.Add("Add at least one enemy.");
            if (labRows.Count > GameRules.MaximumTasks) labErrors.Add("A wave can have at most 15 enemies.");
            return labErrors.Count == 0 ? wave.ToArray() : null;
        }

        void AddPreset(EnemyPreset type)
        {
            int arrival = 0;
            foreach (var r in labRows) { int a; if (ParseCell(r.Arrival, 0, 9999, out a)) arrival = Math.Max(arrival, a + 1); }
            if (labRows.Count == 0) arrival = 0;
            int[] hp = { 2, 1, 4, 9, 15 }; int[] crystals = { 0, 0, 3, 1, 3 };
            int count = type == EnemyPreset.Swarm ? 3 : 1;   // a swarm is a group of short jobs arriving together
            for (int i = 0; i < count && labRows.Count < GameRules.MaximumTasks; i++)
                labRows.Add(new LabRow { Arrival = arrival.ToString(Inv), HP = hp[(int)type].ToString(Inv), Crystals = crystals[(int)type].ToString(Inv) });
        }

        void RandomWave()
        {
            var rng = new System.Random(Environment.TickCount);
            int n = rng.Next(4, 9), t = 0;
            var wave = new List<ProcessData>();
            for (int i = 1; i <= n; i++)
            {
                t += rng.Next(0, 3);
                int[] hps = { 1, 2, 2, 3, 4, 5, 6, 8, 10 };
                wave.Add(new ProcessData(i, t, hps[rng.Next(hps.Length)], rng.Next(0, 4)));
            }
            SetLabRows(wave);
            labMessage = "Random wave with " + n + " enemies."; labMessageColor = KsColors.Accent;
        }

        void RunLab()
        {
            var wave = ValidateLab();
            if (wave == null) { labMessage = "Fix the highlighted cells first."; labMessageColor = KsColors.Bad; return; }
            labWave = wave; labRunPath = labPath;
            labResults.Clear(); labVaults.Clear();
            foreach (var a in AllAlgorithms)
            {
                labResults[a] = SchedulerFactory.Create(a).Run(wave);
                labVaults[a] = VaultRules.Evaluate(wave, labResults[a], labRunPath);
            }
            labTab = 0; labMessage = ""; view = View.LabResults;
            EndGuiPass();
        }

        void WatchLab(SchedulingAlgorithm a)
        {
            var r = MakeRun("WAVE LAB  ·  " + TowerInfo.Label(a).ToUpperInvariant(),
                TowerInfo.Kind(a) + "  ·  " + labWave.Length + " enemies  ·  path " + labRunPath + " tiles", labWave, a, labResults[a], labRunPath);
            r.Lab = true;
            labTab = (int)a;
            StartPlayback(r);
        }

        // ------------------------------------------------------------------ editor screen
        void DrawLabEditor()
        {
            float W = KsGui.W, H = KsGui.H;
            KsGui.Dim(0.8f);
            KsGui.Text(new Rect(50, 26, 1200, 26), "MODE 2", 18, KsColors.Accent, true);
            KsGui.Text(new Rect(50, 50, 1200, 56), "CUSTOM WAVE LAB", 46, KsColors.Text, true);
            KsGui.Text(new Rect(52, 104, 1400, 30), "Enter your own task set. It runs with a single tower under all five algorithms (FCFS, SJF, SRTF, Priority and Round Robin), then shows each Gantt chart, the metrics and a comparison.", 19, KsColors.Muted);
            if (KsGui.Button(new Rect(W - 210, 40, 160, 46), "< Menu", size: 18)) OpenMenu();

            var valid = ValidateLab();
            // ---- task table
            var left = new Rect(40, 150, 1060, H - 190);
            KsGui.Panel(left, KsColors.Accent);
            float x = left.x + 24, y = left.y + 20;
            KsGui.Text(new Rect(x, y, 600, 28), "WAVE EDITOR  ·  " + labRows.Count + " / 15 enemies", 20, KsColors.Text, true); y += 40;
            string[] heads = { "ID", "Type (from HP)", "Arrival turn", "HP (burst)", "Crystals (priority)", "Speed", "" };
            float[] cols = { 0, 90, 270, 440, 610, 800, 940 };
            KsGui.Fill(new Rect(x, y, left.width - 48, 34), new Color(0.1f, 0.15f, 0.22f, 0.95f));
            for (int c = 0; c < heads.Length; c++) KsGui.Text(new Rect(x + cols[c] + 8, y, 180, 34), heads[c], 16, KsColors.Accent, true, TextAnchor.MiddleLeft);
            y += 40;
            int remove = -1;
            for (int i = 0; i < labRows.Count; i++)
            {
                var r = labRows[i];
                int a, h, c;
                bool okA = ParseCell(r.Arrival, 0, 9999, out a), okH = ParseCell(r.HP, 1, 30, out h), okC = ParseCell(r.Crystals, 0, 3, out c);
                if (i % 2 == 1) KsGui.Fill(new Rect(x, y - 2, left.width - 48, 44), new Color(1, 1, 1, 0.03f));
                KsGui.Chip(new Rect(x + 6, y + 4, 54, 32), KsColors.Enemy(i + 1), "E" + (i + 1), 16);
                if (okH)
                {
                    var type = EnemyCatalog.Classify(new ProcessData(i + 1, 0, h, 0));
                    KsGui.Text(new Rect(x + cols[1] + 8, y, 170, 40), type.ToString(), 18, KsColors.Text, true, TextAnchor.MiddleLeft);
                    KsGui.Text(new Rect(x + cols[5] + 8, y, 140, 40), EnemyCatalog.Speed(type) + " tiles/turn", 17, KsColors.Muted, false, TextAnchor.MiddleLeft);
                }
                else KsGui.Text(new Rect(x + cols[1] + 8, y, 170, 40), "?", 18, KsColors.Bad, true, TextAnchor.MiddleLeft);
                r.Arrival = KsGui.Field(new Rect(x + cols[2] + 8, y + 3, 130, 34), r.Arrival, okA);
                r.HP = KsGui.Field(new Rect(x + cols[3] + 8, y + 3, 130, 34), r.HP, okH, 2);
                r.Crystals = KsGui.Field(new Rect(x + cols[4] + 8, y + 3, 130, 34), r.Crystals, okC, 1);
                if (KsGui.Button(new Rect(x + cols[6] + 8, y + 3, 56, 34), "X", KsColors.Bad, size: 16)) remove = i;
                y += 44;
            }
            if (remove >= 0) labRows.RemoveAt(remove);
            if (labRows.Count == 0) { KsGui.Text(new Rect(x, y, 800, 40), "No enemies yet - add some below or load a scenario.", 18, KsColors.Muted, false, TextAnchor.MiddleLeft); }

            float by = left.yMax - 128;
            KsGui.Text(new Rect(x, by - 30, 900, 24), "ADD AN ENEMY (PRESET VALUES, EDIT THEM FREELY)", 15, KsColors.Muted, true);
            string[] presetLabels = { "+ Scout  (2 HP)", "+ Swarm  (3 x 1 HP)", "+ Carrier (4 HP, 3)", "+ Tank  (9 HP, 1)", "+ Boss  (15 HP, 3)" };
            for (int i = 0; i < 5; i++)
                if (KsGui.Button(new Rect(x + i * 202, by, 192, 44), presetLabels[i], enabled: labRows.Count < 15, size: 16)) AddPreset((EnemyPreset)i);
            if (KsGui.Button(new Rect(x, by + 56, 220, 44), "Random wave", KsColors.Warn, size: 17)) RandomWave();
            if (KsGui.Button(new Rect(x + 232, by + 56, 160, 44), "Clear all", KsColors.Bad, size: 17)) { labRows.Clear(); labMessage = ""; }
            if (!string.IsNullOrEmpty(labMessage)) KsGui.Text(new Rect(x + 410, by + 56, 600, 44), labMessage, 17, labMessageColor, false, TextAnchor.MiddleLeft, true);

            // ---- right column
            var right = new Rect(left.xMax + 24, 150, W - left.xMax - 64, H - 190);
            KsGui.Panel(right);
            float rx = right.x + 22, rw = right.width - 44, ry = right.y + 20;
            KsGui.Text(new Rect(rx, ry, rw, 24), "BUILT-IN TEST SCENARIOS", 16, KsColors.Muted, true); ry += 30;
            for (int i = 0; i < ScenarioNames.Length; i++)
            {
                if (KsGui.Button(new Rect(rx, ry, rw, 38), ScenarioNames[i], size: 16)) LoadScenario(i);
                ry += 44;
            }
            ry += 10;
            KsGui.Text(new Rect(rx, ry, rw, 24), "PATH TO THE VAULT:  " + labPath + " tiles", 16, KsColors.Muted, true); ry += 28;
            labPath = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(rx, ry, rw, 20), labPath, 6, 30)); ry += 26;
            KsGui.Text(new Rect(rx, ry, rw, 44), "Only used for 'crystals lost'. HP 1-2 enemies move 2 tiles per turn.", 15, KsColors.Muted, false, TextAnchor.UpperLeft, true); ry += 52;

            KsGui.Text(new Rect(rx, ry, rw, 24), "SAVE / LOAD", 16, KsColors.Muted, true); ry += 30;
            labSaveName = GUI.TextField(new Rect(rx, ry, rw - 130, 38), labSaveName, 32, Styles.Field);
            if (KsGui.Button(new Rect(rx + rw - 118, ry, 118, 38), "Save", KsColors.Good, enabled: valid != null, size: 17))
            {
                try { labStorage.Save(labSaveName, valid); RefreshSaved(); labMessage = "Saved: " + labSaveName; labMessageColor = KsColors.Good; }
                catch (Exception e) { labMessage = e.Message; labMessageColor = KsColors.Bad; }
            }
            ry += 46;
            if (labSaved.Length == 0) { KsGui.Text(new Rect(rx, ry, rw, 26), "No saved waves yet.", 15, KsColors.Muted); ry += 30; }
            else
            {
                float listH = Mathf.Min(labSaved.Length, 4) * 40;
                labSavedScroll = GUI.BeginScrollView(new Rect(rx, ry, rw, listH), labSavedScroll, new Rect(0, 0, rw - 20, labSaved.Length * 40));
                for (int i = 0; i < labSaved.Length; i++)
                    if (KsGui.Button(new Rect(0, i * 40, rw - 24, 34), "Load  " + labSaved[i], size: 15))
                    {
                        try { SetLabRows(labStorage.Load(labSaved[i])); labSaveName = labSaved[i]; labMessage = "Loaded: " + labSaved[i]; labMessageColor = KsColors.Accent; }
                        catch (Exception e) { labMessage = e.Message; labMessageColor = KsColors.Bad; }
                    }
                GUI.EndScrollView();
                ry += listH + 8;
            }

            float vy = right.yMax - 200;
            if (labErrors.Count == 0) KsGui.Text(new Rect(rx, vy, rw, 70), "All inputs are valid. Ready to run.", 18, KsColors.Good, true, TextAnchor.UpperLeft, true);
            else
            {
                string msg = string.Join("\n", labErrors.Take(3).ToArray()) + (labErrors.Count > 3 ? "\n+" + (labErrors.Count - 3) + " more" : "");
                KsGui.Text(new Rect(rx, vy - 30, rw, 110), msg, 16, KsColors.Bad, true, TextAnchor.UpperLeft, true);
            }
            if (KsGui.Button(new Rect(rx, right.yMax - 90, rw, 66), "RUN ALL FIVE ALGORITHMS  >", KsColors.Accent, selected: valid != null, enabled: valid != null, size: 22)) RunLab();
        }

        static class Styles
        {
            static GUIStyle field;
            public static GUIStyle Field
            {
                get
                {
                    if (field == null)
                    {
                        field = new GUIStyle(GUI.skin.textField) { fontSize = 19, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4) };
                        field.normal.background = KsGui.Tex(new Color(0.02f, 0.03f, 0.05f, 1)); field.focused.background = KsGui.Tex(new Color(0.05f, 0.09f, 0.14f, 1));
                        field.hover.background = field.normal.background;
                        field.normal.textColor = field.focused.textColor = field.hover.textColor = KsColors.Text;
                    }
                    return field;
                }
            }
        }

        // ------------------------------------------------------------------ results screen
        void DrawLabResults()
        {
            if (labWave == null) { view = View.LabEditor; return; }
            float W = KsGui.W, H = KsGui.H;
            KsGui.Dim(0.86f);
            KsGui.Text(new Rect(50, 26, 1200, 26), "MODE 2  ·  CUSTOM WAVE LAB", 18, KsColors.Accent, true);
            KsGui.Text(new Rect(50, 50, 1200, 56), "RESULTS", 46, KsColors.Text, true);
            KsGui.Text(new Rect(330, 66, 1100, 40), labWave.Length + " enemies  ·  one tower (one CPU)  ·  vault path " + labRunPath + " tiles", 20, KsColors.Muted, false, TextAnchor.MiddleLeft);
            if (KsGui.Button(new Rect(W - 230, 40, 180, 46), "< Edit wave", size: 18)) view = View.LabEditor;
            if (KsGui.Button(new Rect(W - 430, 40, 186, 46), "Export CSV", size: 18)) ExportCsv();

            int n = AllAlgorithms.Length;
            var tabs = AllAlgorithms.Select(a => ShortName(a) + "  ·  " + TowerInfo.Name(a)).Concat(new[] { "COMPARISON" }).ToArray();
            float tw = Mathf.Min(300, (W - 100 - 12 * n) / (n + 1));
            for (int i = 0; i < tabs.Length; i++)
            {
                Color c = i < n ? KsColors.Tower(AllAlgorithms[i]) : KsColors.Accent;
                if (KsGui.Button(new Rect(50 + i * (tw + 12), 124, tw, 50), tabs[i], c, labTab == i, size: 19)) labTab = i;
            }
            var area = new Rect(40, 190, W - 80, H - 230);
            KsGui.Panel(area, labTab < n ? KsColors.Tower(AllAlgorithms[labTab]) : KsColors.Accent);
            if (labTab < n) DrawLabAlgorithm(area, AllAlgorithms[labTab]); else DrawLabComparison(area);
            if (!string.IsNullOrEmpty(labMessage)) KsGui.Text(new Rect(50, H - 38, W - 100, 30), labMessage, 16, labMessageColor, false, TextAnchor.MiddleLeft);
        }

        void DrawLabAlgorithm(Rect area, SchedulingAlgorithm a)
        {
            var result = labResults[a]; var vault = labVaults[a];
            float x = area.x + 30, y = area.y + 24, w = area.width - 60;
            KsGui.Text(new Rect(x, y, w, 40), TowerInfo.Label(a).ToUpperInvariant() + "  ·  " + TowerInfo.Kind(a), 30, KsColors.Tower(a), true); y += 44;
            KsGui.Text(new Rect(x, y, w, 26), TowerInfo.Rule(a) + "  Ties: earlier arrival, then lower ID.", 18, KsColors.Muted); y += 44;
            KsGui.Text(new Rect(x, y, w, 24), "GANTT CHART", 16, KsColors.Muted, true); y += 30;
            int total = End(result);
            DrawGantt(new Rect(x + 80, y, w - 80, 60), result.Timeline, total, total, 17, label: a.ToString());
            y += 92;
            string order = "Execution order: " + ExecutionOrder(result);
            float oh = KsGui.TextHeight(order, w, 18);
            KsGui.Text(new Rect(x, y, w, oh), order, 18, KsColors.Text, false, TextAnchor.UpperLeft, true); y += oh + 18;
            DrawMetricsTable(new Rect(x, y, Mathf.Min(w, 1500), 0), labWave, result, vault, 34);

            float by = area.yMax - 80;
            if (KsGui.Button(new Rect(x, by, 300, 56), "Watch in 3D  >", KsColors.Tower(a), selected: true, size: 20)) WatchLab(a);
            string next = labTab < AllAlgorithms.Length - 1 ? "Next: " + TowerInfo.Label(AllAlgorithms[labTab + 1]) + "  >" : "Comparison  >";
            if (KsGui.Button(new Rect(area.xMax - 360, by, 330, 56), next, KsColors.Accent, size: 19)) labTab++;
        }

        void DrawLabComparison(Rect area)
        {
            float x = area.x + 30, y = area.y + 24, w = area.width - 60;
            KsGui.Text(new Rect(x, y, w, 40), "COMPARISON OF ALL " + AlgorithmCountWord + " ALGORITHMS", 30, KsColors.Accent, true); y += 54;
            string[] heads = { "Tower / algorithm", "Execution order", "Avg WT", "Avg TAT", "Avg RT", "Crystals lost" };
            float[] widths = { 0.18f, 0.42f, 0.1f, 0.1f, 0.1f, 0.1f };
            KsGui.Fill(new Rect(x, y, w, 36), new Color(0.1f, 0.15f, 0.22f, 0.95f));
            float cx = x;
            for (int c = 0; c < heads.Length; c++) { KsGui.Text(new Rect(cx + 10, y, w * widths[c], 36), heads[c], 17, KsColors.Accent, true, TextAnchor.MiddleLeft); cx += w * widths[c]; }
            y += 40;
            double bWt = labResults.Values.Min(r => r.AverageWaitingTime), bTat = labResults.Values.Min(r => r.AverageTurnaroundTime), bRt = labResults.Values.Min(r => r.AverageResponseTime);
            int bLost = labVaults.Values.Min(v => v.CrystalsLost);
            foreach (var a in AllAlgorithms)
            {
                var r = labResults[a]; var v = labVaults[a];
                KsGui.Fill(new Rect(x, y, w, 44), KsColors.PanelLight);
                KsGui.Fill(new Rect(x, y, 6, 44), KsColors.Tower(a));
                cx = x;
                KsGui.Text(new Rect(cx + 16, y, w * widths[0], 44), TowerInfo.Label(a), 19, KsColors.Text, true, TextAnchor.MiddleLeft); cx += w * widths[0];
                KsGui.Text(new Rect(cx + 10, y, w * widths[1] - 20, 44), ExecutionOrder(r), 16, KsColors.Muted, false, TextAnchor.MiddleLeft); cx += w * widths[1];
                cx = Cell(cx, y, w * widths[2], r.AverageWaitingTime, bWt);
                cx = Cell(cx, y, w * widths[3], r.AverageTurnaroundTime, bTat);
                cx = Cell(cx, y, w * widths[4], r.AverageResponseTime, bRt);
                Cell(cx, y, w * widths[5], v.CrystalsLost, bLost, "0");
                y += 50;
            }
            KsGui.Text(new Rect(x, y, w, 26), "Green = best value in that column.", 16, KsColors.Muted); y += 40;

            // all four Gantt charts stacked + bar chart
            float leftW = w * 0.6f;
            KsGui.Text(new Rect(x, y, leftW, 24), "GANTT CHARTS ON THE SAME TIME AXIS", 16, KsColors.Muted, true);
            int total = labResults.Values.Max(r => End(r));
            float gy = y + 32;
            for (int i = 0; i < AllAlgorithms.Length; i++)
            {
                var a = AllAlgorithms[i];
                DrawGantt(new Rect(x + 90, gy, leftW - 90, 38), labResults[a].Timeline, total, total, 15, i == AllAlgorithms.Length - 1, ShortName(a));
                gy += 50;
            }
            float bx = x + leftW + 50, bw = w - leftW - 50;
            KsGui.Text(new Rect(bx, y, bw, 24), "AVERAGE WAITING TIME", 16, KsColors.Muted, true);
            double max = Math.Max(0.01, labResults.Values.Max(r => r.AverageWaitingTime));
            float barY = y + 34;
            foreach (var a in AllAlgorithms)
            {
                double v = labResults[a].AverageWaitingTime;
                KsGui.Text(new Rect(bx, barY, 110, 34), ShortName(a), 17, KsColors.Text, true, TextAnchor.MiddleLeft);
                float len = (float)(v / max) * (bw - 200);
                KsGui.Fill(new Rect(bx + 110, barY + 4, Mathf.Max(2, len), 26), KsColors.Tower(a));
                KsGui.Text(new Rect(bx + 120 + len, barY, 90, 34), v.ToString("0.00", Inv), 17, Math.Abs(v - bWt) < 1e-9 ? KsColors.Good : KsColors.Text, true, TextAnchor.MiddleLeft);
                barY += 42;
            }

            var best = AllAlgorithms.Where(a => Math.Abs(labResults[a].AverageWaitingTime - bWt) < 1e-9).ToArray();
            var rec = new Rect(bx, barY + 20, bw, 120);
            KsGui.Panel(rec, KsColors.Good);
            KsGui.Text(new Rect(rec.x + 20, rec.y + 14, rec.width - 40, 24), "RECOMMENDATION", 16, KsColors.Good, true);
            string names = string.Join(" and ", best.Select(a => TowerInfo.Label(a)).ToArray());
            string text = (best.Length > 1 ? "Tie: " : "") + names + " - lowest average waiting time (" + bWt.ToString("0.00", Inv) + ")." +
                          (best.Contains(SchedulingAlgorithm.SRTF) ? " SRTF is optimal for average waiting time on one CPU." : "");
            KsGui.Text(new Rect(rec.x + 20, rec.y + 42, rec.width - 40, 74), text, 18, KsColors.Text, false, TextAnchor.UpperLeft, true);

            float by = area.yMax - 80;
            float bwid = Mathf.Min(236, (leftW - 14 * (AllAlgorithms.Length - 1)) / AllAlgorithms.Length);
            for (int i = 0; i < AllAlgorithms.Length; i++)
                if (KsGui.Button(new Rect(x + i * (bwid + 14), by, bwid, 56), "Watch " + ShortName(AllAlgorithms[i]) + " in 3D", KsColors.Tower(AllAlgorithms[i]), size: 18)) WatchLab(AllAlgorithms[i]);
        }

        float Cell(float x, float y, float w, double value, double best, string format = "0.00")
        {
            bool isBest = Math.Abs(value - best) < 1e-9;
            if (isBest) KsGui.Fill(new Rect(x + 2, y + 6, w - 10, 32), new Color(0.2f, 0.6f, 0.3f, 0.35f));
            KsGui.Text(new Rect(x + 10, y, w - 10, 44), value.ToString(format, Inv), 19, isBest ? KsColors.Good : KsColors.Text, true, TextAnchor.MiddleLeft);
            return x + w;
        }

        void ExportCsv()
        {
            try
            {
                string folder = Path.Combine(Application.persistentDataPath, "Results");
                Directory.CreateDirectory(folder);
                var csv = new StringBuilder("Algorithm,Enemy,Type,Arrival,Burst,Crystals,CT,TAT,WT,RT,ReachedVault\n");
                foreach (var a in AllAlgorithms)
                {
                    foreach (var r in labResults[a].Processes)
                    {
                        var job = labWave.First(p => p.Id == r.ProcessId);
                        csv.AppendLine(string.Join(",", new[] { a.ToString(), "E" + r.ProcessId, EnemyCatalog.Classify(job).ToString(), r.ArrivalTime.ToString(Inv), r.BurstTime.ToString(Inv), job.Priority.ToString(Inv),
                            r.CompletionTime.ToString(Inv), r.TurnaroundTime.ToString(Inv), r.WaitingTime.ToString(Inv), r.ResponseTime.ToString(Inv), labVaults[a].Breached(r.ProcessId) ? "yes" : "no" }));
                    }
                    var s = labResults[a];
                    csv.AppendLine(string.Format(Inv, "{0},AVERAGE,,,,,,{1:0.00},{2:0.00},{3:0.00},crystals lost {4}", a, s.AverageTurnaroundTime, s.AverageWaitingTime, s.AverageResponseTime, labVaults[a].CrystalsLost));
                }
                string path = Path.Combine(folder, "kernel_siege_lab_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv) + ".csv");
                File.WriteAllText(path, csv.ToString());
                labMessage = "Exported: " + path; labMessageColor = KsColors.Good;
            }
            catch (Exception e) { labMessage = "Export failed: " + e.Message; labMessageColor = KsColors.Bad; }
        }
    }
}
