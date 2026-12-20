using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // WAVE INTEL between waves: what the next wave brings, on which road, when, how strong and how valuable.
    // Facts from the mission data only (WaveIntel): no advice, no placement, no simulated result. Opens with the
    // Changes phase (after the new-weapon card); PLAN CHANGES, the INTEL button and the I key switch between the two.
    // Every string and position is made once per wave and screen size (IntelView), so OnGUI does not allocate.
    public partial class KernelSiegeGame
    {
        bool intelOpen;
        WaveIntel intelCache; MissionDefinition intelCacheMission; int intelCacheStage = -1;
        IntelView intelView;

        public sealed class IntelView
        {
            public WaveIntel Wave; public float W, H; public WaveIntelLayout L;
            public string Title, Workload, Hint, Subtitle, Keys, Plan, ChangedLabel, Changed, NextWave;
            public int WorkloadSize, HintSize, TotalsSize, ChangedSize;
            public string[] Totals = new string[3]; public float[] TotalsW = new float[3]; public Color RiskColor;
            public string[] RoadName, RoadLength, RoadSpawns, RoadRisk, RoadArrival, Badge;
            public float[] BadgeW;
            public string[][] RoadCounts;
            public WaveIntelTimeline.Result[] Lanes;
            public string[][] IconCounts;
            public int[] Ticks; public string[] TickLabels;
            public int[] GateCounts;
            public string[] CardLine; public int[] CardLineSize;
        }

        bool IntelShowing { get { return campaignPhase == CampaignPhase.Change && intelOpen && !WeaponIntroOpen && stageResult != null && NextStageIndex < campaignMission.Stages.Count; } }

        // The facts about a stage, made once per mission and stage.
        WaveIntel IntelFor(int stage)
        {
            if (intelCache == null || intelCacheMission != campaignMission || intelCacheStage != stage)
            {
                intelCache = WaveIntel.For(campaignMission, stage, campaignTheme.Intel.busyTurns);
                intelCacheMission = campaignMission; intelCacheStage = stage; intelView = null;
            }
            return intelCache;
        }

        // Called when the Changes phase opens: the intel panel comes first (after any new-weapon card).
        void OpenIntel()
        {
            intelOpen = NextStageIndex < campaignMission.Stages.Count;
            if (intelOpen) IntelFor(NextStageIndex);
        }

        // I = switch between WAVE INTEL and the changes (the pending changes stay as they are).
        bool IntelKeys(UnityEngine.InputSystem.Keyboard k)
        {
            if (k == null || campaignPhase != CampaignPhase.Change || WeaponIntroOpen || !k.iKey.wasPressedThisFrame) return false;
            if (NextStageIndex >= campaignMission.Stages.Count) return false;
            intelOpen = !intelOpen; movingPad = 0;
            return true;
        }

        // The gates on the map while the intel panel is open (every frame; the map only changes on a switch).
        void UpdateIntelMap()
        {
            if (campaignMap == null || campaignTheme == null) return;
            if (!IntelShowing) { campaignMap.ShowGateIntel(null, Color.clear); return; }
            var v = IntelViewFor(KsGui.W, KsGui.H);
            campaignMap.ShowGateIntel(v.GateCounts, campaignTheme.Accent);
        }

        Rect IntelFocus(float w, float h)
        {
            var f = IntelViewFor(w, h).L.MapFocus;
            return Rect.MinMaxRect(f.xMin / w, 1 - f.yMax / h, f.xMax / w, 1 - f.yMin / h);
        }

        // The "NEXT WAVE" line on the Analysis screen: roads used, enemies, crystals at risk.
        public static string NextWaveLine(CampaignTheme th, WaveIntel w)
        {
            var used = w.UsedRoads.Select(r => r.Id).ToArray();
            return th.T(used.Length == 1 ? "analysis.nextWaveOne" : "analysis.nextWave", string.Join(", ", used), w.EnemyCount, w.AtRisk);
        }

        // The analysis screen's right column width (the NEXT WAVE line is drawn there).
        public static float AnalysisRightWidth(float W)
        {
            float rx = 30 + 28 + (W - 60) * 0.64f + 34;
            return 30 + (W - 60) - rx - 28;
        }

        string NextWaveText()
        {
            var w = IntelFor(NextStageIndex);
            var v = intelView;
            if (v != null && v.Wave == w && v.NextWave != null) return v.NextWave;
            string s = NextWaveLine(campaignTheme, w);
            if (v != null && v.Wave == w) v.NextWave = s;
            return s;
        }

        // ------------------------------------------------------------------ the strings and positions of one wave
        IntelView IntelViewFor(float W, float H)
        {
            var w = IntelFor(NextStageIndex);
            if (intelView != null && intelView.Wave == w && intelView.W == W && intelView.H == H) return intelView;
            string target = TargetName(campaignTheme, campaignMap != null ? campaignMap.TargetModel : null);
            intelView = BuildIntelView(campaignTheme, w, W, H, stageResult != null ? stageResult.CrystalsLeft : campaignMission.Crystals, MultiStage, target);
            return intelView;
        }

        // What the target is called: the Crystal Tower (Mission 1) or the Core.
        public static string TargetName(CampaignTheme th, string targetModel)
        {
            return th.T(string.IsNullOrEmpty(targetModel) || targetModel == "DataVault" ? "intel.targetTower" : "intel.targetCore");
        }

        public static IntelView BuildIntelView(CampaignTheme th, WaveIntel w, float W, float H, int crystalsLeft, bool multiStage, string target)
        {
            var S = th.Sizes; var I = th.Intel;
            var v = new IntelView { Wave = w, W = W, H = H };
            var L = v.L = WaveIntelLayout.Compute(W, H, w.Roads.Count, w.Types.Count, S, I);
            var body = th.BodyFont; var bold = th.BoldFont;
            v.Title = th.T("intel.wave", w.Name.ToUpperInvariant(), w.EnemyCount);
            v.Subtitle = th.T("intel.subtitle");
            v.Workload = w.Workload ?? "";
            v.Hint = multiStage ? (w.Hint ?? "") : th.T("briefing.stage2Hint");
            v.WorkloadSize = WaveIntelLayout.Fit(body, v.Workload, L.Workload, S.body, S.minText);
            v.HintSize = WaveIntelLayout.Fit(bold, v.Hint, L.Hint, S.label, S.minText);
            v.Keys = th.T("intel.keys"); v.Plan = th.T("intel.plan");

            // totals: enemies and HP, crystals at risk against what the Core holds now (red when it could all go), busiest moment
            v.Totals[0] = th.T("intel.totals", w.EnemyCount, w.TotalHP);
            v.Totals[1] = th.T("intel.risk", w.AtRisk, crystalsLeft, target);
            v.Totals[2] = th.T("intel.busy", w.BusyStart, w.BusyEnd, w.BusyCount);
            v.RiskColor = w.AtRisk >= crystalsLeft ? th.Danger : th.Crystal;
            v.TotalsSize = TotalsSize(bold, v.Totals, L.Totals.width, S.label, S.minText);
            for (int i = 0; i < 3; i++) v.TotalsW[i] = KsMenuGfx.TextWidth(bold, v.Totals[i], v.TotalsSize);

            // what changed
            v.ChangedLabel = th.T("intel.changedLabel");
            string enemies = w.NewTypes.Count == 0 ? th.T("intel.none") : string.Join(", ", w.NewTypes.Select(t => th.T("enemy." + t + ".name")).ToArray());
            string towers = w.NewTowers.Count == 0 ? th.T("intel.none") : string.Join(", ", w.NewTowers.Select(t => t.Name + " (" + TowerInfo.Tag(t.Algorithm) + ")").ToArray());
            v.Changed = w.NewTypes.Count == 0 && w.NewTowers.Count == 0 ? th.T("intel.nothingNew") : th.T("intel.changed", enemies, towers);
            v.ChangedSize = WaveIntelLayout.Fit(body, v.Changed, L.Changed, S.label, S.minText);

            // one row per road
            int n = w.Roads.Count;
            v.RoadName = new string[n]; v.RoadLength = new string[n]; v.RoadSpawns = new string[n]; v.RoadRisk = new string[n]; v.RoadArrival = new string[n];
            v.RoadCounts = new string[n][]; v.Lanes = new WaveIntelTimeline.Result[n]; v.IconCounts = new string[n][];
            v.Badge = new string[n]; v.BadgeW = new float[n]; v.GateCounts = new int[n];
            for (int i = 0; i < n; i++)
            {
                var r = w.Roads[i]; var R = L.Rows[i];
                v.RoadName[i] = r.Id;
                v.RoadLength[i] = th.T("intel.tiles", r.Length);
                v.RoadSpawns[i] = r.Used ? th.T("intel.spawns", r.FirstSpawn, r.LastSpawn) : "";
                v.RoadRisk[i] = th.T("intel.roadRisk", r.AtRisk);
                v.RoadArrival[i] = r.Used ? th.T("intel.arrival", r.FirstArrival, target) : th.T("intel.noEnemies");
                v.RoadCounts[i] = r.Counts.Select(kv => "x" + kv.Value).ToArray();
                v.Lanes[i] = WaveIntelTimeline.Layout(r, w.TimelineEnd, R.Timeline.width, R.Timeline.height, I.iconMax, I.iconMin, I.iconGap);
                v.IconCounts[i] = v.Lanes[i].Icons.Select(c => c.Count > 1 ? "x" + c.Count : null).ToArray();
                v.GateCounts[i] = r.Enemies.Count;
                v.Badge[i] = th.T("intel.gate", r.Id, r.Enemies.Count);
                v.BadgeW[i] = KsTheme.TitleWidth(th, v.Badge[i], S.label) + 28;
            }
            // axis ticks every 5 or 10 turns
            int step = w.TimelineEnd > 50 ? 10 : 5;
            v.Ticks = Enumerable.Range(0, w.TimelineEnd / step + 1).Select(t => t * step).ToArray();
            v.TickLabels = v.Ticks.Select(t => t.ToString()).ToArray();

            // enemy cards: priority (crystals carried) and what it steals if it gets through
            v.CardLine = new string[w.Types.Count]; v.CardLineSize = new int[w.Types.Count];
            for (int i = 0; i < w.Types.Count; i++)
            {
                var t = w.Types[i];
                v.CardLine[i] = th.T("intel.cardLine", t.Crystals, t.Steal);
                v.CardLineSize[i] = WaveIntelLayout.Fit(body, v.CardLine[i], BriefingLayout.PartsOf(L.Cards[i], S).Line, S.body, S.minText);
            }
            return v;
        }

        // The largest size (max .. min) at which the three totals fit side by side with two gaps.
        public static int TotalsSize(Font font, string[] parts, float width, int max, int min)
        {
            for (int size = max; size > min; size--)
            {
                float sum = 0; foreach (var p in parts) sum += KsMenuGfx.TextWidth(font, p, size);
                if (sum + 2 * size * 1.5f <= width) return size;
            }
            return min;
        }

        // ------------------------------------------------------------------ drawing
        // The INTEL button on the changes screens: in the top bar, left of the menu button.
        public static Rect IntelButtonRect(float W) { return new Rect(W - 24 - 150 - 16 - 240, 24, 240, 48); }

        void IntelButton()
        {
            if (KsGui.Button(IntelButtonRect(KsGui.W), T("intel.open"), campaignTheme.Accent)) { intelOpen = true; movingPad = 0; }
        }

        void DrawWaveIntel()
        {
            var th = campaignTheme; var S = th.Sizes; var I = th.Intel;
            float W = KsGui.W, H = KsGui.H;
            var v = IntelViewFor(W, H); var w = v.Wave; var L = v.L;
            bool repaint = Event.current.type == EventType.Repaint;
            DrawCampaignTopBar(T("intel.title"), v.Subtitle);
            KsTheme.Panel(L.Panel, th.Accent, 0.35f);

            // header
            KsTheme.Title(L.Title, v.Title, S.title, th.Accent, TextAnchor.MiddleLeft, false);
            KsTheme.Text(L.Workload, v.Workload, v.WorkloadSize, th.Text, false, TextAnchor.UpperLeft, true);
            KsTheme.Text(L.Hint, v.Hint, v.HintSize, th.Warning, true, TextAnchor.MiddleLeft);

            // roads
            for (int i = 0; i < w.Roads.Count; i++) DrawIntelRoad(v, i, repaint);

            // totals
            float tx = L.Totals.x, gapW = v.TotalsSize * 1.5f;
            KsTheme.Text(new Rect(tx, L.Totals.y, v.TotalsW[0] + 4, L.Totals.height), v.Totals[0], v.TotalsSize, th.Text, true, TextAnchor.MiddleLeft);
            tx += v.TotalsW[0] + gapW;
            KsTheme.Text(new Rect(tx, L.Totals.y, v.TotalsW[1] + 4, L.Totals.height), v.Totals[1], v.TotalsSize, v.RiskColor, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(L.Totals.xMax - v.TotalsW[2] - 4, L.Totals.y, v.TotalsW[2] + 4, L.Totals.height), v.Totals[2], v.TotalsSize, th.Warning, true, TextAnchor.MiddleRight);

            // enemy cards
            for (int i = 0; i < w.Types.Count; i++)
            {
                var t = w.Types[i];
                DrawEnemyCard(L.Cards[i], t.Type, t.HP, t.Speed, t.Crystals, t.Count, v.CardLine[i], v.CardLineSize[i], t.New ? th.Warning : (Color?)null);
            }

            // what changed
            KsTheme.Panel(L.ChangedBox, th.Accent, 0.25f, null, null, true);
            KsTheme.Title(L.ChangedTitle, v.ChangedLabel, S.label, th.Accent, TextAnchor.MiddleLeft, false);
            KsTheme.Text(L.Changed, v.Changed, v.ChangedSize, th.Text, false, TextAnchor.UpperLeft, true);

            // the map side: a count above every gate in use, the key hint and the button
            DrawGateBadges(v);
            KsTheme.Text(L.KeyHint, v.Keys, S.small, th.Muted, false, TextAnchor.MiddleCenter);
            if (KsGui.Button(L.Plan, v.Plan, th.Success, true, size: 24)) { intelOpen = false; campaignNotice = null; }
        }

        void DrawIntelRoad(IntelView v, int i, bool repaint)
        {
            var th = campaignTheme; var S = th.Sizes; var I = th.Intel;
            var w = v.Wave; var r = w.Roads[i]; var R = v.L.Rows[i];
            if (repaint) KsGui.Fill(R.Row, th.Row);
            KsTheme.Title(R.Name, v.RoadName[i], S.bigTitle, r.Used ? th.Accent : th.Dim, TextAnchor.MiddleLeft, false);
            KsTheme.Text(R.Length, v.RoadLength[i], S.small, th.Muted, false, TextAnchor.MiddleLeft);
            KsTheme.Text(R.Spawns, v.RoadSpawns[i], S.small, th.Muted, false, TextAnchor.MiddleLeft);
            if (!r.Used)
            {
                KsTheme.Text(R.Timeline, v.RoadArrival[i], S.label, th.Dim, true, TextAnchor.MiddleCenter);
                return;
            }
            var lanes = v.Lanes[i]; float size = lanes.Size, tl = R.Timeline.x, tw = R.Timeline.width;
            int end = w.TimelineEnd;
            if (repaint)
            {
                // the busiest window, the base line and the ticks
                float bx0 = tl + WaveIntelTimeline.XOf(w.BusyStart, end, tw, size), bx1 = tl + Mathf.Min(tw, WaveIntelTimeline.XOf(Mathf.Min(w.BusyEnd, end), end, tw, size) + size);
                KsGui.Fill(Rect.MinMaxRect(bx0, R.Timeline.y, bx1, R.Timeline.yMax), new Color(th.Warning.r, th.Warning.g, th.Warning.b, 0.08f));
                KsGui.Fill(new Rect(tl, R.Timeline.yMax, tw, 2), th.Dim);
                for (int k = 0; k < v.Ticks.Length; k++)
                    KsGui.Fill(new Rect(tl + WaveIntelTimeline.XOf(v.Ticks[k], end, tw, size) + size / 2 - 1, R.Timeline.yMax - 6, 2, 8), th.Dim);
                // the first possible arrival at the Core
                float ax = tl + WaveIntelTimeline.XOf(r.FirstArrival, end, tw, size) + size / 2;
                KsGui.Fill(new Rect(ax - 1.5f, R.Timeline.y, 3, R.Timeline.height), th.Danger);
            }
            for (int k = 0; k < v.Ticks.Length; k++)
            {
                float x = tl + WaveIntelTimeline.XOf(v.Ticks[k], end, tw, size) + size / 2;
                var lr = new Rect(Mathf.Clamp(x - 30, tl, R.Axis.xMax - 60), R.Axis.y, 60, R.Axis.height);
                KsTheme.Text(lr, v.TickLabels[k], S.minText, th.Dim, false, x - 30 < tl ? TextAnchor.MiddleLeft : x + 30 > R.Axis.xMax ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter);
            }
            var icons = lanes.Icons;
            for (int k = 0; k < icons.Length; k++)
            {
                var c = icons[k];
                var ir = new Rect(tl + c.X, R.Timeline.y + c.Y, c.Size, c.Size);
                if (repaint) KsGui.Fill(ir, new Color(0, 0, 0, 0.35f));
                DrawIcon(ir, EnemyIconTex(c.Type), Color.white);
                int gems = Mathf.Min(c.Crystals, (int)(c.Size / I.gemSize));
                for (int g = 0; g < gems; g++) KsGui.Icon(new Rect(ir.xMax - (g + 1) * I.gemSize, ir.y, I.gemSize, I.gemSize), KsIcon.Gem, th.Crystal);
                var count = v.IconCounts[i][k];
                if (count != null) KsTheme.Text(ir, count, S.minText, th.Text, true, TextAnchor.LowerRight);
            }

            // right: counts per type, crystals at risk, first arrival
            float cx = R.Counts.x, slot = Mathf.Min(70, R.Counts.width / Mathf.Max(1, r.Counts.Count));
            float ic = Mathf.Min(R.Counts.height, 30);
            for (int k = 0; k < r.Counts.Count; k++)
            {
                DrawIcon(new Rect(cx, R.Counts.y + (R.Counts.height - ic) / 2, ic, ic), EnemyIconTex(r.Counts[k].Key), Color.white);
                KsTheme.Text(new Rect(cx + ic + 2, R.Counts.y, slot - ic - 2, R.Counts.height), v.RoadCounts[i][k], S.label, th.Text, true, TextAnchor.MiddleLeft);
                cx += slot;
            }
            KsTheme.Text(R.Risk, v.RoadRisk[i], S.label, th.Crystal, true, TextAnchor.MiddleLeft);
            KsTheme.Text(R.Arrival, v.RoadArrival[i], S.label, th.Danger, true, TextAnchor.MiddleLeft);
        }

        void DrawGateBadges(IntelView v)
        {
            if (campaignMap == null || campaignMap.Camera == null) return;
            var th = campaignTheme; var S = th.Sizes; var L = v.L;
            float scale = Mathf.Max(0.01f, KsGui.Scale), h = th.Intel.gateBadgeHeight;
            for (int i = 0; i < v.GateCounts.Length; i++)
            {
                Vector3 top;
                if (v.GateCounts[i] <= 0 || !campaignMap.GateTop(i, out top)) continue;
                var sp = campaignMap.Camera.WorldToScreenPoint(top);
                if (sp.z <= 0) continue;
                float gx = sp.x / scale, gy = (Screen.height - sp.y) / scale, bw = v.BadgeW[i];
                var br = new Rect(Mathf.Clamp(gx - bw / 2, L.MapArea.x, L.MapArea.xMax - bw), Mathf.Clamp(gy - h - 10, L.MapArea.y, L.MapArea.yMax - h), bw, h);
                KsTheme.Panel(br, th.Accent, 0.6f, null, null, true);
                KsTheme.Title(br, v.Badge[i], S.label, th.Accent, TextAnchor.MiddleCenter, false);
            }
        }
    }
}
