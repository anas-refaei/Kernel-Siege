using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Mode 1 - Scheduler Trials.
    public partial class KernelSiegeGame
    {
        TrialDefinition setupTrial;
        SchedulingAlgorithm setupChoice = SchedulingAlgorithm.FCFS;
        readonly Dictionary<int, Dictionary<SchedulingAlgorithm, TrialAttempt>> attempts = new Dictionary<int, Dictionary<SchedulingAlgorithm, TrialAttempt>>();
        // The four proposal algorithms plus the bonus Round Robin (Carousel). Every screen loops over this list.
        static readonly SchedulingAlgorithm[] AllAlgorithms = { SchedulingAlgorithm.FCFS, SchedulingAlgorithm.SJF, SchedulingAlgorithm.SRTF, SchedulingAlgorithm.Priority, SchedulingAlgorithm.RoundRobin };
        static string AlgorithmCountWord { get { return AllAlgorithms.Length == 5 ? "FIVE" : AllAlgorithms.Length.ToString(); } }

        void OpenTrialSelect()
        {
            if (view == View.Playback || view == View.TrialResult || view == View.TrialSetup) ResetAttract();
            view = View.TrialSelect;
            EndGuiPass();
        }

        Dictionary<SchedulingAlgorithm, TrialAttempt> Attempts(TrialDefinition t)
        {
            Dictionary<SchedulingAlgorithm, TrialAttempt> d;
            if (!attempts.TryGetValue(t.Number, out d)) attempts[t.Number] = d = new Dictionary<SchedulingAlgorithm, TrialAttempt>();
            return d;
        }

        void DrawTrialSelect()
        {
            float W = KsGui.W, H = KsGui.H;
            KsGui.Dim(0.62f);
            KsGui.Text(new Rect(60, 40, 1200, 30), "MODE 1", 18, KsColors.Accent, true);
            KsGui.Text(new Rect(60, 66, 1200, 60), "SCHEDULER TRIALS", 48, KsColors.Text, true);
            KsGui.Text(new Rect(62, 126, 1300, 60), "One tower slot whose range covers the whole path. The wave is fixed - only the algorithm changes, so every attempt is a fair experiment.", 20, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            if (KsGui.Button(new Rect(W - 220, 50, 160, 46), "< Menu", size: 18)) OpenMenu();

            var trials = TrialCatalog.All;
            float gap = 24, cw = (W - 120 - gap * (trials.Length - 1)) / trials.Length, ch = 560, y = 230;
            for (int i = 0; i < trials.Length; i++)
            {
                var t = trials[i];
                var r = new Rect(60 + i * (cw + gap), y, cw, ch);
                bool hover = r.Contains(Event.current.mousePosition);
                KsGui.Fill(r, hover ? new Color(0.08f, 0.13f, 0.2f, 0.97f) : KsColors.Panel);
                KsGui.Outline(r, hover ? KsColors.Accent : KsColors.Border, hover ? 2 : 1);
                float x = r.x + 24, w = r.width - 48, cy = r.y + 22;
                KsGui.Text(new Rect(x, cy, w, 24), "TRIAL " + t.Number, 18, KsColors.Accent, true); cy += 28;
                KsGui.Text(new Rect(x, cy, w, 44), t.Title, 36, KsColors.Text, true); cy += 52;
                float lh = KsGui.TextHeight(t.Lesson, w, 19);
                KsGui.Text(new Rect(x, cy, w, lh), t.Lesson, 19, KsColors.Muted, false, TextAnchor.UpperLeft, true); cy += lh + 18;

                KsGui.Text(new Rect(x, cy, w, 22), "THE WAVE", 15, KsColors.Muted, true); cy += 26;
                foreach (var p in t.Wave)
                {
                    KsGui.Chip(new Rect(x, cy, 46, 28), KsColors.Enemy(p.Id), "E" + p.Id, 15);
                    KsGui.Text(new Rect(x + 56, cy, w - 56, 28), EnemyCatalog.Classify(p) + "  ·  arrives t=" + p.ArrivalTime + "  ·  " + p.BurstTime + " HP", 16, KsColors.Text, false, TextAnchor.MiddleLeft);
                    KsGui.Crystals(new Rect(x + w - 40, cy, 40, 28), p.Priority, p.Priority, 8, 3);
                    cy += 33;
                }
                cy += 10;
                string goal = t.PredictionTrial ? "Goal: predict the lowest average waiting time" : "Goal: keep " + t.TargetCrystals + " / 20 crystals";
                KsGui.Text(new Rect(x, cy, w, 24), "Path " + t.PathLength + " tiles", 17, KsColors.Muted); cy += 26;
                KsGui.Text(new Rect(x, cy, w, 50), goal, 17, KsColors.Warn, true, TextAnchor.UpperLeft, true);

                var tried = Attempts(t);
                string status = tried.Count == 0 ? "Not attempted yet" :
                    tried.Values.Any(a => a.Won) ? "Cleared with " + string.Join(", ", tried.Values.Where(a => a.Won).Select(a => a.Algorithm.ToString()).ToArray())
                    : "Tried " + string.Join(", ", tried.Keys.Select(a => a.ToString()).ToArray()) + " - not cleared";
                KsGui.Text(new Rect(x, r.yMax - 106, w, 40), status, 16, tried.Values.Any(a => a.Won) ? KsColors.Good : KsColors.Muted, true, TextAnchor.UpperLeft, true);
                if (KsGui.Button(new Rect(x, r.yMax - 64, w, 46), "Select", KsColors.Accent, size: 19)) { OpenTrialSetup(t); return; }
            }
            KsGui.Text(new Rect(60, y + ch + 30, W - 120, 80),
                "Rules: enemies walk 1 tile per turn (small enemies with 1-2 HP move 2). The tower deals 1 HP per turn, so HP = burst time. " +
                "An enemy still alive when it reaches the vault steals 1 + the crystals it carries, then waits there until it is destroyed - its CT, TAT, WT and RT stay exact.",
                18, KsColors.Muted, false, TextAnchor.UpperLeft, true);
        }

        // "RR" keeps the five setup cards readable; everywhere else the enum name is used.
        static string ShortName(SchedulingAlgorithm a) { return a == SchedulingAlgorithm.RoundRobin ? "RR" : a.ToString(); }

        void OpenTrialSetup(TrialDefinition trial)
        {
            setupTrial = trial; view = View.TrialSetup; run = null;
            board.Build(trial.PathLength, trial.Wave, setupChoice, trial.Number * 17);
            player.Load(null);
            EndGuiPass();
        }

        void DeployTrial()
        {
            var attempt = TrialCatalog.Run(setupTrial, setupChoice);
            Attempts(setupTrial)[setupChoice] = attempt;
            var r = MakeRun("TRIAL " + setupTrial.Number + "  ·  " + setupTrial.Title.ToUpperInvariant(),
                TowerInfo.Label(setupChoice) + "  ·  " + TowerInfo.Kind(setupChoice) + "  ·  path " + setupTrial.PathLength + " tiles",
                setupTrial.Wave, setupChoice, attempt.Result, setupTrial.PathLength);
            r.Attempt = attempt;
            if (!setupTrial.PredictionTrial) r.Goal = setupTrial.TargetCrystals;
            StartPlayback(r);
        }

        void DrawTrialSetup()
        {
            var t = setupTrial;
            float W = KsGui.W, H = KsGui.H;
            var left = new Rect(30, 30, 650, H - 60);
            KsGui.Panel(left, KsColors.Accent);
            float x = left.x + 28, w = left.width - 56, y = left.y + 24;
            KsGui.Text(new Rect(x, y, w, 24), "MODE 1  ·  TRIAL " + t.Number, 17, KsColors.Accent, true); y += 28;
            KsGui.Text(new Rect(x, y, w, 50), t.Title.ToUpperInvariant(), 42, KsColors.Text, true); y += 60;
            float bh = KsGui.TextHeight(t.Briefing, w, 19);
            KsGui.Text(new Rect(x, y, w, bh), t.Briefing, 19, KsColors.Text, false, TextAnchor.UpperLeft, true); y += bh + 22;

            KsGui.Text(new Rect(x, y, w, 22), "THE WAVE (FIXED)", 16, KsColors.Muted, true); y += 28;
            string[] heads = { "Enemy", "Type", "Arrival", "HP", "Crystals", "Speed", "To vault" };
            float[] cols = { 0, 66, 174, 258, 314, 410, 500 };
            KsGui.Fill(new Rect(x, y, w, 30), new Color(0.1f, 0.15f, 0.22f, 0.95f));
            for (int c = 0; c < heads.Length; c++) KsGui.Text(new Rect(x + cols[c] + 6, y, 100, 30), heads[c], 15, KsColors.Accent, true, TextAnchor.MiddleLeft);
            y += 34;
            foreach (var p in t.Wave)
            {
                KsGui.Chip(new Rect(x + 4, y + 3, 48, 28), KsColors.Enemy(p.Id), "E" + p.Id, 15);
                string[] cells = { EnemyCatalog.Classify(p).ToString(), "t = " + p.ArrivalTime, p.BurstTime.ToString(), p.Priority.ToString(), EnemyCatalog.Speed(p) + " / turn", EnemyCatalog.TurnsToVault(p, t.PathLength) + " turns" };
                for (int c = 0; c < cells.Length; c++) KsGui.Text(new Rect(x + cols[c + 1] + 6, y, 120, 34), cells[c], 17, KsColors.Text, c == 2, TextAnchor.MiddleLeft);
                y += 36;
            }
            y += 16;
            string rules = "An enemy is stopped in time when its turnaround time (CT - arrival) is not longer than its walk to the vault. Otherwise it steals 1 + the crystals it carries and waits at the vault until it is destroyed.";
            float rh = KsGui.TextHeight(rules, w, 17);
            KsGui.Text(new Rect(x, y, w, rh), rules, 17, KsColors.Muted, false, TextAnchor.UpperLeft, true); y += rh + 18;
            string goal = t.PredictionTrial ? "GOAL: build the tower you predict gives the LOWEST AVERAGE WAITING TIME." : "GOAL: keep at least " + t.TargetCrystals + " of 20 crystals.";
            KsGui.Text(new Rect(x, y, w, 60), goal, 20, KsColors.Warn, true, TextAnchor.UpperLeft, true);
            if (KsGui.Button(new Rect(x, left.yMax - 70, 200, 46), "< All trials", size: 18)) OpenTrialSelect();

            // tower choice
            var area = new Rect(710, H - 400, W - 740, 370);
            KsGui.Panel(area);
            KsGui.Text(new Rect(area.x + 24, area.y + 16, area.width - 340, 34), t.PredictionTrial ? "PREDICT: WHICH TOWER GIVES THE LOWEST AVERAGE WAITING TIME?" : "CHOOSE YOUR TOWER (ALL TOWERS HAVE IDENTICAL STATS)", 21, KsColors.Text, true, TextAnchor.MiddleLeft);
            int n = AllAlgorithms.Length;
            float gap = 14, cw = (area.width - 48 - gap * (n - 1)) / n, ch = 230, cy = area.y + 62;
            var tried = Attempts(t);
            for (int i = 0; i < n; i++)
            {
                var a = AllAlgorithms[i];
                var r = new Rect(area.x + 24 + i * (cw + gap), cy, cw, ch);
                bool sel = a == setupChoice, hover = r.Contains(Event.current.mousePosition);
                Color c = KsColors.Tower(a);
                KsGui.Fill(r, sel ? new Color(c.r * 0.22f, c.g * 0.22f, c.b * 0.22f, 0.98f) : hover ? new Color(0.09f, 0.13f, 0.19f, 0.98f) : KsColors.PanelLight);
                KsGui.Outline(r, sel || hover ? c : KsColors.Border, sel ? 3 : 1);
                KsGui.Fill(new Rect(r.x, r.y, r.width, 6), c);
                KsGui.Text(new Rect(r.x + 14, r.y + 18, r.width - 28, 34), TowerInfo.Name(a), 26, c, true);
                KsGui.Text(new Rect(r.x + 14, r.y + 52, r.width - 28, 44), ShortName(a) + "  ·  " + TowerInfo.Kind(a), 15, KsColors.Text, true, TextAnchor.UpperLeft, true);
                KsGui.Text(new Rect(r.x + 14, r.y + 96, r.width - 28, 100), TowerInfo.Rule(a), 15, KsColors.Muted, false, TextAnchor.UpperLeft, true);
                TrialAttempt prev;
                if (tried.TryGetValue(a, out prev))
                    KsGui.Text(new Rect(r.x + 14, r.yMax - 30, r.width - 28, 24), prev.Won ? "Tried: won" : "Tried: lost", 16, prev.Won ? KsColors.Good : KsColors.Bad, true);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && a != setupChoice) { setupChoice = a; board.SetTower(a); board.PlaceFx(); }
            }
            if (KsGui.Button(new Rect(area.xMax - 300, area.yMax - 70, 276, 52), "DEPLOY  " + TowerInfo.Name(setupChoice).ToUpperInvariant() + "  >", KsColors.Tower(setupChoice), selected: true, size: 21)) DeployTrial();
            KsGui.Text(new Rect(area.x + 24, area.yMax - 62, area.width - 360, 40), "Ties are broken by earlier arrival, then by lower enemy ID.", 16, KsColors.Muted, false, TextAnchor.MiddleLeft);
        }

        void OpenTrialResult()
        {
            player.Pause(); view = View.TrialResult;
            if (run != null && run.Attempt != null) KsAudio.Sfx(run.Attempt.Won ? "victory" : "defeat", 0.8f);
            EndGuiPass();
        }

        void DrawTrialResult()
        {
            var a = run.Attempt; var t = a.Trial;
            float W = KsGui.W, H = KsGui.H;
            KsGui.Dim(0.84f);
            var panel = new Rect(30, 30, W - 60, H - 60);
            KsGui.Panel(panel, a.Won ? KsColors.Good : KsColors.Bad);
            float x = panel.x + 32, y = panel.y + 22, full = panel.width - 64;
            KsGui.Text(new Rect(x, y, full, 24), "TRIAL " + t.Number + "  ·  " + t.Title.ToUpperInvariant() + "  ·  RESULTS", 18, KsColors.Accent, true); y += 28;
            KsGui.Text(new Rect(x, y, 420, 64), a.Won ? "VICTORY" : "DEFEAT", 56, a.Won ? KsColors.Good : KsColors.Bad, true);
            string summary;
            if (t.PredictionTrial)
            {
                string best = string.Join(" / ", a.BestByWaitingTime.Select(b => b.ToString()).ToArray());
                summary = "You predicted " + TowerInfo.Label(a.Algorithm) + ". Lowest average waiting time: " + best + (a.Won ? "  -  correct!" : "  -  not this time.");
            }
            else summary = TowerInfo.Label(a.Algorithm) + " kept " + a.Vault.CrystalsRemaining + " / 20 crystals (goal " + t.TargetCrystals + ").";
            KsGui.Text(new Rect(x + 430, y + 8, full - 430, 56), summary, 22, KsColors.Text, true, TextAnchor.MiddleLeft, true);
            y += 84;

            float leftW = full * 0.64f, rightX = x + leftW + 36, rightW = full - leftW - 36;
            KsGui.Text(new Rect(x, y, leftW, 24), "GANTT CHART", 16, KsColors.Muted, true); y += 30;
            int total = End(a.Result);
            DrawGantt(new Rect(x + 80, y, leftW - 80, 56), a.Result.Timeline, total, total, 16, label: TowerInfo.Name(a.Algorithm));
            y += 86;
            string order = "Execution order: " + ExecutionOrder(a.Result);
            float oh = KsGui.TextHeight(order, leftW, 17);
            KsGui.Text(new Rect(x, y, leftW, oh), order, 17, KsColors.Muted, false, TextAnchor.UpperLeft, true); y += oh + 16;
            DrawMetricsTable(new Rect(x, y, leftW, 0), t.Wave, a.Result, a.Vault, 34);

            // right column: why + attempts
            float ry = panel.y + 134;
            KsGui.Text(new Rect(rightX, ry, rightW, 24), "WHY?", 16, KsColors.Muted, true); ry += 28;
            float dh = KsGui.TextHeight(t.Debrief, rightW, 18);
            KsGui.Text(new Rect(rightX, ry, rightW, dh), t.Debrief, 18, KsColors.Text, false, TextAnchor.UpperLeft, true); ry += dh + 26;
            KsGui.Text(new Rect(rightX, ry, rightW, 24), t.PredictionTrial ? "ALL " + AlgorithmCountWord + " ALGORITHMS (REVEALED)" : "YOUR ATTEMPTS ON THIS TRIAL", 16, KsColors.Muted, true); ry += 30;
            var rows = t.PredictionTrial ? AllAlgorithms.Select(alg => TrialCatalog.Run(t, alg)).ToList() : Attempts(t).Values.OrderBy(v => v.Algorithm).ToList();
            double bestWt = rows.Min(v => v.Result.AverageWaitingTime);
            foreach (var v in rows)
            {
                var rr = new Rect(rightX, ry, rightW, 40);
                KsGui.Fill(rr, v.Algorithm == a.Algorithm ? new Color(0.1f, 0.16f, 0.24f, 0.95f) : KsColors.PanelLight);
                KsGui.Fill(new Rect(rr.x, rr.y, 6, rr.height), KsColors.Tower(v.Algorithm));
                KsGui.Text(new Rect(rr.x + 16, rr.y, 200, 40), TowerInfo.Label(v.Algorithm), 17, KsColors.Text, true, TextAnchor.MiddleLeft);
                bool best = Math.Abs(v.Result.AverageWaitingTime - bestWt) < 1e-9;
                KsGui.Text(new Rect(rr.x + 210, rr.y, 150, 40), "avg WT " + v.Result.AverageWaitingTime.ToString("0.00", Inv), 17, best ? KsColors.Good : KsColors.Text, best, TextAnchor.MiddleLeft);
                string tail = t.PredictionTrial ? "lost " + v.Vault.CrystalsLost : (v.Won ? "WON" : "LOST") + "  ·  kept " + v.Vault.CrystalsRemaining;
                KsGui.Text(new Rect(rr.x, rr.y, rr.width - 14, 40), tail, 17, t.PredictionTrial ? KsColors.Muted : v.Won ? KsColors.Good : KsColors.Bad, true, TextAnchor.MiddleRight);
                ry += 46;
            }
            if (!t.PredictionTrial && Attempts(t).Count < AllAlgorithms.Length)
                KsGui.Text(new Rect(rightX, ry + 4, rightW, 50), "Try the other towers on the same wave to compare them.", 16, KsColors.Muted, false, TextAnchor.UpperLeft, true);

            // buttons
            float by = panel.yMax - 76;
            if (KsGui.Button(new Rect(x, by, 200, 50), "Watch again", size: 18)) StartPlayback(run);
            if (KsGui.Button(new Rect(x + 216, by, 240, 50), "Try another tower", KsColors.Accent, size: 18)) OpenTrialSetup(t);
            if (KsGui.Button(new Rect(x + 472, by, 200, 50), "All trials", size: 18)) OpenTrialSelect();
            int next = Array.IndexOf(TrialCatalog.All, t) + 1;
            if (next < TrialCatalog.All.Length && KsGui.Button(new Rect(panel.xMax - 300, by, 268, 50), "Next: " + TrialCatalog.All[next].Title + "  >", KsColors.Good, selected: a.Won, size: 18))
                OpenTrialSetup(TrialCatalog.All[next]);
            else if (next >= TrialCatalog.All.Length && KsGui.Button(new Rect(panel.xMax - 300, by, 268, 50), "Open the Wave Lab  >", KsColors.Good, size: 18))
                OpenLabEditor();
        }
    }
}
