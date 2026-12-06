using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Screenshots for checking the campaign screens in a player build (-ksCampaignShots <folder>): the cloud intro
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
            yield return new WaitForSecondsRealtime(1.5f);
            Launch("campaign");
            if (campaignError != null) { yield return shot("0_error"); Application.Quit(); yield break; }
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
