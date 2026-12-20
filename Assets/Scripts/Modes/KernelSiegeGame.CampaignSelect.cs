using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Defense Campaign, Part B: the mission select screen in front of the key-art scene.
    //   Campaign card -> clouds part over the key-art battle -> mission cards (left) and details (right)
    //   -> PLAY MISSION -> the camera flies down to the Mission 1 island (any key or click skips) -> map intro -> briefing.
    // Missions come from campaign_missions.json; the best result per mission is saved as JSON in persistentDataPath.
    public partial class KernelSiegeGame
    {
        CampaignCatalog campaignCatalog;
        CampaignProgress campaignProgress;
        MissionSelectSceneData selectSceneData;
        MissionSelectScene missionSelect;
        RenderTexture liveThumb;
        int selectIndex;
        float selectStart, flyStart;
        MissionResult recordedResult;
        string campaignProgressPath;      // null = persistentDataPath/<saveFile>; the screenshot run uses a temp file

        // Loaded with the mission in OpenCampaign (a bad file shows like a bad mission file).
        void LoadMissionSelect(KernelSiegeArt art)
        {
            campaignCatalog = art.CampaignMissionsJson != null ? CampaignCatalog.FromJson(art.CampaignMissionsJson.text) : CampaignCatalog.FromAssetsFile();
            selectSceneData = art.MissionSelectSceneJson != null ? MissionSelectSceneData.FromJson(art.MissionSelectSceneJson.text) : MissionSelectSceneData.FromAssetsFile();
            string path = campaignProgressPath ?? Path.Combine(Application.persistentDataPath, campaignCatalog.SaveFile);
            campaignProgress = CampaignProgress.Load(path);
            if (campaignProgress.LoadProblem != null) Debug.LogWarning("Campaign progress ignored: " + campaignProgress.LoadProblem);
        }

        void OpenMissionSelect()
        {
            var art = KernelSiegeArt.Load();
            if (missionSelect == null)
            {
                missionSelect = MissionSelectScene.Create(transform);
                missionSelect.Build(art, selectSceneData);
                foreach (var m in missionSelect.Missing) Debug.LogWarning("Mission select scene: missing model " + m);
            }
            campaignMap.SetVisible(false);
            campaignPhase = CampaignPhase.Select;
            selectStart = Time.unscaledTime;
            selectIndex = Mathf.Max(0, IndexOfFirstPlayable());
            // after this frame's update: the live thumbnail first (normal light), then the key-art scene takes the lights
            iconStudio.Later(() =>
            {
                RenderLiveThumb();
                if (campaignPhase == CampaignPhase.Select && view == View.CampaignMap)
                {
                    missionSelect.Show(true);
                    missionSelect.SetCloudsOpen(SelectCloudsOpen(), campaignTheme.Timings.cloudClearFraction);
                }
            });
        }

        int IndexOfFirstPlayable()
        {
            for (int i = 0; i < campaignCatalog.Missions.Count; i++) if (campaignCatalog.CanPlay(campaignCatalog.Missions[i], campaignProgress)) return i;
            return -1;
        }

        // Mission 1's own island, rendered from the deployment view.
        void RenderLiveThumb()
        {
            if (campaignMap == null || campaignMission == null) return;
            if (liveThumb == null) { liveThumb = new RenderTexture(480, 328, 24, RenderTextureFormat.ARGB32) { name = "MissionThumbLive", antiAliasing = 4 }; liveThumb.Create(); }
            campaignMap.ViewRotation = DeployRotation; campaignMap.Zoom = 1; campaignMap.Pan = Vector2.zero;
            campaignMap.RenderTo(liveThumb);
        }

        void HideMissionSelect() { if (missionSelect != null) missionSelect.Show(false); }

        float SelectCloudsOpen() { return Mathf.Clamp01((Time.unscaledTime - selectStart) / selectSceneData.File.intro.seconds); }
        bool SelectIntroDone() { return Time.unscaledTime - selectStart >= selectSceneData.File.intro.seconds; }

        // ------------------------------------------------------------------ per frame
        // Returns true when the key was taken (the caller stops there).
        bool MissionSelectKeys(UnityEngine.InputSystem.Keyboard k, UnityEngine.InputSystem.Mouse mouse)
        {
            bool any = (k != null && k.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
            if (campaignPhase == CampaignPhase.FlyDown)
            {
                float t = (Time.unscaledTime - flyStart) / selectSceneData.File.flyDown.seconds;
                if ((any && Time.unscaledTime - flyStart > 0.15f) || t >= 1) EndFlyDown(t < 1);
                else missionSelect.SetFly(t, campaignTheme.Timings.cloudClearFraction);
                return true;
            }
            if (campaignPhase != CampaignPhase.Select) return false;
            if (!SelectIntroDone())
            {
                if (any && Time.unscaledTime - selectStart > 0.15f) selectStart = Time.unscaledTime - selectSceneData.File.intro.seconds;   // skip the clouds
                if (missionSelect.Visible) missionSelect.SetCloudsOpen(SelectCloudsOpen(), campaignTheme.Timings.cloudClearFraction);
                return true;
            }
            if (missionSelect.Visible) missionSelect.SetCloudsOpen(1, campaignTheme.Timings.cloudClearFraction);
            if (k == null) return true;
            int n = campaignCatalog.Missions.Count;
            if (k.escapeKey.wasPressedThisFrame) { LeaveCampaign(); return true; }
            if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) selectIndex = (selectIndex + n - 1) % n;
            if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) selectIndex = (selectIndex + 1) % n;
            if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) PlaySelectedMission();
            if (k.uKey.wasPressedThisFrame && k.ctrlKey.isPressed)
            {
                CampaignCatalog.DemoUnlockAll = !CampaignCatalog.DemoUnlockAll;   // demo mode: all missions open (this session)
                KsAudio.Sfx(CampaignCatalog.DemoUnlockAll ? "unlock" : "ui.back");
            }
            return true;
        }

        void PlaySelectedMission()
        {
            var m = campaignCatalog.Missions[selectIndex];
            if (!campaignCatalog.CanPlay(m, campaignProgress) || !UseMission(m.id)) return;
            campaignPhase = CampaignPhase.FlyDown;
            flyStart = Time.unscaledTime;
            missionSelect.SetFly(0, campaignTheme.Timings.cloudClearFraction);
        }

        // The clouds closed over the island (or the player skipped): the map takes over with its own cloud intro.
        void EndFlyDown(bool skipped)
        {
            missionSelect.EndFly();
            missionSelect.Show(false);
            campaignMap.SetVisible(true);
            StartIntro();
            if (skipped) EndIntro();
        }

        // Called from ShowResults: one finished mission run counts once (a what-if replay is not a run).
        void RecordMissionResult()
        {
            if (missionResult == null || missionResult == recordedResult || campaignProgress == null || campaignMission == null) return;
            recordedResult = missionResult;
            campaignProgress.Record(campaignMission.Id, !missionResult.Defeated, missionResult.Stars, missionResult.TotalStolen);
            if (!campaignProgress.Save()) Debug.LogWarning("Campaign progress could not be saved to " + campaignProgress.Path);
        }

        // ------------------------------------------------------------------ texts (shared with the self tests, which measure them)
        public static string CardLine(CampaignTheme th, CampaignCatalog cat, CampaignProgress prog, CampaignMissionEntry m)
        {
            if (m.silhouette) return m.tagline;
            if (!cat.IsOpen(m, prog)) return th.T("select.unlockAfter", cat.Get(m.unlockAfter).number);
            if (!m.playable) return th.T("select.comingSoonLine");
            return m.tagline;
        }

        // The card's best-result text: null when it shows stars instead (won at least once).
        public static string CardBest(CampaignTheme th, CampaignProgress prog, CampaignMissionEntry m)
        {
            if (!m.playable) return null;
            var b = prog != null ? prog.Find(m.id) : null;
            if (b == null || b.plays == 0) return th.T("select.noResult");
            if (b.victories == 0) return th.T("select.noVictory");
            return null;
        }

        public static string BestLine(CampaignTheme th, CampaignProgress prog, CampaignMissionEntry m)
        {
            var b = prog != null ? prog.Find(m.id) : null;
            if (b == null || b.plays == 0) return th.T("select.noResult");
            if (b.victories == 0) return th.T("select.noVictory");
            return th.T("select.bestLine", b.bestStars, b.fewestStolen);
        }

        // The details panel's rows (label, value). The playable mission's stages, enemies and towers come from its
        // mission file, so the panel never lists a tower the mission does not have.
        public static List<KeyValuePair<string, string>> MissionDetailRows(CampaignTheme th, CampaignCatalog cat, CampaignProgress prog, CampaignMissionEntry m, MissionDefinition def)
        {
            var rows = new List<KeyValuePair<string, string>>();
            Action<string, string> add = (k, v) => rows.Add(new KeyValuePair<string, string>(k, v));
            add(th.T("select.story"), m.story);
            add(th.T("select.topic"), m.topic);
            if (m.playable && def != null && def.Id == m.id)
            {
                if (def.Stages.Count > 2)   // Mission 2: "4 waves: Boot, Interrupts, Hostage Data, Kernel Panic" (fits the panel)
                    add(th.T("select.stages"), th.T("select.wavesLine", def.Stages.Count, string.Join(", ", def.Stages.Select(s =>
                        s.Name.Contains(" - ") ? s.Name.Substring(s.Name.IndexOf(" - ") + 3).Trim() : s.Name))));
                else
                    add(th.T("select.stages"), string.Join(", ", def.Stages.Select(s =>
                        th.T("select.stagesLine", s.Name, s.Workload.Contains(":") ? s.Workload.Substring(0, s.Workload.IndexOf(':')).Trim() : s.Workload))));
                add(th.T("select.enemies"), string.Join(", ", ((EnemyPreset[])Enum.GetValues(typeof(EnemyPreset)))
                    .Where(e => def.EnemyTypes.ContainsKey(e)).Select(e => th.T("enemy." + e + ".name"))));
                add(th.T("select.towers"), string.Join(", ", def.TowerTypes.Select(t => th.T("select.towerItem", t.Name, TowerInfo.Tag(t.Algorithm)))));
                add(th.T("select.bestTitle"), BestLine(th, prog, m));
            }
            else
            {
                bool open = cat.IsOpen(m, prog);
                add(th.T("select.status"), !open ? th.T("select.statusLocked", cat.Get(m.unlockAfter).number) : !m.playable ? th.T("select.statusSoon") : th.T("select.notPlayable"));
            }
            return rows;
        }

        // Greedy word wrap with the real font, so what the tests measure is what is drawn (one line per DrawText).
        public static List<string> Wrap(Font font, string text, int size, float width)
        {
            var lines = new List<string>(); string line = "";
            foreach (var word in (text ?? "").Split(' '))
            {
                string next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && KsMenuGfx.TextWidth(font, next, size) > width) { lines.Add(line); line = word; }
                else line = next;
            }
            lines.Add(line);
            return lines;
        }

        public static float RowLabelHeight(CampaignTheme th) { return th.Sizes.label * 1.3f; }
        public static float RowLineHeight(CampaignTheme th) { return th.Sizes.body * 1.2f; }

        // Height of the details rows in a body of the given width (the self tests check it fits the panel).
        public static float DetailRowsHeight(CampaignTheme th, List<KeyValuePair<string, string>> rows, float width)
        {
            float h = 0;
            foreach (var r in rows) h += RowLabelHeight(th) + Wrap(th.BodyFont, r.Value, th.Sizes.body, width).Count * RowLineHeight(th) + th.Select.rowGap;
            return h - th.Select.rowGap;
        }

        // ------------------------------------------------------------------ drawing
        void DrawMissionSelect()
        {
            var th = campaignTheme; var S = th.Sizes; var L = th.Select;
            float W = KsGui.W, H = KsGui.H, t = Time.unscaledTime - selectStart, intro = selectSceneData.File.intro.seconds;
            if (!missionSelect.Visible) { KsGui.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.015f, 0.05f, 1)); return; }
            if (t < intro)
            {
                float dark = 1 - Mathf.Clamp01(t / (intro * 0.3f));
                if (dark > 0) KsGui.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.015f, 0.05f, dark));
                DrawSkipHint();
                return;
            }
            // the panels slide in from the sides once the clouds have gone
            float u = th.Timings.panelFade > 0 ? Mathf.Clamp01((t - intro) / th.Timings.panelFade) : 1, e = 1 - (1 - u) * (1 - u) * (1 - u);
            float slide = (1 - e) * 760;
            var lay = MissionSelectLayout.Compute(W, H, campaignCatalog.Missions.Count, S, L);

            // header, top left
            KsTheme.Text(Shift(lay.Campaign, -slide), T("select.campaign"), S.label, th.Accent, true, TextAnchor.MiddleLeft);
            KsTheme.Title(Shift(lay.Title, -slide), T("select.title"), S.bigTitle, th.Text);

            var art = KernelSiegeArt.Load();
            for (int i = 0; i < lay.Cards.Length; i++) DrawMissionCard(Shift(lay.Cards[i], -slide), i, art);
            DrawMissionDetails(lay, slide);

            // bottom: Back, the key hint on its glass strip, PLAY MISSION
            var m = campaignCatalog.Missions[selectIndex];
            bool canPlay = campaignCatalog.CanPlay(m, campaignProgress) && LoadedMission(m.id) != null;
            if (KsTheme.Button(Shift(lay.Back, -slide), T("select.back"))) { LeaveCampaign(); return; }
            if (KsTheme.Button(Shift(lay.Play, slide), T("select.play"), null, true, canPlay)) PlaySelectedMission();
            string keys = T("select.keys");
            float kw = Mathf.Min(lay.HintArea.width, KsMenuGfx.TextWidth(th.BodyFont, keys, S.small) + 2 * 28);
            var strip = new Rect(lay.HintArea.center.x - kw / 2, lay.HintArea.y, kw, lay.HintArea.height);
            if (Event.current.type == EventType.Repaint) KsGui.Fill(strip, th.HintGlass);
            KsTheme.Text(strip, keys, S.small, th.Muted, false, TextAnchor.MiddleCenter);
            if (CampaignCatalog.DemoUnlockAll)
            {
                // demo mode badge, top right
                string demo = T("select.demo");
                float dw = KsMenuGfx.TextWidth(th.BoldFont, demo, S.label) + 2 * 22;
                var badge = new Rect(W - 30 - dw, 26, dw, 40);
                if (Event.current.type == EventType.Repaint) KsGui.Fill(badge, th.HintGlass);
                KsTheme.Text(badge, demo, S.label, th.Warning, true, TextAnchor.MiddleCenter);
            }
        }

        static Rect Shift(Rect r, float dx) { return new Rect(r.x + dx, r.y, r.width, r.height); }

        void DrawSkipHint()
        {
            var th = campaignTheme;
            KsTheme.Text(new Rect(0, KsGui.H - 56, KsGui.W - 30, 36), T("intro.skip"), th.Sizes.small, new Color(th.Muted.r, th.Muted.g, th.Muted.b, 0.85f), false, TextAnchor.MiddleRight);
        }

        void DrawMissionCard(Rect r, int i, KernelSiegeArt art)
        {
            var th = campaignTheme; var S = th.Sizes; var L = th.Select;
            var m = campaignCatalog.Missions[i];
            bool selected = i == selectIndex, open = campaignCatalog.IsOpen(m, campaignProgress), playable = campaignCatalog.CanPlay(m, campaignProgress);
            bool hover = r.Contains(Event.current.mousePosition);
            KsTheme.Panel(r, selected ? th.Accent : th.Border, selected ? 0.85f : hover ? 0.45f : 0.2f, null, th.CardGlass, true);
            if (selected && Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x - L.selectedBorder - 6, r.y + 14, L.selectedBorder, r.height - 28), th.Accent);
            var p = MissionSelectLayout.PartsOf(r, S, L);

            // thumbnail: dimmed when locked, a dark silhouette for a classified mission, with the lock on top
            Texture tex = m.thumbnail == CampaignCatalog.LiveThumbnail ? (Texture)liveThumb : art.CampaignTexture(m.thumbnail);
            if (Event.current.type == EventType.Repaint)
            {
                KsGui.Fill(p.Thumb, th.Glass);
                if (tex != null)
                {
                    var old = GUI.color;
                    GUI.color = m.silhouette ? th.Silhouette : !open ? new Color(0.42f, 0.4f, 0.5f, 1) : Color.white;
                    GUI.DrawTexture(p.Thumb, tex, ScaleMode.ScaleAndCrop);
                    GUI.color = old;
                }
                Color frame = selected ? th.Accent : th.Border;
                KsGui.Fill(new Rect(p.Thumb.x, p.Thumb.y, p.Thumb.width, 1), frame); KsGui.Fill(new Rect(p.Thumb.x, p.Thumb.yMax - 1, p.Thumb.width, 1), frame);
                KsGui.Fill(new Rect(p.Thumb.x, p.Thumb.y, 1, p.Thumb.height), frame); KsGui.Fill(new Rect(p.Thumb.xMax - 1, p.Thumb.y, 1, p.Thumb.height), frame);
                if (!open || m.silhouette)
                {
                    float s = Mathf.Min(p.Thumb.height * 0.42f, 64);
                    KsGui.Icon(new Rect(p.Thumb.center.x - s / 2, p.Thumb.center.y - s / 2, s, s), KsIcon.Lock, th.Locked);
                }
            }
            KsTheme.Title(p.Number, T("select.mission", m.number), S.label, selected ? th.Accent : th.Muted, TextAnchor.MiddleLeft, false);
            if (!open) KsTheme.Tag(p.Tag, T("select.locked"), th.Locked);
            else if (!m.playable) KsTheme.Tag(p.Tag, T("select.comingSoon"), th.ComingSoon);
            KsTheme.Title(p.Name, m.name.ToUpperInvariant(), S.title, open ? th.Text : th.Muted, TextAnchor.MiddleLeft, selected);
            KsTheme.Text(p.Line, CardLine(th, campaignCatalog, campaignProgress, m), S.body, open ? th.Text : th.Muted, false, TextAnchor.MiddleLeft);
            string best = CardBest(th, campaignProgress, m);
            if (m.playable && best == null)
            {
                string label = T("select.best");
                float lw = KsMenuGfx.TextWidth(th.BoldFont, label, S.label) + 14;
                KsTheme.Text(p.Best, label, S.label, th.Muted, true, TextAnchor.MiddleLeft);
                KsGui.Stars(new Rect(p.Best.x + lw, p.Best.y, 3 * (L.starSize + 6), p.Best.height), campaignProgress.BestStars(m.id), 3, L.starSize, 6);
            }
            else if (best != null) KsTheme.Text(p.Best, best, S.label, th.Muted, false, TextAnchor.MiddleLeft);

            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
            {
                if (selectIndex == i && Event.current.clickCount > 1 && playable) PlaySelectedMission();
                selectIndex = i; Event.current.Use();
            }
        }

        void DrawMissionDetails(MissionSelectLayout lay, float slide)
        {
            var th = campaignTheme; var S = th.Sizes;
            var m = campaignCatalog.Missions[selectIndex];
            var d = Shift(lay.Details, slide);
            KsTheme.Panel(d, th.Accent, 0.5f, T("select.mission", m.number));
            KsTheme.Title(Shift(lay.DetailsName, slide), m.name.ToUpperInvariant(), S.bigTitle, campaignCatalog.IsOpen(m, campaignProgress) ? th.Accent : th.Muted);
            var body = Shift(lay.DetailsBody, slide);
            float y = body.y;
            foreach (var row in MissionDetailRows(th, campaignCatalog, campaignProgress, m, LoadedMission(m.id) ?? campaignMission))
            {
                KsTheme.Text(new Rect(body.x, y, body.width, RowLabelHeight(th)), row.Key, S.label, th.Accent, true, TextAnchor.MiddleLeft);
                y += RowLabelHeight(th);
                foreach (var line in Wrap(th.BodyFont, row.Value, S.body, body.width))
                {
                    KsTheme.Text(new Rect(body.x, y, body.width, RowLineHeight(th)), line, S.body, th.Text, false, TextAnchor.MiddleLeft);
                    y += RowLineHeight(th);
                }
                y += th.Select.rowGap;
            }
        }
    }
}
