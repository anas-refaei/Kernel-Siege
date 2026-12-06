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

        // ------------------------------------------------------------------ flow
        void ShowAnalysis()
        {
            if (stageResult.Defeated) { missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements); ShowResults(); return; }
            campaignPhase = CampaignPhase.Analysis; reportScroll = Vector2.zero; InvalidateBlur();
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

        void ShowResults() { campaignPhase = CampaignPhase.Results; resultsTab = 0; whatIfPad = -1; whatIfResult = null; reportScroll = Vector2.zero; InvalidateBlur(); RecordMissionResult(); }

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
            if (pad == 0) return T("change.keep");
            var from = firstPlacements.Find(p => p.Pad == pad).Algorithm;
            return T("change.label", pad, campaignMission.TowerType(from).Name, campaignMission.TowerType(alg).Name);
        }

        // Short form for the option buttons: "Pad 2 -> Sniper".
        string ChangeShort(int pad, SchedulingAlgorithm alg)
        {
            return pad == 0 ? T("change.keep") : T("change.short", pad, campaignMission.TowerType(alg).Name);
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
        Rect ReportRect() { float W = KsGui.W, H = KsGui.H; return new Rect(30, TopBar + 20, W - 60, H - TopBar - 36); }

        void Cell(Rect r, string text, Color c, bool bold = false, TextAnchor a = TextAnchor.MiddleLeft, int size = 16) { KsGui.Text(r, text, size, c, bold, a); }

        void Label(Rect r, string text) { KsTheme.Text(r, text, campaignTheme.Sizes.small, campaignTheme.Dim, true, TextAnchor.MiddleLeft); }

        static string F1(double v) { return v.ToString("0.0"); }
        static string Opt(int? v) { return v.HasValue ? v.Value.ToString() : "-"; }

        // One row per tower, one block per run of turns on the same target, labelled with the enemy id; grey = idle.
        void DrawGantt(Rect r, StageResult s, string title)
        {
            var th = campaignTheme;
            Label(new Rect(r.x, r.y, r.width, 30), title);
            var pads = s.Placements;
            int n = Mathf.Max(1, s.Turns.Count);
            float label = 190, top = r.y + 34, rowH = Mathf.Min(34, (r.height - 64) / Mathf.Max(1, pads.Count));
            float cw = (r.width - label) / n;
            for (int row = 0; row < pads.Count; row++)
            {
                var pl = pads[row];
                float y = top + row * (rowH + 3);
                KsTheme.Text(new Rect(r.x, y, label - 8, rowH), MissionAnalysis.TowerName(campaignMission, pl.Pad, pl.Algorithm), th.Sizes.small, KsColors.Tower(pl.Algorithm), true, TextAnchor.MiddleLeft);
                int i = 0;
                while (i < n)
                {
                    var tt = s.Turns[i].Towers.Find(t => t.Pad == pl.Pad);
                    int? id = tt != null ? tt.Target : null;
                    int j = i + 1;
                    while (j < n) { var nx = s.Turns[j].Towers.Find(t => t.Pad == pl.Pad); if ((nx != null ? nx.Target : null) != id) break; j++; }
                    var block = new Rect(r.x + label + i * cw, y, (j - i) * cw - 1, rowH);
                    Color c = id.HasValue ? KsColors.Enemy(id.Value) : new Color(0.22f, 0.24f, 0.28f, 0.9f);
                    if (Event.current.type == EventType.Repaint) KsGui.Fill(block, c);
                    if (id.HasValue && block.width >= 22) KsTheme.Text(block, id.Value.ToString(), th.Sizes.minText, KsGui.Luma(c) > 0.55f ? Color.black : Color.white, true, TextAnchor.MiddleCenter);
                    i = j;
                }
            }
            float axisY = top + pads.Count * (rowH + 3);
            for (int t = 0; t < n; t += 5)
                KsTheme.Text(new Rect(r.x + label + t * cw - 4, axisY, 60, 26), "t" + s.Turns[t].Turn, th.Sizes.minText, th.Muted, false, TextAnchor.MiddleLeft);
        }

        void DrawTowerTable(Rect r, StageResult s)
        {
            var th = campaignTheme;
            string[] head = { T("table.tower"), T("table.utilization"), T("table.completed"), T("table.avgQueue"), T("table.maxQueue"), T("table.avgWtServed") };
            float[] x = { 0, 0.28f, 0.44f, 0.58f, 0.71f, 0.83f };
            for (int i = 0; i < head.Length; i++) Label(new Rect(r.x + 8 + x[i] * r.width, r.y, r.width * 0.17f + 40, 28), head[i]);
            float y = r.y + 32;
            foreach (var t in s.Towers)
            {
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x, y, r.width, 36), th.Row);
                var sw = MissionAnalysis.ServedWaiting(s, t.Pad);
                string[] v = { MissionAnalysis.TowerName(campaignMission, t.Pad, t.Algorithm) + " (" + t.Algorithm + ")", Mathf.RoundToInt((float)t.Utilization * 100) + "%", t.Completed.ToString(), F1(t.AverageQueue), t.MaxQueue.ToString(), sw.HasValue ? F1(sw.Value) : "-" };
                for (int i = 0; i < v.Length; i++) KsTheme.Text(new Rect(r.x + 8 + x[i] * r.width, y, r.width * 0.28f, 36), v[i], th.Sizes.label, i == 0 ? KsColors.Tower(t.Algorithm) : th.Text, i == 0, TextAnchor.MiddleLeft);
                y += 40;
            }
        }

        // A big number with its small label above (MISSED, CRYSTALS STOLEN...).
        void Stat(float x, float y, float w, string label, string value, Color c)
        {
            Label(new Rect(x, y, w, 28), label);
            KsTheme.Title(new Rect(x, y + 28, w, 56), value, campaignTheme.Sizes.bigTitle, c, TextAnchor.MiddleLeft);
        }

        // ------------------------------------------------------------------ analysis (after Stage 1)
        void DrawAnalysis()
        {
            var m = campaignMission; var s = stageResult; var th = campaignTheme; var S = th.Sizes;
            DrawBlurBackdrop(); KsGui.Dim(0.5f);
            DrawCampaignTopBar(T("analysis.title"), T("analysis.subtitle"));
            var R = ReportRect();
            KsTheme.Panel(R, th.Accent, 0.35f);
            float x = R.x + 28, y = R.y + 22, leftW = R.width * 0.64f;

            // main score
            Stat(x, y, 200, T("analysis.missed"), s.MissedCount.ToString(), s.MissedCount == 0 ? th.Success : th.Warning);
            Stat(x + 220, y, 330, T("analysis.stolen"), s.CrystalsStolen + "  (" + T("analysis.left", s.CrystalsLeft) + ")", th.Crystal);
            Stat(x + 600, y, 300, T("analysis.completed"), s.CompletedCount + " / " + s.Enemies.Count, th.Text);
            y += 100;
            DrawTowerTable(new Rect(x, y, leftW, 32 + 40 * s.Towers.Count), s);
            y += 44 + 40 * s.Towers.Count;

            Label(new Rect(x, y, leftW, 28), T("analysis.hints"));
            y += 30;
            foreach (var h in MissionAnalysis.Hints(m, s))
            {
                float hh = KsGui.TextHeight(h, leftW - 24, S.small) + 8;
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(x, y, 4, hh), th.Warning);
                KsGui.Text(new Rect(x + 14, y + 2, leftW - 24, hh), h, S.small, th.Text, false, TextAnchor.UpperLeft, true);
                y += hh + 8;
            }

            // right: Stage 2 workload revealed
            float rx = x + leftW + 34, rw = R.xMax - rx - 28, ry = R.y + 22;
            if (m.Stages.Count > 1)
            {
                var st2 = m.Stages[1];
                KsTheme.Title(new Rect(rx, ry, rw, 34), T("analysis.next", st2.Name.ToUpperInvariant(), st2.Enemies.Count), S.label, th.Accent, TextAnchor.MiddleLeft, false);
                ry += 40;
                float wh = KsGui.TextHeight(st2.Workload, rw, S.small) + 6;
                KsGui.Text(new Rect(rx, ry, rw, wh), st2.Workload, S.small, th.Text, false, TextAnchor.UpperLeft, true);
                ry += wh + 8;
                foreach (var kv in st2.CountByType())
                {
                    var et = m.EnemyTypes[kv.Key];
                    if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(rx, ry, rw, 40), th.Row);
                    DrawIcon(new Rect(rx + 4, ry + 2, 36, 36), EnemyIconTex(kv.Key), Color.white);
                    KsTheme.Text(new Rect(rx + 48, ry, rw * 0.45f, 40), T("enemy." + kv.Key + ".name"), S.label, th.Text, true, TextAnchor.MiddleLeft);
                    KsTheme.Text(new Rect(rx + rw * 0.5f, ry, rw * 0.2f, 40), "x " + kv.Value, S.label, th.Accent, true, TextAnchor.MiddleLeft);
                    KsTheme.Text(new Rect(rx + rw * 0.65f, ry, rw * 0.35f - 10, 40), T("analysis.hp", et.HP), S.label, th.Muted, false, TextAnchor.MiddleRight);
                    ry += 44;
                }
                ry += 6;
                if (!string.IsNullOrEmpty(st2.Hint)) { KsTheme.Text(new Rect(rx, ry, rw, 32), T("briefing.stage2Hint"), S.label, th.Warning, true); ry += 38; }
                if (KsGui.Button(new Rect(rx, ry + 10, rw, 60), T("analysis.toChange"), th.Accent, true)) ShowChange();
            }

            float gy = Mathf.Max(y + 10, R.yMax - 64 - 37 * s.Placements.Count - 20);
            DrawGantt(new Rect(x, gy, R.width - 56, R.yMax - gy - 12), s, T("analysis.gantt"));
        }

        // ------------------------------------------------------------------ the one change
        void DrawChange()
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            float W = KsGui.W, H = KsGui.H;
            DrawCampaignTopBar(T("change.title"), T("change.subtitle"));
            var opts = ChangeOptions();
            var r = new Rect(30, H - 320, W - 60, 300);
            KsTheme.Panel(r, th.Accent, 0.4f);
            var sjf = m.TowerType(SchedulingAlgorithm.SJF);
            KsTheme.Text(new Rect(r.x + 28, r.y + 16, r.width - 56, 32), T("change.unlocked") + (sjf != null ? " " + sjf.Line : ""), S.small, th.Text, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(r.x + 28, r.y + 50, r.width - 56, 30), T("change.why"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
            float bw = Mathf.Min(320, (r.width - 56 - 12 * (opts.Count - 1)) / Mathf.Max(1, opts.Count));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool sel = changePad == o.Key && (o.Key == 0 || changeAlg == o.Value);
                Color c = o.Key == 0 ? th.Accent : KsColors.Tower(o.Value);
                if (KsGui.Button(new Rect(r.x + 28 + i * (bw + 12), r.y + 94, bw, 60), ChangeShort(o.Key, o.Value), c, sel)) PickChange(o.Key, o.Value);
            }
            KsTheme.Text(new Rect(r.x + 28, r.y + 170, r.width - 400, 34), T("change.chosen", ChangeLabel(changePad, changeAlg)), S.label, th.Accent, true, TextAnchor.MiddleLeft);
            if (campaignNotice != null) KsTheme.Text(new Rect(r.x + 28, r.y + 208, r.width - 400, 30), campaignNotice, S.small, th.Warning, true, TextAnchor.MiddleLeft);
            if (KsGui.Button(new Rect(r.xMax - 330, r.yMax - 84, 300, 64), T("change.start"), th.Success, true, size: 24)) StartStage2();
            if (KsGui.Button(new Rect(r.xMax - 330, r.y + 16, 300, 50), T("change.back"))) campaignPhase = CampaignPhase.Analysis;
            DrawPadNumbers();
        }

        // ------------------------------------------------------------------ results
        void DrawResults()
        {
            var res = missionResult; var th = campaignTheme;
            DrawBlurBackdrop(); KsGui.Dim(0.55f);
            DrawCampaignTopBar(T("results.title", MissionNumber()), res.Defeated ? T("results.defeat") : T("results.complete"));
            var R = ReportRect();
            KsTheme.Panel(R, res.Defeated ? th.Danger : th.Success, 0.35f);
            for (int i = 0; i < 4; i++)
                if (KsGui.Button(new Rect(R.x + 28 + i * 196, R.y + 18, 184, 50), T("results.tab" + i), th.Accent, resultsTab == i)) { resultsTab = i; reportScroll = Vector2.zero; }
            if (KsGui.Button(new Rect(R.xMax - 420, R.y + 18, 190, 50), T("results.retry"), th.Success)) { RetryMission(); return; }
            if (KsGui.Button(new Rect(R.xMax - 218, R.y + 18, 190, 50), T("results.menu"))) { LeaveCampaign(); return; }
            var body = new Rect(R.x + 28, R.y + 88, R.width - 56, R.height - 104);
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
            var res = missionResult; var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            int missed = MissionAnalysis.Missed(res);
            Stat(b.x, b.y, 260, T("results.missed"), missed.ToString(), missed == 0 ? th.Success : th.Warning);
            Label(new Rect(b.x + 300, b.y, 300, 28), T("results.stars"));
            KsGui.Stars(new Rect(b.x + 300, b.y + 32, 3 * 54 + 2 * 10, 54), res.Stars, 3, 54, 10);
            Stat(b.x + 540, b.y, 340, T("results.kept"), res.CrystalsLeft + " / " + m.Crystals, th.Crystal);
            KsGui.Crystals(new Rect(b.x + 540, b.y + 92, 320, 22), res.CrystalsLeft, m.Crystals, 18, 5);
            Label(new Rect(b.x + 920, b.y, 560, 28), T("results.change"));
            KsTheme.Text(new Rect(b.x + 920, b.y + 32, 640, 40), res.Stages.Count > 1 ? ChangeLabel(changePad, changeAlg) : T("results.notReached"), S.label, th.Text, true, TextAnchor.MiddleLeft);

            float y = b.y + 136;
            Label(new Rect(b.x, y, b.width, 28), T("results.perTower"));
            y += 32;
            string[] head = { T("table.tower"), T("results.s1util"), T("results.s1done"), T("results.s2util"), T("results.s2done"), T("results.throughput") };
            float cw = Mathf.Min(260, b.width / 6);
            for (int i = 0; i < head.Length; i++) Label(new Rect(b.x + 8 + i * cw, y, cw, 28), head[i]);
            y += 30;
            foreach (var p in firstPlacements)
            {
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(b.x, y, 6 * cw, 36), th.Row);
                var s1 = res.Stages[0].Tower(p.Pad); var s2 = res.Stages.Count > 1 ? res.Stages[1].Tower(p.Pad) : null;
                var alg = s2 != null ? s2.Algorithm : p.Algorithm;
                string[] v = { MissionAnalysis.TowerName(m, p.Pad, p.Algorithm) + (alg != p.Algorithm ? " -> " + alg : ""), Pct(s1.Utilization), s1.Completed.ToString(), s2 != null ? Pct(s2.Utilization) : "-", s2 != null ? s2.Completed.ToString() : "-", ((s2 ?? s1).CompletedTotal).ToString() };
                for (int i = 0; i < v.Length; i++) KsTheme.Text(new Rect(b.x + 8 + i * cw, y, cw, 36), v[i], S.label, i == 0 ? KsColors.Tower(p.Algorithm) : th.Text, i == 0, TextAnchor.MiddleLeft);
                y += 40;
            }
            y += 16;
            var missedList = res.Stages.SelectMany(s => s.Enemies.Where(e => e.Missed).Select(e => T("results.missedItem", e.Id, T("enemy." + e.Type + ".name"), s.StageIndex + 1, e.MissedTurn))).ToList();
            Label(new Rect(b.x, y, b.width, 28), T("results.missedTitle"));
            y += 32;
            string ml = missedList.Count == 0 ? T("results.noneMissed") : string.Join(",   ", missedList.ToArray());
            KsGui.Text(new Rect(b.x, y, b.width, b.yMax - y), ml, S.small, missedList.Count == 0 ? th.Success : th.Warning, false, TextAnchor.UpperLeft, true);
        }

        static string Pct(double u) { return Mathf.RoundToInt((float)u * 100) + "%"; }

        void DrawProcessTable(Rect b)
        {
            var th = campaignTheme; var S = th.Sizes;
            var all = missionResult.Stages.SelectMany(s => s.Enemies.Select(e => new { S = s.StageIndex + 1, E = e })).ToList();
            string[] head = { T("proc.id"), T("proc.type"), T("proc.stage"), T("proc.arrival"), T("proc.burst"), "CT", "TAT", "WT", "RT", T("proc.towers"), T("proc.result") };
            float[] w = { 70, 120, 80, 100, 90, 70, 80, 70, 70, 290, 230 };
            float x = b.x;
            for (int i = 0; i < head.Length; i++) { Label(new Rect(x + 10, b.y, w[i], 28), head[i]); x += w[i]; }
            var done = all.Where(a => a.E.Completed).Select(a => a.E).ToList();
            float rowH = 34, listH = b.height - 90;
            var view = new Rect(0, 0, b.width - 20, all.Count * rowH);
            reportScroll = GUI.BeginScrollView(new Rect(b.x, b.y + 32, b.width, listH), reportScroll, view);
            for (int k = 0; k < all.Count; k++)
            {
                var e = all[k].E; float y = k * rowH;
                if (Event.current.type == EventType.Repaint)
                {
                    if (k % 2 == 0) KsGui.Fill(new Rect(0, y, view.width, rowH), th.Row);
                    KsGui.Fill(new Rect(0, y + 5, 5, rowH - 10), KsColors.Enemy(e.Id));
                }
                string[] v = { "E" + e.Id, T("enemy." + e.Type + ".name"), all[k].S.ToString(), e.Arrival.ToString(), e.Burst.ToString(), Opt(e.CompletionTime), Opt(e.Turnaround), Opt(e.Waiting), Opt(e.Response),
                    e.TowersHit.Count == 0 ? "-" : string.Join(", ", e.TowersHit.Select(p => p.ToString()).ToArray()) + "  (" + e.Migrations + ")", e.Completed ? T("proc.completed", e.KilledBy) : e.Missed ? T("proc.missed") : T("proc.unresolved") };
                float cx = 10;
                for (int i = 0; i < v.Length; i++) { KsTheme.Text(new Rect(cx, y, w[i], rowH), v[i], S.small, i == 10 && e.Missed ? th.Warning : th.Text, i == 0, TextAnchor.MiddleLeft); cx += w[i]; }
            }
            GUI.EndScrollView();
            float ay = b.y + 40 + listH;
            string avg = done.Count == 0 ? T("proc.noneCompleted") :
                T("proc.averages", done.Count, F1(done.Average(e => (double)e.CompletionTime.Value)), F1(done.Average(e => (double)e.Turnaround.Value)), F1(done.Average(e => (double)e.Waiting.Value)), F1(done.Average(e => (double)e.Response.Value)));
            KsTheme.Panel(new Rect(b.x, ay, b.width, 44), th.Accent, 0.2f, null, th.GlassLight, true);
            KsTheme.Text(new Rect(b.x + 16, ay, b.width - 32, 44), avg, S.small, th.Accent, true, TextAnchor.MiddleLeft);
        }

        void DrawFullGantt(Rect b)
        {
            int n = missionResult.Stages.Count;
            float h = b.height / Mathf.Max(1, n);
            for (int i = 0; i < n; i++)
            {
                var s = missionResult.Stages[i];
                DrawGantt(new Rect(b.x, b.y + i * h, b.width, h - 16), s, T("results.ganttTitle", s.StageName.ToUpperInvariant(), s.Turns.Count));
            }
        }

        void DrawWhatIf(Rect b)
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            KsTheme.Text(new Rect(b.x, b.y, b.width, 30), T("whatif.intro"), S.small, th.Text, false, TextAnchor.MiddleLeft);
            var opts = ChangeOptions();
            float bw = Mathf.Min(340, (b.width - 12 * opts.Count) / Mathf.Max(1, opts.Count));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool mine = o.Key == changePad && (o.Key == 0 || o.Value == changeAlg);
                bool sel = whatIfPad == o.Key && (o.Key == 0 || whatIfAlg == o.Value);
                if (KsGui.Button(new Rect(b.x + i * (bw + 12), b.y + 40, bw, 56), ChangeShort(o.Key, o.Value) + (mine ? " " + T("whatif.yours") : ""), th.Accent, sel, !mine))
                {
                    whatIfPad = o.Key; whatIfAlg = o.Value;
                    whatIfResult = MissionSimulator.RunMission(m, firstPlacements, new TowerPlacement(o.Key, o.Key == 0 ? SchedulingAlgorithm.FCFS : o.Value));
                }
            }
            if (whatIfResult == null) { KsTheme.Text(new Rect(b.x, b.y + 116, b.width, 34), T("whatif.pick"), S.label, th.Muted); return; }

            var A = missionResult; var B = whatIfResult;
            float y = b.y + 116, c0 = b.x, c1 = b.x + 470, c2 = b.x + 870;
            KsTheme.Text(new Rect(c1, y, 390, 32), T("whatif.yourRun", ChangeLabel(changePad, changeAlg)), S.small, th.Accent, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(c2, y, 520, 32), T("whatif.whatIf", ChangeLabel(whatIfPad, whatIfAlg)), S.small, th.Warning, true, TextAnchor.MiddleLeft);
            y += 38;
            Func<StageResult[], Func<EnemyMetrics, int?>, string> avg = (st, f) =>
            {
                var d = st.SelectMany(s => s.Enemies).Where(e => e.Completed).ToList();
                return d.Count == 0 ? "-" : F1(d.Average(e => (double)f(e).Value));
            };
            var rows = new List<string[]>
            {
                new[] { T("whatif.missed"), MissionAnalysis.Missed(A).ToString(), MissionAnalysis.Missed(B).ToString() },
                new[] { T("whatif.stars"), "", "" },   // drawn as star icons below
                new[] { T("whatif.stolen"), A.TotalStolen.ToString(), B.TotalStolen.ToString() },
                new[] { T("whatif.wt"), avg(A.Stages.ToArray(), e => e.Waiting), avg(B.Stages.ToArray(), e => e.Waiting) },
                new[] { T("whatif.tat"), avg(A.Stages.ToArray(), e => e.Turnaround), avg(B.Stages.ToArray(), e => e.Turnaround) },
                new[] { T("whatif.rt"), avg(A.Stages.ToArray(), e => e.Response), avg(B.Stages.ToArray(), e => e.Response) },
            };
            var fair = MissionAnalysis.FairComparison(A, B);
            rows.Add(new[] { T("whatif.fair", fair.Count), F1(fair.WaitA) + " / " + F1(fair.TurnaroundA) + " / " + F1(fair.ResponseA), F1(fair.WaitB) + " / " + F1(fair.TurnaroundB) + " / " + F1(fair.ResponseB) });
            for (int i = 0; i < rows.Count; i++)
            {
                bool main = i == 0, fairRow = i == rows.Count - 1;
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(c0, y, 1320, 40), fairRow ? new Color(0.08f, 0.18f, 0.13f, 0.95f) : th.Row);
                KsTheme.Text(new Rect(c0 + 14, y, 450, 40), rows[i][0], S.label, main || fairRow ? th.Text : th.Muted, main || fairRow, TextAnchor.MiddleLeft);
                if (i == 1) { KsGui.Stars(new Rect(c1, y, 3 * 28 + 2 * 6, 40), A.Stars, 3, 28, 6); KsGui.Stars(new Rect(c2, y, 3 * 28 + 2 * 6, 40), B.Stars, 3, 28, 6); }
                KsTheme.Text(new Rect(c1, y, 380, 40), rows[i][1], main ? S.title : S.label, th.Accent, true, TextAnchor.MiddleLeft);
                KsTheme.Text(new Rect(c2, y, 380, 40), rows[i][2], main ? S.title : S.label, th.Warning, true, TextAnchor.MiddleLeft);
                y += 44;
            }
            KsGui.Text(new Rect(c0, y + 8, 1320, b.yMax - y - 8), MissionAnalysis.FairNote, S.small, th.Muted, false, TextAnchor.UpperLeft, true);
        }
    }
}
