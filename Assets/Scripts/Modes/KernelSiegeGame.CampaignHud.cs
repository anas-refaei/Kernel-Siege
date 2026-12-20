using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Phase 4: the full stage HUD. Every number comes from MissionHud, which only reads the simulation
    // records of the turn being played; the HUD itself decides nothing.
    //   top bar: "Mission 1 - Stage N/2", enemies left, 10 crystal icons, the clock, playback controls
    //   right: enemies left per type and the "arriving next" strip      bottom: tower cards, live Gantt
    //   left: the selected tower's ready queue      hover: enemy / tower info
    //   H hides the panels, G folds the Gantt.
    public partial class KernelSiegeGame
    {
        MissionHud hud;
        int hudPad, hudRangePad;            // selected tower (0 = none); pad whose range the map shows
        bool hudHidden, ganttOpen = true, ganttFollow = true;
        int ganttFirst;                     // first turn shown when the Gantt is scrolled back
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
                    hudPad = 0; ganttFollow = true; ganttFirst = 0;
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
            var h = Hud; var p = playback; var th = campaignTheme;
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
            else KsTheme.Text(L.Hint, T("hud.hidden"), th.Sizes.small, th.Muted, true, TextAnchor.MiddleLeft);

            // paused: a small pulsing tag under the top bar
            if (p.Paused && !p.Finished)
            {
                float a = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * th.Timings.pausedPulse);
                var pr = new Rect(L.W / 2 - 110, TopBar + 14, 220, 44);
                KsTheme.Panel(pr, new Color(th.Warning.r, th.Warning.g, th.Warning.b, a), 0.5f * a, null, null, true);
                KsTheme.Title(pr, T("hud.paused"), th.Sizes.label, new Color(th.Warning.r, th.Warning.g, th.Warning.b, a), TextAnchor.MiddleCenter, false);
            }

            // Boss staging banner (Full animation), between the side panels
            if (p.Banner != null && p.BannerAlpha > 0.01f)
            {
                float a = p.BannerAlpha, y = KsGui.H * 0.3f;
                float x0 = L.QueueOpen ? L.Queue.xMax + 10 : 0, x1 = L.Hidden ? KsGui.W : L.EnemyBar.x - 10;
                var r = new Rect(x0, y, x1 - x0, 104);
                var red = th.Danger;
                KsGui.Fill(r, new Color(0.08f, 0.01f, 0.03f, 0.72f * a));
                KsGui.Fill(new Rect(r.x, y, r.width, 3), new Color(red.r, red.g, red.b, a)); KsGui.Fill(new Rect(r.x, y + 101, r.width, 3), new Color(red.r, red.g, red.b, a));
                KsTheme.Title(r, p.Banner, 56, new Color(red.r, red.g, red.b, a), TextAnchor.MiddleCenter);
            }

            if (p.Finished) DrawStageComplete();
            else DrawHover(L, h, k);
        }

        void DrawHudTopBar(CampaignHudLayout L, MissionHud h, int k, bool ended)
        {
            var p = playback; var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            DrawHeaderBar(L.W);
            KsTheme.Text(new Rect(L.Title.x, L.Title.y + 2, L.Title.width, 30), MissionHeader(), S.small, th.Muted, true, TextAnchor.MiddleLeft);
            KsTheme.Title(new Rect(L.Title.x, L.Title.y + 30, L.Title.width, 44), T("hud.stage", stageResult.StageIndex + 1, m.Stages.Count), S.title, th.Accent, TextAnchor.MiddleLeft);

            int left = h.EnemiesLeft(k, ended);
            KsTheme.Text(new Rect(L.EnemiesLeft.x, 8, L.EnemiesLeft.width, 28), T("hud.enemiesLeft"), S.small, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Title(new Rect(L.EnemiesLeft.x, 36, L.EnemiesLeft.width, 44), left + " / " + h.Stage.Enemies.Count, S.title, th.Text, TextAnchor.MiddleLeft, false);

            bool lost = p.CrystalsShown < m.Crystals;
            KsTheme.Text(new Rect(L.Crystals.x, 8, L.Crystals.width, 28), T("hud.crystals", p.CrystalsShown, m.Crystals), S.small, lost ? th.Warning : th.Dim, true, TextAnchor.MiddleLeft);
            KsGui.Crystals(new Rect(L.Crystals.x, 42, L.Crystals.width, 30), p.CrystalsShown, m.Crystals, 22, 6);

            KsGui.Icon(new Rect(L.Clock.x, 12, 20, 20), KsIcon.Clock, th.Dim);
            KsTheme.Text(new Rect(L.Clock.x + 26, 8, L.Clock.width - 26, 28), T("hud.clock"), S.small, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Title(new Rect(L.Clock.x, 36, L.Clock.width, 44), "t = " + p.TurnNumber, S.title, th.Text, TextAnchor.MiddleLeft, false);

            if (KsGui.Button(L.Play, p.Paused ? T("hud.play") : T("hud.pause"), th.Accent, p.Paused, !p.Finished)) p.Paused = !p.Paused;
            if (KsGui.Button(L.Step, T("hud.step"), enabled: !p.Finished)) p.Step();
            float[] speeds = { 1, 2, 4 };
            for (int i = 0; i < 3; i++)
                if (KsGui.Button(L.Speeds[i], speeds[i] + "x", th.Accent, Mathf.Approximately(p.Speed, speeds[i]), true)) p.Speed = speeds[i];
            if (KsGui.Button(L.Anim, T(animationFull ? "hud.animFull" : "hud.animSimple"), th.Accent, animationFull, true)) { animationFull = !animationFull; p.SetFull(animationFull); }
            if (KsGui.Button(L.Menu, T("top.menu"))) LeaveCampaign();
        }

        void DrawEnemyBar(CampaignHudLayout L, MissionHud h, int k, bool ended)
        {
            var r = L.EnemyBar; var th = campaignTheme; var S = th.Sizes;
            KsTheme.Panel(r, null, 0.3f, T("hud.byType"), null, true);
            float x = r.x + 16, w = r.width - 32, y = r.y + S.headerHeight + 10;
            foreach (var c in h.LeftByType(k, ended))
            {
                bool none = c.Left == 0;
                DrawIcon(new Rect(x - 4, y - 2, 40, 40), EnemyIconTex(c.Type), none ? new Color(1, 1, 1, 0.35f) : Color.white);
                KsTheme.Text(new Rect(x + 42, y, w - 130, 36), T("enemy." + c.Type + ".name"), S.label, none ? th.Dim : th.Text, true, TextAnchor.MiddleLeft);
                KsTheme.Text(new Rect(x + w - 100, y, 100, 36), c.Left + " / " + c.Total, S.label, none ? th.Dim : th.Accent, true, TextAnchor.MiddleRight);
                y += 40;
            }
            y += 6;
            if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(x, y, w, 1), th.Border);
            y += 10;
            KsTheme.Text(new Rect(x, y, w, 28), T("hud.arriving"), S.small, th.Dim, true, TextAnchor.MiddleLeft);
            y += 32;
            int room = Mathf.Max(0, Mathf.FloorToInt((r.yMax - 10 - y) / 34));
            var next = h.ArrivingNext(k, room);
            if (next.Count == 0) KsTheme.Text(new Rect(x, y, w, 30), T("hud.allOnRoad"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
            foreach (var e in next)
            {
                KsTheme.Text(new Rect(x, y, 62, 30), "t=" + e.Arrival, S.small, th.Muted, true, TextAnchor.MiddleLeft);
                KsGui.Chip(new Rect(x + 64, y + 3, 52, 26), KsColors.Enemy(e.Id), "E" + e.Id);
                KsTheme.Text(new Rect(x + 126, y, w - 126, 30), T("hud.arrivingItem", T("enemy." + e.Type + ".name"), e.Burst), S.small, th.Text, false, TextAnchor.MiddleLeft);
                y += 34;
            }
        }

        // One card per tower: name, algorithm tag, promotion status. A click opens its ready queue.
        void DrawTowerCards(CampaignHudLayout L, MissionHud h, int k)
        {
            var th = campaignTheme; var S = th.Sizes;
            for (int i = 0; i < L.Cards.Length && i < h.Pads.Count; i++)
            {
                var r = L.Cards[i]; int pad = h.Pads[i];
                var c = h.Card(pad, k);
                if (c == null) continue;
                Color col = KsColors.Tower(c.Algorithm);
                bool selected = hudPad == pad, hover = r.Contains(Event.current.mousePosition);
                KsTheme.Panel(r, selected || hover ? col : th.Border, selected ? 0.8f : hover ? 0.45f : 0, null, selected ? new Color(col.r * 0.2f, col.g * 0.2f, col.b * 0.2f, 0.95f) : th.Glass, true);
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x + 3, r.y + 10, 5, r.height - 20), col);
                float x = r.x + 18;
                KsTheme.Text(new Rect(x, r.y + 6, r.width - 120, 34), c.Name, S.label + 2, col, true, TextAnchor.MiddleLeft);
                KsTheme.Tag(new Rect(r.xMax - 92, r.y + 10, 78, 28), TowerInfo.Tag(c.Algorithm), col, S.small);
                if (c.Promoted)
                {
                    KsGui.Icon(new Rect(x, r.y + 44, 22, 22), KsIcon.Star, KsGui.StarLit);
                    KsTheme.Text(new Rect(x + 28, r.y + 40, r.width - 50, 30), T("hud.promoted"), S.small, th.Success, true, TextAnchor.MiddleLeft);
                }
                else KsTheme.Text(new Rect(x, r.y + 40, r.width - 30, 30), T("hud.notPromoted"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) hudPad = selected ? 0 : pad;
            }
        }

        void DrawGantt(CampaignHudLayout L, MissionHud h, int k)
        {
            var r = L.Gantt; var th = campaignTheme; var S = th.Sizes;
            KsTheme.Panel(r, null, 0.25f, null, null, true);
            if (KsGui.Button(new Rect(r.x + 10, r.y + 5, 210, 30), T(ganttOpen ? "hud.ganttHide" : "hud.ganttShow"))) ganttOpen = !ganttOpen;
            KsTheme.Text(new Rect(r.x + 236, r.y + 4, 640, 32), T("hud.ganttTitle"), S.small, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(r.xMax - 980, r.y + 4, 966, 32), T("hud.keys"), S.minText, th.Muted, false, TextAnchor.MiddleRight);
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
                KsTheme.Text(new Rect(r.x + 14, y, CampaignHudLayout.GanttLabel - 20, CampaignHudLayout.GanttRow - 2), h.TowerName(pad), S.minText, KsColors.Tower(alg), true, TextAnchor.MiddleLeft);
                KsGui.Fill(new Rect(cells.x, y + 1, cells.width, CampaignHudLayout.GanttRow - 4), new Color(0, 0, 0, 0.35f));
                for (int t = first; t < played && t < first + vis; t++)
                {
                    var cr = new Rect(cells.x + (t - first) * CampaignHudLayout.CellWidth + 1, y + 1, CampaignHudLayout.CellWidth - 2, CampaignHudLayout.GanttRow - 4);
                    int id = h.GanttCell(pad, t);
                    if (id > 0)
                    {
                        Color c = KsColors.Enemy(id);
                        KsGui.Fill(cr, c);
                        KsTheme.Text(cr, id.ToString(), S.minText, KsGui.Luma(c) > 0.55f ? new Color(0.05f, 0.06f, 0.08f) : Color.white, true, TextAnchor.MiddleCenter);
                    }
                    else if (id == 0) KsGui.Fill(cr, KsColors.Idle);
                }
            }
            // the current turn, the time axis and the scroll position
            float ax = cells.x + (k - first) * CampaignHudLayout.CellWidth;
            if (k >= first && k < first + vis) KsGui.Outline(new Rect(ax, cells.y - 1, CampaignHudLayout.CellWidth, cells.height + 2), th.Accent, 2);
            for (int t = first; t < first + vis && t < h.TurnCount; t++)
                if (t % 5 == 0)
                {
                    float tx = cells.x + (t - first) * CampaignHudLayout.CellWidth;
                    KsGui.Fill(new Rect(tx, cells.yMax, 1, 5), th.Border);
                    KsTheme.Text(new Rect(tx + 2, cells.yMax, 60, CampaignHudLayout.GanttAxis), "t=" + h.Stage.Turns[t].Turn, S.minText, th.Muted, false, TextAnchor.MiddleLeft);
                }
            if (maxFirst > 0)
            {
                var track = new Rect(cells.x, r.yMax - 4, cells.width, 3);
                KsGui.Fill(track, new Color(1, 1, 1, 0.08f));
                float frac = vis / (float)played;
                KsGui.Fill(new Rect(track.x + track.width * first / played, track.y, Mathf.Max(20, track.width * frac), 3), ganttFollow ? th.Border : th.Accent);
            }
        }

        void DrawQueuePanel(CampaignHudLayout L, MissionHud h, int k)
        {
            var r = L.Queue; var th = campaignTheme; var S = th.Sizes;
            var c = h.Card(hudPad, k);
            if (c == null) return;
            Color col = KsColors.Tower(c.Algorithm);
            KsTheme.Panel(r, col, 0.4f, T("hud.queueTitle", playback.TurnNumber), null, true);
            if (KsGui.Button(new Rect(r.xMax - 50, r.y + 6, 40, 34), "x")) { hudPad = 0; return; }
            float x = r.x + 16, w = r.width - 32, y = r.y + S.headerHeight + 8;
            KsTheme.Text(new Rect(x, y, w, 34), c.Name + "  ·  " + TowerInfo.Name(c.Algorithm) + " (" + TowerInfo.Tag(c.Algorithm) + ")", S.label + 2, col, true, TextAnchor.MiddleLeft);
            y += 36;
            KsTheme.Text(new Rect(x, y, w, 30), T("hud.order", MissionHud.OrderRule(c.Algorithm)), S.small, th.Text, false, TextAnchor.MiddleLeft);
            y += 36;

            var rows = h.Queue(hudPad, k, 3, 4);
            float rowH = 34, bottom = r.yMax - 10;
            var sections = new[] { MissionHud.Section.Running, MissionHud.Section.Ready, MissionHud.Section.Coming, MissionHud.Section.Done };
            string[] titles = { T("hud.running"), T("hud.ready"), T("hud.coming"), T("hud.finished") };
            string[] empty = { T("hud.emptyRunning"), T("hud.emptyReady"), T("hud.emptyComing"), T("hud.emptyFinished") };
            // room: headers + rows; the waiting list gets what the others leave
            int readyCount = rows.Count(q => q.Section == MissionHud.Section.Ready);
            int others = Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Running)) + Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Coming)) + Mathf.Max(1, rows.Count(q => q.Section == MissionHud.Section.Done));
            int readyRoom = Mathf.Max(1, Mathf.FloorToInt((bottom - y - 4 * 30) / rowH) - others);
            for (int s = 0; s < sections.Length; s++)
            {
                var list = rows.Where(q => q.Section == sections[s]).ToList();
                if (y + 30 > bottom) break;
                KsTheme.Text(new Rect(x, y, w, 28), titles[s] + (s == 1 ? "  (" + readyCount + ")" : ""), S.minText, th.Dim, true, TextAnchor.MiddleLeft);
                y += 30;
                if (list.Count == 0)
                {
                    KsTheme.Text(new Rect(x + 6, y, w, 28), empty[s], S.minText, th.Muted, false, TextAnchor.MiddleLeft);
                    y += 30; continue;
                }
                int shown = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    bool more = s == 1 && list.Count > readyRoom && shown == readyRoom - 1;
                    if (y + rowH > bottom || more)
                    {
                        KsTheme.Text(new Rect(x + 6, y, w, 28), T("hud.more", list.Count - i), S.minText, th.Muted, true, TextAnchor.MiddleLeft);
                        y += 30; break;
                    }
                    QueueRow(new Rect(x, y, w, rowH - 4), list[i].Enemy, c.Algorithm, s == 1 ? i + 1 : 0);
                    y += rowH; shown++;
                }
                y += 4;
            }
        }

        void QueueRow(Rect r, MissionHud.EnemyInfo e, SchedulingAlgorithm alg, int index)
        {
            var th = campaignTheme; int sz = th.Sizes.minText;
            if (Event.current.type == EventType.Repaint) KsGui.Fill(r, th.Row);
            float x = r.x + 4;
            KsTheme.Text(new Rect(x, r.y, 28, r.height), index > 0 ? index + "." : "", sz, th.Muted, true, TextAnchor.MiddleLeft);
            KsGui.Chip(new Rect(x + 28, r.y + 3, 50, r.height - 6), KsColors.Enemy(e.Id), "E" + e.Id);
            KsGui.Icon(new Rect(x + 84, r.y + 6, 18, 18), KsColors.EnemyIcon(e.Type), KsColors.EnemyType(e.Type));
            KsTheme.Text(new Rect(x + 106, r.y, 76, r.height), T("enemy." + e.Type + ".name"), sz, th.Text, false, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(x + 182, r.y, 74, r.height), e.Hp + "/" + e.Burst + " HP", sz, th.Text, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(x + 258, r.y, r.xMax - 118 - x - 258, r.height), MissionHud.OrderKey(alg, e), sz, th.Muted, false, TextAnchor.MiddleLeft);
            StateBadge(new Rect(r.xMax - 114, r.y + 3, 112, r.height - 6), e.State);
        }

        static void StateBadge(Rect r, ProcessState s) { KsGui.Chip(r, KsColors.State(s), MissionHud.StateLabel(s), 13); }

        // Hover info: an enemy (id, type, HP left / burst, priority, state, turns waited) or a tower.
        void DrawHover(CampaignHudLayout L, MissionHud h, int k)
        {
            var mp = Event.current.mousePosition;
            if (L.Blocks(mp) || mp.y < TopBar) return;
            if (Event.current.type != EventType.Repaint) return;
            var th = campaignTheme; var S = th.Sizes;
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
                var r = TipRect(mp, 400, 236);
                KsTheme.Panel(r, KsColors.Enemy(e.Id), 0.5f, null, null, true);
                float x = r.x + 16, w = r.width - 32, y = r.y + 12;
                KsGui.Chip(new Rect(x, y + 2, 56, 30), KsColors.Enemy(e.Id), "E" + e.Id);
                DrawIcon(new Rect(x + 62, y - 4, 40, 40), EnemyIconTex(e.Type), Color.white);
                KsTheme.Title(new Rect(x + 108, y, w - 108, 34), T("enemy." + e.Type + ".name").ToUpperInvariant(), S.label, th.Text, TextAnchor.MiddleLeft, false);
                y += 42;
                TipLine(x, ref y, w, T("tip.hp"), e.Hp + " / " + e.Burst);
                TipLine(x, ref y, w, T("tip.priority"), e.Priority.ToString());
                KsTheme.Text(new Rect(x, y, w, 30), T("tip.state"), S.minText, th.Muted, false, TextAnchor.MiddleLeft);
                StateBadge(new Rect(r.xMax - 16 - 120, y + 2, 120, 26), e.State);
                y += 32;
                TipLine(x, ref y, w, T("tip.waited"), T(e.Waited == 1 ? "tip.waitedOne" : "tip.waitedMany", e.Waited, e.WaitedInQueue));
                TipLine(x, ref y, w, T("tip.arrived"), "t = " + e.Arrival);
                return;
            }
            int pad = HudPadAt(mp * KsGui.Scale);
            if (pad <= 0) return;
            var c = h.Card(pad, k);
            var tr = TipRect(mp, 400, 196);
            Color col = KsColors.Tower(c.Algorithm);
            KsTheme.Panel(tr, col, 0.5f, null, null, true);
            float tx = tr.x + 16, tw = tr.width - 32, ty = tr.y + 10;
            KsTheme.Text(new Rect(tx, ty, tw, 34), c.Name + "  ·  " + c.Algorithm, S.label + 2, col, true, TextAnchor.MiddleLeft);
            ty += 38;
            TipLine(tx, ref ty, tw, T("tip.target"), c.Target.HasValue ? "E" + c.Target.Value + "  (" + c.TargetHp + "/" + c.TargetBurst + " HP)" : T("tip.idle"));
            TipLine(tx, ref ty, tw, T("tip.queue"), T("tip.waiting", c.QueueLength));
            TipLine(tx, ref ty, tw, T("tip.completed"), c.CompletedTotal + (c.Promoted ? "  " + T("tip.promoted") : " / " + c.Threshold));
            KsTheme.Text(new Rect(tx, ty, tw, 28), T("tip.clickTower"), S.minText, th.Muted, false, TextAnchor.MiddleLeft);
        }

        void TipLine(float x, ref float y, float w, string label, string value)
        {
            var th = campaignTheme;
            KsTheme.Text(new Rect(x, y, w, 30), label, th.Sizes.minText, th.Muted, false, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(x + 150, y, w - 150, 30), value, th.Sizes.minText, th.Text, true, TextAnchor.MiddleRight);
            y += 30;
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
