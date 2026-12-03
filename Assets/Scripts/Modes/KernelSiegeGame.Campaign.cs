using System;
using UnityEngine;
namespace KernelSiege
{
    // Mode 3 - Defense Campaign, Mission 1 "Power On". Phase 2A: the map built from the level JSON.
    // (Intro, briefing and deployment come in Phase 2B; playback in Phase 3.)
    public partial class KernelSiegeGame
    {
        CampaignMapView campaignMap;
        MissionDefinition campaignMission;
        LevelFile campaignLevel;
        string campaignError;
        bool campaignPreview;

        static readonly int[] PreviewPads = { 2, 3, 4, 5 };

        void OpenCampaign()
        {
            campaignError = null; campaignPreview = false;
            try
            {
                var art = KernelSiegeArt.Load();
                campaignMission = art.Mission1 != null ? MissionLoader.FromJson(art.Mission1.text, "mission1_power_on.json") : MissionLoader.FromAssetsFile(MissionLoader.Mission1Path);
                campaignLevel = art.Level1 != null ? LevelLoader.FromJson(art.Level1.text, "level1_power_on_v2.json") : LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
                LevelLoader.CheckAgainst(campaignLevel, campaignMission);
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
            if (campaignError == null) campaignMap.Build(campaignLevel, campaignMission);
            else campaignMap.SetVisible(false);
            view = View.CampaignMap;
            EndGuiPass();
        }

        void CloseCampaign()
        {
            if (campaignMap != null) { campaignMap.ClearTowers(); campaignMap.SetVisible(false); }
            if (board != null) board.SetVisible(true);
        }

        void LeaveCampaign() { CloseCampaign(); OpenMenu(); }

        void CampaignKeys()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            if (k != null && k.escapeKey.wasPressedThisFrame) LeaveCampaign();
        }

        void ToggleCampaignPreview()
        {
            campaignPreview = !campaignPreview;
            campaignMap.ClearTowers();
            if (!campaignPreview) return;
            for (int i = 0; i < PreviewPads.Length; i++)
                campaignMap.SetTower(PreviewPads[i], i % 2 == 0 ? SchedulingAlgorithm.FCFS : SchedulingAlgorithm.SJF);
        }

        void DrawCampaignMap()
        {
            float W = KsGui.W, H = KsGui.H;
            if (campaignError == null && campaignMap != null) DrawPadNumbers();

            KsGui.Fill(new Rect(0, 0, W, 92), KsColors.Panel);
            KsGui.Fill(new Rect(0, 92, W, 2), KsColors.Accent);
            string title = campaignMission != null ? "MISSION 1  ·  " + campaignMission.Name.ToUpperInvariant() : "DEFENSE CAMPAIGN";
            KsGui.Text(new Rect(28, 14, 900, 40), title, 28, KsColors.Text, true);
            KsGui.Text(new Rect(28, 54, 1100, 30), "Defense Campaign  ·  map preview: 7 platform pads, 46-tile road, the Crystal Tower with "
                + (campaignMission != null ? campaignMission.Crystals : 10) + " crystals. Deployment comes next.", 18, KsColors.Muted);
            if (KsGui.Button(new Rect(W - 170, 24, 140, 44), "< Menu", size: 18)) LeaveCampaign();
            if (campaignError == null && KsGui.Button(new Rect(W - 420, 24, 236, 44), campaignPreview ? "Hide preview towers" : "Preview towers", KsColors.Accent, campaignPreview, size: 17))
                ToggleCampaignPreview();
            if (campaignPreview)
                KsGui.Text(new Rect(W - 760, 96, 740, 26), "Preview: Sentinels (FCFS) on pads 2 and 4, Snipers (SJF) on pads 3 and 5", 16, KsColors.Muted, false, TextAnchor.UpperRight);

            if (campaignError != null)
            {
                var r = new Rect(W / 2 - 460, 180, 920, Mathf.Min(H - 260, 520));
                KsGui.Panel(r, KsColors.Bad);
                KsGui.Text(new Rect(r.x + 24, r.y + 18, r.width - 48, 40), "The mission data could not be loaded", 26, KsColors.Bad, true);
                KsGui.Text(new Rect(r.x + 24, r.y + 64, r.width - 48, r.height - 80), campaignError, 17, KsColors.Text, false, TextAnchor.UpperLeft, true);
            }
        }

        void DrawPadNumbers()
        {
            foreach (int spot in campaignMap.PadNumbers)
            {
                Vector2 sp;
                if (!campaignMap.ScreenPoint(campaignMap.PadAnchor(spot) + Vector3.up * (campaignMap.TowerOn(spot).HasValue ? 2.0f : 0.25f), out sp)) continue;
                var p = KsGui.FromScreen(sp);
                var r = new Rect(p.x - 17, p.y - 34, 34, 30);
                var tower = campaignMap.TowerOn(spot);
                Color c = tower.HasValue ? KsColors.Tower(tower.Value) : KsColors.Muted;
                KsGui.Fill(r, new Color(0.02f, 0.03f, 0.05f, 0.85f)); KsGui.Outline(r, c, 2);
                KsGui.Text(r, spot.ToString(), 18, KsColors.Text, true, TextAnchor.MiddleCenter);
            }
        }
    }
}
