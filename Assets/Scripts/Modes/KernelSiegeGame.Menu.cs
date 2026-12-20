using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // The main menu: boot log, slanted "process" cards on the left, a live background on the right
    // (orbiting Mission 1 island replaying a fixed stage, the Trials board, or a Lab Gantt), a system-monitor
    // status bar, Settings and About. Colours, sizes, texts and timings: Assets/GameData/Menu/menu.json.
    // The modes open exactly as before (OpenTrialSelect, OpenLabEditor, OpenCampaign).
    public partial class KernelSiegeGame
    {
        enum MenuScreen { Boot, Main, Settings, About }
        enum MenuBackground { None, Island, Board, Lab, Still }

        MenuData menuData; string menuError;
        Font menuLogoFont, menuBodyFont, menuBoldFont;
        MenuScreen menuScreen = MenuScreen.Main;
        MenuLayout menuLayout;
        bool menuOpen, menuShots;
        float bootStart = -1, bootEnd = -1;
        int menuFocus = -1, settingsRow;
        float[] cardSlide = new float[0];
        Vector2 menuMouse = new Vector2(-1, -1);
        int launchItem = -1; float launchStart;
        // backgrounds
        CampaignMapView menuIsland; CampaignPlayback menuPlayback; MissionDefinition menuMission; StageResult menuStage; CampaignAnimation menuAnim;
        MenuBackground menuShown = MenuBackground.None;
        float menuOrbit, menuBaseYaw = -32, menuLoopAt = -1, menuEnteredAt;
        RenderTexture menuStill, thumbTrials, thumbIsland;
        bool thumbsDone, stillWanted;
        SchedulerResult[] labGantt; int labSpan;
        // status bar
        readonly float[] cpuHistory = new float[64]; float cpuNext;
        readonly List<Rect> circuit = new List<Rect>(); float circuitW;


        // ------------------------------------------------------------------ setup
        void MenuInit()
        {
            try
            {
                var art = KernelSiegeArt.Load();
                menuData = art != null && art.MenuJson != null ? MenuData.FromJson(art.MenuJson.text) : MenuData.FromAssetsFile();
                if (art != null) { menuLogoFont = art.LogoFont; menuBodyFont = art.BodyFont; menuBoldFont = art.BodyBoldFont; }
                labGantt = AllAlgorithms.Select(a => SchedulerFactory.Create(a).Run(menuData.LabWave())).ToArray();
                labSpan = labGantt.Max(r => r.Timeline.Count > 0 ? r.Timeline.Max(s => s.EndTime) : 1);
            }
            catch (Exception e) { menuError = e.Message; menuData = null; Debug.LogError(e.Message); }
            var args = Environment.GetCommandLineArgs();
            bool tour = Array.IndexOf(args, "-ksTour") >= 0;
            if (menuData != null && !tour && menuData.Timing.bootSeconds > 0) { menuScreen = MenuScreen.Boot; bootStart = Time.unscaledTime; }
        }

        bool MenuReady { get { return menuData != null; } }

        void MenuEnter()
        {
            menuOpen = true; menuEnteredAt = Time.unscaledTime; menuShown = MenuBackground.None;
            launchItem = -1; menuLoopAt = -1;
            if (menuScreen != MenuScreen.Boot) menuScreen = MenuScreen.Main;
            if (!MenuReady) return;
            cardSlide = new float[menuData.Cards.Length];
            if (menuIsland == null)
            {
                try
                {
                    var art = KernelSiegeArt.Load();
                    menuMission = art.Mission1 != null ? MissionLoader.FromJson(art.Mission1.text, "mission1_power_on.json") : MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
                    var level = art.Level1 != null ? LevelLoader.FromJson(art.Level1.text, "level1_power_on_v2.json") : LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
                    menuAnim = art.CampaignAnimationJson != null ? CampaignAnimation.FromJson(art.CampaignAnimationJson.text) : CampaignAnimation.FromAssetsFile();
                    var place = menuData.BackgroundPlacements();
                    MissionSimulator.ValidatePlacement(menuMission, place, menuData.File.background.stage);
                    menuStage = MissionSimulator.RunStage(menuMission, menuData.File.background.stage, place, menuMission.Crystals);
                    menuIsland = new GameObject("MenuIslandView").AddComponent<CampaignMapView>();
                    menuIsland.transform.SetParent(transform, false);
                    menuIsland.Init();
                    menuIsland.Build(level, menuMission);
                    if (level.camera != null && level.camera.rotation != null && level.camera.rotation.Length == 3) menuBaseYaw = level.camera.rotation[1];
                    menuPlayback = menuIsland.gameObject.AddComponent<CampaignPlayback>();
                }
                catch (Exception e) { Debug.LogError("Menu background: " + e.Message); if (menuIsland != null) Destroy(menuIsland.gameObject); menuIsland = null; menuPlayback = null; }
            }
            RestartMenuIsland();
        }

        void RestartMenuIsland()
        {
            if (menuIsland == null) return;
            menuIsland.SetTowerLight(1); menuIsland.SetCrystals(menuMission.Crystals); menuIsland.SetTowerDamage(0);
            menuIsland.ClearTowers();
            foreach (var p in menuStage.Placements) menuIsland.SetTower(p.Pad, p.Algorithm);
            menuPlayback.Begin(menuIsland, menuMission, menuStage, menuMission.Crystals, menuAnim, menuData.File.background.fullAnimation);
            menuPlayback.Speed = 1;
            menuLoopAt = -1;
        }

        void MenuLeave()
        {
            menuOpen = false; launchItem = -1;
            if (menuScreen != MenuScreen.Boot) menuScreen = MenuScreen.Main;
            if (menuPlayback != null) menuPlayback.Stop();
            if (menuIsland != null) menuIsland.SetVisible(false);
            menuShown = MenuBackground.None;
            if (view != View.CampaignMap) board.SetVisible(true);
        }

        // ------------------------------------------------------------------ per frame (Update)
        void MenuUpdate()
        {
            if (view != View.Menu) { if (menuOpen) MenuLeave(); return; }
            if (!menuOpen) MenuEnter();
            if (!MenuReady) return;
            var t = menuData.Timing;
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            var k = UnityEngine.InputSystem.Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (menuLayout == null || menuLayout.W != KsGui.W || menuLayout.H != KsGui.H) menuLayout = MenuLayout.Compute(Mathf.Max(1, KsGui.W), Mathf.Max(1, KsGui.H), menuData);

            // boot: lines, then fade; any key or click skips
            if (menuScreen == MenuScreen.Boot)
            {
                bool skip = now - bootStart > 0.12f && ((k != null && k.anyKey.wasPressedThisFrame) || (mouse != null && mouse.leftButton.wasPressedThisFrame));
                if (skip || now - bootStart >= t.bootSeconds) { menuScreen = MenuScreen.Main; bootEnd = now; MenuSounds.Play("boot"); }
            }
            else if (launchItem >= 0)
            {
                if (now - launchStart >= t.launchSeconds) Launch(menuData.Cards[launchItem].mode);
                return;
            }
            else if (k != null) MenuKeys(k);

            for (int i = 0; i < cardSlide.Length; i++)
            {
                float target = i == menuFocus && menuScreen == MenuScreen.Main && menuData.Cards[i].mode != "locked" ? menuData.Layout.hoverSlide : 0;
                cardSlide[i] = Mathf.Lerp(cardSlide[i], target, 1 - Mathf.Exp(-t.hoverSlideSpeed * dt));
            }
            MenuBackgrounds(now, dt);
            if (now >= cpuNext)
            {
                cpuNext = now + t.cpuSampleSeconds;
                Array.Copy(cpuHistory, 1, cpuHistory, 0, cpuHistory.Length - 1);
                cpuHistory[cpuHistory.Length - 1] = CpuSample(now);
            }
        }

        // CPU graph: the share of busy towers in the background replay (from its records), else a gentle wave.
        float CpuSample(float now)
        {
            if (menuShown == MenuBackground.Island && menuStage != null && menuStage.Turns.Count > 0)
            {
                var turn = menuStage.Turns[menuPlayback.TurnIndex];
                return turn.Towers.Count(x => x.Target.HasValue) / (float)Mathf.Max(1, turn.Towers.Count);
            }
            return 0.25f + 0.5f * Mathf.PerlinNoise(now * 0.6f, 0.37f);
        }

        int ItemCount { get { return menuData.Cards.Length + 3; } }
        bool ItemEnabled(int i) { return i >= menuData.Cards.Length || menuData.Cards[i].mode != "locked"; }

        void MenuKeys(UnityEngine.InputSystem.Keyboard k)
        {
            bool up = k.upArrowKey.wasPressedThisFrame, down = k.downArrowKey.wasPressedThisFrame;
            bool enter = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame;
            bool esc = k.escapeKey.wasPressedThisFrame;
            bool left = k.leftArrowKey.wasPressedThisFrame, right = k.rightArrowKey.wasPressedThisFrame;
            if (menuScreen == MenuScreen.Main)
            {
                if (up || down)
                {
                    int n = ItemCount, i = menuFocus < 0 ? (down ? -1 : 0) : menuFocus;
                    for (int s = 0; s < n; s++) { i = (i + (down ? 1 : -1) + n) % n; if (ItemEnabled(i)) break; }
                    if (i != menuFocus) { menuFocus = i; MenuSounds.Play("hover"); }
                }
                if (enter && menuFocus >= 0) Activate(menuFocus);
            }
            else if (menuScreen == MenuScreen.Settings)
            {
                int rows = SettingsRows.Length + 1;   // + Back
                if (up) settingsRow = (settingsRow - 1 + rows) % rows;
                if (down) settingsRow = (settingsRow + 1) % rows;
                if ((left || right) && settingsRow < SettingsRows.Length) ChangeSetting(settingsRow, right ? 1 : -1);
                if (esc || (enter && settingsRow == SettingsRows.Length)) BackToMain();
            }
            else if (menuScreen == MenuScreen.About && (esc || enter)) BackToMain();
        }

        void BackToMain() { menuScreen = MenuScreen.Main; MenuSounds.Play("back"); }

        void Activate(int item)
        {
            int cards = menuData.Cards.Length;
            if (item < cards)
            {
                if (menuData.Cards[item].mode == "locked") return;
                launchItem = item; launchStart = Time.unscaledTime; MenuSounds.Play("launch");
                return;
            }
            MenuSounds.Play("click");
            switch (item - cards)
            {
                case 0: menuScreen = MenuScreen.Settings; settingsRow = 0; break;
                case 1: menuScreen = MenuScreen.About; break;
                default: Application.Quit(); break;
            }
        }

        void Launch(string mode)
        {
            MenuLeave();
            switch (mode)
            {
                case "trials": OpenTrialSelect(); break;
                case "lab": OpenLabEditor(); break;
                case "campaign": OpenCampaign(); break;
            }
        }

        // ------------------------------------------------------------------ backgrounds
        MenuBackground WantedBackground()
        {
            string mode = menuScreen == MenuScreen.Main && menuFocus >= 0 && menuFocus < menuData.Cards.Length ? menuData.Cards[menuFocus].mode : (launchItem >= 0 ? menuData.Cards[launchItem].mode : "campaign");
            if (mode == "trials") return MenuBackground.Board;
            if (mode == "lab") return MenuBackground.Lab;
            if (menuIsland == null) return MenuBackground.Board;
            return MenuSettings.LiveBackground || menuStill == null ? MenuBackground.Island : MenuBackground.Still;
        }

        void MenuBackgrounds(float now, float dt)
        {
            var t = menuData.Timing;
            if (menuIsland != null)
            {
                menuIsland.Focus = menuLayout.FocusFraction();
                menuOrbit += t.orbitDegreesPerSecond * dt;
                menuIsland.ViewRotation = new Vector3(t.orbitPitch, menuBaseYaw + menuOrbit, 0);
                menuIsland.Snap = true;
                if (menuPlayback.Finished)
                {
                    if (menuLoopAt < 0) menuLoopAt = now + t.loopPauseSeconds;
                    else if (now >= menuLoopAt) RestartMenuIsland();
                }
                // thumbnails (and the still background) once enemies are on the road
                bool ready = menuPlayback.TurnIndex >= 6 || now - menuEnteredAt > 6;
                if (!thumbsDone && ready && frame != null) RenderThumbnails();
                stillWanted = !MenuSettings.LiveBackground;
                if (stillWanted && menuStill == null && ready) RenderStill();
                if (!stillWanted && menuStill != null) { menuStill.Release(); Destroy(menuStill); menuStill = null; }
            }
            else if (!thumbsDone && frame != null) RenderThumbnails();

            var want = WantedBackground();
            if (want == menuShown) return;
            menuShown = want;
            bool island = want == MenuBackground.Island;
            if (menuIsland != null) { menuIsland.SetVisible(island); menuPlayback.Paused = !island; }
            board.SetVisible(!island);
        }

        RenderTexture NewRT(int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "MenuRT" };
            rt.Create();
            return rt;
        }

        // Card thumbnails: one render of the Trials board and of the island (drawn cropped to their preview area).
        void RenderThumbnails()
        {
            thumbsDone = true;
            int w = 960, h = 540;
            thumbTrials = NewRT(w, h);
            bool boardOn = board.Camera.enabled;
            board.SetVisible(true);
            board.Camera.targetTexture = thumbTrials; board.Camera.Render(); board.Camera.targetTexture = null;
            board.SetVisible(boardOn);
            if (menuIsland != null) { thumbIsland = NewRT(w, h); menuIsland.RenderTo(thumbIsland); }
        }

        void RenderStill()
        {
            menuStill = NewRT(Mathf.Clamp(Screen.width, 640, 2560), Mathf.Clamp(Screen.height, 360, 1440));
            menuIsland.RenderTo(menuStill);
            menuShown = MenuBackground.None;   // re-apply: the island now hides behind the still image
        }

        // Texture coordinates of the 16:9 window inside the preview area (the thumbnails are full-screen renders).
        Rect PreviewCrop()
        {
            var f = menuLayout.FocusFraction();
            float aspect = Mathf.Max(0.5f, menuLayout.W / menuLayout.H);
            float hw = f.width, hh = hw * aspect * 9f / 16f;
            if (hh > f.height) { hh = f.height; hw = hh / aspect * 16f / 9f; }
            return new Rect(f.center.x - hw / 2, f.center.y - hh / 2, hw, hh);
        }

        // ------------------------------------------------------------------ drawing (OnGUI)
        void DrawMenu()
        {
            if (!MenuReady) { DrawMenuFallback(); return; }
            if (menuLayout == null) menuLayout = MenuLayout.Compute(KsGui.W, KsGui.H, menuData);
            var L = menuLayout; var C = menuData.Colors; var D = menuData.Layout;
            float W = L.W, H = L.H, now = Time.unscaledTime;

            if (menuScreen == MenuScreen.Boot) { DrawBoot(1); return; }

            // mouse hover moves the focus (keyboard focus stays while the mouse is still)
            var mp = Event.current.mousePosition;
            if (!menuShots && Event.current.type == EventType.Repaint && launchItem < 0 && (mp - menuMouse).sqrMagnitude > 1)
            {
                menuMouse = mp;
                if (menuScreen == MenuScreen.Main)
                {
                    int over = L.CardAt(mp, cardSlide);
                    if (over < 0) for (int i = 0; i < 3; i++) if (L.Buttons[i].Contains(mp)) over = menuData.Cards.Length + i;
                    if (over >= 0 && !ItemEnabled(over)) over = -1;
                    if (over != menuFocus) { menuFocus = over; if (over >= 0) MenuSounds.Play("hover"); }
                }
            }

            // right side: the still image or the Lab Gantt over the 3D background
            if (menuShown == MenuBackground.Still && menuStill != null && Event.current.type == EventType.Repaint)
            {
                float u = Mathf.Sin(now * 2 * Mathf.PI / menuData.Timing.stillPanSeconds) * 0.5f + 0.5f;
                GUI.DrawTextureWithTexCoords(new Rect(0, 0, W, H), menuStill, new Rect(0.02f + 0.04f * u, 0.03f, 0.92f, 0.92f));
            }
            if (menuShown == MenuBackground.Lab) DrawLabPreview(L.Preview, now);

            // left column: shade, grid, circuit lines
            DrawMenuShade(L, C);
            DrawLogo(L, C, D);
            switch (menuScreen)
            {
                case MenuScreen.Main: DrawMenuCards(L, C, D, now); break;
                case MenuScreen.Settings: DrawSettings(L, C, D); break;
                case MenuScreen.About: DrawAbout(L, C, D); break;
            }
            // caption of the live preview
            string cap = menuFocus >= 0 && menuFocus < menuData.Cards.Length && menuScreen == MenuScreen.Main ? menuData.Cards[menuFocus].preview : menuData.Texts.previewIsland;
            if (!string.IsNullOrEmpty(cap)) KsMenuGfx.Text(L.Caption, cap, menuBoldFont, D.captionSize, new Color(C.Accent.r, C.Accent.g, C.Accent.b, 0.85f), TextAnchor.MiddleRight);
            DrawStatusBar(L, C, D, now);
            KsMenuGfx.Scanlines(W, H, C.Scanline);

            // boot fading out, launch transition
            if (bootEnd >= 0 && now - bootEnd < menuData.Timing.fadeSeconds) DrawBoot(1 - (now - bootEnd) / menuData.Timing.fadeSeconds);
            if (launchItem >= 0) DrawLaunch(L, C, D, now);
        }

        void DrawMenuFallback()
        {
            KsGui.Fill(new Rect(0, 0, KsGui.W, KsGui.H), new Color(0.01f, 0.02f, 0.04f, 0.85f));
            KsGui.Text(new Rect(70, 80, 900, 90), "KERNEL SIEGE", 64, KsColors.Accent, true);
            KsGui.Text(new Rect(70, 170, 1100, 300), "The menu file could not be read:\n" + menuError, 18, KsColors.Bad, false, TextAnchor.UpperLeft, true);
            if (KsGui.Button(new Rect(70, 480, 320, 54), "1  Scheduler Trials", size: 20)) OpenTrialSelect();
            if (KsGui.Button(new Rect(70, 546, 320, 54), "2  Custom Wave Lab", size: 20)) OpenLabEditor();
            if (KsGui.Button(new Rect(70, 612, 320, 54), "3  Defense Campaign", size: 20)) OpenCampaign();
            if (KsGui.Button(new Rect(70, 678, 320, 54), "Quit", size: 20)) Application.Quit();
        }

        void DrawMenuShade(MenuLayout L, MenuColors C)
        {
            if (Event.current.type != EventType.Repaint) return;
            float x0 = L.Column.xMax, x1 = L.Preview.x + 40;
            KsGui.Fill(new Rect(0, 0, x0, L.H), C.LeftShade);
            int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                float a = C.LeftShade.a * (1 - (i + 0.5f) / steps);
                KsGui.Fill(new Rect(x0 + (x1 - x0) * i / steps, 0, (x1 - x0) / steps + 1, L.H), new Color(C.LeftShade.r, C.LeftShade.g, C.LeftShade.b, a));
            }
            for (float x = 0; x < x0; x += 48) KsGui.Fill(new Rect(x, 0, 1, L.H), C.Grid);
            for (float y = 0; y < L.H; y += 48) KsGui.Fill(new Rect(0, y, x0, 1), C.Grid);
            if (circuit.Count == 0 || circuitW != x0)
            {
                circuit.Clear(); circuitW = x0;
                var rnd = new System.Random(7);
                for (int n = 0; n < 30; n++)
                {
                    float x = rnd.Next(0, Mathf.Max(1, (int)(x0 / 48))) * 48, y = rnd.Next(2, Mathf.Max(3, (int)(L.H / 48) - 1)) * 48;
                    for (int s = 0; s < 3; s++)
                    {
                        bool horizontal = rnd.Next(2) == 0;
                        float len = (rnd.Next(1, 4)) * 48 * (rnd.Next(2) == 0 ? 1 : -1);
                        if (horizontal) { circuit.Add(new Rect(Mathf.Min(x, x + len), y - 1, Mathf.Abs(len), 2)); x += len; }
                        else { circuit.Add(new Rect(x - 1, Mathf.Min(y, y + len), 2, Mathf.Abs(len))); y += len; }
                    }
                    circuit.Add(new Rect(x - 4, y - 4, 8, 8));   // a node at the end
                }
            }
            foreach (var r in circuit)
                if (r.width == 8 && r.height == 8) KsGui.Icon(r, KsIcon.Circle, C.Circuit * new Color(1, 1, 1, 1.6f));
                else KsGui.Fill(r, C.Circuit);
        }

        void DrawLogo(MenuLayout L, MenuColors C, MenuLayoutData D)
        {
            var T = menuData.Texts;
            KsMenuGfx.GlowText(L.Logo, T.title, menuLogoFont, D.logoSize, new Color(0.93f, 0.98f, 1f), C.Accent, 8, TextAnchor.MiddleLeft);
            KsMenuGfx.Text(L.Subtitle, T.subtitle, menuBodyFont, D.subtitleSize, C.Muted, TextAnchor.MiddleLeft);
            KsGui.Fill(new Rect(L.Algorithms.x, L.Algorithms.center.y - 2, 150, 3), C.Accent);
            KsMenuGfx.Text(new Rect(L.Algorithms.x + 168, L.Algorithms.y, L.Algorithms.width - 168, L.Algorithms.height), T.algorithms, menuBoldFont, D.algorithmsSize, C.Dim, TextAnchor.MiddleLeft);
        }

        void DrawMenuCards(MenuLayout L, MenuColors C, MenuLayoutData D, float now)
        {
            var T = menuData.Texts;
            float pulse = 0.82f + 0.18f * Mathf.Sin(now * 3.2f);
            for (int i = 0; i < menuData.Cards.Length; i++)
            {
                var c = menuData.Cards[i];
                var r = L.Cards[i]; r.x += i < cardSlide.Length ? cardSlide[i] : 0;
                bool locked = c.mode == "locked", focus = i == menuFocus && !locked;
                KsMenuGfx.DrawSlant(r, locked ? D.cardSlant * 0.5f : D.cardSlant, D.border, D.glow, focus ? C.PanelHover : C.Panel, locked ? C.Locked : focus ? C.Accent : C.Border, C.Accent, locked ? 0 : focus ? pulse : 0.18f);
                KsGui.Fill(new Rect(r.x, r.y, 7, r.height), locked ? C.Locked : focus ? C.Accent : C.Border);
                if (locked)
                {
                    KsMenuGfx.Text(new Rect(r.x + 26, r.y, 90, r.height), "PID " + c.pid, menuBoldFont, D.pidSize, C.Dim, TextAnchor.MiddleLeft);
                    KsMenuGfx.Text(new Rect(r.x + 112, r.y, r.width - 300, r.height), c.title + "  ·  " + c.line, menuBodyFont, D.tagSize + 2, C.Dim, TextAnchor.MiddleLeft);
                    Badge(new Rect(r.xMax - D.cardSlant * 0.5f - 150, r.y + (r.height - 34) / 2, 124, 34), T.locked, C.Locked, new Color(0.75f, 0.78f, 0.84f), D);
                    continue;
                }
                Color numberColor = focus ? C.Accent : new Color(C.Accent.r * 0.62f, C.Accent.g * 0.62f, C.Accent.b * 0.62f);
                var P = MenuLayout.PartsOf(r, D);
                KsMenuGfx.Text(P.Pid, "PID " + c.pid, menuBoldFont, D.pidSize, focus ? C.Accent : C.Dim, TextAnchor.MiddleLeft);
                KsMenuGfx.Text(P.Number, (i + 1).ToString(), menuLogoFont, D.numberSize, numberColor, TextAnchor.UpperLeft);
                var thumb = P.Thumb;
                KsMenuGfx.Text(P.Title, c.title, menuLogoFont, D.titleSize, C.Text, TextAnchor.MiddleLeft);
                KsMenuGfx.Text(P.Line, c.line, menuBodyFont, D.lineSize, focus ? C.Text : C.Muted, TextAnchor.UpperLeft, true);
                // tag and process state
                float tagW = KsMenuGfx.TextWidth(menuBoldFont, c.tag, D.tagSize) + 28;
                var tag = new Rect(P.Line.x, P.TagY, tagW, 36);
                if (Event.current.type == EventType.Repaint) { KsGui.Fill(tag, new Color(0, 0, 0, 0.3f)); KsGui.Outline(tag, C.Border, 1); }
                KsMenuGfx.Text(tag, c.tag, menuBoldFont, D.tagSize, C.Muted, TextAnchor.MiddleCenter);
                Badge(new Rect(tag.xMax + 12, tag.y, 132, 36), focus ? T.running : T.ready, focus ? C.Running : C.Ready, new Color(0.03f, 0.05f, 0.08f), D);
                DrawThumb(thumb, c.mode, focus, C, now);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && launchItem < 0) Activate(i);
            }
            // Settings, About, Quit
            string[] labels = { T.settings, T.about, T.quit };
            for (int i = 0; i < 3; i++)
            {
                var r = L.Buttons[i];
                bool focus = menuFocus == menuData.Cards.Length + i;
                KsMenuGfx.DrawSlant(r, 16, D.border, D.glow * 0.7f, focus ? C.PanelHover : C.Panel, focus ? C.Accent : C.Border, C.Accent, focus ? pulse : 0);
                KsMenuGfx.Text(new Rect(r.x, r.y, r.width - 12, r.height), labels[i], menuBoldFont, D.buttonSize, focus ? C.Accent : C.Text, TextAnchor.MiddleCenter);
                if (GUI.Button(r, GUIContent.none, GUIStyle.none) && launchItem < 0) Activate(menuData.Cards.Length + i);
            }
        }

        void Badge(Rect r, string text, Color fill, Color textColor, MenuLayoutData D)
        {
            if (Event.current.type == EventType.Repaint) KsGui.Fill(r, fill);
            KsMenuGfx.Text(r, text, menuBoldFont, D.badgeSize, textColor, TextAnchor.MiddleCenter);
        }

        void DrawThumb(Rect r, string mode, bool focus, MenuColors C, float now)
        {
            if (Event.current.type != EventType.Repaint) return;
            KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 1));
            var old = GUI.color;
            GUI.color = focus ? Color.white : new Color(0.55f, 0.58f, 0.62f, 1);
            Texture tex = mode == "trials" ? thumbTrials : mode == "campaign" ? thumbIsland : null;
            if (tex != null) GUI.DrawTextureWithTexCoords(r, tex, PreviewCrop());
            GUI.color = old;
            if (mode == "lab") DrawGantt(r, labSpan, focus ? 1f : 0.55f, false);
            else if (tex == null) KsGui.Text(r, "loading...", 14, KsColors.Muted, false, TextAnchor.MiddleCenter);
            KsGui.Outline(r, focus ? C.Accent : C.Border, 1);
        }

        // The Lab preview: the same wave under the four schedulers, growing turn by turn.
        void DrawLabPreview(Rect area, float now)
        {
            var C = menuData.Colors;
            if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(area.x - 40, 0, menuLayout.W - area.x + 40, menuLayout.StatusBar.y), C.PreviewPanel);
            float loop = labSpan + 4;
            float shown = Mathf.Repeat(now * menuData.Timing.ganttUnitsPerSecond, loop);
            var box = new Rect(area.x + 40, area.y + area.height * 0.2f, area.width - 80, area.height * 0.56f);
            KsMenuGfx.Text(new Rect(box.x, box.y - 92, box.width, 44), "CUSTOM WAVE LAB", menuLogoFont, 30, C.Text, TextAnchor.MiddleLeft);
            KsMenuGfx.Text(new Rect(box.x, box.y - 50, box.width, 34), "One task set, five schedulers: Gantt charts and the average waiting time", menuBodyFont, 24, C.Muted, TextAnchor.MiddleLeft);
            DrawGantt(box, Mathf.Min(labSpan, shown), 1, true);
        }

        void DrawGantt(Rect box, float upTo, float bright, bool labels)
        {
            if (Event.current.type != EventType.Repaint || labGantt == null) return;
            float label = labels ? 230 : 0, rowGap = labels ? 14 : 4;
            int rows = labGantt.Length;
            float rowH = (box.height - (labels ? 30 : 0) - rowGap * (rows - 1)) / rows, unit = (box.width - label - (labels ? 150 : 0)) / Mathf.Max(1, labSpan);
            for (int a = 0; a < rows; a++)
            {
                var alg = AllAlgorithms[a];
                float y = box.y + a * (rowH + rowGap);
                Color tc = KsColors.Tower(alg);
                if (labels) KsMenuGfx.Text(new Rect(box.x, y, label - 12, rowH), TowerInfo.Name(alg) + "  " + alg, menuBoldFont, 24, tc, TextAnchor.MiddleLeft);
                KsGui.Fill(new Rect(box.x + label, y, unit * labSpan, rowH), new Color(0, 0, 0, 0.35f));
                foreach (var s in labGantt[a].Timeline)
                {
                    if (s.StartTime >= upTo) continue;
                    float end = Mathf.Min(s.EndTime, upTo);
                    var r = new Rect(box.x + label + s.StartTime * unit + 1, y + 1, (end - s.StartTime) * unit - 2, rowH - 2);
                    Color c = s.ProcessId.HasValue ? KsColors.Enemy(s.ProcessId.Value) : KsColors.Idle;
                    KsGui.Fill(r, new Color(c.r * bright, c.g * bright, c.b * bright, 1));
                    if (labels && s.ProcessId.HasValue && r.width > 26)
                        KsMenuGfx.Text(r, "E" + s.ProcessId.Value, menuBoldFont, 20, KsGui.Luma(c) > 0.55f ? new Color(0.05f, 0.06f, 0.08f) : Color.white, TextAnchor.MiddleCenter);
                }
                if (labels && upTo >= labSpan)
                    KsMenuGfx.Text(new Rect(box.x + label + unit * labSpan + 16, y, 140, rowH), "avg WT " + labGantt[a].AverageWaitingTime.ToString("0.0", Inv), menuBoldFont, 22, KsColors.Text, TextAnchor.MiddleLeft);
            }
            if (labels)
                for (int t = 0; t <= labSpan; t += 2)
                    KsMenuGfx.Text(new Rect(box.x + label + t * unit - 20, box.yMax - 26, 40, 24), t.ToString(), menuBodyFont, 18, KsColors.Muted, TextAnchor.MiddleCenter);
        }

        void DrawStatusBar(MenuLayout L, MenuColors C, MenuLayoutData D, float now)
        {
            var r = L.StatusBar; var T = menuData.Texts;
            if (Event.current.type == EventType.Repaint)
            {
                KsGui.Fill(r, C.StatusBar); KsGui.Fill(new Rect(0, r.y, r.width, 1), C.Border);
                float gx = 70, gw = 3;
                for (int i = 0; i < cpuHistory.Length; i++)
                {
                    float v = cpuHistory[i], bh = Mathf.Max(1, v * (r.height - 14));
                    KsGui.Fill(new Rect(gx + i * gw, r.yMax - 7 - bh, gw - 1, bh), new Color(C.Running.r, C.Running.g, C.Running.b, 0.35f + 0.65f * i / cpuHistory.Length));
                }
            }
            KsMenuGfx.Text(new Rect(20, r.y, 50, r.height), "CPU", menuBoldFont, D.statusSize, C.Muted, TextAnchor.MiddleLeft);
            KsMenuGfx.Text(new Rect(70 + cpuHistory.Length * 3 + 12, r.y, 70, r.height), Mathf.RoundToInt(cpuHistory[cpuHistory.Length - 1] * 100) + "%", menuBoldFont, D.statusSize, C.Running, TextAnchor.MiddleLeft);
            KsMenuGfx.Text(new Rect(360, r.y, 600, r.height), T.statusLoaded, menuBodyFont, D.statusSize, C.Muted, TextAnchor.MiddleLeft);
            var up = TimeSpan.FromSeconds(Time.realtimeSinceStartup);
            KsMenuGfx.Text(new Rect(r.width / 2 + 60, r.y, 300, r.height), T.statusUptime + "  " + ((int)up.TotalHours).ToString("00") + ":" + up.Minutes.ToString("00") + ":" + up.Seconds.ToString("00"), menuBodyFont, D.statusSize, C.Muted, TextAnchor.MiddleLeft);
            KsMenuGfx.Text(new Rect(r.width - 820, r.y, 800, r.height), string.Format(T.statusBuild, menuData.File.version), menuBodyFont, D.statusSize, C.Dim, TextAnchor.MiddleRight);
        }

        void DrawBoot(float alpha)
        {
            var C = menuData.Colors; var t = menuData.Timing;
            float W = KsGui.W, H = KsGui.H;
            float age = bootEnd >= 0 ? 99 : Time.unscaledTime - bootStart;
            Func<Color, Color> a = c => new Color(c.r, c.g, c.b, c.a * alpha);
            KsGui.Fill(new Rect(0, 0, W, H), a(C.BootBackground));
            float y = 120;
            for (int i = 0; i < menuData.File.boot.Length; i++)
            {
                if (age < i * t.bootLineSeconds) break;
                var line = menuData.File.boot[i];
                string text = string.Format(line.text ?? "", menuData.File.version);
                if (i == menuData.File.boot.Length - 1 && Mathf.Repeat(Time.unscaledTime, 0.8f) > 0.4f) text = text.TrimEnd('_');
                KsMenuGfx.Text(new Rect(120, y, 1100, 40), text, menuBodyFont, 30, a(line.dim ? C.Dim : C.BootText), TextAnchor.MiddleLeft);
                if (line.ok)
                {
                    KsMenuGfx.Text(new Rect(1060, y, 140, 40), "[        ]", menuBoldFont, 30, a(C.BootText), TextAnchor.MiddleLeft);
                    KsMenuGfx.Text(new Rect(1060, y, 98, 40), "OK", menuBoldFont, 30, a(C.BootOk), TextAnchor.MiddleCenter);
                }
                y += 46;
            }
            float p = Mathf.Clamp01(age / Mathf.Max(0.01f, t.bootSeconds));
            KsGui.Outline(new Rect(120, H - 130, 720, 12), a(C.Border), 1);
            KsGui.Fill(new Rect(122, H - 128, 716 * p, 8), a(C.Accent));
            KsMenuGfx.Text(new Rect(W - 720, H - 146, 600, 40), menuData.Texts.bootSkip, menuBodyFont, 24, a(C.Dim), TextAnchor.MiddleRight);
            if (alpha >= 1) KsMenuGfx.Scanlines(W, H, C.Scanline);
        }

        void DrawLaunch(MenuLayout L, MenuColors C, MenuLayoutData D, float now)
        {
            var c = menuData.Cards[launchItem];
            float p = Mathf.Clamp01((now - launchStart) / menuData.Timing.launchSeconds);
            KsGui.Fill(new Rect(0, 0, L.W, L.H), new Color(0.01f, 0.02f, 0.04f, 0.9f * p));
            var box = new Rect(L.W / 2 - 420, L.H / 2 - 70, 840, 140);
            KsMenuGfx.DrawSlant(box, 26, D.border, D.glow, C.Panel, C.Accent, C.Accent, 1);
            KsMenuGfx.Text(new Rect(box.x + 40, box.y + 18, box.width - 80, 44), menuData.Texts.launching + " PID " + c.pid + "  ·  " + c.process + (Mathf.Repeat(now, 0.5f) > 0.25f ? " ..." : " .."), menuBoldFont, 30, C.Text, TextAnchor.MiddleLeft);
            KsGui.Outline(new Rect(box.x + 40, box.y + 80, box.width - 110, 18), C.Border, 1);
            KsGui.Fill(new Rect(box.x + 42, box.y + 82, (box.width - 114) * p, 14), C.Running);
        }

        // ------------------------------------------------------------------ Settings and About
        static readonly string[] SettingsRows = { "Graphics quality", "Default animation", "Menu background", "Display", "Resolution", "Master volume", "Music volume", "Effects volume" };

        string SettingValue(int row)
        {
            switch (row)
            {
                case 0: return QualitySettings.names.Length > 0 ? QualitySettings.names[MenuSettings.Quality] : "-";
                case 1: return MenuSettings.AnimationChoice < 0 ? (CampaignDefaultFull() ? "Full" : "Simple") + " (default)" : MenuSettings.AnimationChoice == 1 ? "Full" : "Simple";
                case 2: return MenuSettings.LiveBackground ? "Live" : "Still";
                case 3: return Screen.fullScreen ? "Fullscreen" : "Windowed";
                case 4: return Screen.width + " x " + Screen.height;
                default: return Mathf.RoundToInt(MenuSettings.Volume(VolumeChannel(row)) * 100) + "%";
            }
        }

        static string VolumeChannel(int row) { return row == 5 ? "master" : row == 6 ? "music" : "effects"; }

        bool CampaignDefaultFull()
        {
            try { var art = KernelSiegeArt.Load(); return (art.CampaignAnimationJson != null ? CampaignAnimation.FromJson(art.CampaignAnimationJson.text) : CampaignAnimation.FromAssetsFile()).FullByDefault; }
            catch (ArgumentException) { return true; }
        }

        void ChangeSetting(int row, int dir)
        {
            MenuSounds.Play("click");
            var res = menuData.Resolutions;
            switch (row)
            {
                case 0: int n = QualitySettings.names.Length; if (n > 0) MenuSettings.Quality = (MenuSettings.Quality + dir + n) % n; break;
                case 1: MenuSettings.AnimationChoice = MenuSettings.AnimationFull(CampaignDefaultFull()) ? 0 : 1; break;
                case 2: MenuSettings.LiveBackground = !MenuSettings.LiveBackground; menuShown = MenuBackground.None; break;
                case 3: MenuSettings.SetDisplay(new Vector2Int(Screen.width, Screen.height), !Screen.fullScreen); break;
                case 4:
                    int i = res.FindIndex(r => r.x == Screen.width && r.y == Screen.height);
                    i = i < 0 ? (dir > 0 ? 0 : res.Count - 1) : (i + dir + res.Count) % res.Count;
                    MenuSettings.SetDisplay(res[i], Screen.fullScreen); break;
                default: MenuSettings.SetVolume(VolumeChannel(row), MenuSettings.Volume(VolumeChannel(row)) + 0.1f * dir); break;
            }
        }

        void DrawScreenPanel(MenuLayout L, MenuColors C, MenuLayoutData D, string title)
        {
            KsMenuGfx.DrawSlant(L.Screen, D.cardSlant, D.border, D.glow, C.Panel, C.Border, C.Accent, 0.25f);
            KsGui.Fill(new Rect(L.Screen.x, L.Screen.y, 7, L.Screen.height), C.Accent);
            KsMenuGfx.Text(new Rect(L.Screen.x + 36, L.Screen.y + 20, L.Screen.width - 80, D.screenTitleSize * 1.4f), title, menuLogoFont, D.screenTitleSize, C.Text, TextAnchor.MiddleLeft);
        }

        void DrawSettings(MenuLayout L, MenuColors C, MenuLayoutData D)
        {
            DrawScreenPanel(L, C, D, menuData.Texts.settings);
            var s = L.Screen;
            float y = s.y + 24 + D.screenTitleSize * 1.6f, x = s.x + 36, w = s.width - 36 - D.cardSlant - 40;
            var mp = Event.current.mousePosition;
            bool moved = Event.current.type == EventType.Repaint && (mp - menuMouse).sqrMagnitude > 1;
            if (moved) menuMouse = mp;
            for (int row = 0; row < SettingsRows.Length; row++)
            {
                var r = new Rect(x, y, w, D.rowHeight - 8);
                if (moved && r.Contains(mp)) settingsRow = row;
                bool focus = settingsRow == row;
                if (Event.current.type == EventType.Repaint) KsGui.Fill(r, focus ? C.PanelHover : new Color(0, 0, 0, 0.25f));
                if (focus && Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(r.x, r.y, 4, r.height), C.Accent);
                KsMenuGfx.Text(new Rect(r.x + 18, r.y, 300, r.height), SettingsRows[row], menuBodyFont, D.rowSize, focus ? C.Text : C.Muted, TextAnchor.MiddleLeft);
                var val = new Rect(r.xMax - 360, r.y + 6, 360, r.height - 12);
                if (row >= 5)
                {
                    float v = MenuSettings.Volume(VolumeChannel(row));
                    float nv = GUI.HorizontalSlider(new Rect(val.x + 10, val.center.y - 8, 240, 20), v, 0, 1);
                    if (Mathf.Abs(nv - v) > 0.001f) MenuSettings.SetVolume(VolumeChannel(row), nv);
                    KsMenuGfx.Text(new Rect(val.xMax - 90, val.y, 80, val.height), SettingValue(row), menuBoldFont, D.rowSize, C.Text, TextAnchor.MiddleRight);
                }
                else
                {
                    if (MenuArrow(new Rect(val.x, val.y, 44, val.height), "<")) ChangeSetting(row, -1);
                    KsMenuGfx.Text(new Rect(val.x + 44, val.y, val.width - 88, val.height), SettingValue(row), menuBoldFont, D.rowSize, focus ? C.Accent : C.Text, TextAnchor.MiddleCenter);
                    if (MenuArrow(new Rect(val.xMax - 44, val.y, 44, val.height), ">")) ChangeSetting(row, 1);
                }
                y += D.rowHeight;
            }
            DrawBackRow(L, C, D, settingsRow == SettingsRows.Length);
        }

        bool MenuArrow(Rect r, string s)
        {
            var C = menuData.Colors;
            bool hover = r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint) { KsGui.Fill(r, hover ? C.PanelHover : new Color(0, 0, 0, 0.3f)); KsGui.Outline(r, hover ? C.Accent : C.Border, 1); }
            KsMenuGfx.Text(r, s, menuBoldFont, 26, hover ? C.Accent : C.Text, TextAnchor.MiddleCenter);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void DrawBackRow(MenuLayout L, MenuColors C, MenuLayoutData D, bool focus)
        {
            var s = L.Screen;
            var r = new Rect(s.x + 36, s.yMax - D.buttonHeight - 22, D.buttonWidth, D.buttonHeight);
            KsMenuGfx.DrawSlant(r, 16, D.border, D.glow * 0.7f, focus || r.Contains(Event.current.mousePosition) ? C.PanelHover : C.Panel, focus ? C.Accent : C.Border, C.Accent, focus ? 0.8f : 0);
            KsMenuGfx.Text(new Rect(r.x, r.y, r.width - 12, r.height), menuData.Texts.back, menuBoldFont, D.buttonSize, focus ? C.Accent : C.Text, TextAnchor.MiddleCenter);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) BackToMain();
            KsMenuGfx.Text(new Rect(r.xMax + 24, r.y, s.width - D.buttonWidth - 120, r.height), menuData.Texts.backHint, menuBodyFont, 20, C.Dim, TextAnchor.MiddleLeft, true);
        }

        void DrawAbout(MenuLayout L, MenuColors C, MenuLayoutData D)
        {
            var A = menuData.File.about;
            DrawScreenPanel(L, C, D, menuData.Texts.about);
            var s = L.Screen;
            float x = s.x + 40, w = s.width - 40 - D.cardSlant - 50, y = s.y + 30 + D.screenTitleSize * 1.6f;
            KsMenuGfx.Text(new Rect(x, y, w, 50), A.title, menuLogoFont, 34, C.Accent, TextAnchor.MiddleLeft); y += 56;
            KsMenuGfx.Text(new Rect(x, y, w, 40), A.course, menuBodyFont, D.rowSize, C.Text, TextAnchor.MiddleLeft); y += 56;
            KsMenuGfx.Text(new Rect(x, y, w, 30), A.teamTitle, menuBoldFont, 22, C.Dim, TextAnchor.MiddleLeft); y += 34;
            foreach (var m in A.team) { KsMenuGfx.Text(new Rect(x + 16, y, w, 36), m, menuBodyFont, D.rowSize, C.Text, TextAnchor.MiddleLeft); y += 38; }
            y += 16;
            float mh = KsMenuGfx.Style(menuBodyFont, D.rowSize, C.Text, TextAnchor.UpperLeft, true).CalcHeight(new GUIContent(A.mapping), w);
            KsMenuGfx.Text(new Rect(x, y, w, mh), A.mapping, menuBodyFont, D.rowSize, C.Muted, TextAnchor.UpperLeft, true); y += mh + 18;
            KsMenuGfx.Text(new Rect(x, y, w, 60), A.credits, menuBodyFont, 20, C.Dim, TextAnchor.UpperLeft, true);
            DrawBackRow(L, C, D, true);
        }

        // ------------------------------------------------------------------ screenshots for checking the menu (-ksMenuShots <folder>)
        IEnumerator MenuShots(string folder)
        {
            menuShots = true;
            Application.runInBackground = true;   // keep going if the window loses focus
            Directory.CreateDirectory(folder);
            string size = Screen.width + "x" + Screen.height;
            Func<string, IEnumerator> shot = name => Capture(Path.Combine(folder, size + "_" + name + ".png"));
            bool liveBefore = MenuSettings.LiveBackground;
            MenuSettings.LiveBackground = true;
            yield return new WaitForSecondsRealtime(0.5f);
            if (menuData != null) { menuScreen = MenuScreen.Boot; bootStart = Time.unscaledTime; bootEnd = -1; }   // replay the boot from the start
            yield return new WaitForSecondsRealtime(menuData != null ? menuData.Timing.bootSeconds * 0.7f : 0.5f);
            if (menuScreen == MenuScreen.Boot) yield return shot("1_boot");
            float until = Time.realtimeSinceStartup + 20;
            while ((menuScreen == MenuScreen.Boot || !thumbsDone) && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(2.5f);
            menuFocus = -1; yield return new WaitForSecondsRealtime(0.8f); yield return shot("2_menu_island");
            menuFocus = 0; yield return new WaitForSecondsRealtime(1.2f); yield return shot("3_hover_trials");
            menuFocus = 1; yield return new WaitForSecondsRealtime(4f); yield return shot("4_hover_lab");
            menuFocus = 2; yield return new WaitForSecondsRealtime(1.2f); yield return shot("5_hover_campaign");
            menuFocus = -1; menuScreen = MenuScreen.Settings; settingsRow = 2; yield return new WaitForSecondsRealtime(0.5f); yield return shot("6_settings");
            menuScreen = MenuScreen.About; yield return new WaitForSecondsRealtime(0.5f); yield return shot("7_about");
            menuScreen = MenuScreen.Main; MenuSettings.LiveBackground = false; menuShown = MenuBackground.None;
            until = Time.realtimeSinceStartup + 10;
            while (menuStill == null && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(0.8f); yield return shot("8_still_background");
            MenuSettings.LiveBackground = liveBefore;
            menuFocus = 0; Activate(0); yield return new WaitForSecondsRealtime(menuData.Timing.launchSeconds * 0.6f); yield return shot("9_launching");
            yield return new WaitForSecondsRealtime(1f); yield return shot("10_trials_opened");
            Application.Quit();
        }
    }
}
