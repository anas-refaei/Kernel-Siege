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
        enum CampaignPhase { Intro, Briefing, Deploy, Playing, Analysis, Change, Results }

        CampaignMapView campaignMap;
        MissionDefinition campaignMission;
        LevelFile campaignLevel;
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
                campaignMission = art.Mission1 != null ? MissionLoader.FromJson(art.Mission1.text, "mission1_power_on.json") : MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
                campaignLevel = art.Level1 != null ? LevelLoader.FromJson(art.Level1.text, "level1_power_on_v2.json") : LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
                LevelLoader.CheckAgainst(campaignLevel, campaignMission);
                campaignAnimation = art.CampaignAnimationJson != null ? CampaignAnimation.FromJson(art.CampaignAnimationJson.text) : CampaignAnimation.FromAssetsFile();
                animationFull = campaignAnimation.FullByDefault;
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
            if (campaignError == null) { campaignMap.Build(campaignLevel, campaignMission); StartIntro(); }
            else campaignMap.SetVisible(false);
            EndGuiPass();
        }

        void CloseCampaign()
        {
            StopDefeat();
            if (playback != null) playback.Stop();
            if (campaignMap != null)
            {
                campaignMap.SetCloudCover(1); campaignMap.ShowRange(0, Color.clear); campaignMap.SetHoverPad(0);
                campaignMap.ClearTowers(); campaignMap.SetVisible(false);
            }
            if (board != null) board.SetVisible(true);
        }

        void LeaveCampaign() { CloseCampaign(); OpenMenu(); }

        Vector3 DeployRotation { get { var p = campaignMission.Presentation; return new Vector3(p.DeployPitch, p.DeployYaw, p.DeployRoll); } }

        // The island sits between the top bar and the tower cards in every phase, so the intro lands on the deployment view.
        Rect CampaignFocus(float w, float h)
        {
            float bottom = campaignPhase == CampaignPhase.Playing ? (ControlBar + 8) / h : campaignPhase == CampaignPhase.Change ? 308 / h : (CardBar + 8) / h;
            return Rect.MinMaxRect(0.02f, bottom, 0.98f, 1 - (TopBar + 16) / h);
        }

        const float ControlBar = 84;

        // ------------------------------------------------------------------ per frame
        void CampaignKeys()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (campaignError == null && campaignPhase == CampaignPhase.Intro)
            {
                bool skip = Time.unscaledTime - introStart > 0.15f &&
                    ((k != null && k.anyKey.wasPressedThisFrame) || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)));
                if (skip) EndIntro(); else UpdateIntro();
                return;
            }
            if (k != null && k.escapeKey.wasPressedThisFrame) { LeaveCampaign(); return; }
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
            if (mouse == null) return;
            var pos = mouse.position.ReadValue();
            float scale = Mathf.Max(0.3f, KsGui.Scale);
            float fromTop = (Screen.height - pos.y) / scale;
            bool overMap = fromTop > TopBar && fromTop < KsGui.H - ControlBar && !(playback.Finished && StagePanelRect().Contains(new Vector2(pos.x / scale, fromTop)));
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

        // Warning cracks on the Crystal Tower as crystals are stolen (thresholds in the animation data file).
        void ShowTowerDamage()
        {
            var dd = campaignAnimation.Data.defeat;
            int stolen = campaignMission.Crystals - playback.CrystalsShown;
            campaignMap.SetTowerDamage(stolen >= dd.warnBigStolen ? 2 : stolen >= dd.warnSmallStolen ? 1 : 0);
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
        }

        // ------------------------------------------------------------------ drawing
        void DrawCampaignMap()
        {
            float W = KsGui.W, H = KsGui.H;
            if (campaignMap != null && Event.current.type == EventType.Repaint) campaignMap.Snap = campaignError == null && (campaignPhase == CampaignPhase.Intro || panning);
            if (campaignError != null) { DrawCampaignTopBar("DEFENSE CAMPAIGN", "The mission could not be opened."); DrawCampaignError(); return; }
            switch (campaignPhase)
            {
                case CampaignPhase.Intro: DrawIntro(); break;
                case CampaignPhase.Briefing:
                    DrawCampaignTopBar(MissionTitle(), "Briefing  ·  read the orders, then deploy your CPUs");
                    DrawBriefing(); break;
                case CampaignPhase.Deploy:
                    DrawPadNumbers();
                    DrawCampaignTopBar(MissionTitle(), "Stage 1  ·  deploy up to " + campaignMission.TowerBudget + " towers on the platforms. Hover a platform to see its range.");
                    if (KsGui.Button(new Rect(W - 330, 24, 140, 44), "Briefing", size: 18)) campaignPhase = CampaignPhase.Briefing;
                    DrawDeployment();
                    break;
                case CampaignPhase.Playing: DrawStageHud(); break;
                case CampaignPhase.Analysis: DrawAnalysis(); break;
                case CampaignPhase.Change: DrawChange(); break;
                case CampaignPhase.Results: DrawResults(); break;
            }
        }

        string MissionTitle() { return "MISSION 1  ·  " + campaignMission.Name.ToUpperInvariant(); }

        void DrawCampaignTopBar(string title, string subtitle)
        {
            float W = KsGui.W;
            KsGui.Fill(new Rect(0, 0, W, TopBar - 2), KsColors.Panel);
            KsGui.Fill(new Rect(0, TopBar - 2, W, 2), KsColors.Accent);
            KsGui.Text(new Rect(28, 14, 900, 40), title, 28, KsColors.Text, true);
            KsGui.Text(new Rect(28, 54, W - 400, 30), subtitle, 18, KsColors.Muted);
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
            var p = campaignMission.Presentation;
            float W = KsGui.W, H = KsGui.H, t = Time.unscaledTime - introStart;
            // dark until the first clouds move, so no gap between them shows
            float dark = 1 - Mathf.Clamp01(t / (p.CloudsOpenSeconds * 0.3f));
            if (dark > 0) KsGui.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.03f, 0.07f, dark));
            float a = p.TitleFadeSeconds > 0 ? Mathf.Clamp01((t - p.TitleStart) / p.TitleFadeSeconds) : (t >= p.TitleStart ? 1 : 0);
            if (a > 0)
            {
                var band = new Rect(0, H * 0.14f, W, 150);
                KsGui.Fill(band, new Color(0.02f, 0.03f, 0.06f, 0.75f * a));
                KsGui.Fill(new Rect(W / 2 - 360, band.y + 20, 720, 2), new Color(KsColors.Accent.r, KsColors.Accent.g, KsColors.Accent.b, a));
                KsGui.Text(new Rect(0, band.y + 30, W, 70), "MISSION " + MissionNumber() + ": " + campaignMission.Name.ToUpperInvariant(), 56, new Color(1, 1, 1, a), true, TextAnchor.MiddleCenter);
                KsGui.Text(new Rect(0, band.y + 98, W, 32), campaignMission.Campaign, 20, new Color(KsColors.Accent.r, KsColors.Accent.g, KsColors.Accent.b, a), false, TextAnchor.MiddleCenter);
            }
            KsGui.Text(new Rect(0, H - 50, W - 30, 30), "Press any key or click to skip", 16, new Color(KsColors.Muted.r, KsColors.Muted.g, KsColors.Muted.b, 0.85f), false, TextAnchor.MiddleRight);
        }

        string MissionNumber() { return "1"; }

        // ------------------------------------------------------------------ briefing
        void DrawBriefing()
        {
            var m = campaignMission;
            float W = KsGui.W, H = KsGui.H;
            var r = new Rect(W / 2 - 560, Mathf.Max(TopBar + 20, H / 2 - 330), 1120, 640);
            KsGui.Dim(0.35f);
            KsGui.Panel(r, KsColors.Accent);
            float x = r.x + 32, y = r.y + 22, col = (r.width - 96) / 2;
            KsGui.Text(new Rect(x, y, r.width - 64, 36), "BRIEFING", 30, KsColors.Accent, true);
            y += 42;
            float gh = KsGui.TextHeight(m.Goal, r.width - 64, 18);
            KsGui.Text(new Rect(x, y, r.width - 64, gh + 4), m.Goal, 18, KsColors.Text, false, TextAnchor.UpperLeft, true);
            y += gh + 22;

            // left: the Stage 1 workload
            var stage = m.Stages[0];
            float ly = y;
            KsGui.Text(new Rect(x, ly, col, 28), stage.Name.ToUpperInvariant() + "  ·  " + stage.Enemies.Count + " INCOMING PROCESSES", 19, KsColors.Muted, true);
            ly += 34;
            KsGui.Text(new Rect(x + 150, ly, 120, 22), "COUNT", 14, KsColors.Muted, true);
            KsGui.Text(new Rect(x + 240, ly, 120, 22), "HP (burst)", 14, KsColors.Muted, true);
            KsGui.Text(new Rect(x + 350, ly, 160, 22), "SPEED (tiles/turn)", 14, KsColors.Muted, true);
            ly += 24;
            foreach (var kv in stage.CountByType())
            {
                var et = m.EnemyTypes[kv.Key];
                KsGui.Fill(new Rect(x, ly, col, 36), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                KsGui.Text(new Rect(x + 12, ly, 140, 36), kv.Key.ToString(), 19, KsColors.Text, true, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(x + 150, ly, 80, 36), "× " + kv.Value, 19, KsColors.Accent, true, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(x + 240, ly, 100, 36), et.HP.ToString(), 18, KsColors.Text, false, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(x + 350, ly, 100, 36), et.Speed.ToString(), 18, KsColors.Text, false, TextAnchor.MiddleLeft);
                ly += 40;
            }
            KsGui.Text(new Rect(x, ly + 4, col, 50), "Each tower damages 1 HP per turn. A destroyed enemy is a completed process.", 16, KsColors.Muted, false, TextAnchor.UpperLeft, true);

            // right: crystals, stars, towers
            float rx = x + col + 32, ry = y;
            KsGui.Text(new Rect(rx, ry, col, 28), "CRYSTAL TOWER", 19, KsColors.Muted, true);
            ry += 34;
            KsGui.Text(new Rect(rx, ry, 70, 34), m.Crystals.ToString(), 30, KsColors.Crystal, true, TextAnchor.MiddleLeft);
            KsGui.Crystals(new Rect(rx + 60, ry + 8, col - 60, 20), m.Crystals, m.Crystals, 16, 5);
            ry += 40;
            KsGui.Text(new Rect(rx, ry, col, 26), "Each enemy that reaches it steals " + m.CrystalsPerMiss + " crystal (a missed deadline).", 16, KsColors.Text, false, TextAnchor.UpperLeft, true);
            ry += 34;
            foreach (var line in StarRules(m))
            {
                KsGui.Fill(new Rect(rx, ry, col, 30), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                KsGui.Text(new Rect(rx + 12, ry, col * 0.55f, 30), line.Key, 17, KsColors.Text, false, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(rx + col * 0.5f, ry, col * 0.5f - 12, 30), line.Value, 17, line.Value == "Defeat" ? KsColors.Bad : KsColors.Warn, true, TextAnchor.MiddleRight);
                ry += 34;
            }
            ry += 10;
            KsGui.Text(new Rect(rx, ry, col, 28), "YOUR CPUs  ·  up to " + m.TowerBudget + " towers", 19, KsColors.Muted, true);
            ry += 32;
            foreach (var tt in m.TowerTypes)
            {
                bool open = m.Allows(tt.Algorithm, 0);
                KsGui.Text(new Rect(rx, ry, col * 0.6f, 26), tt.Name + " (" + tt.Algorithm + ")", 18, open ? KsColors.Tower(tt.Algorithm) : KsColors.Muted, true);
                KsGui.Text(new Rect(rx + col * 0.45f, ry, col * 0.55f, 26), open ? "Available now" : LockLabel(tt.Algorithm), 16, open ? KsColors.Good : KsColors.Warn, false, TextAnchor.MiddleRight);
                ry += 28;
            }

            if (KsGui.Button(new Rect(r.xMax - 300, r.yMax - 70, 270, 50), "Deploy towers  >", KsColors.Accent, true, size: 20))
            {
                campaignPhase = CampaignPhase.Deploy; campaignNotice = null;
            }
        }

        // "0-1 crystals stolen" -> "3 stars" ... "10 stolen" -> "Defeat", from the mission's star table.
        static List<KeyValuePair<string, string>> StarRules(MissionDefinition m)
        {
            var rows = new List<KeyValuePair<string, string>>();
            int low = 0;
            foreach (var band in m.Stars)
            {
                string range = band.MaxStolen == low ? low.ToString() : low + "-" + band.MaxStolen;
                rows.Add(new KeyValuePair<string, string>(range + " crystals stolen", band.Stars + (band.Stars == 1 ? " star" : " stars")));
                low = band.MaxStolen + 1;
            }
            if (low < m.Crystals) rows.Add(new KeyValuePair<string, string>(low + "-" + (m.Crystals - 1) + " crystals stolen", "0 stars"));
            rows.Add(new KeyValuePair<string, string>(m.Crystals + " crystals stolen", "Defeat"));
            return rows;
        }

        string LockLabel(SchedulingAlgorithm a)
        {
            int unlock = campaignMission.UnlockStage(a);
            return unlock > 0 ? "Unlocks after Stage " + unlock : "Not available";
        }

        // ------------------------------------------------------------------ deployment
        void DrawDeployment()
        {
            var m = campaignMission;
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
            KsGui.Fill(new Rect(0, H - CardBar, W, CardBar), KsColors.Panel);
            KsGui.Fill(new Rect(0, H - CardBar, W, 2), KsColors.Border);
            for (int i = 0; i < m.TowerTypes.Count; i++) DrawTowerCard(m.TowerTypes[i], new Rect(24 + i * 356, H - CardBar + 16, 340, CardBar - 32), deploy);

            float bx = W - 560;
            KsGui.Text(new Rect(bx, H - CardBar + 16, 250, 26), "TOWERS", 16, KsColors.Muted, true);
            KsGui.Text(new Rect(bx, H - CardBar + 40, 250, 50), deployment.Count + " / " + m.TowerBudget, 40, deployment.Count == m.TowerBudget ? KsColors.Warn : KsColors.Text, true);
            KsGui.Text(new Rect(bx, H - CardBar + 96, 250, 26), "CRYSTALS", 16, KsColors.Muted, true);
            KsGui.Crystals(new Rect(bx, H - CardBar + 124, 250, 18), m.Crystals, m.Crystals, 14, 4);

            if (deploy)
            {
                if (KsGui.Button(new Rect(W - 290, H - CardBar + 18, 260, 40), "Clear all", enabled: deployment.Count > 0, size: 17))
                {
                    deployment.Clear(); campaignMap.ClearTowers(); campaignNotice = null;
                }
                if (KsGui.Button(new Rect(W - 290, H - CardBar + 70, 260, 64), "Start Stage 1  >", KsColors.Good, deployment.Count > 0, deployment.Count > 0, 22))
                    StartStage();
                if (deployment.Count == 0)
                    KsGui.Text(new Rect(W - 290, H - CardBar + 140, 260, 24), "Deploy at least one tower", 15, KsColors.Muted, false, TextAnchor.MiddleCenter);
            }
            if (campaignNotice != null)
                KsGui.Text(new Rect(0, H - CardBar - 40, W, 30), campaignNotice, 18, KsColors.Warn, true, TextAnchor.MiddleCenter);
        }

        void DrawTowerCard(MissionTowerType tt, Rect r, bool interactive)
        {
            bool open = campaignMission.Allows(tt.Algorithm, 0);
            bool selected = open && deploySelected == tt.Algorithm;
            Color c = KsColors.Tower(tt.Algorithm);
            bool hover = interactive && open && r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                KsGui.Fill(r, open ? (selected ? new Color(c.r * 0.22f, c.g * 0.22f, c.b * 0.22f, 0.98f) : hover ? new Color(0.1f, 0.16f, 0.24f, 0.98f) : KsColors.PanelLight) : new Color(0.05f, 0.06f, 0.08f, 0.95f));
                KsGui.Outline(r, open ? (selected ? c : KsColors.Border) : new Color(0.2f, 0.22f, 0.26f), selected ? 3 : 1);
                KsGui.Fill(new Rect(r.x, r.y, 6, r.height), open ? c : new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f));
            }
            KsGui.Text(new Rect(r.x + 18, r.y + 8, r.width - 30, 30), tt.Name, 22, open ? c : KsColors.Muted, true);
            KsGui.Text(new Rect(r.x + 18, r.y + 38, r.width - 30, 22), tt.Algorithm + "  ·  " + TowerInfo.Kind(tt.Algorithm), 15, open ? KsColors.Text : KsColors.Muted, true);
            KsGui.Text(new Rect(r.x + 18, r.y + 62, r.width - 30, r.height - 66), tt.Line, 14, open ? KsColors.Muted : new Color(0.4f, 0.44f, 0.5f), false, TextAnchor.UpperLeft, true);
            if (!open)
            {
                var lockRect = new Rect(r.xMax - 190, r.y + 10, 178, 26);
                KsGui.Fill(lockRect, new Color(0.25f, 0.18f, 0.04f, 0.95f));
                KsGui.Outline(lockRect, KsColors.Warn, 1);
                KsGui.Text(lockRect, "LOCKED · " + LockLabel(tt.Algorithm), 12, KsColors.Warn, true, TextAnchor.MiddleCenter);
            }
            else if (interactive && GUI.Button(r, GUIContent.none, GUIStyle.none)) deploySelected = tt.Algorithm;
        }

        void DrawPadTip(int spot)
        {
            Vector2 sp;
            if (!campaignMap.ScreenPoint(campaignMap.PadAnchor(spot), out sp)) return;
            var p = KsGui.FromScreen(sp);
            var on = campaignMap.TowerOn(spot);
            var pad = campaignMission.Pad(spot);
            string action = on.HasValue ? "Click to remove the " + campaignMission.TowerType(on.Value).Name
                : deployment.Count >= campaignMission.TowerBudget ? "Budget full: remove a tower first"
                : "Click to deploy a " + campaignMission.TowerType(deploySelected).Name;
            string text = "Platform " + spot + "  ·  covers " + (pad != null ? pad.RangeTiles.Count : 0) + " road tiles\n" + action;
            var r = new Rect(p.x + 34, p.y - 70, 330, 56);
            if (r.xMax > KsGui.W - 10) r.x = p.x - 34 - r.width;
            KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.92f));
            KsGui.Outline(r, KsColors.Tower(on ?? deploySelected), 1);
            KsGui.Text(new Rect(r.x + 10, r.y + 4, r.width - 20, r.height - 8), text, 15, KsColors.Text, false, TextAnchor.MiddleLeft, true);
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
            if (deployment.ContainsKey(spot)) { deployment.Remove(spot); campaignMap.SetTower(spot, null); return; }
            if (!campaignMission.Allows(deploySelected, 0)) { campaignNotice = campaignMission.TowerType(deploySelected).Name + " is locked: " + LockLabel(deploySelected) + "."; return; }
            if (deployment.Count >= campaignMission.TowerBudget) { campaignNotice = "Tower budget is " + campaignMission.TowerBudget + ": remove a tower before deploying another."; return; }
            deployment[spot] = deploySelected;
            campaignMap.SetTower(spot, deploySelected);
        }

        List<TowerPlacement> DeploymentList() { return deployment.Select(kv => new TowerPlacement(kv.Key, kv.Value)).ToList(); }

        void StartStage()
        {
            try { MissionSimulator.ValidatePlacement(campaignMission, DeploymentList(), 0); }
            catch (ArgumentException e) { campaignNotice = e.Message; return; }
            campaignNotice = null;
            StopDefeat();
            campaignMap.SetHoverPad(0); campaignMap.ShowRange(0, Color.clear);
            firstPlacements = DeploymentList(); missionResult = null; changePad = 0;
            stageResult = MissionSimulator.RunStage(campaignMission, 0, firstPlacements, campaignMission.Crystals);
            campaignPhase = CampaignPhase.Playing;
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

        // ------------------------------------------------------------------ stage playback HUD (3A: simple)
        void DrawStageHud()
        {
            if (defeat != null && defeat.Playing) { DrawDefeat(); return; }
            float W = KsGui.W, H = KsGui.H;
            var p = playback;
            int stageNo = stageResult.StageIndex + 1;
            DrawCampaignTopBar("MISSION 1  ·  STAGE " + stageNo + "/" + campaignMission.Stages.Count, campaignMission.Stages[stageResult.StageIndex].Workload);
            // turn, enemies left, crystals
            float x = W - 860;
            KsGui.Text(new Rect(x, 12, 150, 24), "TURN", 14, KsColors.Muted, true);
            KsGui.Text(new Rect(x, 34, 150, 44), "t = " + p.TurnNumber, 30, KsColors.Text, true);
            KsGui.Text(new Rect(x + 160, 12, 190, 24), "ENEMIES LEFT", 14, KsColors.Muted, true);
            KsGui.Text(new Rect(x + 160, 34, 190, 44), p.EnemiesLeft + " / " + p.EnemiesTotal, 30, KsColors.Text, true);
            KsGui.Text(new Rect(x + 360, 12, 300, 24), "CRYSTALS  " + p.CrystalsShown + " / " + campaignMission.Crystals, 14, p.CrystalsShown < campaignMission.Crystals ? KsColors.Warn : KsColors.Muted, true);
            KsGui.Crystals(new Rect(x + 360, 44, 300, 20), p.CrystalsShown, campaignMission.Crystals, 18, 6);

            // controls
            var bar = new Rect(0, H - ControlBar, W, ControlBar);
            KsGui.Fill(bar, KsColors.Panel); KsGui.Fill(new Rect(0, bar.y, W, 2), KsColors.Border);
            float bx = W / 2 - 330, by = bar.y + 16;
            if (KsGui.Button(new Rect(bx, by, 150, 50), p.Paused ? "Play" : "Pause", KsColors.Accent, p.Paused, !p.Finished, 20)) p.Paused = !p.Paused;
            if (KsGui.Button(new Rect(bx + 160, by, 120, 50), "Step >", enabled: !p.Finished, size: 18)) p.Step();
            float[] speeds = { 1, 2, 4 };
            for (int i = 0; i < speeds.Length; i++)
                if (KsGui.Button(new Rect(bx + 300 + i * 100, by, 90, 50), speeds[i] + "x", KsColors.Accent, Mathf.Approximately(p.Speed, speeds[i]), true, 20)) p.Speed = speeds[i];
            if (KsGui.Button(new Rect(bx + 610, by, 240, 50), "Animation: " + (animationFull ? "Full" : "Simple"), KsColors.Accent, animationFull, true, 18)) { animationFull = !animationFull; p.SetFull(animationFull); }
            KsGui.Text(new Rect(24, by, 420, 50), "Mouse wheel: zoom  ·  drag: pan  ·  A: animation\nSpace: pause  ·  Right arrow: step  ·  1 / 2 / 3: speed", 14, KsColors.Muted, false, TextAnchor.MiddleLeft, true);

            // Boss staging banner (Full animation)
            if (p.Banner != null && p.BannerAlpha > 0.01f)
            {
                float a = p.BannerAlpha, y = H * 0.26f;
                KsGui.Fill(new Rect(0, y, W, 96), new Color(0.08f, 0.01f, 0.03f, 0.72f * a));
                KsGui.Fill(new Rect(0, y, W, 3), new Color(1f, 0.25f, 0.3f, a)); KsGui.Fill(new Rect(0, y + 93, W, 3), new Color(1f, 0.25f, 0.3f, a));
                KsGui.Text(new Rect(0, y, W, 96), p.Banner, 52, new Color(1f, 0.35f, 0.38f, a), true, TextAnchor.MiddleCenter);
            }

            if (p.Finished) DrawStageComplete();
        }

        // KERNEL PANIC: dark screen, the title, then Retry / Back to menu (and the mission results, as before).
        void DrawDefeat()
        {
            float W = KsGui.W, H = KsGui.H;
            var c = defeat;
            if (c.Fade > 0.001f) KsGui.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, c.Fade));
            if (!c.Done) KsGui.Text(new Rect(0, H - 64, W - 36, 40), "Click to skip", 16, new Color(1, 1, 1, 0.6f), false, TextAnchor.MiddleRight);
            float y = H * 0.18f;
            if (c.TextAlpha > 0)
            {
                float a = c.TextAlpha;
                KsGui.Text(new Rect(0, y, W, 96), "KERNEL PANIC", 76, new Color(1f, 0.24f, 0.3f, a), true, TextAnchor.MiddleCenter);
                KsGui.Fill(new Rect(W / 2 - 260, y + 100, 520, 2), new Color(1f, 0.24f, 0.3f, 0.7f * a));
                KsGui.Text(new Rect(0, y + 106, W, 46), "System Failure", 30, new Color(0.88f, 0.9f, 0.95f, 0.92f * a), false, TextAnchor.MiddleCenter);
            }
            if (!c.Done) return;
            var r = new Rect(W / 2 - 320, y + 190, 640, 210);
            KsGui.Panel(r, KsColors.Bad);
            var s = stageResult;
            KsGui.Text(new Rect(r.x + 28, r.y + 22, r.width - 56, 30), "Every crystal was stolen.", 22, KsColors.Bad, true, TextAnchor.MiddleCenter);
            KsGui.Text(new Rect(r.x + 28, r.y + 56, r.width - 56, 50), "Stage " + (s.StageIndex + 1) + " (" + s.StageName + ") fell after " + s.Turns.Count + " turns." + "\n" + "Change your towers and try again.",
                16, KsColors.Muted, false, TextAnchor.MiddleCenter, true);
            bool ready = defeatDoneAt >= 0 && Time.unscaledTime - defeatDoneAt > 0.3f;
            if (KsGui.Button(new Rect(r.x + 28, r.yMax - 78, 280, 54), "Retry", KsColors.Accent, true, ready, 22)) { RetryMission(); return; }
            if (KsGui.Button(new Rect(r.xMax - 308, r.yMax - 78, 280, 54), "Back to menu", enabled: ready, size: 20)) { LeaveCampaign(); return; }
            if (KsGui.Button(new Rect(W / 2 - 120, r.yMax + 16, 240, 40), "See the results  >", enabled: ready, size: 15))
            {
                StopDefeat();
                if (missionResult == null) missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements);
                ShowResults();
            }
        }

        Rect StagePanelRect() { return new Rect(KsGui.W / 2 - 360, KsGui.H / 2 - 190, 720, 360); }

        void DrawStageComplete()
        {
            var r = StagePanelRect();
            var s = stageResult;
            int destroyed = s.Enemies.Count(e => e.Completed), missed = s.Enemies.Count(e => e.Missed);
            KsGui.Panel(r, missed == 0 ? KsColors.Good : KsColors.Warn);
            KsGui.Text(new Rect(r.x + 28, r.y + 20, r.width - 56, 40), s.StageName.ToUpperInvariant() + " COMPLETE", 30, missed == 0 ? KsColors.Good : KsColors.Warn, true);
            string[] rows =
            {
                "Processes completed (destroyed)", destroyed + " / " + s.Enemies.Count,
                "Missed deadlines (reached the Crystal Tower)", missed.ToString(),
                "Crystals left", playback.CrystalsShown + " / " + campaignMission.Crystals,
                "Turns played", s.Turns.Count.ToString(),
            };
            for (int i = 0; i < rows.Length; i += 2)
            {
                float y = r.y + 80 + i / 2 * 40;
                KsGui.Fill(new Rect(r.x + 28, y, r.width - 56, 34), new Color(0.06f, 0.09f, 0.14f, 0.9f));
                KsGui.Text(new Rect(r.x + 42, y, r.width - 220, 34), rows[i], 18, KsColors.Text, false, TextAnchor.MiddleLeft);
                KsGui.Text(new Rect(r.xMax - 220, y, 178, 34), rows[i + 1], 20, i == 2 && missed > 0 ? KsColors.Warn : KsColors.Accent, true, TextAnchor.MiddleRight);
            }
            bool last = s.StageIndex >= campaignMission.Stages.Count - 1 || s.Defeated;
            if (s.Defeated) KsGui.Text(new Rect(r.x + 28, r.yMax - 110, r.width - 56, 26), "Defeat: every crystal was stolen.", 16, KsColors.Bad, true);
            if (KsGui.Button(new Rect(r.x + 28, r.yMax - 70, 200, 48), "Watch again", size: 18)) ReplayStage();
            if (s.StageIndex == 0 && KsGui.Button(new Rect(r.x + 240, r.yMax - 70, 200, 48), "< Deployment", size: 17)) BackToDeployment();
            if (KsGui.Button(new Rect(r.xMax - 260, r.yMax - 70, 232, 48), last ? "See the results  >" : "See the analysis  >", KsColors.Accent, true, size: 18))
            {
                if (last) { if (missionResult == null) missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements); ShowResults(); }
                else ShowAnalysis();
            }
        }

        void DrawPadNumbers()
        {
            foreach (int spot in campaignMap.PadNumbers)
            {
                Vector2 sp;
                var tower = campaignMap.TowerOn(spot);
                if (!campaignMap.ScreenPoint(campaignMap.PadAnchor(spot) + campaignMap.Camera.transform.up * (campaignMap.PadRadius(spot) + 0.15f), out sp)) continue;
                var p = KsGui.FromScreen(sp);
                var r = new Rect(p.x - 17, p.y - 30, 34, 28);
                Color c = tower.HasValue ? KsColors.Tower(tower.Value) : KsColors.Muted;
                KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.85f)); KsGui.Outline(r, c, 2);
                KsGui.Text(r, spot.ToString(), 17, KsColors.Text, true, TextAnchor.MiddleCenter);
            }
        }
    }
}
