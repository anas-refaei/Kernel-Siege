using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Screenshots for checking the campaign screens in a player build (-ksCampaignShots <folder>): mission select
    // (clouds, cards, a seeded best, the fly-down), the map's cloud intro
    // at several moments, briefing, deployment, the HUD, stage complete, analysis, change, the four results tabs and
    // the defeat panel. Not used in normal play.
    public partial class KernelSiegeGame
    {
        IEnumerator CampaignShots(string folder)
        {
            menuShots = true;
            Application.runInBackground = true;
            Directory.CreateDirectory(folder);
            string size = Screen.width + "x" + Screen.height;
            Func<string, IEnumerator> shot = name => Capture(Path.Combine(folder, size + "_" + name + ".png"));
            // a temp progress file: empty first, then a seeded win (the real save is never touched)
            campaignProgressPath = Path.Combine(folder, "progress_shots.json");
            if (File.Exists(campaignProgressPath)) File.Delete(campaignProgressPath);
            yield return new WaitForSecondsRealtime(1.5f);
            Launch("campaign");
            if (campaignError != null) { yield return shot("0_error"); Application.Quit(); yield break; }

            // mission select: the clouds part over the key-art scene, the cards, a seeded best, the fly-down
            float selIntro = selectSceneData.File.intro.seconds;
            foreach (float f in new[] { 0.1f, 0.5f, 0.85f })
            {
                float at = selectStart + selIntro * f;
                while (Time.unscaledTime < at) yield return null;
                yield return shot("0a_select_clouds_" + Mathf.RoundToInt(f * 100));
            }
            yield return new WaitForSecondsRealtime(selIntro * 0.15f + campaignTheme.Timings.panelFade + 0.8f); yield return shot("0b_select");
            campaignProgress.Record(campaignMission.Id, true, 2, 3);
            selectIndex = 1; yield return new WaitForSecondsRealtime(0.5f); yield return shot("0c_select_won_mission2");
            selectIndex = 2; yield return new WaitForSecondsRealtime(0.5f); yield return shot("0d_select_mission3");
            selectIndex = 0; yield return new WaitForSecondsRealtime(0.3f);
            PlaySelectedMission();
            float flySeconds = selectSceneData.File.flyDown.seconds;
            foreach (float f in new[] { 0.35f, 0.7f })
            {
                float at = flyStart + flySeconds * f;
                while (Time.unscaledTime < at) yield return null;
                yield return shot("0e_fly_" + Mathf.RoundToInt(f * 100));
            }
            float wait = Time.realtimeSinceStartup + 10;
            while (campaignPhase != CampaignPhase.Intro && Time.realtimeSinceStartup < wait) yield return null;
            float open = campaignMission.Presentation.CloudsOpenSeconds;
            foreach (float f in new[] { 0.05f, 0.35f, 0.6f, campaignTheme.Timings.cloudClearFraction })
            {
                float at = introStart + open * f;
                while (Time.unscaledTime < at) yield return null;
                yield return shot("1_intro_" + Mathf.RoundToInt(f * 100));
            }
            float until = Time.realtimeSinceStartup + 20;
            while (campaignPhase == CampaignPhase.Intro && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(1.2f); yield return shot("2_briefing");

            // deployment: the budget's towers on the first pads, the first allowed tower type
            campaignPhase = CampaignPhase.Deploy;
            var alg = campaignMission.TowerTypes.First(t => campaignMission.Allows(t.Algorithm, 0)).Algorithm;
            deploySelected = alg;
            foreach (var pad in campaignMission.Pads.Take(campaignMission.TowerBudget)) TogglePad(pad.Number);
            yield return new WaitForSecondsRealtime(0.8f); yield return shot("3_deployment");

            StartStage();
            yield return new WaitForSecondsRealtime(3f);
            playback.Paused = true; hudPad = campaignMission.Pads[0].Number;
            yield return new WaitForSecondsRealtime(0.6f); yield return shot("4_hud_paused_queue");
            hudPad = 0; playback.Paused = false; playback.Speed = 8;
            until = Time.realtimeSinceStartup + 120;
            while (!playback.Finished && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(1.5f); yield return shot("5_stage_end");
            if (!stageResult.Defeated)
            {
                ShowAnalysis(); yield return new WaitForSecondsRealtime(0.8f); yield return shot("6_analysis");
                ShowChange(); PickChange(campaignMission.Pads[0].Number, alg == SchedulingAlgorithm.FCFS ? SchedulingAlgorithm.SJF : SchedulingAlgorithm.FCFS);
                yield return new WaitForSecondsRealtime(0.8f); yield return shot("7_change");
                PickChange(0, alg);
                missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements);
            }
            else missionResult = MissionSimulator.RunMission(campaignMission, firstPlacements);
            ShowResults();
            for (int tab = 0; tab < 4; tab++)
            {
                resultsTab = tab; yield return new WaitForSecondsRealtime(0.8f); yield return shot("8_results_tab" + tab);
            }

            // defeat: one tower only
            campaignPhase = CampaignPhase.Deploy;
            BackToDeployment();
            foreach (var pad in deployment.Keys.ToList().Skip(1)) TogglePad(pad);
            StartStage(); playback.Speed = 8;
            until = Time.realtimeSinceStartup + 120;
            while (!(playback.Finished && (!stageResult.Defeated || defeatDoneAt >= 0)) && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(1.5f); yield return shot(stageResult.Defeated ? "9_defeat" : "9_one_tower_won");
            Application.Quit();
        }
    }
}
