using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Stage analysis, the change(s) between stages, the next stages and the results (with "What if?").
    // Mission 1: 2 stages, ONE change. Mission 2: 4 waves, up to ChangesPerStage changes before each.
    // Every number shown comes from MissionSimulator / MissionAnalysis; this file only draws.
    public partial class KernelSiegeGame
    {
        MissionResult missionResult, whatIfResult;
        List<TowerPlacement> firstPlacements;
        // the towers of every stage played or chosen so far: [0] = the deployment, [i] = the towers of stage i
        readonly List<List<TowerPlacement>> stagePlacements = new List<List<TowerPlacement>>();
        // the change screen: new type per tower (key = its pad in the stage just played) and moves (old pad -> new pad)
        readonly SortedDictionary<int, SchedulingAlgorithm> pending = new SortedDictionary<int, SchedulingAlgorithm>();
        readonly SortedDictionary<int, int> pendingMove = new SortedDictionary<int, int>();
        int movingPad;                                   // the tower whose new pad is being chosen (0 = none)
        int whatIfOption = -1;
        int resultsTab;
        Vector2 reportScroll;

        bool MultiStage { get { return campaignMission != null && (campaignMission.Stages.Count > 2 || campaignMission.ChangesPerStage > 1); } }
        int NextStageIndex { get { return stageResult != null ? stageResult.StageIndex + 1 : 1; } }
        List<TowerPlacement> PlayedPlacements() { return stageResult.Placements.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList(); }
        SchedulingAlgorithm PlayedAlgorithm(int pad) { var p = stageResult.Placements.Find(x => x.Pad == pad); return p != null ? p.Algorithm : SchedulingAlgorithm.FCFS; }

        // The towers of the next stage as picked so far (played towers with the pending switches and moves).
        List<TowerPlacement> PendingPlacement()
        {
            var list = new List<TowerPlacement>();
            foreach (var p in stageResult.Placements)
            {
                SchedulingAlgorithm a; int to;
                list.Add(new TowerPlacement(pendingMove.TryGetValue(p.Pad, out to) ? to : p.Pad, pending.TryGetValue(p.Pad, out a) ? a : p.Algorithm));
            }
            list.Sort((x, y) => x.Pad.CompareTo(y.Pad));
            return list;
        }
        int PendingCount { get { return MissionSimulator.ChangedTowers(stageResult.Placements, PendingPlacement()); } }
        MissionResult RunPlayed() { return MissionSimulator.RunMissionPlacements(campaignMission, stagePlacements.Count > 0 ? stagePlacements : new List<List<TowerPlacement>> { firstPlacements }); }

        // ------------------------------------------------------------------ flow
        void ShowAnalysis()
        {
            if (stageResult.Defeated) { if (missionResult == null) missionResult = RunPlayed(); ShowResults(); return; }
            campaignPhase = CampaignPhase.Analysis; reportScroll = Vector2.zero; InvalidateBlur();
        }

        void ShowChange() { campaignPhase = CampaignPhase.Change; ClearPending(); QueueWeaponIntros(); OpenIntel(); }

        // Puts the map back to the towers of the stage just played.
        void ClearPending()
        {
            foreach (var kv in pendingMove) campaignMap.SetTower(kv.Value, null);
            foreach (var p in stageResult.Placements) campaignMap.SetTower(p.Pad, p.Algorithm);
            pending.Clear(); pendingMove.Clear(); movingPad = 0; campaignNotice = null;
        }

        void PreviewPending()
        {
            foreach (var kv in pendingMove) campaignMap.SetTower(kv.Key, null);
            foreach (var p in PendingPlacement()) campaignMap.SetTower(p.Pad, p.Algorithm);
        }

        // pad 0 = keep all. Picking the chosen option again undoes it. With ONE change allowed a new pick replaces the old one.
        void PickChange(int pad, SchedulingAlgorithm alg)
        {
            if (pad == 0) { ClearPending(); return; }
            SchedulingAlgorithm cur;
            if (pending.TryGetValue(pad, out cur) && cur == alg)
            {
                pending.Remove(pad); campaignNotice = null;
                int to; campaignMap.SetTower(pendingMove.TryGetValue(pad, out to) ? to : pad, PlayedAlgorithm(pad));
                return;
            }
            bool counted = pending.ContainsKey(pad) || pendingMove.ContainsKey(pad);
            if (!counted && PendingCount >= campaignMission.ChangesPerStage)
            {
                if (campaignMission.ChangesPerStage == 1) ClearPending();
                else { campaignNotice = T("change.limit", campaignMission.ChangesPerStage); return; }
            }
            if (alg == PlayedAlgorithm(pad)) pending.Remove(pad); else pending[pad] = alg;
            campaignNotice = null;
            PreviewPending();
            int at; PlaceFx(pendingMove.TryGetValue(pad, out at) ? at : pad);
        }

        // Mission 2: move the tower that stood on `pad` (in the stage just played) to the free pad `to` (to == pad: back).
        void PickMove(int pad, int to)
        {
            movingPad = 0;
            int was; bool moved = pendingMove.TryGetValue(pad, out was);
            if (moved) campaignMap.SetTower(was, null);
            if (to == pad) { pendingMove.Remove(pad); PreviewPending(); return; }
            bool counted = pending.ContainsKey(pad) || moved;
            if (!counted && PendingCount >= campaignMission.ChangesPerStage) { campaignNotice = T("change.limit", campaignMission.ChangesPerStage); PreviewPending(); return; }
            pendingMove[pad] = to; campaignNotice = null;
            PreviewPending();
            PlaceFx(to);
        }

        // Pads free for a move: no tower there after the pending changes.
        List<int> FreePads()
        {
            var used = new HashSet<int>(PendingPlacement().Select(p => p.Pad));
            return campaignMission.Pads.Select(p => p.Number).Where(n => !used.Contains(n)).ToList();
        }

        void StartNextStage()
        {
            int next = NextStageIndex;
            var chosen = PendingPlacement();
            if (stagePlacements.Count == 0) stagePlacements.Add(firstPlacements.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList());
            while (stagePlacements.Count > next) stagePlacements.RemoveAt(stagePlacements.Count - 1);
            while (stagePlacements.Count < next) stagePlacements.Add(stagePlacements[stagePlacements.Count - 1]);
            stagePlacements.Add(chosen);
            MissionResult run;
            try { run = MissionSimulator.RunMissionPlacements(campaignMission, stagePlacements); }
            catch (ArgumentException e) { stagePlacements.RemoveAt(stagePlacements.Count - 1); campaignNotice = e.Message; return; }
            campaignNotice = null; pending.Clear(); pendingMove.Clear(); movingPad = 0;
            missionResult = run;
            if (missionResult.Stages.Count <= next) { ShowResults(); return; }
            stageResult = missionResult.Stages[next];
            campaignPhase = CampaignPhase.Playing;
            KsAudio.Sfx("wave", 0.7f);
            playback.Speed = 1;
            playback.Begin(campaignMap, campaignMission, stageResult, missionResult.Stages[next - 1].CrystalsLeft, campaignAnimation, animationFull);
        }

        // Kept for the screenshot tour and old callers.
        void StartStage2() { StartNextStage(); }

        void ShowResults()
        {
            campaignPhase = CampaignPhase.Results; resultsTab = 0; whatIfOption = -1; whatIfResult = null; reportScroll = Vector2.zero; InvalidateBlur(); RecordMissionResult();
            if (missionResult != null && !missionResult.Defeated) KsAudio.Sfx("victory", 0.8f);
        }

        void RetryMission()
        {
            StopDefeat();
            playback.Stop();
            campaignMap.SetTowerDamage(0);
            campaignMap.SetCrystals(campaignMission.Crystals);
            campaignMap.ClearTowers();
            foreach (var p in firstPlacements) campaignMap.SetTower(p.Pad, p.Algorithm);
            campaignMap.ViewRotation = DeployRotation; campaignMap.Zoom = 1; campaignMap.Pan = Vector2.zero;
            missionResult = null; whatIfResult = null; stagePlacements.Clear(); pending.Clear(); pendingMove.Clear(); movingPad = 0;
            campaignPhase = CampaignPhase.Deploy;
        }

        // "Pad 2: Sentinel -> Sniper" (from = the tower before this change).
        string ChangeLabel(int pad, SchedulingAlgorithm from, SchedulingAlgorithm alg)
        {
            if (pad == 0) return T("change.keep");
            return T("change.label", pad, campaignMission.TowerType(from).Name, campaignMission.TowerType(alg).Name);
        }

        // The differences between two stages' towers: switches ("Pad 2: Sentinel -> Sniper") and moves ("Sniper: pad 2 -> pad 7").
        List<string> Differences(List<TowerPlacement> before, List<TowerPlacement> after)
        {
            var parts = new List<string>();
            var gone = before.Where(o => !after.Any(n => n.Pad == o.Pad)).OrderBy(o => o.Pad).ToList();
            var arrived = after.Where(n => !before.Any(o => o.Pad == n.Pad)).OrderBy(n => n.Pad).ToList();
            foreach (var n in after)
            {
                var o = before.Find(x => x.Pad == n.Pad);
                if (o != null && o.Algorithm != n.Algorithm) parts.Add(ChangeLabel(n.Pad, o.Algorithm, n.Algorithm));
            }
            for (int i = 0; i < Math.Min(gone.Count, arrived.Count); i++)
            {
                var o = gone[i]; var n = arrived[i];
                parts.Add(o.Algorithm == n.Algorithm ? T("change.move", campaignMission.TowerType(n.Algorithm).Name, o.Pad, n.Pad)
                                                     : T("change.moveSwitch", campaignMission.TowerType(o.Algorithm).Name, o.Pad, n.Pad, campaignMission.TowerType(n.Algorithm).Name));
            }
            return parts;
        }

        // The changes picked on the change screen, or "keep all".
        string PendingLabel()
        {
            var parts = Differences(PlayedPlacements(), PendingPlacement());
            return parts.Count == 0 ? T("change.keep") : string.Join(",  ", parts.ToArray());
        }

        // Every change made in the run, e.g. "Before wave 2: Pad 3 -> Finisher" (Mission 1: just the one change).
        string RunChangesLabel(IList<List<TowerPlacement>> placements)
        {
            var parts = new List<string>();
            for (int i = 1; i < placements.Count; i++)
                foreach (var one in Differences(placements[i - 1], placements[i]))
                    parts.Add(MultiStage ? T("change.before", i + 1, one) : one);
            return parts.Count == 0 ? T("change.keep") : string.Join(",  ", parts.ToArray());
        }

        // Short form for the option buttons: "Pad 2 -> Sniper".
        string ChangeShort(int pad, SchedulingAlgorithm alg)
        {
            return pad == 0 ? T("change.keep") : T("change.short", pad, campaignMission.TowerType(alg).Name);
        }

        // Every allowed single change before the next stage (pad 0 = keep all).
        List<KeyValuePair<int, SchedulingAlgorithm>> ChangeOptions()
        {
            var list = new List<KeyValuePair<int, SchedulingAlgorithm>> { new KeyValuePair<int, SchedulingAlgorithm>(0, SchedulingAlgorithm.FCFS) };
            int next = NextStageIndex;
            if (stageResult == null || next >= campaignMission.Stages.Count) return list;
            foreach (var p in stageResult.Placements)
                foreach (var a in campaignMission.Stages[next].AllowedTowers)
                    if (a != p.Algorithm) list.Add(new KeyValuePair<int, SchedulingAlgorithm>(p.Pad, a));
            return list;
        }

        // Tower types the next stage unlocks (not allowed in the stage just played).
        List<MissionTowerType> NewlyUnlocked()
        {
            int next = NextStageIndex; var m = campaignMission;
            if (stageResult == null || next >= m.Stages.Count) return new List<MissionTowerType>();
            return m.TowerTypes.Where(t => m.Stages[next].Allows(t.Algorithm) && !m.Stages[stageResult.StageIndex].Allows(t.Algorithm)).ToList();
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
                string[] v = { MissionAnalysis.TowerName(campaignMission, t.Pad, t.Algorithm) + " (" + TowerInfo.Tag(t.Algorithm) + ")", Mathf.RoundToInt((float)t.Utilization * 100) + "%", t.Completed.ToString(), F1(t.AverageQueue), t.MaxQueue.ToString(), sw.HasValue ? F1(sw.Value) : "-" };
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
            if (MultiStage) DrawCampaignTopBar(T("analysis.titleN", s.StageName.ToUpperInvariant()), T("analysis.subtitleN"));
            else DrawCampaignTopBar(T("analysis.title"), T("analysis.subtitle"));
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
            if (NextStageIndex < m.Stages.Count)
            {
                var st2 = m.Stages[NextStageIndex];
                KsTheme.Title(new Rect(rx, ry, rw, 34), T("analysis.next", st2.Name.ToUpperInvariant(), st2.Enemies.Count), S.label, th.Accent, TextAnchor.MiddleLeft, false);
                ry += 40;
                // one line of WAVE INTEL: roads used, enemies, crystals at risk
                KsTheme.Text(new Rect(rx, ry, rw, S.small * 1.3f), NextWaveText(), S.small, th.Crystal, true, TextAnchor.MiddleLeft);
                ry += S.small * 1.3f + 8;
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
                if (!string.IsNullOrEmpty(st2.Hint))
                {
                    string hint = MultiStage ? st2.Hint : T("briefing.stage2Hint");
                    float hh = KsGui.TextHeight(hint, rw, S.label) + 4;
                    KsTheme.Text(new Rect(rx, ry, rw, hh), hint, S.label, th.Warning, true, TextAnchor.UpperLeft, true); ry += hh + 6;
                }
                if (KsGui.Button(new Rect(rx, ry + 10, rw, 60), MultiStage ? T("analysis.toChanges", m.ChangesPerStage) : T("analysis.toChange"), th.Accent, true)) ShowChange();
            }

            float gy = Mathf.Max(y + 10, R.yMax - 64 - 37 * s.Placements.Count - 20);
            DrawGantt(new Rect(x, gy, R.width - 56, R.yMax - gy - 12), s, T("analysis.gantt"));
        }

        // ------------------------------------------------------------------ the one change
        void DrawChange()
        {
            if (WeaponIntroOpen) { DrawWeaponIntro(); return; }   // a newly unlocked tower is introduced first
            if (IntelShowing) { DrawWaveIntel(); return; }        // then the facts about the next wave
            if (MultiStage) { DrawChanges(); return; }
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
                SchedulingAlgorithm cur;
                bool sel = o.Key == 0 ? pending.Count == 0 : pending.TryGetValue(o.Key, out cur) && cur == o.Value;
                Color c = o.Key == 0 ? th.Accent : KsColors.Tower(o.Value);
                if (KsGui.Button(new Rect(r.x + 28 + i * (bw + 12), r.y + 94, bw, 60), ChangeShort(o.Key, o.Value), c, sel)) PickChange(o.Key, o.Value);
            }
            KsTheme.Text(new Rect(r.x + 28, r.y + 170, r.width - 400, 34), T("change.chosen", PendingLabel()), S.label, th.Accent, true, TextAnchor.MiddleLeft);
            if (campaignNotice != null) KsTheme.Text(new Rect(r.x + 28, r.y + 208, r.width - 400, 30), campaignNotice, S.small, th.Warning, true, TextAnchor.MiddleLeft);
            if (KsGui.Button(new Rect(r.xMax - 330, r.yMax - 84, 300, 64), T("change.start"), th.Success, true, size: 24)) StartStage2();
            if (KsGui.Button(new Rect(r.xMax - 330, r.y + 16, 300, 50), T("change.back"))) { ClearPending(); campaignPhase = CampaignPhase.Analysis; }
            IntelButton();
            DrawPadNumbers();
        }

        public const float ChangesPanelHeight = 480;

        // Several changes (Mission 2): one row per tower with a button per tower type the next wave allows, and MOVE
        // (pick a free pad). A switched or moved tower counts as one change.
        void DrawChanges()
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            float W = KsGui.W, H = KsGui.H;
            int next = NextStageIndex, K = m.ChangesPerStage;
            DrawCampaignTopBar(T("changes.title", K), T(m.AllowMoves ? "changes.subtitleMoves" : "changes.subtitle", K, m.Stages[next].Name));
            var r = new Rect(30, H - ChangesPanelHeight - 20, W - 60, ChangesPanelHeight);
            KsTheme.Panel(r, th.Accent, 0.4f);
            var fresh = NewlyUnlocked();
            string unlocked = fresh.Count == 0 ? T("changes.noneNew")
                : fresh.Count == 1 ? T("changes.unlocked", fresh[0].Name, fresh[0].Algorithm, fresh[0].Line)
                : T("changes.unlockedMany", string.Join(", ", fresh.Select(t => t.Name + " (" + TowerInfo.Tag(t.Algorithm) + ")").ToArray()));
            KsGui.Text(new Rect(r.x + 28, r.y + 12, r.width - 400, 60), unlocked, S.small, th.Text, true, TextAnchor.UpperLeft, true);
            var allowed = m.Stages[next].AllowedTowers;
            int rows = stageResult.Placements.Count;
            float y = r.y + 76, rowH = Mathf.Min(50, (r.height - 76 - 150 - (m.AllowMoves ? 50 : 0)) / Mathf.Max(1, rows));
            float labelW = 300, moveW = m.AllowMoves ? 170 : 0;
            float bw = Mathf.Min(230, (r.width - 56 - labelW - moveW - 400 - 12 * allowed.Count) / Mathf.Max(1, allowed.Count));
            foreach (var p in stageResult.Placements)
            {
                SchedulingAlgorithm chosen; bool changed = pending.TryGetValue(p.Pad, out chosen);
                int to; bool moved = pendingMove.TryGetValue(p.Pad, out to);
                var now = changed ? chosen : p.Algorithm;
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x + 24, y, labelW + 12 + allowed.Count * (bw + 12) + moveW, rowH - 6), movingPad == p.Pad ? new Color(th.Accent.r, th.Accent.g, th.Accent.b, 0.18f) : th.Row);
                string label = moved ? T("changes.padMoved", p.Pad, to, m.TowerType(now).Name) : T("changes.pad", p.Pad, m.TowerType(now).Name);
                KsTheme.Text(new Rect(r.x + 36, y, labelW, rowH - 6), label, S.label, KsColors.Tower(now), true, TextAnchor.MiddleLeft);
                for (int i = 0; i < allowed.Count; i++)
                {
                    var a = allowed[i];
                    var br = new Rect(r.x + 36 + labelW + i * (bw + 12), y + 3, bw, rowH - 12);
                    if (a == p.Algorithm)
                    {
                        // the type it had: "keep" (selected while this tower keeps its type)
                        if (KsGui.Button(br, T("changes.keepOne", m.TowerType(a).Name), KsColors.Tower(a), !changed) && changed) PickChange(p.Pad, chosen);
                        continue;
                    }
                    if (KsGui.Button(br, T("changes.to", m.TowerType(a).Name), KsColors.Tower(a), changed && chosen == a)) PickChange(p.Pad, a);
                }
                if (m.AllowMoves)
                {
                    var mr = new Rect(r.x + 36 + labelW + allowed.Count * (bw + 12), y + 3, moveW - 12, rowH - 12);
                    if (KsGui.Button(mr, moved ? T("changes.moved") : T("changes.move"), th.Accent, movingPad == p.Pad || moved)) movingPad = movingPad == p.Pad ? 0 : p.Pad;
                }
                y += rowH;
            }
            if (movingPad != 0)
            {
                // the free pads for the tower being moved, and "stay"
                var free = FreePads();
                KsTheme.Text(new Rect(r.x + 28, y + 4, 260, 40), T("changes.moveTo", movingPad), S.label, th.Accent, true, TextAnchor.MiddleLeft);
                float fx = r.x + 300;
                foreach (int f in free)
                {
                    if (KsGui.Button(new Rect(fx, y + 4, 110, 40), T("changes.padButton", f), th.Accent)) { PickMove(movingPad, f); break; }
                    fx += 120;
                }
                if (movingPad != 0 && KsGui.Button(new Rect(fx, y + 4, 150, 40), T("changes.stay"))) PickMove(movingPad, movingPad);
            }
            KsTheme.Text(new Rect(r.x + 28, r.yMax - 118, r.width - 400, 34), T("changes.count", PendingCount, K) + "   " + PendingLabel(), S.label, th.Accent, true, TextAnchor.MiddleLeft);
            if (campaignNotice != null) KsTheme.Text(new Rect(r.x + 28, r.yMax - 80, r.width - 400, 30), campaignNotice, S.small, th.Warning, true, TextAnchor.MiddleLeft);
            if (KsGui.Button(new Rect(r.xMax - 330, r.yMax - 84, 300, 64), T("changes.start", next + 1), th.Success, true, size: 24)) StartNextStage();
            if (KsGui.Button(new Rect(r.xMax - 330, r.y + 16, 300, 50), T("change.back"))) { ClearPending(); campaignPhase = CampaignPhase.Analysis; }
            if (KsGui.Button(new Rect(r.xMax - 330, r.y + 78, 300, 50), T("change.keep"), th.Accent, PendingCount == 0)) PickChange(0, SchedulingAlgorithm.FCFS);
            IntelButton();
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
            Label(new Rect(b.x + 920, b.y, 560, 28), MultiStage ? T("results.changes") : T("results.change"));
            string changes = res.Stages.Count > 1 ? RunChangesLabel(res.Stages.Select(st => st.Placements).ToList()) : T("results.notReached");
            KsGui.Text(new Rect(b.x + 920, b.y + 32, b.xMax - b.x - 920, 92), changes, MultiStage ? S.small : S.label, th.Text, true, TextAnchor.UpperLeft, true);

            float y = b.y + 136;
            Label(new Rect(b.x, y, b.width, 28), T("results.perTower"));
            y += 32;
            if (MultiStage)
            {
                if (m.BestStolen >= 0) KsTheme.Text(new Rect(b.x + 540, b.y + 116, 380, 24), T("results.bestPossible", m.BestStolen), S.small, th.Muted, false, TextAnchor.MiddleLeft);
                y = DrawPerTowerStages(b, y);
            }
            else
            {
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
            }
            y += 16;
            var missedList = res.Stages.SelectMany(s => s.Enemies.Where(e => e.Missed).Select(e => T("results.missedItem", e.Id, T("enemy." + e.Type + ".name"), s.StageIndex + 1, e.MissedTurn))).ToList();
            Label(new Rect(b.x, y, b.width, 28), T("results.missedTitle"));
            y += 32;
            string ml = missedList.Count == 0 ? T("results.noneMissed") : string.Join(",   ", missedList.ToArray());
            KsGui.Text(new Rect(b.x, y, b.width, b.yMax - y), ml, S.small, missedList.Count == 0 ? th.Success : th.Warning, false, TextAnchor.UpperLeft, true);
        }

        static string Pct(double u) { return Mathf.RoundToInt((float)u * 100) + "%"; }

        // Mission 2: one column per wave (tower type that wave, completed), then the throughput.
        float DrawPerTowerStages(Rect b, float y)
        {
            var res = missionResult; var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            int n = m.Stages.Count;
            float first = 300, cw = Mathf.Min(260, (b.width - first - 180) / n);
            Label(new Rect(b.x + 8, y, first, 28), T("table.tower"));
            for (int s = 0; s < n; s++) Label(new Rect(b.x + 8 + first + s * cw, y, cw, 28), T("results.waveDone", s + 1));
            Label(new Rect(b.x + 8 + first + n * cw, y, 180, 28), T("results.throughput"));
            y += 30;
            // one row per pad that held a tower in any wave (towers may move in Mission 2)
            foreach (int pad in res.Stages.SelectMany(st => st.Placements.Select(p => p.Pad)).Distinct().OrderBy(x => x))
            {
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(b.x, y, first + n * cw + 180, 36), th.Row);
                KsTheme.Text(new Rect(b.x + 8, y, first, 36), T("changes.padButton", pad), S.label, th.Text, true, TextAnchor.MiddleLeft);
                TowerMetrics last = null;
                for (int s = 0; s < n; s++)
                {
                    var t = s < res.Stages.Count ? res.Stages[s].Tower(pad) : null;
                    if (t == null) { KsTheme.Text(new Rect(b.x + 8 + first + s * cw, y, cw, 36), "-", S.label, th.Muted, false, TextAnchor.MiddleLeft); continue; }
                    last = t;
                    KsTheme.Text(new Rect(b.x + 8 + first + s * cw, y, cw, 36), m.TowerType(t.Algorithm).Name + " · " + t.Completed, S.label, KsColors.Tower(t.Algorithm), true, TextAnchor.MiddleLeft);
                }
                KsTheme.Text(new Rect(b.x + 8 + first + n * cw, y, 180, 36), last != null ? last.CompletedTotal.ToString() : "-", S.label, th.Text, true, TextAnchor.MiddleLeft);
                y += 40;
            }
            return y;
        }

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

        static string PlacementKey(IList<List<TowerPlacement>> runs)
        {
            // trailing stages equal to the one before change nothing: drop them
            var l = runs.Select(r => string.Join(",", r.OrderBy(p => p.Pad).Select(p => p.Pad + ":" + p.Algorithm).ToArray())).ToList();
            while (l.Count > 1 && l[l.Count - 1] == l[l.Count - 2]) l.RemoveAt(l.Count - 1);
            return string.Join("|", l.ToArray());
        }

        // The towers of each stage in the run shown on the results.
        List<List<TowerPlacement>> RunPlacements() { return missionResult.Stages.Select(st => st.Placements.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList()).ToList(); }

        // Mission 1: every single change before Stage 2. Mission 2: no changes at all, or your run without the changes before one wave.
        List<KeyValuePair<string, List<List<TowerPlacement>>>> WhatIfOptions()
        {
            var list = new List<KeyValuePair<string, List<List<TowerPlacement>>>>();
            var m = campaignMission;
            var first = firstPlacements.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList();
            if (!MultiStage)
            {
                if (m.Stages.Count < 2) return list;
                list.Add(new KeyValuePair<string, List<List<TowerPlacement>>>(T("change.keep"), new List<List<TowerPlacement>> { first, first }));
                foreach (var p in firstPlacements)
                    foreach (var a in m.Stages[1].AllowedTowers)
                        if (a != p.Algorithm)
                        {
                            var changed = first.Select(x => new TowerPlacement(x.Pad, x.Pad == p.Pad ? a : x.Algorithm)).ToList();
                            list.Add(new KeyValuePair<string, List<List<TowerPlacement>>>(ChangeShort(p.Pad, a), new List<List<TowerPlacement>> { first, changed }));
                        }
                return list;
            }
            list.Add(new KeyValuePair<string, List<List<TowerPlacement>>>(T("whatif.noChanges"), new List<List<TowerPlacement>> { first }));
            // your run, but the towers of wave k stay as they were in wave k - 1 (every later wave keeps its own towers if that is still a legal step)
            var mine = RunPlacements();
            for (int k = 1; k < mine.Count; k++)
            {
                if (PlacementKey(new List<List<TowerPlacement>> { mine[k - 1], mine[k] }) == PlacementKey(new List<List<TowerPlacement>> { mine[k - 1] })) continue;
                var alt = mine.Select((r, i) => i == k ? mine[k - 1] : r).ToList();
                bool legal = true;
                for (int i = 1; i < alt.Count && legal; i++) { try { MissionSimulator.ValidateChange(m, alt[i - 1], alt[i], i); } catch (ArgumentException) { legal = false; } }
                if (legal) list.Add(new KeyValuePair<string, List<List<TowerPlacement>>>(T("whatif.skipWave", k + 1), alt));
            }
            return list;
        }

        void DrawWhatIf(Rect b)
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            var opts = WhatIfOptions();
            string myKey = PlacementKey(RunPlacements());
            KsTheme.Text(new Rect(b.x, b.y, b.width, 30), MultiStage ? T("whatif.introN") : T("whatif.intro"), S.small, th.Text, false, TextAnchor.MiddleLeft);
            float bw = Mathf.Min(340, (b.width - 12 * opts.Count) / Mathf.Max(1, opts.Count));
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                bool mine = PlacementKey(o.Value) == myKey;
                if (KsGui.Button(new Rect(b.x + i * (bw + 12), b.y + 40, bw, 56), o.Key + (mine ? " " + T("whatif.yours") : ""), th.Accent, whatIfOption == i, !mine))
                {
                    whatIfOption = i;
                    whatIfResult = MissionSimulator.RunMissionPlacements(m, o.Value);
                }
            }
            if (whatIfResult == null || whatIfOption < 0 || whatIfOption >= opts.Count) { KsTheme.Text(new Rect(b.x, b.y + 116, b.width, 34), T("whatif.pick"), S.label, th.Muted); return; }

            var A = missionResult; var B = whatIfResult;
            float y = b.y + 116, c0 = b.x, c1 = b.x + 470, c2 = b.x + 870;
            KsTheme.Text(new Rect(c1, y, 390, 32), T("whatif.yourRun", MultiStage ? T("whatif.yourChanges") : RunChangesLabel(RunPlacements())), S.small, th.Accent, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(c2, y, 520, 32), T("whatif.whatIf", opts[whatIfOption].Key), S.small, th.Warning, true, TextAnchor.MiddleLeft);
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
