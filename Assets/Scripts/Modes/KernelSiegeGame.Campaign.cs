using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Mode 3 - Defense Campaign, Mission 1 "Power On".
    // Phase 2A: the map built from the level JSON. Phase 2B: intro, briefing and deployment.
    // Phase 3A: Stage 1 playback (angled camera, controls, simple HUD). Analysis, the one change, Stage 2 and results: 3B.
    public partial class KernelSiegeGame
    {
        enum CampaignPhase { Select, FlyDown, Intro, Briefing, Deploy, Playing, Analysis, Change, Results }

        CampaignMapView campaignMap;
        MissionDefinition campaignMission;
        LevelFile campaignLevel;
        // every playable mission that loaded, by id (Mission 1 always; Mission 2 when its files are valid)
        readonly Dictionary<string, MissionDefinition> campaignMissions = new Dictionary<string, MissionDefinition>();
        readonly Dictionary<string, LevelFile> campaignLevels = new Dictionary<string, LevelFile>();

        // Switches the campaign to another loaded mission and rebuilds the map (mission select, before the fly-down).
        bool UseMission(string id)
        {
            MissionDefinition m; LevelFile l;
            if (!campaignMissions.TryGetValue(id, out m) || !campaignLevels.TryGetValue(id, out l)) return false;
            if (campaignMission == m) return true;
            campaignMission = m; campaignLevel = l;
            deployment.Clear(); stageResult = null; missionResult = null; firstPlacements = null; stagePlacements.Clear(); pending.Clear(); pendingMove.Clear();
            campaignMap.Build(campaignLevel, campaignMission);
            campaignMap.SetVisible(false);
            return true;
        }

        void LoadExtraMission(TextAsset mission, TextAsset level, string missionPath, string levelPath)
        {
            try
            {
                var m = mission != null ? MissionLoader.FromJson(mission.text, System.IO.Path.GetFileName(missionPath)) : MissionLoader.FromAssetsFile(missionPath);
                var l = level != null ? LevelLoader.FromJson(level.text, System.IO.Path.GetFileName(levelPath)) : LevelLoader.FromAssetsFile(levelPath);
                LevelLoader.CheckAgainst(l, m);
                campaignMissions[m.Id] = m; campaignLevels[m.Id] = l;
            }
            catch (ArgumentException e) { Debug.LogWarning(System.IO.Path.GetFileName(missionPath) + " is not available: " + e.Message); }
        }

        MissionDefinition LoadedMission(string id) { MissionDefinition m; return id != null && campaignMissions.TryGetValue(id, out m) ? m : null; }
        string campaignError, campaignNotice;
        CampaignPhase campaignPhase;
        float introStart;
        readonly SortedDictionary<int, SchedulingAlgorithm> deployment = new SortedDictionary<int, SchedulingAlgorithm>();
        SchedulingAlgorithm deploySelected = SchedulingAlgorithm.FCFS;
        int deployHover;
        CampaignPlayback playback;
        CampaignAnimation campaignAnimation;   // tuning of the Full animations (GameData/Animation)
        bool animationFull;                    // Full or Simple playback look (default from the data file)
        StageResult stageResult;
        CampaignDefeatCinematic defeat;         // the Crystal Tower breaking apart after a lost stage
        bool defeatSeen; float defeatDoneAt = -1;
        bool panning;

        const float TopBar = 94, CardBar = 186;

        void OpenCampaign()
        {
            campaignError = null; campaignNotice = null;
            try
            {
                var art = KernelSiegeArt.Load();
                campaignMissions.Clear(); campaignLevels.Clear();
                var m1 = art.Mission1 != null ? MissionLoader.FromJson(art.Mission1.text, "mission1_power_on.json") : MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
                var l1 = art.Level1 != null ? LevelLoader.FromJson(art.Level1.text, "level1_power_on_v2.json") : LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
                LevelLoader.CheckAgainst(l1, m1);
                campaignMissions[m1.Id] = m1; campaignLevels[m1.Id] = l1;
                // Missions 2 and 3: a broken or missing file only disables that mission, Mission 1 still plays
                LoadExtraMission(art.Mission2, art.Level2, MissionLoader.Mission2Path, LevelLoader.Level2Path);
                LoadExtraMission(art.Mission3, art.Level3, MissionLoader.Mission3Path, LevelLoader.Level3Path);
                campaignMission = m1; campaignLevel = l1;
                campaignAnimation = art.CampaignAnimationJson != null ? CampaignAnimation.FromJson(art.CampaignAnimationJson.text) : CampaignAnimation.FromAssetsFile();
                animationFull = MenuSettings.AnimationFull(campaignAnimation.FullByDefault);   // Settings > Default animation (unset = data file)
                LoadCampaignTheme(art);
                LoadMissionSelect(art);
                if (campaignMission.Presentation == null)
                    throw new MissionDataException("mission1_power_on.json", new List<string> { "presentation: the intro and deployment camera block is missing" });
            }
            catch (ArgumentException e) { campaignError = e.Message; campaignMission = null; campaignLevel = null; Debug.LogError(e.Message); }

            player.Pause();
            board.SetVisible(false);
            if (campaignMap == null)
            {
                campaignMap = new GameObject("CampaignMapView").AddComponent<CampaignMapView>();
                campaignMap.transform.SetParent(transform, false);
                campaignMap.Init();
            }
            view = View.CampaignMap;
            if (campaignError == null) { campaignMap.Build(campaignLevel, campaignMission); OpenMissionSelect(); }
            else campaignMap.SetVisible(false);
            EndGuiPass();
        }

        void CloseCampaign()
        {
            StopDefeat();
            ReleaseBlur();
            HideMissionSelect();
            if (playback != null) playback.Stop();
            if (campaignMap != null)
            {
                campaignMap.SetCloudCover(1); campaignMap.ShowRange(0, Color.clear); campaignMap.SetHoverPad(0); campaignMap.ShowGateIntel(null, Color.clear);
                campaignMap.ClearTowers(); campaignMap.SetVisible(false);
            }
            if (board != null) board.SetVisible(true);
        }

        void LeaveCampaign() { CloseCampaign(); OpenMenu(); }

        Vector3 DeployRotation { get { var p = campaignMission.Presentation; return new Vector3(p.DeployPitch, p.DeployYaw, p.DeployRoll); } }

        // The island sits between the top bar and the tower cards in every phase, so the intro lands on the deployment view.
        Rect CampaignFocus(float w, float h)
        {
            if (campaignPhase == CampaignPhase.Playing && campaignError == null && stageResult != null) return PlayingFocus(w, h);
            if (campaignPhase == CampaignPhase.Select || campaignPhase == CampaignPhase.FlyDown) return new Rect(0, 0, 1, 1);
            if (campaignError == null && IntelShowing) return IntelFocus(w, h);
            float bottom = campaignPhase == CampaignPhase.Change ? (MultiStage ? (ChangesPanelHeight + 28) : 308) / h : (CardBar + 8) / h;
            return Rect.MinMaxRect(0.02f, bottom, 0.98f, 1 - (TopBar + 16) / h);
        }

        const float ControlBar = 84;

        // ------------------------------------------------------------------ per frame
        void CampaignKeys()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (campaignError == null && MissionSelectKeys(k, mouse)) return;
            if (campaignError == null && campaignPhase == CampaignPhase.Intro)
            {
                bool skip = Time.unscaledTime - introStart > 0.15f &&
                    ((k != null && k.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)));
                if (skip) EndIntro(); else UpdateIntro();
                return;
            }
            if (k != null && k.escapeKey.wasPressedThisFrame) { LeaveCampaign(); return; }
            if (campaignError == null) { if (IntelKeys(k)) return; UpdateIntelMap(); }
            if (campaignError == null && campaignPhase == CampaignPhase.Briefing && k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) { campaignPhase = CampaignPhase.Deploy; campaignNotice = null; return; }
            if (campaignError == null && WeaponIntroOpen && k != null && Time.unscaledTime - weaponIntroStart > 0.3f && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) { NextWeaponIntro(); return; }
            if (campaignError == null && campaignPhase == CampaignPhase.Playing) PlaybackInput(k, mouse);
        }

        // Space = pause, Right arrow = step, 1/2/3 = 1x/2x/4x; mouse wheel = zoom, drag = pan.
        void PlaybackInput(UnityEngine.InputSystem.Keyboard k, UnityEngine.InputSystem.Mouse mouse)
        {
            if (playback == null || playback.Stage == null) return;
            ShowTowerDamage();
            if (DefeatInput(k, mouse)) return;
            if (k != null)
            {
                if (k.spaceKey.wasPressedThisFrame) playback.Paused = !playback.Paused;
                if (k.rightArrowKey.wasPressedThisFrame) playback.Step();
                if (k.digit1Key.wasPressedThisFrame) playback.Speed = 1;
                if (k.digit2Key.wasPressedThisFrame) playback.Speed = 2;
                if (k.digit3Key.wasPressedThisFrame) playback.Speed = 4;
                if (k.aKey.wasPressedThisFrame) { animationFull = !animationFull; playback.SetFull(animationFull); }
            }
            if (mouse == null) { HudInput(k, null, false); return; }
            var pos = mouse.position.ReadValue();
            float scale = Mathf.Max(0.3f, KsGui.Scale);
            float fromTop = (Screen.height - pos.y) / scale;
            bool overMap = fromTop > TopBar && !OverHud(pos) && !(playback.Finished && StagePanelRect().Contains(new Vector2(pos.x / scale, fromTop)));
            HudInput(k, mouse, overMap);
            float wheel = mouse.scroll.ReadValue().y;
            if (overMap && Mathf.Abs(wheel) > 0.01f)
                campaignMap.Zoom = Mathf.Clamp(campaignMap.Zoom * (wheel > 0 ? 0.88f : 1 / 0.88f), campaignMission.Presentation.MinZoom, 1);
            if (mouse.leftButton.wasPressedThisFrame) panning = overMap;
            if (!mouse.leftButton.isPressed) panning = false;
            if (panning)
            {
                var d = mouse.delta.ReadValue();
                float worldPerPixel = 2 * campaignMap.Camera.orthographicSize / Mathf.Max(1, Screen.height);
                campaignMap.Pan -= d * worldPerPixel;
                campaignMap.Snap = true;
            }
        }

        // Warning cracks on the target as crystals are stolen (thresholds in the animation data file, scaled to the
        // mission's crystal count).
        void ShowTowerDamage()
        {
            var dd = campaignAnimation.Data.defeat;
            int crystals = campaignMission.Crystals, stolen = crystals - playback.CrystalsShown;
            campaignMap.SetTowerDamage(stolen >= dd.WarnBig(crystals) ? 2 : stolen >= dd.WarnSmall(crystals) ? 1 : 0);
        }

        // A lost stage ends with the defeat cinematic; a click or a key skips it. It owns the input while it plays.
        bool DefeatInput(UnityEngine.InputSystem.Keyboard k, UnityEngine.InputSystem.Mouse mouse)
        {
            if (defeat == null || !defeat.Playing)
            {
                if (defeatSeen || !playback.Finished || !stageResult.Defeated) return false;
                if (defeat == null) defeat = campaignMap.gameObject.AddComponent<CampaignDefeatCinematic>();
                defeatSeen = true; defeatDoneAt = -1; panning = false;
                playback.Paused = true;
                defeat.Begin(campaignMap, campaignAnimation);
            }
            bool any = (k != null && k.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame));
            if (!defeat.Done && any && defeat.Age > 0.15f) defeat.Skip();
            if (defeat.Done && defeatDoneAt < 0) defeatDoneAt = Time.unscaledTime;
            return true;
        }

        void StopDefeat() { if (defeat != null) defeat.Stop(); defeatSeen = false; defeatDoneAt = -1; }

        // ------------------------------------------------------------------ intro
        void StartIntro()
        {
            var p = campaignMission.Presentation;
            campaignPhase = CampaignPhase.Intro;
            introStart = Time.unscaledTime;
            deployment.Clear(); deployHover = 0; campaignNotice = null;
            campaignMap.ClearTowers();
            campaignMap.ViewRotation = DeployRotation + new Vector3(0, p.StartYaw, 0);
            campaignMap.Zoom = p.StartZoom; campaignMap.Snap = true;
            if (campaignTheme != null) campaignMap.CloudClearFraction = campaignTheme.Timings.cloudClearFraction;
            campaignMap.BuildCloudCover(p.CloudCount);
            campaignMap.SetTowerLight(0);
        }

        void UpdateIntro()
        {
            var p = campaignMission.Presentation;
            float t = Time.unscaledTime - introStart;
            campaignMap.SetCloudCover(t / p.CloudsOpenSeconds);
            float u = Mathf.Clamp01(t / p.CameraSeconds), e = 1 - (1 - u) * (1 - u) * (1 - u);   // ease out: fast from high above, settles gently
            campaignMap.Zoom = Mathf.Lerp(p.StartZoom, 1, e);
            campaignMap.ViewRotation = DeployRotation + new Vector3(0, p.StartYaw * (1 - e), 0);
            campaignMap.SetTowerLight(p.TowerLightSeconds > 0 ? (t - p.TowerLightStart) / p.TowerLightSeconds : (t >= p.TowerLightStart ? 1 : 0));
            if (t >= p.IntroEnd) EndIntro();
        }

        void EndIntro()
        {
            campaignMap.SetCloudCover(1);
            campaignMap.Zoom = 1; campaignMap.ViewRotation = DeployRotation; campaignMap.Snap = true;
            campaignMap.SetTowerLight(1);
            campaignPhase = CampaignPhase.Briefing;
            InvalidateBlur();
        }

        // ------------------------------------------------------------------ drawing
        void DrawCampaignMap()
        {
            KsGui.Theme = campaignError == null ? campaignTheme : null;
            try { DrawCampaignScreens(); }
            finally { KsGui.Theme = null; }
        }

        void DrawCampaignScreens()
        {
            float W = KsGui.W;
            if (campaignMap != null && Event.current.type == EventType.Repaint) campaignMap.Snap = campaignError == null && (campaignPhase == CampaignPhase.Intro || panning);
            if (campaignMap != null && Event.current.type == EventType.Repaint && hudRangePad != 0 && campaignPhase != CampaignPhase.Playing) SyncHudRange(false);
            if (campaignError != null) { DrawPlainErrorBar(); DrawCampaignError(); return; }
            switch (campaignPhase)
            {
                case CampaignPhase.Select: DrawMissionSelect(); break;
                case CampaignPhase.FlyDown: DrawSkipHint(); break;
                case CampaignPhase.Intro: DrawIntro(); break;
                case CampaignPhase.Briefing: DrawBriefing(); break;
                case CampaignPhase.Deploy:
                    DrawPadNumbers();
                    DrawCampaignTopBar(MissionHeader(), T("deploy.subtitle", campaignMission.TowerBudget));
                    if (KsGui.Button(new Rect(W - 24 - 150 - 16 - 170, 24, 170, 48), T("deploy.briefing"))) campaignPhase = CampaignPhase.Briefing;
                    DrawDeployment();
                    break;
                case CampaignPhase.Playing: DrawStageHud(); break;
                case CampaignPhase.Analysis: DrawAnalysis(); break;
                case CampaignPhase.Change: DrawChange(); break;
                case CampaignPhase.Results: DrawResults(); break;
            }
        }

        // The mission or theme file could not be read: plain look (the theme may be what is broken).
        void DrawPlainErrorBar()
        {
            float W = KsGui.W;
            KsGui.Fill(new Rect(0, 0, W, TopBar - 2), KsColors.Panel);
            KsGui.Fill(new Rect(0, TopBar - 2, W, 2), KsColors.Accent);
            KsGui.Text(new Rect(28, 14, 900, 40), "DEFENSE CAMPAIGN", 28, KsColors.Text, true);
            KsGui.Text(new Rect(28, 54, W - 400, 30), "The mission could not be opened.", 18, KsColors.Muted);
            if (KsGui.Button(new Rect(W - 170, 24, 140, 44), "< Menu", size: 18)) LeaveCampaign();
        }

        void DrawCampaignError()
        {
            float W = KsGui.W, H = KsGui.H;
            var r = new Rect(W / 2 - 460, 180, 920, Mathf.Min(H - 260, 520));
            KsGui.Panel(r, KsColors.Bad);
            KsGui.Text(new Rect(r.x + 24, r.y + 18, r.width - 48, 40), "The mission data could not be loaded", 26, KsColors.Bad, true);
            KsGui.Text(new Rect(r.x + 24, r.y + 64, r.width - 48, r.height - 80), campaignError, 17, KsColors.Text, false, TextAnchor.UpperLeft, true);
        }

        void DrawIntro()
        {
            var p = campaignMission.Presentation; var th = campaignTheme;
            float W = KsGui.W, H = KsGui.H, t = Time.unscaledTime - introStart;
            // dark until the first clouds move, so no gap between them shows
            float dark = 1 - Mathf.Clamp01(t / (p.CloudsOpenSeconds * 0.3f));
            if (dark > 0) KsGui.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.07f, dark));
            float a = p.TitleFadeSeconds > 0 ? Mathf.Clamp01((t - p.TitleStart) / p.TitleFadeSeconds) : (t >= p.TitleStart ? 1 : 0);
            if (a > 0)
            {
                var band = new Rect(0, H * 0.14f, W, 170);
                KsGui.Fill(band, new Color(th.Glass.r, th.Glass.g, th.Glass.b, 0.8f * a));
                KsGui.Fill(new Rect(0, band.y, W, 2), new Color(th.Accent.r, th.Accent.g, th.Accent.b, 0.8f * a));
                KsGui.Fill(new Rect(0, band.yMax - 2, W, 2), new Color(th.Accent.r, th.Accent.g, th.Accent.b, 0.8f * a));
                KsTheme.Title(new Rect(0, band.y + 22, W, 80), MissionHeader(), th.Sizes.bigTitle + 12, new Color(th.Accent.r, th.Accent.g, th.Accent.b, a), TextAnchor.MiddleCenter);
                KsTheme.Text(new Rect(0, band.y + 108, W, 40), campaignMission.Campaign, th.Sizes.body, new Color(th.Text.r, th.Text.g, th.Text.b, a), false, TextAnchor.MiddleCenter);
            }
            KsTheme.Text(new Rect(0, H - 56, W - 30, 36), T("intro.skip"), th.Sizes.small, new Color(th.Muted.r, th.Muted.g, th.Muted.b, 0.85f), false, TextAnchor.MiddleRight);
        }

        string MissionNumber()
        {
            var e = campaignCatalog != null && campaignMission != null ? campaignCatalog.Get(campaignMission.Id) : null;
            return e != null ? e.number.ToString() : "1";
        }

        // "0-1 crystals stolen" -> 3 stars ... "10 stolen" -> -1 (Defeat), from the mission's star table.
        List<KeyValuePair<string, int>> StarRules(MissionDefinition m)
        {
            var rows = new List<KeyValuePair<string, int>>();
            int low = 0;
            foreach (var band in m.Stars)
            {
                string range = band.MaxStolen == low ? low.ToString() : low + " - " + band.MaxStolen;
                rows.Add(new KeyValuePair<string, int>(T("briefing.stolen", range), band.Stars));
                low = band.MaxStolen + 1;
            }
            if (low < m.Crystals) rows.Add(new KeyValuePair<string, int>(T("briefing.stolen", low + " - " + (m.Crystals - 1)), 0));
            rows.Add(new KeyValuePair<string, int>(T("briefing.stolen", m.Crystals), -1));
            return rows;
        }

        string LockLabel(SchedulingAlgorithm a)
        {
            int unlock = campaignMission.UnlockStage(a);
            return unlock > 0 ? T("tower.unlocksAfter", unlock) : T("tower.notAvailable");
        }

        // ------------------------------------------------------------------ deployment
        void DrawDeployment()
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            float W = KsGui.W, H = KsGui.H;
            bool deploy = campaignPhase == CampaignPhase.Deploy;

            // hover / click on platforms (only over the map area, never through the bars)
            var ev = Event.current;
            Vector2 mp = ev.mousePosition;
            int hover = deploy && mp.y > TopBar && mp.y < H - CardBar ? PadAt(mp) : 0;
            if (ev.type == EventType.Repaint)
            {
                deployHover = hover;
                campaignMap.SetHoverPad(hover);
                SchedulingAlgorithm? on = hover > 0 ? campaignMap.TowerOn(hover) : null;
                campaignMap.ShowRange(hover, KsColors.Tower(on ?? deploySelected));
            }
            if (deploy && ev.type == EventType.MouseDown && ev.button == 0 && hover > 0) { TogglePad(hover); ev.Use(); }
            if (deploy && deployHover > 0) DrawPadTip(deployHover);

            // bottom bar: tower cards, budget, start
            var bar = new Rect(0, H - CardBar, W, CardBar);
            if (ev.type == EventType.Repaint)
            {
                KsGui.Fill(bar, new Color(th.Glass.r, th.Glass.g, th.Glass.b, 0.94f));
                KsGui.Fill(new Rect(0, bar.y, W, 2), th.Accent);
                KsGui.Fill(new Rect(0, bar.y - 6, W, 6), new Color(th.Accent.r, th.Accent.g, th.Accent.b, 0.12f));
            }
            // up to 2 types: wide cards (Mission 1); more (Mission 2 has 4): narrower, compact cards left of the budget block
            int nt = m.TowerTypes.Count;
            float cardGap = nt >= 6 ? 10 : 16;   // 6 types (Mission 3): a little more room for each name
            float cardW = Mathf.Min(480, (W - 600 - 24 - cardGap * (nt - 1)) / Mathf.Max(1, nt));
            for (int i = 0; i < nt; i++) DrawTowerCard(m.TowerTypes[i], new Rect(24 + i * (cardW + cardGap), H - CardBar + 16, cardW, CardBar - 32), deploy);

            float bx = W - 600;
            KsTheme.Text(new Rect(bx, H - CardBar + 14, 260, 30), T("deploy.towers"), S.label, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Title(new Rect(bx, H - CardBar + 44, 260, 56), deployment.Count + " / " + m.TowerBudget, S.bigTitle, deployment.Count == m.TowerBudget ? th.Warning : th.Text, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(bx, H - CardBar + 104, 260, 30), T("deploy.crystals"), S.label, th.Dim, true, TextAnchor.MiddleLeft);
            KsGui.Crystals(new Rect(bx, H - CardBar + 138, 260, 24), m.Crystals, m.Crystals, 18, 5);

            if (deploy)
            {
                if (KsGui.Button(new Rect(W - 310, H - CardBar + 16, 280, 46), T("deploy.clear"), enabled: deployment.Count > 0))
                {
                    deployment.Clear(); campaignMap.ClearTowers(); campaignNotice = null;
                }
                if (KsGui.Button(new Rect(W - 310, H - CardBar + 74, 280, 64), T("deploy.start"), th.Success, deployment.Count > 0, deployment.Count > 0, 24))
                    StartStage();
                if (deployment.Count == 0)
                    KsTheme.Text(new Rect(W - 310, H - CardBar + 140, 280, 30), T("deploy.needOne"), S.small, th.Muted, false, TextAnchor.MiddleCenter);
            }
            if (campaignNotice != null)
            {
                var nr = new Rect(W / 2 - 520, H - CardBar - 64, 1040, 48);
                KsTheme.Panel(nr, th.Warning, 0.4f, null, null, true);
                KsTheme.Text(nr, campaignNotice, S.label, th.Warning, true, TextAnchor.MiddleCenter);
            }
        }

        void DrawTowerCard(MissionTowerType tt, Rect r, bool interactive)
        {
            var th = campaignTheme; var S = th.Sizes;
            bool open = campaignMission.Allows(tt.Algorithm, 0);
            bool selected = open && deploySelected == tt.Algorithm;
            Color c = KsColors.Tower(tt.Algorithm);
            bool hover = interactive && open && r.Contains(Event.current.mousePosition);
            KsTheme.Panel(r, open ? (selected || hover ? c : th.Border) : th.Locked, selected ? 0.8f : hover ? 0.5f : 0, null,
                open ? (selected ? new Color(c.r * 0.2f, c.g * 0.2f, c.b * 0.2f, 0.95f) : th.GlassLight) : th.Glass, true);
            bool compact = r.width < 420;
            bool narrow = r.width < 280;   // 5 tower types (Mission 3): smaller icon, text shrinks to the card
            bool tiny = r.width < 230;     // 6 tower types: small model top-left, the rows below it use the whole card width
            float isz = Mathf.Min(r.height - 16, tiny ? 44 : narrow ? 52 : compact ? 72 : 104);
            var icon = tiny ? new Rect(r.x + 8, r.y + 8, isz, isz) : new Rect(r.x + 10, r.center.y - isz / 2, isz, isz);
            DrawIcon(icon, TowerIconTex(tt.Algorithm), open ? Color.white : new Color(0.32f, 0.34f, 0.4f, 0.85f));
            float x = icon.xMax + 12, w = r.xMax - 16 - x;
            float titleX = tiny ? icon.xMax + 8 : x, titleW = tiny ? r.xMax - 10 - titleX : w;
            if (tiny) { x = r.x + 12; w = r.width - 24; }
            string title = tt.Name.ToUpperInvariant();
            int tsize = S.title;
            if (compact) while (tsize > S.minText && KsTheme.TitleWidth(th, title, tsize) > titleW) tsize--;
            KsTheme.Title(new Rect(titleX, r.y + 10, compact ? titleW : titleW - 100, 40), title, tsize, open ? th.Text : th.Muted, TextAnchor.MiddleLeft, false);
            if (compact) KsTheme.Tag(new Rect(x, r.y + 54, Mathf.Min(w, 110), 30), TowerInfo.Tag(tt.Algorithm), open ? c : th.Locked, S.label);
            else
            {
                KsTheme.Tag(new Rect(r.xMax - 16 - 92, r.y + 14, 92, 32), TowerInfo.Tag(tt.Algorithm), open ? c : th.Locked, S.label);
                KsTheme.Text(new Rect(x, r.y + 54, w, 30), T("tower." + tt.Algorithm + ".short"), S.label, open ? c : th.Dim, true, TextAnchor.MiddleLeft);
            }
            string kind = TowerKind(tt.Algorithm);
            if (narrow && kind.IndexOf(':') > 0) kind = kind.Substring(0, kind.IndexOf(':'));   // "Non-preemptive"
            KsTheme.Text(new Rect(x, r.y + 86, w, 30), kind, FitSmall(th, kind, w, false), open ? th.Muted : th.Dim, false, TextAnchor.MiddleLeft);
            if (!open)
            {
                float li = Mathf.Min(44, isz);
                KsGui.Icon(new Rect(icon.center.x - li / 2, icon.center.y - li / 2, li, li), KsIcon.Lock, new Color(0.86f, 0.9f, 0.96f));
                string lockText = narrow && campaignMission.UnlockStage(tt.Algorithm) > 0 ? T("tower.unlocksShort", campaignMission.UnlockStage(tt.Algorithm)) : LockLabel(tt.Algorithm);
                KsTheme.Text(new Rect(x, r.y + 116, w, 30), lockText, FitSmall(th, lockText, w, true), th.Warning, true, TextAnchor.MiddleLeft);
            }
            else if (interactive && GUI.Button(r, GUIContent.none, GUIStyle.none)) deploySelected = tt.Algorithm;
        }

        // The theme's small size, shrunk (not below minText) until the line fits the card width.
        static int FitSmall(CampaignTheme th, string text, float w, bool bold)
        {
            int size = th.Sizes.small;
            while (size > th.Sizes.minText && KsMenuGfx.TextWidth(bold ? th.BoldFont : th.BodyFont, text, size) > w) size--;
            return size;
        }

        string TowerKind(SchedulingAlgorithm a) { return T(TowerInfo.Preemptive(a) ? "tower.preemptive" : "tower.nonPreemptive"); }

        void DrawPadTip(int spot)
        {
            Vector2 sp;
            if (!campaignMap.ScreenPoint(campaignMap.PadAnchor(spot), out sp)) return;
            var th = campaignTheme;
            var p = KsGui.FromScreen(sp);
            var on = campaignMap.TowerOn(spot);
            var pad = campaignMission.Pad(spot);
            string action = on.HasValue ? T("deploy.tipRemove", campaignMission.TowerType(on.Value).Name)
                : deployment.Count >= campaignMission.TowerBudget ? T("deploy.tipFull")
                : T("deploy.tipPlace", campaignMission.TowerType(deploySelected).Name);
            var r = new Rect(p.x + 34, p.y - 84, 420, 76);
            if (r.xMax > KsGui.W - 10) r.x = p.x - 34 - r.width;
            KsTheme.Panel(r, KsColors.Tower(on ?? deploySelected), 0.5f, null, null, true);
            KsTheme.Text(new Rect(r.x + 16, r.y + 6, r.width - 32, 32), T("deploy.tipPad", spot, pad != null ? pad.TileCount : 0), th.Sizes.label, th.Text, true, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(r.x + 16, r.y + 38, r.width - 32, 32), action, th.Sizes.small, th.Muted, false, TextAnchor.MiddleLeft);
        }

        // The platform under a GUI point: nearest pad centre within its (projected) radius.
        int PadAt(Vector2 gui)
        {
            int best = 0; float bestD = float.MaxValue;
            var right = campaignMap.Camera.transform.right;
            foreach (int spot in campaignMap.PadNumbers)
            {
                Vector2 c, e;
                var anchor = campaignMap.PadAnchor(spot);
                if (!campaignMap.ScreenPoint(anchor, out c) || !campaignMap.ScreenPoint(anchor + right * campaignMap.PadRadius(spot), out e)) continue;
                Vector2 cg = KsGui.FromScreen(c);
                float radius = Vector2.Distance(cg, KsGui.FromScreen(e)) * 1.15f, d = Vector2.Distance(gui, cg);
                if (d < radius && d < bestD) { best = spot; bestD = d; }
            }
            return best;
        }

        void TogglePad(int spot)
        {
            campaignNotice = null;
            if (deployment.ContainsKey(spot)) { deployment.Remove(spot); campaignMap.SetTower(spot, null); KsAudio.Sfx("remove", 0.7f); return; }
            if (!campaignMission.Allows(deploySelected, 0)) { campaignNotice = T("deploy.lockedNotice", campaignMission.TowerType(deploySelected).Name, LockLabel(deploySelected)); KsAudio.Sfx("ui.back", 0.6f); return; }
            if (deployment.Count >= campaignMission.TowerBudget) { campaignNotice = T("deploy.budgetNotice", campaignMission.TowerBudget); KsAudio.Sfx("ui.back", 0.6f); return; }
            deployment[spot] = deploySelected;
            campaignMap.SetTower(spot, deploySelected);
            PlaceFx(spot);
        }

        // A tower lands on its pad: drop-in with squash and stretch, and the placing sound.
        void PlaceFx(int spot)
        {
            var tv = campaignMap.TowerViewOn(spot);
            if (tv != null) tv.PlayPlace();
            KsAudio.Sfx("place", 0.8f);
        }

        List<TowerPlacement> DeploymentList() { return deployment.Select(kv => new TowerPlacement(kv.Key, kv.Value)).ToList(); }

        void StartStage()
        {
            try { MissionSimulator.ValidatePlacement(campaignMission, DeploymentList(), 0); }
            catch (ArgumentException e) { campaignNotice = e.Message; return; }
            campaignNotice = null;
            StopDefeat();
            campaignMap.SetHoverPad(0); campaignMap.ShowRange(0, Color.clear);
            firstPlacements = DeploymentList(); missionResult = null; stagePlacements.Clear(); stagePlacements.Add(DeploymentList()); pending.Clear(); pendingMove.Clear();
            stageResult = MissionSimulator.RunStage(campaignMission, 0, firstPlacements, campaignMission.Crystals);
            campaignPhase = CampaignPhase.Playing;
            KsAudio.Sfx("wave", 0.7f);
            // the angled game camera (the level's own angle), whole island, then zoom/pan by the player
            campaignMap.ViewRotation = null; campaignMap.Zoom = 1; campaignMap.Pan = Vector2.zero;
            if (playback == null) playback = campaignMap.gameObject.AddComponent<CampaignPlayback>();
            playback.Speed = 1;
            playback.Begin(campaignMap, campaignMission, stageResult, campaignMission.Crystals, campaignAnimation, animationFull);
        }

        void ReplayStage()
        {
            StopDefeat();
            foreach (var p in stageResult.Placements) campaignMap.SetTower(p.Pad, p.Algorithm);   // tiers are set again from the records
            playback.Begin(campaignMap, campaignMission, stageResult, stageResult.CrystalsAtStart, campaignAnimation, animationFull);
        }

        void BackToDeployment()
        {
            StopDefeat();
            playback.Stop();
            campaignMap.SetTowerDamage(0);
            foreach (var kv in deployment) campaignMap.SetTower(kv.Key, kv.Value);
            campaignMap.SetCrystals(campaignMission.Crystals);
            campaignMap.ViewRotation = DeployRotation; campaignMap.Zoom = 1; campaignMap.Pan = Vector2.zero;
            campaignPhase = CampaignPhase.Deploy;
        }

        // ------------------------------------------------------------------ stage playback HUD: KernelSiegeGame.CampaignHud.cs (Phase 4)

        // KERNEL PANIC: dark screen, the title, then Retry / Back to menu (and the mission results, as before).
        void DrawDefeat()
        {
            float W = KsGui.W, H = KsGui.H;
            var th = campaignTheme; var S = th.Sizes;
            var c = defeat;
            if (c.Fade > 0.001f) KsGui.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, c.Fade));
            if (!c.Done) KsTheme.Text(new Rect(0, H - 64, W - 36, 40), T("defeat.skip"), S.small, new Color(1, 1, 1, 0.6f), false, TextAnchor.MiddleRight);
            float y = H * 0.16f;
            if (c.TextAlpha > 0)
            {
                float a = c.TextAlpha; var red = th.Danger;
                KsTheme.Title(new Rect(0, y, W, 110), T("defeat.title"), 84, new Color(red.r, red.g, red.b, a), TextAnchor.MiddleCenter);
                KsGui.Fill(new Rect(W / 2 - 300, y + 116, 600, 2), new Color(red.r, red.g, red.b, 0.7f * a));
                KsTheme.Title(new Rect(0, y + 124, W, 50), T("defeat.subtitle"), S.title, new Color(th.Text.r, th.Text.g, th.Text.b, 0.92f * a), TextAnchor.MiddleCenter, false);
            }
            if (!c.Done) return;
            var r = new Rect(W / 2 - 380, y + 210, 760, 280);
            KsTheme.Panel(r, th.Danger, 0.6f, T("defeat.panel"));
            var s = stageResult;
            KsTheme.Text(new Rect(r.x + 32, r.y + S.headerHeight + 16, r.width - 64, 36), T("defeat.allStolen"), S.title, th.Danger, true, TextAnchor.MiddleCenter);
            KsTheme.Text(new Rect(r.x + 32, r.y + S.headerHeight + 56, r.width - 64, 70), T("defeat.line", s.StageIndex + 1, s.StageName, s.Turns.Count), S.body, th.Muted, false, TextAnchor.UpperCenter, true);
            bool ready = defeatDoneAt >= 0 && Time.unscaledTime - defeatDoneAt > 0.3f;
            if (KsGui.Button(new Rect(r.x + 32, r.yMax - 84, 300, 60), T("defeat.retry"), th.Accent, true, ready, 24)) { RetryMission(); return; }
            if (KsGui.Button(new Rect(r.xMax - 332, r.yMax - 84, 300, 60), T("defeat.menu"), enabled: ready, size: 22)) { LeaveCampaign(); return; }
            if (KsGui.Button(new Rect(W / 2 - 160, r.yMax + 20, 320, 50), T("defeat.results"), enabled: ready, size: 20))
            {
                StopDefeat();
                if (missionResult == null) missionResult = RunPlayed();
                ShowResults();
            }
        }

        Rect StagePanelRect() { return CampaignHudLayout.StagePanel(KsGui.W, KsGui.H); }

        void DrawStageComplete()
        {
            var r = StagePanelRect();
            var th = campaignTheme; var S = th.Sizes;
            var s = stageResult;
            int destroyed = s.Enemies.Count(e => e.Completed), missed = s.Enemies.Count(e => e.Missed);
            Color col = missed == 0 ? th.Success : th.Warning;
            KsTheme.Panel(r, col, 0.6f, T("stage.complete", s.StageName.ToUpperInvariant()));
            string[] rows =
            {
                T("stage.completed"), destroyed + " / " + s.Enemies.Count,
                T("stage.missed"), missed.ToString(),
                T("stage.crystalsLeft"), playback.CrystalsShown + " / " + campaignMission.Crystals,
                T("stage.turns"), s.Turns.Count.ToString(),
            };
            for (int i = 0; i < rows.Length; i += 2)
            {
                float y = r.y + S.headerHeight + 16 + i / 2 * 46;
                if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x + 24, y, r.width - 48, 40), th.Row);
                KsTheme.Text(new Rect(r.x + 38, y, r.width - 220, 40), rows[i], S.label, th.Text, false, TextAnchor.MiddleLeft);
                KsTheme.Text(new Rect(r.xMax - 220, y, 182, 40), rows[i + 1], S.label + 2, i == 2 && missed > 0 ? th.Warning : th.Accent, true, TextAnchor.MiddleRight);
            }
            bool last = s.StageIndex >= campaignMission.Stages.Count - 1 || s.Defeated;
            if (s.Defeated) KsTheme.Text(new Rect(r.x + 24, r.yMax - 116, r.width - 48, 30), T("stage.defeat"), S.small, th.Danger, true);
            float bw = (r.width - 48 - 24 - 260) / 2;
            if (KsGui.Button(new Rect(r.x + 24, r.yMax - 76, bw, 54), T("stage.watchAgain"))) ReplayStage();
            if (s.StageIndex == 0 && KsGui.Button(new Rect(r.x + 36 + bw, r.yMax - 76, bw, 54), T("stage.toDeployment"))) BackToDeployment();
            if (KsGui.Button(new Rect(r.xMax - 284, r.yMax - 76, 260, 54), last ? T("stage.toResults") : T("stage.toAnalysis"), th.Accent, true))
            {
                if (last) { if (missionResult == null) missionResult = RunPlayed(); ShowResults(); }
                else ShowAnalysis();
            }
        }

        void DrawPadNumbers()
        {
            var th = campaignTheme;
            foreach (int spot in campaignMap.PadNumbers)
            {
                Vector2 sp;
                var tower = campaignMap.TowerOn(spot);
                if (!campaignMap.ScreenPoint(campaignMap.PadAnchor(spot) + campaignMap.Camera.transform.up * (campaignMap.PadRadius(spot) + 0.15f), out sp)) continue;
                var p = KsGui.FromScreen(sp);
                var r = new Rect(p.x - 20, p.y - 36, 40, 34);
                Color c = tower.HasValue ? KsColors.Tower(tower.Value) : th.Muted;
                KsTheme.Tag(r, spot.ToString(), new Color(0.02f, 0.04f, 0.07f, 0.88f), th.Sizes.label);
                if (Event.current.type == EventType.Repaint) KsGui.Outline(r, c, 2);
            }
        }
    }
}
