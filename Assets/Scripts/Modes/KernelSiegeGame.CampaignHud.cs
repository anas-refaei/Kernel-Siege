using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Phase 4: the full stage HUD. Every number comes from MissionHud, which only reads the simulation
    // records of the turn being played; the HUD itself decides nothing.
    //   top bar: "Mission 1 - Stage N/2", enemies left, 10 crystal icons, the clock, playback controls
    //   right: enemies left per type and the "arriving next" strip      bottom: tower cards, live Gantt
    //   left: the selected tower's ready queue      top centre: toast hints      hover: enemy / tower info
    //   H hides the panels, G folds the Gantt.
    public partial class KernelSiegeGame
    {
        MissionHud hud;
        int hudPad, hudRangePad;            // selected tower (0 = none); pad whose range the map shows
        bool hudHidden, ganttOpen = true, ganttFollow = true;
        int ganttFirst;                     // first turn shown when the Gantt is scrolled back
        int toastTurn = -1;
        readonly List<KeyValuePair<MissionHud.Toast, float>> liveToasts = new List<KeyValuePair<MissionHud.Toast, float>>();
        readonly List<KeyValuePair<int, Vector3>> hudEnemies = new List<KeyValuePair<int, Vector3>>();
        CampaignHudLayout hudLayout;
        Vector2 hudPressAt; bool hudPressed;

        MissionHud Hud
        {
            get
            {
                if (hud == null || hud.Stage != stageResult)
                {
                    hud = new MissionHud(campaignMission, stageResult);
                    hudPad = 0; ganttFollow = true; ganttFirst = 0; toastTurn = -1; liveToasts.Clear();
                }
                return hud;
            }
        }

        CampaignHudLayout HudLayout()
        {
            return hudLayout = CampaignHudLayout.Compute(KsGui.W, KsGui.H, Hud.Pads.Count, ganttOpen, hudHidden, hudPad > 0);
        }

        // Map framing while a stage plays: above the cards and Gantt, left of the enemy bar.
        Rect PlayingFocus(float w, float h)
        {
            var L = hudLayout ?? (stageResult != null ? HudLayout() : null);
            float bottom = L != null ? (L.BottomHeight + 8) / h : (ControlBar + 8) / h;
            float right = L != null ? 1 - (L.RightWidth + 8) / w : 0.98f;
            return Rect.MinMaxRect(0.02f, bottom, Mathf.Max(0.5f, right), 1 - (TopBar + 16) / h);
        }

        bool OverHud(Vector2 screenPixels)
        {
            var p = new Vector2(screenPixels.x, Screen.height - screenPixels.y) / Mathf.Max(0.3f, KsGui.Scale);
            return hudLayout != null && hudLayout.Blocks(p);
        }

        // ------------------------------------------------------------------ per frame (from PlaybackInput)
        void HudInput(UnityEngine.InputSystem.Keyboard k, UnityEngine.InputSystem.Mouse mouse, bool overMap)
        {
            var h = Hud;
            if (k != null)
            {
                if (k.hKey.wasPressedThisFrame) hudHidden = !hudHidden;
                if (k.gKey.wasPressedThisFrame) ganttOpen = !ganttOpen;
            }
            UpdateToasts(h);
            if (mouse == null) return;
            // a click (not a drag) on a tower on the map selects it
            var pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame) { hudPressed = overMap; hudPressAt = pos; }
            if (mouse.leftButton.wasReleasedThisFrame && hudPressed)
            {
                hudPressed = false;
                if ((pos - hudPressAt).magnitude < 8)
                {
                    int pad = HudPadAt(new Vector2(pos.x, Screen.height - pos.y));
                    if (pad > 0) hudPad = hudPad == pad ? 0 : pad;
                }
            }
        }

        // The tower pad under a screen point (pixels, y down), 0 = none.
        int HudPadAt(Vector2 screen)
        {
            int best = 0; float bestD = float.MaxValue;
            foreach (int pad in Hud.Pads)
            {
                Vector2 c, e;
                var a = campaignMap.PadAnchor(pad);
                if (!campaignMap.ScreenPoint(a + Vector3.up * 0.4f, out c)) continue;
                if (!campaignMap.ScreenPoint(a + campaignMap.Camera.transform.right * campaignMap.PadRadius(pad), out e)) continue;
                float r = Mathf.Max(18 * KsGui.Scale, (e - c).magnitude * 1.25f), d = (screen - c).magnitude;
                if (d < r && d < bestD) { best = pad; bestD = d; }
            }
            return best;
        }

        // New toasts when the playback reaches their turn; a jump back (replay) starts over.
        void UpdateToasts(MissionHud h)
        {
            int k = playback.TurnIndex;
            if (k < toastTurn) { liveToasts.Clear(); toastTurn = -1; }
            if (k > toastTurn)
            {
                foreach (var t in h.ToastsBetween(toastTurn, k)) liveToasts.Add(new KeyValuePair<MissionHud.Toast, float>(t, Time.unscaledTime));
                toastTurn = k;
            }
            float life = ToastSeconds;
            liveToasts.RemoveAll(t => Time.unscaledTime - t.Value > life);
            while (liveToasts.Count > CampaignHudLayout.MaxToasts) liveToasts.RemoveAt(0);
        }

        float ToastSeconds { get { return campaignMission.Presentation != null ? campaignMission.Presentation.ToastSeconds : 3.5f; } }

        void SyncHudRange(bool playing)
        {
            int want = playing ? hudPad : 0;
            if (want == hudRangePad) return;
            hudRangePad = want;
            campaignMap.ShowRange(want, want > 0 ? KsColors.Tower(Hud.Algorithm(want)) : Color.clear);
        }

        // ------------------------------------------------------------------ drawing
        void DrawStageHud()
        {
            if (defeat != null && defeat.Playing) { if (Event.current.type == EventType.Repaint) SyncHudRange(false); DrawDefeat(); return; }
            var h = Hud; var p = playback;
            int k = p.TurnIndex; bool ended = p.Finished;
            if (hudPad > 0 && !h.Pads.Contains(hudPad)) hudPad = 0;
            var L = HudLayout();
            if (Event.current.type == EventType.Repaint) SyncHudRange(true);

            DrawHudTopBar(L, h, k, ended);
            if (!L.Hidden)
            {
                DrawEnemyBar(L, h, k, ended);
                DrawTowerCards(L, h, k);
                DrawGantt(L, h, k);
                if (L.QueueOpen) DrawQueuePanel(L, h, k);
            }
            else KsGui.Text(L.Hint, "HUD hidden  ·  press H to show it", 15, KsColors.Muted, true, TextAnchor.MiddleLeft);
            DrawToasts(L);

            // Boss staging banner (Full animation), between the side panels
            if (p.Banner != null && p.BannerAlpha > 0.01f)
            {
                float a = p.BannerAlpha, y = KsGui.H * 0.3f;
                float x0 = L.QueueOpen ? L.Queue.xMax + 10 : 0, x1 = L.Hidden ? KsGui.W : L.EnemyBar.x - 10;
                var r = new Rect(x0, y, x1 - x0, 96);
                KsGui.Fill(r, new Color(0.08f, 0.01f, 0.03f, 0.72f * a));
                KsGui.Fill(new Rect(r.x, y, r.width, 3), new Color(1f, 0.25f, 0.3f, a)); KsGui.Fill(new Rect(r.x, y + 93, r.width, 3), new Color(1f, 0.25f, 0.3f, a));
                KsGui.Text(r, p.Banner, 52, new Color(1f, 0.35f, 0.38f, a), true, TextAnchor.MiddleCenter);
            }

            if (p.Finished) DrawStageComplete();
            else DrawHover(L, h, k);
        }

        void DrawHudTopBar(CampaignHudLayout L, MissionHud h, int k, bool ended)
        {
            var p = playback; var m = campaignMission;
            KsGui.Fill(new Rect(0, 0, L.W, TopBar - 2), KsColors.Panel);
            KsGui.Fill(new Rect(0, TopBar - 2, L.W, 2), KsColors.Accent);
            var st = m.Stages[stageResult.StageIndex];
            KsGui.Text(new Rect(L.Title.x, 12, L.Title.width, 38), "Mission 1 - Stage " + (stageResult.StageIndex + 1) + "/" + m.Stages.Count, 28, KsColors.Text, true);
            KsGui.Text(new Rect(L.Title.x, 52, L.Title.width, 26), st.Name + "  ·  " + st.Workload, 15, KsColors.Muted);

            int left = h.EnemiesLeft(k, ended);
            KsGui.Text(new Rect(L.EnemiesLeft.x, 12, L.EnemiesLeft.width, 20), "ENEMIES LEFT", 13, KsColors.Muted, true);
            KsGui.Text(new Rect(L.EnemiesLeft.x, 34, L.EnemiesLeft.width, 44), left + " / " + h.Stage.Enemies.Count, 30, KsColors.Text, true);

            bool lost = p.CrystalsShown < m.Crystals;
            KsGui.Text(new Rect(L.Crystals.x, 12, L.Crystals.width, 20), "CRYSTALS  " + p.CrystalsShown + " / " + m.Crystals, 13, lost ? KsColors.Warn : KsColors.Muted, true);
            KsGui.Crystals(new Rect(L.Crystals.x, 40, L.Crystals.width, 30), p.CrystalsShown, m.Crystals, 22, 6);

            KsGui.Text(new Rect(L.Clock.x, 12, L.Clock.width, 20), "CLOCK", 13, KsColors.Muted, true);
            KsGui.Text(new Rect(L.Clock.x, 34, L.Clock.width, 44), "t = " + p.TurnNumber, 30, KsColors.Text, true);

            if (KsGui.Button(L.Play, p.Paused ? "Play" : "Pause", KsColors.Accent, p.Paused, !p.Finished, 19)) p.Paused = !p.Paused;
            if (KsGui.Button(L.Step, "Step >", enabled: !p.Finished, size: 17)) p.Step();
            float[] speeds = { 1, 2, 4 };
            for (int i = 0; i < 3; i++)
                if (KsGui.Button(L.Speeds[i], speeds[i] + "x", KsColors.Accent, Mathf.Approximately(p.Speed, speeds[i]), true, 18)) p.Speed = speeds[i];
            if (KsGui.Button(L.Anim, "Animation: " + (animationFull ? "Full" : "Simple"), KsColors.Accent, animationFull, true, 17)) { animationFull = !animationFull; p.SetFull(animationFull); }
            if (KsGui.Button(L.Menu, "< Menu", size: 17)) LeaveCampaign();
        }

        void DrawEnemyBar(CampaignHudLayout L, MissionHud h, int k, bool ended)
        {
            var r = L.EnemyBar;
            KsGui.Panel(r, KsColors.Accent);
            float x = r.x + 14, w = r.width - 28, y = r.y + 12;
            KsGui.Text(new Rect(x, y, w, 20), "ENEMIES LEFT BY TYPE", 14, KsColors.Muted, true);
            y += 28;
            foreach (var c in h.LeftByType(k, ended))
            {
                bool none = c.Left == 0;
                Color tc = KsColors.EnemyType(c.Type);
                KsGui.Icon(new Rect(x, y + 4, 22, 22), KsColors.EnemyIcon(c.Type), none ? tc * 0.45f : tc);
                KsGui.Text(new Rect(x + 32, y, w - 110, 30), c.Type.ToString(), 18, none ? KsColors.Muted : KsColors.Text, true, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(x + w - 100, y, 100, 30), c.Left + " / " + c.Total, 18, none ? KsColors.Muted : KsColors.Accent, true, TextAnchor.MiddleRight);
                y += 32;
            }
            y += 6;
            KsGui.Fill(new Rect(x, y, w, 1), KsColors.Border);
            y += 10;
            KsGui.Text(new Rect(x, y, w, 20), "ARRIVING NEXT  (by spawn turn)", 14, KsColors.Muted, true);
            y += 26;
            int room = Mathf.Max(0, Mathf.FloorToInt((r.yMax - 10 - y) / 30));
            var next = h.ArrivingNext(k, room);
            if (next.Count == 0) KsGui.Text(new Rect(x, y, w, 26), "Every enemy is on the road.", 15, KsColors.Muted, false, TextAnchor.MiddleLeft);
            foreach (var e in next)
            {
                KsGui.Text(new Rect(x, y, 58, 26), "t=" + e.Arrival, 15, KsColors.Muted, true, TextAnchor.MiddleLeft);
                KsGui.Chip(new Rect(x + 60, y + 2, 44, 22), KsColors.Enemy(e.Id), "E" + e.Id, 14);
                KsGui.Icon(new Rect(x + 114, y + 4, 18, 18), KsColors.EnemyIcon(e.Type), KsColors.EnemyType(e.Type));
                KsGui.Text(new Rect(x + 138, y, w - 138, 26), e.Type + "  " + e.Burst + " HP", 15, KsColors.Text, false, TextAnchor.MiddleLeft);
                y += 30;
            }
        }

        void DrawTowerCards(CampaignHudLayout L, MissionHud h, int k)
        {
            for (int i = 0; i < L.Cards.Length && i < h.Pads.Count; i++)
            {
                var r = L.Cards[i]; int pad = h.Pads[i];
                var c = h.Card(pad, k);
                if (c == null) continue;
                Color col = KsColors.Tower(c.Algorithm);
                bool selected = hudPad == pad, hover = r.Contains(Event.current.mousePosition);
                if (Event.current.type == EventType.Repaint)
                {
                    KsGui.Fill(r, selected ? new Color(col.r * 0.2f, col.g * 0.2f, col.b * 0.2f, 0.97f) : hover ? new Color(0.09f, 0.14f, 0.21f, 0.97f) : KsColors.Panel);
                    KsGui.Outline(r, selected ? col : KsColors.Border, selected ? 3 : 1);
                    KsGui.Fill(new Rect(r.x, r.y, 6, r.height), col);
                }
                float x = r.x + 16, w = r.width - 28;
                KsGui.Text(new Rect(x, r.y + 8, w - 80, 26), c.Name, 20, col, true, TextAnchor.MiddleLeft);
                KsGui.Chip(new Rect(r.xMax - 82, r.y + 10, 70, 22), col, c.Algorithm.ToString(), 14);
                // current target and ready-queue length
                if (c.Target.HasValue)
                {
                    KsGui.Chip(new Rect(x, r.y + 40, 44, 20), KsColors.Enemy(c.Target.Value), "E" + c.Target.Value, 13);
                    KsGui.Text(new Rect(x + 52, r.y + 36, w - 150, 28), "target  ·  " + c.TargetHp + " / " + c.TargetBurst + " HP", 15, KsColors.Text, false, TextAnchor.MiddleLeft);
                }
                else KsGui.Text(new Rect(x, r.y + 36, w - 100, 28), "Idle  ·  no target", 15, KsColors.Muted, false, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(r.xMax - 112, r.y + 36, 100, 28), "queue " + c.QueueLength, 15, c.QueueLength > 0 ? KsColors.Warn : KsColors.Muted, true, TextAnchor.MiddleRight);
                // utilization so far
                KsGui.Text(new Rect(x, r.y + 64, 70, 22), "Busy", 14, KsColors.Muted, true, TextAnchor.MiddleLeft);
                KsGui.Bar(new Rect(x + 90, r.y + 70, w - 150, 10), (float)c.Utilization, col);
                KsGui.Text(new Rect(r.xMax - 62, r.y + 64, 50, 22), Mathf.RoundToInt((float)c.Utilization * 100) + "%", 15, KsColors.Text, true, TextAnchor.MiddleRight);
                // completed, with the promotion progress
                KsGui.Text(new Rect(x, r.y + 90, 90, 22), "Completed", 14, KsColors.Muted, true, TextAnchor.MiddleLeft);
                if (c.Promoted)
                {
                    KsGui.Icon(new Rect(x + 90, r.y + 91, 20, 20), KsIcon.Star, KsGui.StarLit);
                    KsGui.Text(new Rect(x + 116, r.y + 90, w - 116, 22), "Promoted  ·  " + c.CompletedTotal + " done", 15, KsColors.Good, true, TextAnchor.MiddleLeft);
                }
                else
                {
                    KsGui.Bar(new Rect(x + 90, r.y + 96, w - 150, 10), c.CompletedTotal / (float)c.Threshold, KsGui.StarLit);
                    KsGui.Text(new Rect(r.xMax - 72, r.y + 90, 60, 22), c.CompletedTotal + "/" + c.Threshold, 15, KsColors.Text, true, TextAnchor.MiddleRight);
                }
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) hudPad = selected ? 0 : pad;
            }
        }

        void DrawGantt(CampaignHudLayout L, MissionHud h, int k)
        {
            var r = L.Gantt;
            KsGui.Panel(r);
            if (KsGui.Button(new Rect(r.x + 8, r.y + 5, 188, 24), (ganttOpen ? "Hide" : "Show") + " Gantt  (G)", size: 14)) ganttOpen = !ganttOpen;
            KsGui.Text(new Rect(r.x + 210, r.y + 4, 560, 26), "LIVE GANTT  ·  block = enemy shot that turn (its id), grey = idle", 14, KsColors.Muted, true, TextAnchor.MiddleLeft);
            KsGui.Text(new Rect(r.xMax - 900, r.y + 4, 890, 26), "Space pause · Right step · 1/2/3 speed · A animation · H hide HUD · click a card or tower · wheel zoom · drag pan", 13, KsColors.Muted, false, TextAnchor.MiddleRight);
            if (!ganttOpen) return;

            var cells = L.GanttCells;
            int vis = L.GanttVisibleTurns, played = k + 1;
            int maxFirst = Mathf.Max(0, played - vis);
            // the wheel over the chart scrolls back in time; scrolling to the end follows the clock again
            var ev = Event.current;
            if (ev.type == EventType.ScrollWheel && r.Contains(ev.mousePosition))
            {
                int from = ganttFollow ? maxFirst : ganttFirst;
                ganttFirst = Mathf.Clamp(from + (ev.delta.y > 0 ? 4 : -4), 0, maxFirst);
                ganttFollow = ganttFirst >= maxFirst;
                ev.Use();
            }
            int first = ganttFollow ? maxFirst : Mathf.Min(ganttFirst, maxFirst);
            if (ev.type != EventType.Repaint) return;

            for (int row = 0; row < h.Pads.Count; row++)
            {
                int pad = h.Pads[row];
                float y = cells.y + row * CampaignHudLayout.GanttRow;
                var alg = h.Algorithm(pad);
                KsGui.Text(new Rect(r.x + 12, y, CampaignHudLayout.GanttLabel - 18, CampaignHudLayout.GanttRow - 2), h.TowerName(pad), 15, KsColors.Tower(alg), true, TextAnchor.MiddleLeft);
                KsGui.Fill(new Rect(cells.x, y + 1, cells.width, CampaignHudLayout.GanttRow - 4), new Color(0, 0, 0, 0.35f));
                for (int t = first; t < played && t < first + vis; t++)
                {
                    var cr = new Rect(cells.x + (t - first) * CampaignHudLayout.CellWidth + 1, y + 1, CampaignHudLayout.CellWidth - 2, CampaignHudLayout.GanttRow - 4);
                    int id = h.GanttCell(pad, t);
                    if (id > 0)
                    {
                        Color c = KsColors.Enemy(id);
                        KsGui.Fill(cr, c);
                        KsGui.Text(cr, id.ToString(), 13, KsGui.Luma(c) > 0.55f ? new Color(0.05f, 0.06f, 0.08f) : Color.white, true, TextAnchor.MiddleCenter);
                    }
                    else if (id == 0) KsGui.Fill(cr, KsColors.Idle);
                }
            }
            // the current turn, the time axis and the scroll position
            float ax = cells.x + (k - first) * CampaignHudLayout.CellWidth;
            if (k >= first && k < first + vis) KsGui.Outline(new Rect(ax, cells.y - 1, CampaignHudLayout.CellWidth, cells.height + 2), KsColors.Accent, 2);
            for (int t = first; t < first + vis && t < h.TurnCount; t++)
                if (t % 5 == 0)
                {
                    float tx = cells.x + (t - first) * CampaignHudLayout.CellWidth;
                    KsGui.Fill(new Rect(tx, cells.yMax, 1, 5), KsColors.Border);
                    KsGui.Text(new Rect(tx + 2, cells.yMax + 1, 50, 18), "t=" + h.Stage.Turns[t].Turn, 12, KsColors.Muted, false, TextAnchor.MiddleLeft);
                }
            if (maxFirst > 0)
            {
                var track = new Rect(cells.x, r.yMax - 4, cells.width, 3);
                KsGui.Fill(track, new Color(1, 1, 1, 0.08f));
                float frac = vis / (float)played;
                KsGui.Fill(new Rect(track.x + track.width * first / played, track.y, Mathf.Max(20, track.width * frac), 3), ganttFollow ? KsColors.Border : KsColors.Accent);
            }
        }

        void DrawQueuePanel(CampaignHudLayout L, MissionHud h, int k)
        {
            var r = L.Queue;
            var c = h.Card(hudPad, k);
            if (c == null) return;
            Color col = KsColors.Tower(c.Algorithm);
            KsGui.Panel(r, col);
            float x = r.x + 14, w = r.width - 28, y = r.y + 12;
            KsGui.Text(new Rect(x, y, w - 40, 20), "READY QUEUE  ·  turn t = " + playback.TurnNumber, 14, KsColors.Muted, true);
            if (KsGui.Button(new Rect(r.xMax - 42, r.y + 10, 30, 26), "x", size: 15)) { hudPad = 0; return; }
            y += 24;
            KsGui.Text(new Rect(x, y, w, 28), c.Name + "  ·  " + TowerInfo.Name(c.Algorithm) + " (" + c.Algorithm + ")", 20, col, true, TextAnchor.MiddleLeft);
            y += 30;
            KsGui.Text(new Rect(x, y, w, 22), "Order: " + MissionHud.OrderRule(c.Algorithm), 15, KsColors.Text, false, TextAnchor.MiddleLeft);
            y += 30;

            var rows = h.Queue(hudPad, k, 3, 4);
            float rowH = 30, bottom = r.yMax - 10;
            var sections = new[] { MissionHud.Section.Running, MissionHud.Section.Ready, MissionHud.Section.Coming, MissionHud.Section.Done };
            string[] titles = { "RUNNING  (shot this turn)", "READY  ·  waiting in range", "COMING  ·  on the road, before the range", "FINISHED  ·  in this range" };
            // room: headers + rows; the waiting list gets what the others leave
            int readyCount = rows.Count(q => q.Section == MissionHud.Section.Ready);
            int others = Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Running)) + Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Coming)) + Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Done));
            int readyRoom = Mathf.Max(1, Mathf.FloorToInt((bottom - y - 4 * 28) / rowH) - others);
            for (int s = 0; s < sections.Length; s++)
            {
                var list = rows.Where(q => q.Section == sections[s]).ToList();
                if (y + 26 > bottom) break;
                KsGui.Text(new Rect(x, y, w, 22), titles[s] + (s == 1 ? "  (" + readyCount + ")" : ""), 13, KsColors.Muted, true, TextAnchor.MiddleLeft);
                y += 24;
                if (list.Count == 0)
                {
                    KsGui.Text(new Rect(x + 6, y, w, 24), s == 0 ? "Idle: nothing in range." : s == 1 ? "Empty." : s == 2 ? "Nothing on the way." : "None yet.", 14, KsColors.Muted, false, TextAnchor.MiddleLeft);
                    y += 26; continue;
                }
                int shown = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    bool more = s == 1 && list.Count > readyRoom && shown == readyRoom - 1;
                    if (y + rowH > bottom || more)
                    {
                        KsGui.Text(new Rect(x + 6, y, w, 24), "+ " + (list.Count - i) + " more", 14, KsColors.Muted, true, TextAnchor.MiddleLeft);
                        y += 26; break;
                    }
                    QueueRow(new Rect(x, y, w, rowH - 4), list[i].Enemy, c.Algorithm, s == 1 ? i + 1 : 0);
                    y += rowH; shown++;
                }
                y += 4;
            }
        }

        void QueueRow(Rect r, MissionHud.EnemyInfo e, SchedulingAlgorithm alg, int index)
        {
            KsGui.Fill(r, new Color(0.06f, 0.09f, 0.14f, 0.9f));
            float x = r.x + 4;
            KsGui.Text(new Rect(x, r.y, 26, r.height), index > 0 ? index + "." : "", 13, KsColors.Muted, true, TextAnchor.MiddleLeft);
            KsGui.Chip(new Rect(x + 26, r.y + 3, 44, r.height - 6), KsColors.Enemy(e.Id), "E" + e.Id, 13);
            KsGui.Icon(new Rect(x + 76, r.y + 5, 16, 16), KsColors.EnemyIcon(e.Type), KsColors.EnemyType(e.Type));
            KsGui.Text(new Rect(x + 96, r.y, 70, r.height), e.Type.ToString(), 14, KsColors.Text, false, TextAnchor.MiddleLeft);
            KsGui.Text(new Rect(x + 166, r.y, 62, r.height), e.Hp + "/" + e.Burst + " HP", 14, KsColors.Text, true, TextAnchor.MiddleLeft);
            KsGui.Text(new Rect(x + 230, r.y, 74, r.height), MissionHud.OrderKey(alg, e), 12, KsColors.Muted, false, TextAnchor.MiddleLeft);
            StateBadge(new Rect(r.xMax - 86, r.y + 3, 82, r.height - 6), e.State);
        }

        static void StateBadge(Rect r, ProcessState s) { KsGui.Chip(r, KsColors.State(s), MissionHud.StateLabel(s), 13); }

        void DrawToasts(CampaignHudLayout L)
        {
            float now = Time.unscaledTime, life = ToastSeconds;
            var area = L.Toasts;
            for (int i = 0; i < liveToasts.Count; i++)
            {
                var t = liveToasts[liveToasts.Count - 1 - i];   // newest on top
                float age = now - t.Value;
                float a = Mathf.Clamp01(age / 0.2f) * Mathf.Clamp01((life - age) / 0.6f);
                if (a <= 0.01f) continue;
                var r = new Rect(area.x, area.y + i * (CampaignHudLayout.ToastHeight + CampaignHudLayout.ToastGap), area.width, CampaignHudLayout.ToastHeight);
                Color kc = ToastColor(t.Key.Kind);
                KsGui.Fill(r, new Color(0.03f, 0.05f, 0.085f, 0.9f * a));
                KsGui.Fill(new Rect(r.x, r.y, 5, r.height), new Color(kc.r, kc.g, kc.b, a));
                var chip = new Rect(r.x + 14, r.y + 11, 108, 24);
                KsGui.Fill(chip, new Color(kc.r, kc.g, kc.b, 0.9f * a));
                KsGui.Text(chip, ToastLabel(t.Key.Kind), 13, new Color(0.04f, 0.05f, 0.07f, a), true, TextAnchor.MiddleCenter);
                float tx = chip.xMax + 12;
                if (t.Key.Kind == MissionHud.ToastKind.Promotion) { KsGui.Icon(new Rect(tx, r.y + 12, 22, 22), KsIcon.Star, new Color(KsGui.StarLit.r, KsGui.StarLit.g, KsGui.StarLit.b, a)); tx += 28; }
                KsGui.Text(new Rect(tx, r.y + 2, r.xMax - tx - 10, r.height - 4), t.Key.Text, 15, new Color(KsColors.Text.r, KsColors.Text.g, KsColors.Text.b, a), false, TextAnchor.MiddleLeft, true);
            }
        }

        string ToastLabel(MissionHud.ToastKind k)
        {
            switch (k)
            {
                case MissionHud.ToastKind.Stage: return "STAGE " + (stageResult.StageIndex + 1);
                case MissionHud.ToastKind.Convoy: return "CONVOY";
                case MissionHud.ToastKind.Starving: return "STARVING";
                case MissionHud.ToastKind.Idle: return "IDLE CPU";
                case MissionHud.ToastKind.Migration: return "MIGRATION";
                default: return "PROMOTION";
            }
        }

        static Color ToastColor(MissionHud.ToastKind k)
        {
            switch (k)
            {
                case MissionHud.ToastKind.Stage: return new Color(0.75f, 0.85f, 1f);
                case MissionHud.ToastKind.Convoy: return KsColors.Warn;
                case MissionHud.ToastKind.Starving: return KsColors.Bad;
                case MissionHud.ToastKind.Idle: return new Color(0.62f, 0.68f, 0.76f);
                case MissionHud.ToastKind.Migration: return KsColors.Accent;
                default: return KsColors.Good;
            }
        }

        // Hover info: an enemy (id, type, HP left / burst, priority, state, turns waited) or a tower.
        void DrawHover(CampaignHudLayout L, MissionHud h, int k)
        {
            var mp = Event.current.mousePosition;
            if (L.Blocks(mp) || mp.y < TopBar) return;
            if (Event.current.type != EventType.Repaint) return;
            playback.VisibleEnemies(hudEnemies);
            int bestId = 0; float best = 34;
            foreach (var kv in hudEnemies)
            {
                Vector2 sp;
                if (!campaignMap.ScreenPoint(kv.Value, out sp)) continue;
                float d = (KsGui.FromScreen(sp) - mp).magnitude;
                if (d < best) { best = d; bestId = kv.Key; }
            }
            if (bestId > 0)
            {
                var e = h.Enemy(bestId, k);
                var r = TipRect(mp, 310, 186);
                KsGui.Panel(r, KsColors.Enemy(e.Id));
                float x = r.x + 14, w = r.width - 28, y = r.y + 12;
                KsGui.Chip(new Rect(x, y + 2, 50, 26), KsColors.Enemy(e.Id), "E" + e.Id, 16);
                KsGui.Icon(new Rect(x + 60, y + 5, 20, 20), KsColors.EnemyIcon(e.Type), KsColors.EnemyType(e.Type));
                KsGui.Text(new Rect(x + 86, y, w - 86, 30), e.Type.ToString(), 20, KsColors.Text, true, TextAnchor.MiddleLeft);
                y += 38;
                TipLine(x, ref y, w, "HP left / burst", e.Hp + " / " + e.Burst);
                TipLine(x, ref y, w, "Priority (crystals)", e.Priority.ToString());
                KsGui.Text(new Rect(x, y, w, 24), "State", 15, KsColors.Muted, false, TextAnchor.MiddleLeft);
                StateBadge(new Rect(r.xMax - 14 - 100, y + 2, 100, 20), e.State);
                y += 26;
                TipLine(x, ref y, w, "Waited so far", e.Waited + (e.Waited == 1 ? " turn" : " turns") + "  (" + e.WaitedInQueue + " in a queue)");
                TipLine(x, ref y, w, "Arrived", "t = " + e.Arrival);
                return;
            }
            int pad = HudPadAt(mp * KsGui.Scale);
            if (pad <= 0) return;
            var c = h.Card(pad, k);
            var tr = TipRect(mp, 300, 150);
            Color col = KsColors.Tower(c.Algorithm);
            KsGui.Panel(tr, col);
            float tx = tr.x + 14, tw = tr.width - 28, ty = tr.y + 10;
            KsGui.Text(new Rect(tx, ty, tw, 28), c.Name + "  ·  " + c.Algorithm, 19, col, true, TextAnchor.MiddleLeft);
            ty += 32;
            TipLine(tx, ref ty, tw, "Target", c.Target.HasValue ? "E" + c.Target.Value + "  (" + c.TargetHp + "/" + c.TargetBurst + " HP)" : "idle");
            TipLine(tx, ref ty, tw, "Ready queue", c.QueueLength + " waiting");
            TipLine(tx, ref ty, tw, "Completed", c.CompletedTotal + (c.Promoted ? "  (promoted)" : " / " + c.Threshold));
            KsGui.Text(new Rect(tx, ty, tw, 22), "Click to see its ready queue", 13, KsColors.Muted, false, TextAnchor.MiddleLeft);
        }

        static void TipLine(float x, ref float y, float w, string label, string value)
        {
            KsGui.Text(new Rect(x, y, w, 24), label, 15, KsColors.Muted, false, TextAnchor.MiddleLeft);
            KsGui.Text(new Rect(x + 120, y, w - 120, 24), value, 15, KsColors.Text, true, TextAnchor.MiddleRight);
            y += 26;
        }

        static Rect TipRect(Vector2 mp, float w, float hgt)
        {
            float x = mp.x + 20, y = mp.y + 20;
            if (x + w > KsGui.W - 8) x = mp.x - 20 - w;
            if (y + hgt > KsGui.H - 8) y = mp.y - 20 - hgt;
            return new Rect(Mathf.Max(8, x), Mathf.Max(TopBar + 4, y), w, hgt);
        }
    }
}
