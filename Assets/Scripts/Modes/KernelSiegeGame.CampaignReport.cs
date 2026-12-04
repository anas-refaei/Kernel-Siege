using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Mission 1, Phase 3B: Stage 1 analysis, the one change, Stage 2 and the results (with "What if?").
    // Every number shown comes from MissionSimulator / MissionAnalysis; this file only draws.
    public partial class KernelSiegeGame
    {
        MissionResult missionResult, whatIfResult;
        List<TowerPlacement> firstPlacements;
        int changePad;                                  // 0 = keep all
        SchedulingAlgorithm changeAlg;
        int whatIfPad = -1; SchedulingAlgorithm whatIfAlg;
        int resultsTab;
        Vector2 reportScroll;
        static readonly string[] ResultTabs = { "Summary", "Processes", "Gantt", "What if?" };

        // ------------------------------------------------------------------ flow
        void ShowAnalysis()
        {
            if (stageResult.Defeated) { missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements); ShowResults(); return; }
            campaignPhase = CampaignPhase.Analysis; reportScroll = Vector2.zero;
        }

        void ShowChange() { campaignPhase = CampaignPhase.Change; changePad = 0; }

        void PickChange(int pad, SchedulingAlgorithm alg)
        {
            if (changePad != 0) campaignMap.SetTower(changePad, firstPlacements.Find(p => p.Pad == changePad).Algorithm);
            changePad = pad; changeAlg = alg;
            if (pad != 0) campaignMap.SetTower(pad, alg);   // preview on the map
        }

        void StartStage2()
        {
            var change = new TowerPlacement(changePad, changePad == 0 ? SchedulingAlgorithm.FCFS : changeAlg);
            try { missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements, change); }
            catch (ArgumentException e) { campaignNotice = e.Message; return; }
            campaignNotice = null;
            if (missionResult.Stages.Count < 2) { ShowResults(); return; }
            stageResult = missionResult.Stages[1];
            campaignPhase = CampaignPhase.Playing;
            playback.Speed = 1;
            playback.Begin(campaignMap, campaignMission, stageResult, missionResult.Stages[0].CrystalsLeft, campaignAnimation, animationFull);
        }

        void ShowResults() { campaignPhase = CampaignPhase.Results; resultsTab = 0; whatIfPad = -1; whatIfResult = null; reportScroll = Vector2.zero; }

        void RetryMission()
        {
            StopDefeat();
            playback.Stop();
            campaignMap.SetTowerDamage(0);
            campaignMap.SetCrystals(campaignMission.Crystals);
            foreach (var p in firstPlacements) campaignMap.SetTower(p.Pad, p.Algorithm);
            campaignMap.ViewRotation = DeployRotation; campaignMap.Zoom = 1; campaignMap.Pan = Vector2.zero;
            missionResult = null; whatIfResult = null; changePad = 0;
            campaignPhase = CampaignPhase.Deploy;
        }

        string ChangeLabel(int pad, SchedulingAlgorithm alg)
        {
            if (pad == 0) return "Keep all towers";
            var from = firstPlacements.Find(p => p.Pad == pad).Algorithm;
            return "Pad " + pad + ": " + campaignMission.TowerType(from).Name + " -> " + campaignMission.TowerType(alg).Name;
        }

        // Every allowed single change before Stage 2 (pad 0 = keep all).
        List<KeyValuePair<int, SchedulingAlgorithm>> ChangeOptions()
        {
            var list = new List<KeyValuePair<int, SchedulingAlgorithm>> { new KeyValuePair<int, SchedulingAlgorithm>(0, SchedulingAlgorithm.FCFS) };
            if (campaignMission.Stages.Count < 2) return list;
            foreach (var p in firstPlacements)
                foreach (var a in campaignMission.Stages[1].AllowedTowers)
                    if (a != p.Algorithm) list.Add(new KeyValuePair<int, SchedulingAlgorithm>(p.Pad, a));
            return list;
        }

        // ------------------------------------------------------------------ shared drawing
        Rect ReportRect() { float W = KsGui.W, H = KsGui.H; return new Rect(30, TopBar + 14, W - 60, H - TopBar - 28); }

        void Cell(Rect r, string text, Color c, bool bold = false, TextAnchor a = TextAnchor.MiddleLeft, int size = 16) { KsGui.Text(r, text, size, c, bold, a); }

        static string F1(double v) { return v.ToString("0.0"); }
        static string Opt(int? v) { return v.HasValue ? v.Value.ToString() : "-"; }

        // One row per tower, one block per run of turns on the same target, labelled with the enemy id; grey = idle.
        void DrawGantt(Rect r, StageResult s, string title)
        {
            KsGui.Text(new Rect(r.x, r.y, r.width, 24), title, 16, KsColors.Muted, true);
            var pads = s.Placements;
            int n = Mathf.Max(1, s.Turns.Count);
            float label = 150, top = r.y + 26, rowH = Mathf.Min(30, (r.height - 48) / Mathf.Max(1, pads.Count));
            float cw = (r.width - label) / n;
            for (int row = 0; row < pads.Count; row++)
            {
                var pl = pads[row];
                float y = top + row * (rowH + 3);
                KsGui.Text(new Rect(r.x, y, label - 8, rowH), MissionAnalysis.TowerName(campaignMission, pl.Pad, pl.Algorithm), 14, KsColors.Tower(pl.Algorithm), true, TextAnchor.MiddleLeft);
                int i = 0;
                while (i < n)
                {
                    var tt = s.Turns[i].Towers.Find(t => t.Pad == pl.Pad);
                    int? id = tt != null ? tt.Target : null;
                    int j = i + 1;
                    while (j < n) { var nx = s.Turns[j].Towers.Find(t => t.Pad == pl.Pad); if ((nx != null ? nx.Target : null) != id) break; j++; }
                    var block = new Rect(r.x + label + i * cw, y, (j - i) * cw - 1, rowH);
                    Color c = id.HasValue ? KsColors.Enemy(id.Value) : new Color(0.22f, 0.24f, 0.28f, 0.9f);
                    KsGui.Fill(block, c);
                    if (id.HasValue) KsGui.Text(block, id.Value.ToString(), block.width < 16 ? 9 : 12, KsGui.Luma(c) > 0.55f ? Color.black : Color.white, true, TextAnchor.MiddleCenter);
                    i = j;
                }
            }
            float axisY = top + pads.Count * (rowH + 3);
            for (int t = 0; t < n; t += 5)
                KsGui.Text(new Rect(r.x + label + t * cw - 10, axisY, 30, 18), "t" + s.Turns[t].Turn, 11, KsColors.Muted, false, TextAnchor.UpperLeft);
        }

        void DrawTowerTable(Rect r, StageResult s)
        {
            string[] head = { "Tower", "Utilization", "Completed", "Avg queue", "Max queue", "Avg WT served" };
            float[] x = { 0, 0.26f, 0.42f, 0.56f, 0.70f, 0.84f };
            for (int i = 0; i < head.Length; i++) Cell(new Rect(r.x + x[i] * r.width, r.y, r.width * 0.16f + 60, 22), head[i], KsColors.Muted, true, TextAnchor.MiddleLeft, 13);
            float y = r.y + 26;
            foreach (var t in s.Towers)
            {
                KsGui.Fill(new Rect(r.x, y, r.width, 28), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                var sw = MissionAnalysis.ServedWaiting(s, t.Pad);
                string[] v = { MissionAnalysis.TowerName(campaignMission, t.Pad, t.Algorithm) + " (" + t.Algorithm + ")", Mathf.RoundToInt((float)t.Utilization * 100) + "%", t.Completed.ToString(), F1(t.AverageQueue), t.MaxQueue.ToString(), sw.HasValue ? F1(sw.Value) : "-" };
                for (int i = 0; i < v.Length; i++) Cell(new Rect(r.x + 8 + x[i] * r.width, y, r.width * 0.26f, 28), v[i], i == 0 ? KsColors.Tower(t.Algorithm) : KsColors.Text, i == 0, TextAnchor.MiddleLeft, 15);
                y += 31;
            }
        }

        // ------------------------------------------------------------------ analysis (after Stage 1)
        void DrawAnalysis()
        {
            var m = campaignMission; var s = stageResult;
            DrawCampaignTopBar("STAGE 1 ANALYSIS", "How your CPUs scheduled the first workload");
            var R = ReportRect();
            KsGui.Dim(0.55f); KsGui.Panel(R, KsColors.Accent);
            float x = R.x + 24, y = R.y + 18, leftW = R.width * 0.64f;

            // main score
            KsGui.Text(new Rect(x, y, 200, 22), "MISSED", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(x, y + 20, 200, 54), s.MissedCount.ToString(), 46, s.MissedCount == 0 ? KsColors.Good : KsColors.Warn, true);
            KsGui.Text(new Rect(x + 180, y, 240, 22), "CRYSTALS STOLEN", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(x + 180, y + 20, 240, 54), s.CrystalsStolen + "  (" + s.CrystalsLeft + " left)", 30, KsColors.Text, true);
            KsGui.Text(new Rect(x + 470, y, 240, 22), "COMPLETED", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(x + 470, y + 20, 240, 54), s.CompletedCount + " / " + s.Enemies.Count, 30, KsColors.Text, true);
            y += 86;
            DrawTowerTable(new Rect(x, y, leftW, 26 + 31 * s.Towers.Count), s);
            y += 36 + 31 * s.Towers.Count;

            KsGui.Text(new Rect(x, y, leftW, 22), "HINTS", 15, KsColors.Muted, true);
            y += 24;
            foreach (var h in MissionAnalysis.Hints(m, s))
            {
                float hh = KsGui.TextHeight(h, leftW - 20, 15) + 6;
                KsGui.Fill(new Rect(x, y, 4, hh), KsColors.Warn);
                KsGui.Text(new Rect(x + 12, y + 2, leftW - 20, hh), h, 15, KsColors.Text, false, TextAnchor.UpperLeft, true);
                y += hh + 6;
            }

            // right: Stage 2 workload revealed
            float rx = x + leftW + 30, rw = R.xMax - rx - 24, ry = R.y + 18;
            if (m.Stages.Count > 1)
            {
                var st2 = m.Stages[1];
                KsGui.Text(new Rect(rx, ry, rw, 24), "NEXT: " + st2.Name.ToUpperInvariant() + "  ·  " + st2.Enemies.Count + " PROCESSES", 17, KsColors.Accent, true);
                ry += 28;
                KsGui.Text(new Rect(rx, ry, rw, 44), st2.Workload, 15, KsColors.Text, false, TextAnchor.UpperLeft, true);
                ry += 48;
                foreach (var kv in st2.CountByType())
                {
                    var et = m.EnemyTypes[kv.Key];
                    KsGui.Fill(new Rect(rx, ry, rw, 30), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                    Cell(new Rect(rx + 10, ry, rw * 0.4f, 30), kv.Key.ToString(), KsColors.Text, true);
                    Cell(new Rect(rx + rw * 0.4f, ry, rw * 0.2f, 30), "x " + kv.Value, KsColors.Accent, true);
                    Cell(new Rect(rx + rw * 0.6f, ry, rw * 0.4f - 10, 30), et.HP + " HP", KsColors.Muted, false, TextAnchor.MiddleRight);
                    ry += 33;
                }
                ry += 6;
                if (!string.IsNullOrEmpty(st2.Hint)) { KsGui.Text(new Rect(rx, ry, rw, 26), st2.Hint, 16, KsColors.Warn, true); ry += 30; }
                if (KsGui.Button(new Rect(rx, ry + 10, rw, 52), "Choose the one change  >", KsColors.Accent, true, size: 19)) ShowChange();
            }

            float gy = Mathf.Max(y + 10, R.yMax - 40 - 34 * s.Placements.Count - 30);
            DrawGantt(new Rect(x, gy, R.width - 48, R.yMax - gy - 12), s, "GANTT  ·  one row per tower, block = enemy id, grey = idle");
        }

        // ------------------------------------------------------------------ the one change
        void DrawChange()
        {
            var m = campaignMission;
            float W = KsGui.W, H = KsGui.H;
            DrawCampaignTopBar("THE ONE CHANGE", "Switch the algorithm of ONE tower before Stage 2, or keep them all");
            var opts = ChangeOptions();
            var r = new Rect(30, H - 300, W - 60, 280);
            KsGui.Panel(r, KsColors.Accent);
            var sjf = m.TowerType(SchedulingAlgorithm.SJF);
            KsGui.Text(new Rect(r.x + 24, r.y + 14, r.width - 48, 26), "Sniper (SJF) is now unlocked. " + (sjf != null ? sjf.Line : ""), 17, KsColors.Text, false, TextAnchor.UpperLeft, true);
            KsGui.Text(new Rect(r.x + 24, r.y + 44, r.width - 48, 24), "SJF serves short jobs first, so a long process can no longer hold up a queue of short ones (convoy effect).", 15, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            float bw = Mathf.Min(300, (r.width - 48 - 12 * (opts.Count - 1)) / Mathf.Max(1, opts.Count));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool sel = changePad == o.Key && (o.Key == 0 || changeAlg == o.Value);
                Color c = o.Key == 0 ? KsColors.Accent : KsColors.Tower(o.Value);
                if (KsGui.Button(new Rect(r.x + 24 + i * (bw + 12), r.y + 84, bw, 60), ChangeLabel(o.Key, o.Value), c, sel, size: 15)) PickChange(o.Key, o.Value);
            }
            KsGui.Text(new Rect(r.x + 24, r.y + 156, r.width - 360, 30), "Chosen: " + ChangeLabel(changePad, changeAlg), 18, KsColors.Accent, true);
            if (campaignNotice != null) KsGui.Text(new Rect(r.x + 24, r.y + 190, r.width - 360, 26), campaignNotice, 15, KsColors.Warn, true);
            if (KsGui.Button(new Rect(r.xMax - 300, r.yMax - 80, 270, 60), "Start Stage 2  >", KsColors.Good, true, size: 21)) StartStage2();
            if (KsGui.Button(new Rect(r.xMax - 300, r.y + 84, 270, 44), "< Analysis", size: 16)) campaignPhase = CampaignPhase.Analysis;
            DrawPadNumbers();
        }

        // ------------------------------------------------------------------ results
        void DrawResults()
        {
            var res = missionResult;
            DrawCampaignTopBar("MISSION 1  ·  RESULTS", res.Defeated ? "Defeat: all crystals were stolen" : "Mission complete");
            var R = ReportRect();
            KsGui.Dim(0.6f); KsGui.Panel(R, res.Defeated ? KsColors.Bad : KsColors.Good);
            for (int i = 0; i < ResultTabs.Length; i++)
                if (KsGui.Button(new Rect(R.x + 24 + i * 170, R.y + 16, 160, 42), ResultTabs[i], KsColors.Accent, resultsTab == i, size: 17)) { resultsTab = i; reportScroll = Vector2.zero; }
            if (KsGui.Button(new Rect(R.xMax - 380, R.y + 16, 170, 42), "Retry", KsColors.Good, size: 17)) { RetryMission(); return; }
            if (KsGui.Button(new Rect(R.xMax - 200, R.y + 16, 176, 42), "Back to menu", size: 17)) { LeaveCampaign(); return; }
            var body = new Rect(R.x + 24, R.y + 74, R.width - 48, R.height - 90);
            switch (resultsTab)
            {
                case 0: DrawResultSummary(body); break;
                case 1: DrawProcessTable(body); break;
                case 2: DrawFullGantt(body); break;
                case 3: DrawWhatIf(body); break;
            }
        }

        void DrawResultSummary(Rect b)
        {
            var res = missionResult; var m = campaignMission;
            int missed = MissionAnalysis.Missed(res);
            KsGui.Text(new Rect(b.x, b.y, 260, 22), "MISSED (main score)", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(b.x, b.y + 22, 260, 64), missed.ToString(), 56, missed == 0 ? KsColors.Good : KsColors.Warn, true);
            KsGui.Text(new Rect(b.x + 280, b.y, 300, 22), "STARS", 15, KsColors.Muted, true);
            for (int i = 0; i < 3; i++)
            {
                var sr = new Rect(b.x + 280 + i * 64, b.y + 28, 54, 54);
                KsGui.Fill(sr, i < res.Stars ? KsColors.Warn : new Color(0.15f, 0.17f, 0.2f));
                KsGui.Text(sr, "*", 44, i < res.Stars ? Color.black : KsColors.Muted, true, TextAnchor.MiddleCenter);
            }
            KsGui.Text(new Rect(b.x + 500, b.y, 340, 22), "CRYSTALS KEPT", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(b.x + 500, b.y + 22, 340, 40), res.CrystalsLeft + " / " + m.Crystals, 34, KsColors.Crystal, true);
            KsGui.Crystals(new Rect(b.x + 500, b.y + 66, 300, 18), res.CrystalsLeft, m.Crystals, 16, 5);
            KsGui.Text(new Rect(b.x + 860, b.y, 500, 22), "THE ONE CHANGE", 15, KsColors.Muted, true);
            KsGui.Text(new Rect(b.x + 860, b.y + 26, 500, 30), res.Stages.Count > 1 ? ChangeLabel(changePad, changeAlg) : "(not reached)", 20, KsColors.Text, true);

            float y = b.y + 110;
            KsGui.Text(new Rect(b.x, y, b.width, 22), "PER TOWER  ·  throughput = processes completed, utilization = busy turns / turns", 15, KsColors.Muted, true);
            y += 26;
            string[] head = { "Tower", "Stage 1 util.", "Stage 1 done", "Stage 2 util.", "Stage 2 done", "Throughput (total)" };
            for (int i = 0; i < head.Length; i++) Cell(new Rect(b.x + i * 220, y, 220, 22), head[i], KsColors.Muted, true, TextAnchor.MiddleLeft, 13);
            y += 24;
            foreach (var p in firstPlacements)
            {
                KsGui.Fill(new Rect(b.x, y, 6 * 220, 28), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                var s1 = res.Stages[0].Tower(p.Pad); var s2 = res.Stages.Count > 1 ? res.Stages[1].Tower(p.Pad) : null;
                var alg = s2 != null ? s2.Algorithm : p.Algorithm;
                string[] v = { MissionAnalysis.TowerName(m, p.Pad, p.Algorithm) + (alg != p.Algorithm ? " -> " + alg : ""), Pct(s1.Utilization), s1.Completed.ToString(), s2 != null ? Pct(s2.Utilization) : "-", s2 != null ? s2.Completed.ToString() : "-", ((s2 ?? s1).CompletedTotal).ToString() };
                for (int i = 0; i < v.Length; i++) Cell(new Rect(b.x + 8 + i * 220, y, 220, 28), v[i], i == 0 ? KsColors.Tower(p.Algorithm) : KsColors.Text, i == 0, TextAnchor.MiddleLeft, 15);
                y += 31;
            }
            y += 14;
            var missedList = res.Stages.SelectMany(s => s.Enemies.Where(e => e.Missed).Select(e => "E" + e.Id + " " + e.Type + " (stage " + (s.StageIndex + 1) + ", t" + e.MissedTurn + ")")).ToList();
            KsGui.Text(new Rect(b.x, y, b.width, 22), "MISSED DEADLINES (reached the Crystal Tower, not completed)", 15, KsColors.Muted, true);
            y += 24;
            string ml = missedList.Count == 0 ? "None. Every process completed." : string.Join(",   ", missedList.ToArray());
            KsGui.Text(new Rect(b.x, y, b.width, 80), ml, 16, missedList.Count == 0 ? KsColors.Good : KsColors.Warn, false, TextAnchor.UpperLeft, true);
        }

        static string Pct(double u) { return Mathf.RoundToInt((float)u * 100) + "%"; }

        void DrawProcessTable(Rect b)
        {
            var all = missionResult.Stages.SelectMany(s => s.Enemies.Select(e => new { S = s.StageIndex + 1, E = e })).ToList();
            string[] head = { "ID", "Type", "Stage", "Arrival", "Burst", "CT", "TAT", "WT", "RT", "Towers (migrations)", "Result" };
            float[] w = { 60, 110, 70, 90, 80, 70, 70, 70, 70, 260, 160 };
            float x = b.x;
            for (int i = 0; i < head.Length; i++) { Cell(new Rect(x, b.y, w[i], 22), head[i], KsColors.Muted, true, TextAnchor.MiddleLeft, 13); x += w[i]; }
            var done = all.Where(a => a.E.Completed).Select(a => a.E).ToList();
            float rowH = 26, listH = b.height - 90;
            var view = new Rect(0, 0, b.width - 20, all.Count * rowH);
            reportScroll = GUI.BeginScrollView(new Rect(b.x, b.y + 26, b.width, listH), reportScroll, view);
            for (int k = 0; k < all.Count; k++)
            {
                var e = all[k].E; float y = k * rowH;
                if (k % 2 == 0) KsGui.Fill(new Rect(0, y, view.width, rowH), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                KsGui.Fill(new Rect(0, y + 4, 5, rowH - 8), KsColors.Enemy(e.Id));
                string[] v = { "E" + e.Id, e.Type.ToString(), all[k].S.ToString(), e.Arrival.ToString(), e.Burst.ToString(), Opt(e.CompletionTime), Opt(e.Turnaround), Opt(e.Waiting), Opt(e.Response),
                    e.TowersHit.Count == 0 ? "-" : string.Join(", ", e.TowersHit.Select(p => p.ToString()).ToArray()) + "  (" + e.Migrations + ")", e.Completed ? "Completed (pad " + e.KilledBy + ")" : e.Missed ? "MISSED" : "Unresolved" };
                float cx = 10;
                for (int i = 0; i < v.Length; i++) { Cell(new Rect(cx, y, w[i], rowH), v[i], i == 10 && e.Missed ? KsColors.Warn : KsColors.Text, i == 0, TextAnchor.MiddleLeft, 14); cx += w[i]; }
            }
            GUI.EndScrollView();
            float ay = b.y + 30 + listH;
            string avg = done.Count == 0 ? "No process completed." :
                "Averages over the " + done.Count + " completed processes:   CT " + F1(done.Average(e => (double)e.CompletionTime.Value)) + "   TAT " + F1(done.Average(e => (double)e.Turnaround.Value)) +
                "   WT " + F1(done.Average(e => (double)e.Waiting.Value)) + "   RT " + F1(done.Average(e => (double)e.Response.Value)) + "   (missed processes are listed but not averaged)";
            KsGui.Fill(new Rect(b.x, ay, b.width, 34), new Color(0.1f, 0.14f, 0.2f, 0.95f));
            KsGui.Text(new Rect(b.x + 12, ay, b.width - 24, 34), avg, 16, KsColors.Accent, true, TextAnchor.MiddleLeft);
        }

        void DrawFullGantt(Rect b)
        {
            int n = missionResult.Stages.Count;
            float h = b.height / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                var s = missionResult.Stages[i];
                DrawGantt(new Rect(b.x, b.y + i * h, b.width, h - 16), s, s.StageName.ToUpperInvariant() + "  ·  " + s.Turns.Count + " turns  ·  block = enemy id, grey = idle");
            }
        }

        void DrawWhatIf(Rect b)
        {
            var m = campaignMission;
            KsGui.Text(new Rect(b.x, b.y, b.width, 24), "What if you had made a different change before Stage 2? The mission is re-simulated with the same Stage 1 towers.", 16, KsColors.Text);
            var opts = ChangeOptions();
            float bw = Mathf.Min(280, (b.width - 12 * opts.Count) / Mathf.Max(1, opts.Count));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool mine = o.Key == changePad && (o.Key == 0 || o.Value == changeAlg);
                bool sel = whatIfPad == o.Key && (o.Key == 0 || whatIfAlg == o.Value);
                if (KsGui.Button(new Rect(b.x + i * (bw + 12), b.y + 32, bw, 50), ChangeLabel(o.Key, o.Value) + (mine ? " (yours)" : ""), KsColors.Accent, sel, !mine, 14))
                {
                    whatIfPad = o.Key; whatIfAlg = o.Value;
                    whatIfResult = MissionSimulator.RunMission(m, firstPlacements, new TowerPlacement(o.Key, o.Key == 0 ? SchedulingAlgorithm.FCFS : o.Value));
                }
            }
            if (whatIfResult == null) { KsGui.Text(new Rect(b.x, b.y + 100, b.width, 30), "Pick another change to compare it side by side.", 17, KsColors.Muted); return; }

            var A = missionResult; var B = whatIfResult;
            float y = b.y + 104, c0 = b.x, c1 = b.x + 420, c2 = b.x + 760;
            Cell(new Rect(c1, y, 320, 26), "YOUR RUN: " + ChangeLabel(changePad, changeAlg), KsColors.Accent, true);
            Cell(new Rect(c2, y, 420, 26), "WHAT IF: " + ChangeLabel(whatIfPad, whatIfAlg), KsColors.Warn, true);
            y += 32;
            Func<StageResult[], Func<EnemyMetrics, int?>, string> avg = (st, f) =>
            {
                var d = st.SelectMany(s => s.Enemies).Where(e => e.Completed).ToList();
                return d.Count == 0 ? "-" : F1(d.Average(e => (double)f(e).Value));
            };
            var rows = new List<string[]>
            {
                new[] { "Missed (main score)", MissionAnalysis.Missed(A).ToString(), MissionAnalysis.Missed(B).ToString() },
                new[] { "Stars", A.Stars.ToString(), B.Stars.ToString() },
                new[] { "Crystals stolen", A.TotalStolen.ToString(), B.TotalStolen.ToString() },
                new[] { "Avg WT (completed only)", avg(A.Stages.ToArray(), e => e.Waiting), avg(B.Stages.ToArray(), e => e.Waiting) },
                new[] { "Avg TAT (completed only)", avg(A.Stages.ToArray(), e => e.Turnaround), avg(B.Stages.ToArray(), e => e.Turnaround) },
                new[] { "Avg RT (completed only)", avg(A.Stages.ToArray(), e => e.Response), avg(B.Stages.ToArray(), e => e.Response) },
            };
            var fair = MissionAnalysis.FairComparison(A, B);
            rows.Add(new[] { "Fair WT / TAT / RT (" + fair.Count + " in both)", F1(fair.WaitA) + " / " + F1(fair.TurnaroundA) + " / " + F1(fair.ResponseA), F1(fair.WaitB) + " / " + F1(fair.TurnaroundB) + " / " + F1(fair.ResponseB) });
            for (int i = 0; i < rows.Count; i++)
            {
                bool main = i == 0, fairRow = i == rows.Count - 1;
                KsGui.Fill(new Rect(c0, y, 1180, 36), fairRow ? new Color(0.1f, 0.16f, 0.12f, 0.95f) : new Color(0.06f, 0.09f, 0.14f, 0.9f));
                Cell(new Rect(c0 + 12, y, 400, 36), rows[i][0], main || fairRow ? KsColors.Text : KsColors.Muted, main || fairRow, TextAnchor.MiddleLeft, main ? 18 : 16);
                Cell(new Rect(c1, y, 320, 36), rows[i][1], KsColors.Accent, true, TextAnchor.MiddleLeft, main ? 22 : 17);
                Cell(new Rect(c2, y, 320, 36), rows[i][2], KsColors.Warn, true, TextAnchor.MiddleLeft, main ? 22 : 17);
                y += 40;
            }
            KsGui.Text(new Rect(c0, y + 6, 1180, 50), MissionAnalysis.FairNote, 15, KsColors.Muted, false, TextAnchor.UpperLeft, true);
        }
    }
}
