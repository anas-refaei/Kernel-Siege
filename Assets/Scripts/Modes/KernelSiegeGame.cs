using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Game front-end: main menu, Mode 1 (Scheduler Trials) and Mode 2 (Custom Wave Lab).
    // All scheduling numbers come from the pure C# engine; this class only presents them. No audio.
    public partial class KernelSiegeGame : MonoBehaviour
    {
        enum View { Menu, TrialSelect, TrialSetup, Playback, TrialResult, LabEditor, LabResults, CampaignMap }

        // A schedule that is being shown on the 3D board.
        sealed class PlaybackRun
        {
            public string Title, Subtitle;
            public ProcessData[] Wave;
            public SchedulingAlgorithm Algorithm;
            public SchedulerResult Result;
            public VaultReport Vault;
            public int PathLength;
            public SimulationReplay Replay;
            public TrialAttempt Attempt;   // Mode 1
            public bool Lab;               // Mode 2
            public int? Goal;
        }

        View view = View.Menu;
        KernelSiegeBoard board;
        PlaybackController player;
        PlaybackRun run, attract;
        TurnSnapshot frame, previousFrame;
        bool snapping;
        float speed = 2f, attractRestart;
        string toast; Color toastColor; float toastUntil;
        // tower promotion (visual only): completed processes per frame of the replay on the board
        const int BoardTowerId = 1;                 // the single-tower replays use tower id 1
        const float PromotionLabelSeconds = 1.5f;
        SimulationReplay countedReplay; int[] completedTimeline = new int[0];
        readonly List<Camera> disabledCameras = new List<Camera>();
        readonly List<Light> disabledLights = new List<Light>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // ------------------------------------------------------------------ lifecycle
        void Awake()
        {
            foreach (var c in FindObjectsByType<Camera>()) if (c.enabled) { disabledCameras.Add(c); c.enabled = false; }
            foreach (var l in FindObjectsByType<Light>()) if (l.enabled) { disabledLights.Add(l); l.enabled = false; }
            board = new GameObject("KernelSiegeBoard").AddComponent<KernelSiegeBoard>();
            board.transform.SetParent(transform, false);
            board.Init();
            if (!TryGetComponent(out player)) player = gameObject.AddComponent<PlaybackController>();
            player.FrameChanged += OnFrame;
            LabInit();
            OpenMenu();
        }

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-ksTour");
            if (i >= 0) StartCoroutine(Tour(i + 1 < args.Length ? args[i + 1] : "KernelSiegeTour"));
        }

        // Re-attach after a script recompile in Play mode (event subscriptions are not kept).
        void OnEnable()
        {
            if (player != null) { player.FrameChanged -= OnFrame; player.FrameChanged += OnFrame; }
        }

        // A screen change during OnGUI must stop drawing the old screen (its data may be gone).
        bool inGui;
        void EndGuiPass() { if (inGui) GUIUtility.ExitGUI(); }

        // True when a recompile in Play mode wiped the data the current screen needs.
        bool StateLost()
        {
            if (board == null || player == null) return false;
            switch (view)
            {
                case View.TrialSetup: return setupTrial == null;
                case View.Playback: return run == null || run.Result == null;
                case View.TrialResult: return run == null || run.Attempt == null;
                case View.LabResults: return labWave == null || labResults.Count < 4;
                case View.CampaignMap: return campaignMap == null;
                default: return false;
            }
        }

        void OnDestroy()
        {
            if (player != null) player.FrameChanged -= OnFrame;
            foreach (var c in disabledCameras) if (c != null) c.enabled = true;
            foreach (var l in disabledLights) if (l != null) l.enabled = true;
        }

        void Update()
        {
            if (StateLost()) { CloseCampaign(); ResetAttract(); view = View.Menu; }
            // keep the animated attract board looping behind the menu, trial list and lab screens
            if (run == null && attract != null && player.Replay == attract.Replay && player.State == PlaybackState.Finished)
            {
                if (attractRestart <= 0) attractRestart = Time.time + 2.5f;
                else if (Time.time > attractRestart) { attractRestart = 0; player.Reset(); player.Play(); }
            }
            if (view == View.Playback) PlaybackKeys();
            if (view == View.CampaignMap) CampaignKeys();
            SetFocus();
        }

        void SetFocus()
        {
            float w = Mathf.Max(1, KsGui.W), h = Mathf.Max(1, KsGui.H);
            switch (view)
            {
                case View.Menu: board.Focus = Rect.MinMaxRect(760 / w, 0.06f, 0.99f, 0.94f); break;
                case View.TrialSetup: board.Focus = Rect.MinMaxRect(700 / w, 400 / h, 0.985f, 1 - 40 / h); break;
                case View.Playback: board.Focus = Rect.MinMaxRect(450 / w, 310 / h, 0.99f, 1 - 108 / h); break;
                case View.CampaignMap: if (campaignMap != null) campaignMap.Focus = Rect.MinMaxRect(0.02f, 0.02f, 0.98f, 1 - 110 / h); break;
                default: board.Focus = new Rect(0.05f, 0.05f, 0.9f, 0.9f); break;
            }
        }

        // ------------------------------------------------------------------ playback
        PlaybackRun MakeRun(string title, string subtitle, ProcessData[] wave, SchedulingAlgorithm algorithm, SchedulerResult result, int pathLength)
        {
            return new PlaybackRun
            {
                Title = title, Subtitle = subtitle, Wave = wave, Algorithm = algorithm, Result = result, PathLength = pathLength,
                Vault = VaultRules.Evaluate(wave, result, pathLength),
                Replay = SingleTowerReplay.Build(wave, result, pathLength, GameMode.SchedulerTrials)
            };
        }

        void StartPlayback(PlaybackRun next, bool autoPlay = true)
        {
            run = next; view = View.Playback;
            board.Build(run.PathLength, run.Wave, run.Algorithm, run.Wave.Length * 31 + run.PathLength);
            frame = previousFrame = null; toast = null;
            player.Load(run.Replay); player.SetSpeed(speed);
            if (autoPlay) player.Play();
            EndGuiPass();
        }

        void OnFrame(TurnSnapshot f)
        {
            previousFrame = frame; frame = f;
            board.SetTowerTier(TowerPromotion.Tier(CompletedNow()), !snapping && f != null);   // before Show: the new model fires
            board.Show(f, snapping);
            if (snapping || f == null || view != View.Playback || run == null) return;
            DetectEvents(f, previousFrame);
        }

        void DetectEvents(TurnSnapshot f, TurnSnapshot before)
        {
            int? target = Target(f), last = before != null ? Target(before) : null;
            foreach (var s in f.Enemies)
            {
                int reach;
                if (run.Vault.Breached(s.ProcessId) && run.Vault.ReachTurn.TryGetValue(s.ProcessId, out reach) && reach == f.Turn)
                { Toast("E" + s.ProcessId + " reached the vault and stole " + run.Vault.Stolen[s.ProcessId] + " crystal" + (run.Vault.Stolen[s.ProcessId] > 1 ? "s" : ""), KsColors.Bad); return; }
            }
            if (last.HasValue && target.HasValue && last != target)
            {
                var prev = f.Enemies.Find(x => x.ProcessId == last.Value);
                if (prev != null && prev.Status == EnemyStatus.Ready)
                { Toast("PREEMPTION: E" + last + " is paused, E" + target + " has less HP left", KsColors.Warn); return; }
            }
            var killed = f.Enemies.Find(x => x.Status == EnemyStatus.Destroyed && x.CompletionTime == f.Turn + 1);
            if (killed != null) { Toast("E" + killed.ProcessId + " destroyed  ·  completion time CT = " + killed.CompletionTime, KsColors.Good); return; }
            var arrived = run.Wave.Where(p => p.ArrivalTime == f.Turn).Select(p => "E" + p.Id).ToArray();
            if (arrived.Length > 0) Toast(string.Join(", ", arrived) + (arrived.Length > 1 ? " arrive" : " arrives"), KsColors.Accent);
        }

        static int? Target(TurnSnapshot f)
        {
            foreach (var a in f.Actions) if (a.TargetProcessId.HasValue) return a.TargetProcessId;
            return null;
        }

        void Toast(string text, Color color) { toast = text; toastColor = color; toastUntil = Time.time + Mathf.Max(1.4f, player.SecondsPerTurn * 1.6f); }

        // Processes the board's tower has completed up to the current frame (0 before the first frame).
        int CompletedNow()
        {
            if (player.Replay == null || player.FrameIndex < 0) return 0;
            if (!ReferenceEquals(countedReplay, player.Replay))
            { countedReplay = player.Replay; completedTimeline = TowerPromotion.CompletedTimeline(player.Replay, BoardTowerId); }
            int i = player.FrameIndex;
            return i < completedTimeline.Length ? completedTimeline[i] : 0;
        }

        // One frame back: replays silently up to the previous frame (the tower drops back to tier 1
        // when that frame is before the promotion).
        void StepBack()
        {
            if (player.Replay == null || player.FrameIndex < 0) return;
            int target = player.FrameIndex - 1;
            snapping = true;
            player.Reset();
            while (player.FrameIndex < target) player.Step();
            snapping = false;
            toast = null;
        }

        void Restart() { snapping = true; player.Reset(); snapping = false; frame = previousFrame = null; player.Play(); }

        void SkipToEnd()
        {
            if (player.Replay == null) return;
            snapping = true;
            player.Pause();
            while (player.FrameIndex + 1 < player.Replay.Turns.Count) player.Step();
            snapping = false;
        }

        void PlaybackKeys()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            if (k == null) return;
            if (k.spaceKey.wasPressedThisFrame) { if (player.State == PlaybackState.Playing) player.Pause(); else player.Play(); }
            if (k.rightArrowKey.wasPressedThisFrame) { player.Pause(); player.Step(); }
            if (k.leftArrowKey.wasPressedThisFrame) StepBack();
        }

        // ------------------------------------------------------------------ OnGUI
        void OnGUI()
        {
            KsGui.Begin();
            if (StateLost()) return;
            inGui = true;
            try { DrawView(); }
            finally { inGui = false; }
        }

        void DrawView()
        {
            switch (view)
            {
                case View.Menu: DrawMenu(); break;
                case View.TrialSelect: DrawTrialSelect(); break;
                case View.TrialSetup: DrawTrialSetup(); break;
                case View.Playback: DrawPlayback(); break;
                case View.TrialResult: DrawTrialResult(); break;
                case View.LabEditor: DrawLabEditor(); break;
                case View.LabResults: DrawLabResults(); break;
                case View.CampaignMap: DrawCampaignMap(); break;
            }
        }

        // ------------------------------------------------------------------ menu
        void OpenMenu() { ResetAttract(); view = View.Menu; EndGuiPass(); }

        // Loops a short SRTF battle on the board behind the menus.
        void ResetAttract()
        {
            run = null;
            var trial = TrialCatalog.All[0];
            var result = SchedulerFactory.Create(SchedulingAlgorithm.SRTF).Run(trial.Wave);
            attract = MakeRun("", "", trial.Wave, SchedulingAlgorithm.SRTF, result, trial.PathLength);
            board.Build(attract.PathLength, attract.Wave, attract.Algorithm, 11);
            frame = null; player.Load(attract.Replay); player.SetSpeed(2.5f); player.Play();
            if (labStorage == null) LabInit();
        }

        void DrawMenu()
        {
            float x = 70, w = 640;
            KsGui.Fill(new Rect(0, 0, 760, KsGui.H), new Color(0.01f, 0.02f, 0.04f, 0.78f));
            KsGui.Text(new Rect(x, 96, 690, 100), "KERNEL SIEGE", 74, KsColors.Accent, true);
            KsGui.Text(new Rect(x + 4, 190, w, 70), "A 3D turn-based tower defense game for comparing CPU scheduling algorithms", 22, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            KsGui.Fill(new Rect(x + 4, 262, 120, 3), KsColors.Accent);

            float y = 300;
            if (ModeCard(new Rect(x, y, w, 170), "1", "SCHEDULER TRIALS", "Four short levels with a single tower slot. The wave is fixed - choose the algorithm, watch the battle, learn why it won or lost.", true))
                OpenTrialSelect();
            y += 190;
            if (ModeCard(new Rect(x, y, w, 170), "2", "CUSTOM WAVE LAB", "Enter your own task set. It runs under FCFS, SJF, SRTF and Priority with Gantt charts, CT / TAT / WT / RT and a full comparison.", true))
                OpenLabEditor();
            y += 190;
            if (ModeCard(new Rect(x, y, w, 150), "3", "DEFENSE CAMPAIGN", "Mission 1: Power On  -  up to four CPUs (towers) defend the Crystal Tower against two waves of processes.", true))
                OpenCampaign();

            KsGui.Text(new Rect(x, KsGui.H - 120, w, 60),
                "1 turn = 1 CPU time unit  ·  1 shot = 1 HP  ·  HP = burst time\nCrystals carried = priority (0-3, higher number = more urgent)", 17, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            if (KsGui.Button(new Rect(x, KsGui.H - 60, 140, 40), "Quit", KsColors.Muted, size: 18)) Application.Quit();
        }

        bool ModeCard(Rect r, string number, string title, string body, bool enabled)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            KsGui.Fill(r, hover ? new Color(0.08f, 0.13f, 0.2f, 0.97f) : KsColors.Panel);
            KsGui.Outline(r, hover ? KsColors.Accent : KsColors.Border, hover ? 2 : 1);
            Color c = enabled ? KsColors.Accent : KsColors.Muted;
            KsGui.Text(new Rect(r.x + 26, r.y + 18, 80, 80), number, 64, enabled ? c : new Color(0.3f, 0.34f, 0.4f), true);
            KsGui.Text(new Rect(r.x + 110, r.y + 24, r.width - 140, 40), title, 30, enabled ? KsColors.Text : KsColors.Muted, true);
            KsGui.Text(new Rect(r.x + 110, r.y + 66, r.width - 140, r.height - 76), body, 18, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // ------------------------------------------------------------------ playback HUD
        void DrawPlayback()
        {
            if (run == null) return;
            float W = KsGui.W, H = KsGui.H;
            DrawEnemyTags();
            DrawPromotionLabel();

            // top bar
            KsGui.Fill(new Rect(0, 0, W, 92), KsColors.Panel);
            KsGui.Fill(new Rect(0, 92, W, 2), KsColors.Tower(run.Algorithm));
            KsGui.Text(new Rect(28, 14, 760, 40), run.Title, 28, KsColors.Text, true);
            KsGui.Text(new Rect(28, 54, 760, 30), run.Subtitle, 18, KsColors.Muted);
            int turn = frame == null ? 0 : frame.Turn;
            KsGui.Text(new Rect(W / 2 - 120, 8, 240, 22), "TURN", 15, KsColors.Muted, true, TextAnchor.MiddleCenter);
            KsGui.Text(new Rect(W / 2 - 120, 26, 240, 60), turn.ToString(Inv), 50, KsColors.Text, true, TextAnchor.MiddleCenter);
            int crystals = frame == null ? GameRules.StartingCrystals : frame.CrystalsRemaining;
            float cx = W - 360;
            KsGui.Text(new Rect(cx, 12, 330, 22), "DATA VAULT", 15, KsColors.Muted, true);
            KsGui.Crystals(new Rect(cx, 38, 300, 16), crystals, GameRules.StartingCrystals, 11, 4);
            string goal = run.Goal.HasValue ? "  ·  goal " + run.Goal.Value : "";
            KsGui.Text(new Rect(cx, 60, 330, 26), crystals + " / 20 crystals" + goal, 18, run.Goal.HasValue && crystals < run.Goal.Value ? KsColors.Bad : KsColors.Crystal, true);

            DrawQueuePanel(new Rect(20, 108, 410, H - 108 - 310));

            // bottom bar: controls + live Gantt
            var bottom = new Rect(20, H - 292, W - 40, 276);
            KsGui.Panel(bottom);
            float bx = bottom.x + 18, by = bottom.y + 16;
            if (KsGui.Button(new Rect(bx, by, 120, 44), "Restart", size: 18)) Restart();
            bool playing = player.State == PlaybackState.Playing;
            if (KsGui.Button(new Rect(bx + 132, by, 130, 44), playing ? "Pause" : "Play", KsColors.Good, selected: playing, size: 18)) { if (playing) player.Pause(); else player.Play(); }
            if (KsGui.Button(new Rect(bx + 274, by, 100, 44), "< Back", size: 18)) { player.Pause(); StepBack(); }
            if (KsGui.Button(new Rect(bx + 386, by, 100, 44), "Step >", size: 18)) { player.Pause(); player.Step(); }
            if (KsGui.Button(new Rect(bx + 498, by, 150, 44), "Skip to end", size: 18)) SkipToEnd();
            KsGui.Text(new Rect(bx + 672, by - 2, 220, 22), "Speed  " + speed.ToString("0.0", Inv) + " turns/s", 16, KsColors.Muted);
            float s = GUI.HorizontalSlider(new Rect(bx + 672, by + 24, 220, 20), speed, 0.5f, 8f);
            if (Math.Abs(s - speed) > 0.001f) { speed = Mathf.Round(s * 2) / 2; player.SetSpeed(speed); }
            KsGui.Text(new Rect(bx + 910, by + 10, 360, 30), "Space = play / pause   ·   Left / Right arrow = step", 15, KsColors.Muted);

            float right = bottom.xMax - 18;
            if (run.Lab)
            {
                var nextAlg = (SchedulingAlgorithm)(((int)run.Algorithm + 1) % 4);
                if (KsGui.Button(new Rect(right - 250, by, 250, 44), "Next: " + TowerInfo.Label(nextAlg) + "  >", KsColors.Tower(nextAlg), size: 17)) WatchLab(nextAlg);
                if (KsGui.Button(new Rect(right - 450, by, 190, 44), "< Lab results", size: 18)) { player.Pause(); view = View.LabResults; }
            }
            else
            {
                bool done = player.State == PlaybackState.Finished;
                if (KsGui.Button(new Rect(right - 210, by, 210, 44), done ? "See results  >" : "Skip to results", KsColors.Accent, selected: done, size: 18)) { SkipToEnd(); OpenTrialResult(); }
                if (KsGui.Button(new Rect(right - 400, by, 180, 44), "< Change tower", size: 18)) OpenTrialSetup(run.Attempt.Trial);
            }

            KsGui.Text(new Rect(bx, by + 64, 600, 24), "GANTT CHART  ·  one block per turn (time unit)", 16, KsColors.Muted, true);
            int executed = frame == null ? 0 : (player.State == PlaybackState.Finished ? End(run.Result) : frame.Turn + 1);
            DrawGantt(new Rect(bx + 70, by + 96, bottom.width - 36 - 70, 74), run.Result.Timeline, End(run.Result), executed, 16, label: TowerInfo.Name(run.Algorithm));

            // toast + finished banner
            if (!string.IsNullOrEmpty(toast) && Time.time < toastUntil)
            {
                var size = KsGui.Style(22, toastColor, true).CalcSize(new GUIContent(toast));
                var tr = new Rect(W / 2 - size.x / 2 - 24, 108, size.x + 48, 46);
                KsGui.Fill(tr, new Color(0.02f, 0.03f, 0.05f, 0.92f)); KsGui.Outline(tr, toastColor);
                KsGui.Text(tr, toast, 22, toastColor, true, TextAnchor.MiddleCenter);
            }
            if (player.State == PlaybackState.Finished && !run.Lab)
            {
                var a = run.Attempt;
                var br = new Rect(W / 2 - 280, 170, 560, 150);
                KsGui.Panel(br, a.Won ? KsColors.Good : KsColors.Bad);
                KsGui.Text(new Rect(br.x, br.y + 14, br.width, 44), a.Won ? "VICTORY" : "DEFEAT", 38, a.Won ? KsColors.Good : KsColors.Bad, true, TextAnchor.MiddleCenter);
                string line = a.Trial.PredictionTrial ? "Wave cleared - see if your prediction was right"
                    : "Crystals kept: " + a.Vault.CrystalsRemaining + " / 20   (goal " + a.Trial.TargetCrystals + ")";
                KsGui.Text(new Rect(br.x, br.y + 58, br.width, 30), line, 19, KsColors.Text, false, TextAnchor.MiddleCenter);
                if (KsGui.Button(new Rect(br.x + 170, br.y + 96, 220, 40), "See results  >", KsColors.Accent, size: 18)) OpenTrialResult();
            }
        }

        // "PROMOTED: <Tower> Mk II" above the tower for 1.5 s after a promotion (rises and fades).
        void DrawPromotionLabel()
        {
            float age = Time.time - board.PromotedAt;
            if (age < 0 || age > PromotionLabelSeconds || !board.TowerAlgorithm.HasValue) return;
            Vector2 sp;
            if (!board.ScreenPoint(board.TowerLabelPosition, out sp)) return;
            var p = KsGui.FromScreen(sp);
            var alg = board.TowerAlgorithm.Value;
            var color = KsColors.Tower(alg);
            string text = "PROMOTED: " + TowerInfo.Name(alg) + " Mk II";
            float rise = Mathf.SmoothStep(0, 1, age / PromotionLabelSeconds) * 36;
            float alpha = Mathf.Clamp01(age / 0.15f) * Mathf.Clamp01((PromotionLabelSeconds - age) / 0.4f);
            var size = KsGui.Style(24, color, true).CalcSize(new GUIContent(text));
            var r = new Rect(p.x - size.x / 2 - 18, p.y - 48 - rise, size.x + 36, 42);
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.9f)); KsGui.Outline(r, color, 2);
            KsGui.Text(r, text, 24, color, true, TextAnchor.MiddleCenter);
            GUI.color = old;
        }

        void DrawQueuePanel(Rect r)
        {
            KsGui.Panel(r, KsColors.Tower(run.Algorithm));
            float x = r.x + 18, y = r.y + 16, w = r.width - 36;
            KsGui.Text(new Rect(x, y, w, 24), TowerInfo.Label(run.Algorithm).ToUpperInvariant() + "  ·  " + TowerInfo.Kind(run.Algorithm), 17, KsColors.Tower(run.Algorithm), true);
            y += 26;
            float th = KsGui.TextHeight(TowerInfo.Rule(run.Algorithm), w, 15);
            KsGui.Text(new Rect(x, y, w, th), TowerInfo.Rule(run.Algorithm), 15, KsColors.Muted, false, TextAnchor.UpperLeft, true);
            y += th + 6;
            int completed = CompletedNow();
            string promo = board.TowerTier >= 2 ? "MK II  ·  " + completed + " processes completed"
                : "Completed " + completed + " / " + GameRules.UpgradeThreshold + "  ·  promotion to Mk II";
            KsGui.Text(new Rect(x, y, w, 20), promo, 15, board.TowerTier >= 2 ? KsColors.Tower(run.Algorithm) : KsColors.Muted, board.TowerTier >= 2);
            y += 28;

            var jobs = run.Wave.ToDictionary(p => p.Id);
            int t = frame == null ? 0 : frame.Turn;
            int? target = frame == null ? null : Target(frame);
            KsGui.Text(new Rect(x, y, w, 22), "RUNNING (CPU)", 15, KsColors.Muted, true); y += 26;
            if (frame != null && target.HasValue)
            {
                var s = frame.Enemies.Find(e => e.ProcessId == target.Value);
                QueueRow(new Rect(x, y, w, 38), jobs[target.Value], s, t, true);
            }
            else KsGui.Text(new Rect(x, y, w, 38), frame == null ? "Press Play to start" : player.State == PlaybackState.Finished ? "Wave complete" : "IDLE - the ready queue is empty", 17, KsColors.Muted, false, TextAnchor.MiddleLeft);
            y += 48;

            KsGui.Text(new Rect(x, y, w, 22), "READY QUEUE  ·  " + QueueOrder(run.Algorithm), 15, KsColors.Muted, true); y += 26;
            if (frame != null)
            {
                var ready = frame.Enemies.Where(e => e.Status == EnemyStatus.Ready && e.ProcessId != target).ToList();
                ready.Sort((a, b) => SchedulerEngine.Compare(jobs[a.ProcessId], a.RemainingHP, jobs[b.ProcessId], b.RemainingHP, run.Algorithm));
                if (ready.Count == 0) { KsGui.Text(new Rect(x, y, w, 30), "empty", 16, KsColors.Muted); y += 32; }
                foreach (var s in ready)
                {
                    if (y > r.yMax - 150) { KsGui.Text(new Rect(x, y, w, 24), "+ more...", 15, KsColors.Muted); y += 26; break; }
                    QueueRow(new Rect(x, y, w, 34), jobs[s.ProcessId], s, t, false); y += 40;
                }
            }
            y += 6;
            var upcoming = run.Wave.Where(p => frame == null || p.ArrivalTime > t).OrderBy(p => p.ArrivalTime).ThenBy(p => p.Id).Take(4).ToList();
            if (upcoming.Count > 0 && y < r.yMax - 90)
            {
                KsGui.Text(new Rect(x, y, w, 22), "NOT ARRIVED YET", 15, KsColors.Muted, true); y += 24;
                KsGui.Text(new Rect(x, y, w, 24), string.Join("    ", upcoming.Select(p => "E" + p.Id + " at t=" + p.ArrivalTime).ToArray()), 16, KsColors.Text); y += 30;
            }
            if (frame != null && y < r.yMax - 60)
            {
                var vault = frame.Enemies.Where(e => e.PathTile >= run.PathLength && run.Vault.Breached(e.ProcessId) && e.Status != EnemyStatus.NotArrived).Select(e => "E" + e.ProcessId + " (-" + run.Vault.Stolen[e.ProcessId] + ")").ToArray();
                if (vault.Length > 0)
                {
                    KsGui.Text(new Rect(x, y, w, 22), "REACHED THE VAULT", 15, KsColors.Bad, true); y += 24;
                    KsGui.Text(new Rect(x, y, w, 24), string.Join("   ", vault), 16, KsColors.Bad); y += 30;
                }
                var done = frame.Enemies.Where(e => e.Status == EnemyStatus.Destroyed && e.CompletionTime <= t).OrderBy(e => e.CompletionTime).Select(e => "E" + e.ProcessId + " CT " + e.CompletionTime).ToArray();
                if (done.Length > 0 && y < r.yMax - 50)
                {
                    KsGui.Text(new Rect(x, y, w, 22), "DESTROYED (COMPLETED)", 15, KsColors.Good, true); y += 24;
                    float dh = KsGui.TextHeight(string.Join("   ", done), w, 16);
                    KsGui.Text(new Rect(x, y, w, dh), string.Join("   ", done), 16, KsColors.Text, false, TextAnchor.UpperLeft, true);
                }
            }
        }

        static string QueueOrder(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "by arrival";
                case SchedulingAlgorithm.SJF: return "by total HP";
                case SchedulingAlgorithm.SRTF: return "by HP left";
                default: return "by crystals (high first)";
            }
        }

        void QueueRow(Rect r, ProcessData p, EnemyRuntimeState s, int t, bool running)
        {
            if (running) { KsGui.Fill(r, new Color(0.1f, 0.16f, 0.24f, 0.9f)); KsGui.Outline(r, KsColors.Tower(run.Algorithm)); }
            KsGui.Chip(new Rect(r.x + 4, r.y + 4, 52, r.height - 8), KsColors.Enemy(p.Id), "E" + p.Id, 17);
            KsGui.Text(new Rect(r.x + 66, r.y, 120, r.height), "HP " + s.RemainingHP + " / " + p.BurstTime, 17, KsColors.Text, true, TextAnchor.MiddleLeft);
            KsGui.Crystals(new Rect(r.x + 178, r.y, 60, r.height), p.Priority, p.Priority, 9, 4);
            int waited = t - p.ArrivalTime - (p.BurstTime - s.RemainingHP - (running ? 1 : 0));
            KsGui.Text(new Rect(r.x + 230, r.y, r.width - 236, r.height), running ? EnemyCatalog.Classify(p).ToString() : "waited " + Mathf.Max(0, waited), 15, KsColors.Muted, false, TextAnchor.MiddleRight);
        }

        void DrawEnemyTags()
        {
            int? target = frame == null ? null : Target(frame);
            foreach (var e in board.Enemies)
            {
                if (!e.gameObject.activeInHierarchy || e.Dying) continue;
                Vector2 sp;
                if (!board.ScreenPoint(e.TagPosition, out sp)) continue;
                var p = KsGui.FromScreen(sp);
                var r = new Rect(p.x - 34, p.y - 30, 68 + (e.Crystals > 0 ? e.Crystals * 9 + 4 : 0), 30);
                KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.85f));
                if (target == e.ProcessId) KsGui.Outline(r, KsColors.Tower(run.Algorithm), 2);
                KsGui.Fill(new Rect(r.x, r.y, 5, r.height), KsColors.Enemy(e.ProcessId));
                KsGui.Text(new Rect(r.x + 9, r.y + 1, 40, 20), "E" + e.ProcessId, 16, KsColors.Text, true);
                KsGui.Text(new Rect(r.x + 36, r.y + 2, 32, 18), e.RemainingHP.ToString(Inv), 14, KsColors.Muted, true, TextAnchor.UpperRight);
                if (e.Crystals > 0) KsGui.Crystals(new Rect(r.x + 72, r.y + 2, 40, 16), e.Crystals, e.Crystals, 6, 3);
                KsGui.Bar(new Rect(r.x + 9, r.y + 22, r.width - 15, 5), e.BurstTime > 0 ? e.RemainingHP / (float)e.BurstTime : 0, KsColors.Enemy(e.ProcessId));
            }
        }

        // ------------------------------------------------------------------ shared charts and tables
        static int End(SchedulerResult r) { return r.Timeline.Count == 0 ? 0 : r.Timeline[r.Timeline.Count - 1].EndTime; }

        void DrawGantt(Rect r, IReadOnlyList<ExecutionSegment> timeline, int total, int upTo, int fontSize = 15, bool axis = true, string label = null)
        {
            if (label != null) KsGui.Text(new Rect(r.x - 74, r.y, 70, r.height), label, 15, KsColors.Muted, true, TextAnchor.MiddleRight);
            KsGui.Fill(r, new Color(0, 0, 0, 0.35f));
            if (total <= 0) return;
            foreach (var s in timeline)
            {
                if (s.StartTime >= upTo) break;
                float x0 = r.x + r.width * s.StartTime / total;
                float x1 = r.x + r.width * Mathf.Min(s.EndTime, upTo) / total;
                var b = new Rect(x0, r.y, Mathf.Max(1, x1 - x0 - 1), r.height);
                KsGui.Fill(b, s.ProcessId.HasValue ? KsColors.Enemy(s.ProcessId.Value) : KsColors.Idle);
                string text = s.ProcessId.HasValue ? "E" + s.ProcessId.Value : "idle";
                if (b.width > fontSize * 1.6f) KsGui.Text(b, text, fontSize, Color.white, true, TextAnchor.MiddleCenter);
            }
            if (upTo < total && upTo > 0) KsGui.Fill(new Rect(r.x + r.width * upTo / total - 1, r.y - 4, 3, r.height + 8), Color.white);
            if (!axis) return;
            int step = total <= 30 ? 1 : total <= 80 ? 5 : total <= 200 ? 10 : 50;
            for (int t = 0; t <= total; t += step)
            {
                float x = r.x + r.width * t / total;
                KsGui.Fill(new Rect(x, r.yMax, 1, 5), KsColors.Muted);
                KsGui.Text(new Rect(x - 20, r.yMax + 5, 40, 18), t.ToString(Inv), 13, KsColors.Muted, false, TextAnchor.UpperCenter);
            }
            if (total % step != 0)
            {
                KsGui.Fill(new Rect(r.xMax, r.yMax, 1, 5), KsColors.Muted);
                KsGui.Text(new Rect(r.xMax - 20, r.yMax + 5, 40, 18), total.ToString(Inv), 13, KsColors.Muted, false, TextAnchor.UpperCenter);
            }
        }

        static readonly string[] MetricHeaders = { "Enemy", "Type", "Arrival", "Burst", "Crystals", "CT", "TAT", "WT", "RT", "Vault" };
        static readonly float[] MetricWidths = { 0.1f, 0.13f, 0.09f, 0.09f, 0.1f, 0.08f, 0.08f, 0.08f, 0.08f, 0.17f };

        float DrawMetricsTable(Rect r, ProcessData[] wave, SchedulerResult result, VaultReport vault, int rowHeight = 32)
        {
            float x = r.x, y = r.y;
            KsGui.Fill(new Rect(r.x, y, r.width, rowHeight), new Color(0.1f, 0.15f, 0.22f, 0.95f));
            for (int c = 0; c < MetricHeaders.Length; c++)
            {
                float cw = r.width * MetricWidths[c];
                KsGui.Text(new Rect(x + 8, y, cw - 8, rowHeight), MetricHeaders[c], 16, KsColors.Accent, true, TextAnchor.MiddleLeft);
                x += cw;
            }
            y += rowHeight;
            var jobs = wave.ToDictionary(p => p.Id);
            int i = 0;
            foreach (var p in result.Processes)
            {
                var job = jobs[p.ProcessId];
                if (i++ % 2 == 1) KsGui.Fill(new Rect(r.x, y, r.width, rowHeight), new Color(1, 1, 1, 0.03f));
                bool breached = vault != null && vault.Breached(p.ProcessId);
                string[] cells =
                {
                    "E" + p.ProcessId, EnemyCatalog.Classify(job).ToString(), p.ArrivalTime.ToString(Inv), p.BurstTime.ToString(Inv), job.Priority.ToString(Inv),
                    p.CompletionTime.ToString(Inv), p.TurnaroundTime.ToString(Inv), p.WaitingTime.ToString(Inv), p.ResponseTime.ToString(Inv),
                    vault == null ? "" : breached ? "reached (-" + vault.Stolen[p.ProcessId] + ")" : "stopped"
                };
                x = r.x;
                for (int c = 0; c < cells.Length; c++)
                {
                    float cw = r.width * MetricWidths[c];
                    if (c == 0) KsGui.Chip(new Rect(x + 6, y + 4, 46, rowHeight - 8), KsColors.Enemy(p.ProcessId), cells[c], 15);
                    else KsGui.Text(new Rect(x + 8, y, cw - 8, rowHeight), cells[c], 17, c == 9 ? (breached ? KsColors.Bad : KsColors.Good) : KsColors.Text, c >= 5 && c <= 8, TextAnchor.MiddleLeft);
                    x += cw;
                }
                y += rowHeight;
            }
            KsGui.Fill(new Rect(r.x, y, r.width, 2), KsColors.Border);
            y += 6;
            string avg = string.Format(Inv, "Average   WT {0:0.00}    TAT {1:0.00}    RT {2:0.00}", result.AverageWaitingTime, result.AverageTurnaroundTime, result.AverageResponseTime);
            KsGui.Text(new Rect(r.x + 8, y, r.width, 30), avg, 20, KsColors.Text, true, TextAnchor.MiddleLeft);
            if (vault != null) KsGui.Text(new Rect(r.x, y, r.width - 8, 30), "Crystals lost: " + vault.CrystalsLost, 20, vault.CrystalsLost > 0 ? KsColors.Bad : KsColors.Good, true, TextAnchor.MiddleRight);
            return y + 34 - r.y;
        }

        static string ExecutionOrder(SchedulerResult r)
        {
            return string.Join(" > ", r.Timeline.Select(s => s.ProcessId.HasValue ? "E" + s.ProcessId.Value : "idle").ToArray());
        }

        // ------------------------------------------------------------------ screenshot tour (-ksTour <folder>)
        IEnumerator Tour(string folder)
        {
            Directory.CreateDirectory(folder);
            int n = 0;
            Func<string, IEnumerator> shot = name => Capture(Path.Combine(folder, (++n).ToString("00") + "_" + name + ".png"));
            yield return new WaitForSeconds(2.5f);
            yield return shot("menu");
            OpenTrialSelect(); yield return new WaitForSeconds(0.5f); yield return shot("trial_select");
            OpenTrialSetup(TrialCatalog.All[0]); setupChoice = SchedulingAlgorithm.FCFS; board.SetTower(setupChoice);
            yield return new WaitForSeconds(1f); yield return shot("trial_setup");
            DeployTrial(); speed = 4; player.SetSpeed(speed);
            while (frame == null || frame.Turn < 9) yield return null;
            yield return new WaitForSeconds(0.1f); yield return shot("trial_playback");
            SkipToEnd(); yield return new WaitForSeconds(0.6f); yield return shot("trial_finished");
            OpenTrialResult(); yield return new WaitForSeconds(0.3f); yield return shot("trial_result");
            OpenTrialSetup(TrialCatalog.All[2]); setupChoice = SchedulingAlgorithm.SRTF; board.SetTower(setupChoice);
            DeployTrial(); while (frame == null || frame.Turn < 3) yield return null;
            yield return new WaitForSeconds(0.15f); yield return shot("ambush_preemption");
            OpenLabEditor(); yield return new WaitForSeconds(0.5f); yield return shot("lab_editor");
            labRows[1].HP = "x"; yield return null; yield return shot("lab_validation");
            LoadScenario(2); RunLab(); yield return new WaitForSeconds(0.3f); yield return shot("lab_results_fcfs");
            labTab = 4; yield return null; yield return shot("lab_comparison");
            WatchLab(SchedulingAlgorithm.SRTF); while (frame == null || frame.Turn < 4) yield return null;
            yield return new WaitForSeconds(0.1f); yield return shot("lab_playback");
            Application.Quit();
        }

        static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return null; yield return null;
        }
    }
}
