using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // The campaign's shared look (GameData/UI/campaign_ui.json): the theme, the model icons, the blurred map behind
    // the report screens, the header bar, and the briefing. Every text comes from the theme file (T with a key).
    public partial class KernelSiegeGame
    {
        CampaignTheme campaignTheme;
        ModelIconStudio iconStudio;
        RenderTexture[] blurChain;
        bool blurValid, blurPending; int blurW, blurH;
        BriefingLayout briefLayout;

        string T(string key, params object[] args) { return campaignTheme != null ? campaignTheme.T(key, args) : key; }

        // Loads the theme with the mission (a bad file is shown like a bad mission file).
        void LoadCampaignTheme(KernelSiegeArt art)
        {
            campaignTheme = art != null && art.CampaignUiJson != null ? CampaignTheme.FromJson(art.CampaignUiJson.text) : CampaignTheme.FromAssetsFile();
            if (art != null) { campaignTheme.TitleFont = art.LogoFont; campaignTheme.BodyFont = art.BodyFont; campaignTheme.BoldFont = art.BodyBoldFont; }
            if (iconStudio == null) iconStudio = ModelIconStudio.Create(transform);
        }

        // ------------------------------------------------------------------ model icons
        Texture EnemyIconTex(EnemyPreset type)
        {
            var art = KernelSiegeArt.Load();
            // the campaign's own Boss (spider) and Tank, as on the map
            string model = type == EnemyPreset.Boss ? "Enemy_Boss_Spider" : type == EnemyPreset.Tank ? "Enemy_Tank_Anim" : null;
            var prefab = model != null ? art.MapModel(model) : null;
            return iconStudio != null ? iconStudio.Icon("enemy_" + type, prefab != null ? prefab : art.Enemy(type), campaignTheme.Sizes.iconPixels, 40, 22) : null;
        }

        Texture TowerIconTex(SchedulingAlgorithm a)
        {
            return iconStudio != null ? iconStudio.Icon("tower_" + a, KernelSiegeArt.Load().Tower(a), campaignTheme.Sizes.iconPixels, 30, 20) : null;
        }

        Texture CrystalTowerTex()
        {
            return iconStudio != null ? iconStudio.Icon("crystal_tower", KernelSiegeArt.Load().DataVault, campaignTheme.Sizes.iconPixels, 20, 18) : null;
        }

        static void DrawIcon(Rect r, Texture t, Color tint)
        {
            if (t == null || Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = tint;
            GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ the blurred map behind report screens
        // One render of the map at a quarter size, halved twice more; drawn stretched it reads as a soft blur.
        void DrawBlurBackdrop()
        {
            if (Event.current.type != EventType.Repaint || campaignMap == null) return;
            if (!blurValid || blurW != Screen.width || blurH != Screen.height || blurChain == null)
            {
                if (!blurPending && iconStudio != null) { blurPending = true; iconStudio.Later(CaptureBlur); }
                if (!blurValid || blurChain == null) return;
            }
            GUI.DrawTexture(new Rect(0, 0, KsGui.W, KsGui.H), blurChain[2], ScaleMode.ScaleAndCrop, false);
        }

        // One render of the map into a small texture, halved twice more: the blurred backdrop (outside OnGUI).
        void CaptureBlur()
        {
            blurPending = false;
            if (campaignMap == null || campaignTheme == null) return;
            int div = Mathf.Max(2, Mathf.RoundToInt(campaignTheme.Sizes.blurDivisor));
            {
                ReleaseBlur();
                blurW = Screen.width; blurH = Screen.height;
                int w = Mathf.Max(16, Screen.width / 4), h = Mathf.Max(9, Screen.height / 4);
                blurChain = new RenderTexture[3];
                for (int i = 0; i < 3; i++)
                {
                    int d = i == 0 ? 1 : (i == 1 ? 2 : Mathf.Max(2, div / 4));
                    blurChain[i] = new RenderTexture(Mathf.Max(8, w / d), Mathf.Max(8, h / d), i == 0 ? 24 : 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, name = "CampaignBlur" + i };
                    blurChain[i].Create();
                }
                campaignMap.RenderTo(blurChain[0]);
                Graphics.Blit(blurChain[0], blurChain[1]);
                Graphics.Blit(blurChain[1], blurChain[2]);
                blurValid = true;
            }
        }

        void InvalidateBlur() { blurValid = false; }

        void ReleaseBlur()
        {
            if (blurChain == null) return;
            foreach (var rt in blurChain) if (rt != null) { rt.Release(); Destroy(rt); }
            blurChain = null;
        }

        // ------------------------------------------------------------------ header bar (every campaign screen)
        void DrawCampaignTopBar(string title, string subtitle)
        {
            var th = campaignTheme; float W = KsGui.W;
            DrawHeaderBar(W);
            KsTheme.Title(new Rect(28, 10, W - 520, 50), title, th.Sizes.screenTitle, th.Accent, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(30, 58, W - 520, 30), subtitle, th.Sizes.small, th.Muted, false, TextAnchor.MiddleLeft);
            if (KsGui.Button(new Rect(W - 24 - 150, 24, 150, 48), T("top.menu"))) LeaveCampaign();
        }

        // The glass bar with its glowing cyan bottom line.
        void DrawHeaderBar(float W)
        {
            if (Event.current.type != EventType.Repaint) return;
            var th = campaignTheme; var a = th.Accent;
            KsGui.Fill(new Rect(0, 0, W, TopBar - 2), new Color(th.Glass.r, th.Glass.g, th.Glass.b, 0.94f));
            for (int i = 1; i <= 4; i++) KsGui.Fill(new Rect(0, TopBar - 2 + i * 2 - 8, W, 2), new Color(a.r, a.g, a.b, 0.05f * i));
            KsGui.Fill(new Rect(0, TopBar - 2, W, 2), a);
            KsGui.Fill(new Rect(0, TopBar, W, 6), new Color(a.r, a.g, a.b, 0.14f));
        }

        string MissionHeader() { return T("mission.title", MissionNumber(), campaignMission.Name.ToUpperInvariant()); }

        // ------------------------------------------------------------------ briefing
        void DrawBriefing()
        {
            var m = campaignMission; var th = campaignTheme; var S = th.Sizes;
            float W = KsGui.W, H = KsGui.H;
            var stage = m.Stages[0];
            var types = stage.CountByType().ToList();
            var L = briefLayout = BriefingLayout.Compute(W, H, types.Count, m.TowerTypes.Count, S);

            DrawBlurBackdrop();
            KsGui.Dim(0.42f);

            // header: title, stage timeline, menu
            DrawHeaderBar(W);
            KsTheme.Title(new Rect(L.Title.x, L.Title.y, L.Title.width, 50), MissionHeader(), S.screenTitle, th.Accent, TextAnchor.MiddleLeft);
            KsTheme.Text(new Rect(L.Title.x + 2, L.Title.y + 50, L.Title.width, 28), T("briefing.subtitle"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
            KsTheme.Panel(L.StageNow, th.Accent, 0.6f, null, new Color(th.Accent.r, th.Accent.g, th.Accent.b, 0.18f), true);
            KsTheme.Title(new Rect(L.StageNow.x + 18, L.StageNow.y, 160, L.StageNow.height), T("briefing.stage", 1), S.label, th.Text, TextAnchor.MiddleLeft, false);
            KsTheme.Text(new Rect(L.StageNow.x + 150, L.StageNow.y, L.StageNow.width - 160, L.StageNow.height), m.Stages.Count > 2 ? T("briefing.nowShort") : T("briefing.now"), S.label, th.Accent, true, TextAnchor.MiddleLeft);
            if (Event.current.type == EventType.Repaint)
            {
                var ar = L.StageArrow; float cy = ar.center.y;
                KsGui.Fill(new Rect(ar.x + 10, cy - 1.5f, ar.width - 30, 3), th.Dim);
                KsGui.Icon(new Rect(ar.xMax - 26, cy - 9, 18, 18), KsIcon.Triangle, th.Dim);
            }
            if (m.Stages.Count > 1)
            {
                var st2 = m.Stages[1];
                KsTheme.Panel(L.StageNext, th.Locked, 0, null, null, true);
                KsGui.Icon(new Rect(L.StageNext.x + 14, L.StageNext.center.y - 12, 24, 24), KsIcon.Lock, th.Muted);
                KsTheme.Title(new Rect(L.StageNext.x + 46, L.StageNext.y, 150, L.StageNext.height), T("briefing.stage", 2), S.label, th.Muted, TextAnchor.MiddleLeft, false);
                KsTheme.Text(new Rect(L.StageNext.x + 178, L.StageNext.y, L.StageNext.width - 188, L.StageNext.height), m.Stages.Count > 2 ? T("briefing.moreStages", m.Stages.Count - 1) : T("briefing.stage2Hint"), S.small, th.Warning, true, TextAnchor.MiddleLeft);
            }
            if (KsGui.Button(L.Menu, T("top.menu"))) { LeaveCampaign(); return; }

            // incoming processes
            KsTheme.Panel(L.Enemies, null, 0.35f, EnemiesHeader(th, stage, L.Enemies.width));
            for (int i = 0; i < types.Count; i++)
            {
                var et = m.EnemyTypes[types[i].Key];
                DrawEnemyCard(L.EnemyCards[i], et.Type, et.HP, et.Speed, et.Crystals, types[i].Value, T("enemy." + et.Type + ".line"), S.body, null);
            }

            // the Crystal Tower and the star rules
            KsTheme.Panel(L.Crystal, null, 0.35f, T("briefing.crystalTower"));
            DrawIcon(L.CrystalIcon, CrystalTowerTex(), Color.white);
            KsTheme.Title(L.CrystalCount, T("briefing.crystals", m.Crystals), S.title, th.Crystal, TextAnchor.MiddleCenter);
            KsTheme.Text(L.CrystalLine, (m.StealCarried ? T("briefing.crystalLineCarried", m.CrystalsPerMiss) : T("briefing.crystalLine", m.CrystalsPerMiss)), S.body, th.Muted, false, TextAnchor.UpperCenter, true);
            var rows = StarRules(m);
            float rowH = Mathf.Min(58, L.StarRows.height / Mathf.Max(1, rows.Count)), ry = L.StarRows.y;
            foreach (var row in rows)
            {
                var rr = new Rect(L.StarRows.x, ry, L.StarRows.width, rowH - 8);
                if (Event.current.type == EventType.Repaint) KsGui.Fill(rr, th.Row);
                if (row.Value < 0) KsTheme.Title(new Rect(rr.x + 14, rr.y, 200, rr.height), T("briefing.defeat"), S.label, th.Danger, TextAnchor.MiddleLeft, false);
                else KsGui.Stars(new Rect(rr.x + 14, rr.y, 3 * 30 + 2 * 6, rr.height), row.Value, 3, 30, 6);
                KsTheme.Text(new Rect(rr.x + 140, rr.y, rr.width - 154, rr.height), row.Key, S.label, row.Value < 0 ? th.Danger : th.Text, true, TextAnchor.MiddleRight);
                ry += rowH;
            }

            // your CPUs
            KsTheme.Panel(L.Towers, null, 0.35f, T("briefing.towers", m.TowerBudget));
            for (int i = 0; i < m.TowerTypes.Count; i++) DrawBriefTowerCard(L.TowerCards[i], m.TowerTypes[i]);

            KsTheme.Text(L.Hint, T("briefing.keys"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
            if (KsGui.Button(L.Deploy, T("briefing.deploy"), th.Accent, true)) { campaignPhase = CampaignPhase.Deploy; campaignNotice = null; }
        }

        // An enemy card (briefing and WAVE INTEL): model, name, count, crystals as gems, a line, HP and speed bars.
        void DrawEnemyCard(Rect r, EnemyPreset type, int hp, int speed, int crystals, int count, string line, int lineSize, Color? border)
        {
            var th = campaignTheme; var S = th.Sizes;
            var P = BriefingLayout.PartsOf(r, S);
            KsTheme.Panel(r, border ?? new Color(th.Border.r, th.Border.g, th.Border.b, 0.7f), border.HasValue ? 0.4f : 0, null, th.GlassLight, true);
            if (Event.current.type == EventType.Repaint) KsGui.Fill(P.Icon, new Color(0, 0, 0, 0.25f));
            DrawIcon(P.Icon, EnemyIconTex(type), Color.white);
            KsTheme.Title(P.Name, T("enemy." + type + ".name"), S.title, th.Text, TextAnchor.MiddleLeft, false);
            KsTheme.Title(P.Count, CountText(count), S.bigTitle, th.Accent, TextAnchor.MiddleRight);
            for (int g = 0; g < crystals; g++) KsGui.Icon(new Rect(P.Gems.xMax - (g + 1) * 26, P.Gems.y, 22, 22), KsIcon.Gem, th.Crystal);
            KsTheme.Text(P.Line, line, lineSize, th.Muted, false, TextAnchor.MiddleLeft);
            KsTheme.Text(P.HpLabel, T("label.hp"), S.label, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Bar(P.HpBar, hp / 14f, th.Danger);
            KsTheme.Text(P.HpValue, NumberText(hp), S.label, th.Text, true, TextAnchor.MiddleLeft);
            KsTheme.Text(P.SpeedLabel, T("label.speed"), S.label, th.Dim, true, TextAnchor.MiddleLeft);
            KsTheme.Bar(P.SpeedBar, speed / 2f, th.Success);
            KsTheme.Text(P.SpeedValue, T("label.perTurn", speed), S.label, th.Text, true, TextAnchor.MiddleLeft);
        }

        // small cached number texts (no string per frame for the usual counts)
        static readonly string[] numberTexts = Enumerable.Range(0, 100).Select(i => i.ToString()).ToArray();
        static readonly string[] countTexts = Enumerable.Range(0, 100).Select(i => "x" + i).ToArray();
        static string NumberText(int n) { return n >= 0 && n < numberTexts.Length ? numberTexts[n] : n.ToString(); }
        static string CountText(int n) { return n >= 0 && n < countTexts.Length ? countTexts[n] : "x" + n; }

        // The tower rule's size: the body size on tall cards, shrunk (not below the small size) to fit a compact card.
        public static int RuleSize(CampaignTheme th, Font font, string rule, BriefingLayout.TowerParts P)
        {
            var S = th.Sizes;
            return P.Compact ? KsTheme.FitWrapped(font, rule, P.Line.width, P.Line.height, S.body, S.small) : S.body;
        }

        // A stage name without its "Wave N - " part ("Wave 1 - Three Gates" -> "Three Gates").
        public static string StageShortName(string name)
        {
            int i = (name ?? "").IndexOf(" - ");
            return i >= 0 ? name.Substring(i + 3) : name;
        }

        // The enemies panel header: the full stage name, or its short name when the full one does not fit.
        public static string EnemiesHeader(CampaignTheme th, MissionStage stage, float panelWidth)
        {
            string full = th.T("briefing.enemies", stage.Name.ToUpperInvariant(), stage.Enemies.Count);
            if (KsTheme.TitleWidth(th, full, th.Sizes.headerText) <= panelWidth - th.Sizes.corner - 24) return full;
            return th.T("briefing.enemies", StageShortName(stage.Name).ToUpperInvariant(), stage.Enemies.Count);
        }

        void DrawBriefTowerCard(Rect r, MissionTowerType tt)
        {
            var th = campaignTheme; var S = th.Sizes;
            bool open = campaignMission.Allows(tt.Algorithm, 0);
            var P = BriefingLayout.TowerPartsOf(r, S);
            Color col = KsColors.Tower(tt.Algorithm);
            KsTheme.Panel(r, open ? col : th.Locked, open ? 0.5f : 0, null, open ? th.GlassLight : th.Glass, true);
            DrawIcon(P.Icon, TowerIconTex(tt.Algorithm), open ? Color.white : new Color(0.32f, 0.34f, 0.4f, 0.85f));
            KsTheme.Title(P.Name, tt.Name.ToUpperInvariant(), S.title, open ? th.Text : th.Muted, TextAnchor.MiddleLeft, false);
            KsTheme.Tag(P.Tag, TowerInfo.Tag(tt.Algorithm), open ? col : th.Locked, S.label);
            KsTheme.Text(P.Line, tt.Line, RuleSize(th, th.BodyFont, tt.Line, P), open ? th.Muted : th.Dim, false, TextAnchor.UpperLeft, true);
            if (!open && P.Compact)
            {
                // model on the left: the lock sits on its upper half, a short "After stage N" on the lower half
                float li = Mathf.Min(44, P.Lock.y - P.Icon.y - 4);
                KsGui.Icon(new Rect(P.Icon.center.x - li / 2, P.Icon.y + 2, li, li), KsIcon.Lock, new Color(0.86f, 0.9f, 0.96f));
                if (Event.current.type == EventType.Repaint) KsGui.Fill(P.Lock, new Color(0, 0, 0, 0.6f));
                string lockText = T("tower.unlocksShort", campaignMission.UnlockStage(tt.Algorithm));
                KsTheme.Text(P.Lock, lockText, S.label, th.Warning, true, TextAnchor.MiddleCenter, true);
            }
            else if (!open)
            {
                KsGui.Icon(new Rect(P.Icon.center.x - 28, P.Icon.center.y - 40, 56, 56), KsIcon.Lock, new Color(0.86f, 0.9f, 0.96f));
                if (Event.current.type == EventType.Repaint) KsGui.Fill(P.Lock, new Color(0, 0, 0, 0.6f));
                KsTheme.Text(P.Lock, LockLabel(tt.Algorithm), S.label, th.Warning, true, TextAnchor.MiddleCenter);
            }
        }
    }
}
