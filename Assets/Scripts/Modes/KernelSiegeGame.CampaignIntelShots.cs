using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // Screenshots for checking WAVE INTEL and the breaking target in a player build (-ksIntelShots <folder>):
    // Missions 1, 2 and 3 played through every wave with towers that hold (the intel panel before each wave, the
    // analysis with its NEXT WAVE line, the changes screen once), then each mission again with one tower until it
    // is lost (the warning cracks as they appear, the defeat cinematic). The warning-crack thresholds are written to
    // the player log. A temp progress file opens the later missions (the real save is never touched).
    // Not used in normal play.
    public partial class KernelSiegeGame
    {
        IEnumerator IntelShots(string folder)
        {
            menuShots = true;
            Application.runInBackground = true;
            Directory.CreateDirectory(folder);
            string size = Screen.width + "x" + Screen.height;
            Func<string, IEnumerator> shot = name => Capture(Path.Combine(folder, size + "_" + name + ".png"));
            campaignProgressPath = Path.Combine(folder, "progress_intel_shots.json");
            if (File.Exists(campaignProgressPath)) File.Delete(campaignProgressPath);
            yield return new WaitForSecondsRealtime(1.5f);
            Launch("campaign");
            if (campaignError != null) { yield return shot("0_error"); Application.Quit(); yield break; }
            foreach (var m in campaignCatalog.Missions) campaignProgress.Record(m.id, true, 3, 0);

            for (int mi = 0; mi < campaignCatalog.Missions.Count && mi < 3; mi++)
            {
                string tag = "m" + (mi + 1);
                yield return OpenMissionForShots(mi);
                if (campaignPhase != CampaignPhase.Briefing && campaignPhase != CampaignPhase.Deploy) { yield return shot(tag + "_not_opened"); continue; }

                // every wave with towers that hold
                campaignPhase = CampaignPhase.Deploy;
                var plan = ShotPlan(campaignMission);
                var hold = plan[0];
                Debug.Log("[INTEL SHOTS] " + campaignMission.Id + " towers: " + string.Join(" | ", plan.Select(pl => string.Join(", ", pl.Select(p => p.Pad + "=" + p.Algorithm).ToArray())).ToArray()));
                foreach (var pad in deployment.Keys.ToList()) TogglePad(pad);
                foreach (var p in hold) { deploySelected = p.Algorithm; TogglePad(p.Pad); }
                StartStage();
                bool defeatOnly = Array.IndexOf(Environment.GetCommandLineArgs(), "-ksDefeatOnly") >= 0;   // skip the waves
                for (int stage = 0; !defeatOnly; stage++)
                {
                    playback.Speed = 8;
                    float until = Time.realtimeSinceStartup + 180;
                    while (!playback.Finished && Time.realtimeSinceStartup < until) yield return null;
                    yield return new WaitForSecondsRealtime(1.0f);
                    if (stageResult.Defeated || NextStageIndex >= campaignMission.Stages.Count) break;
                    ShowAnalysis(); yield return new WaitForSecondsRealtime(0.8f);
                    if (stage == 0) yield return shot(tag + "_analysis_wave1");
                    ShowChange();
                    while (WeaponIntroOpen) { NextWeaponIntro(); yield return null; }
                    yield return new WaitForSecondsRealtime(1.5f);   // the map frames the gates
                    yield return shot(tag + "_intel_wave" + (NextStageIndex + 1));
                    if (stage == 0)
                    {
                        intelOpen = false; yield return new WaitForSecondsRealtime(1.2f); yield return shot(tag + "_changes_wave2");
                        intelOpen = true; yield return new WaitForSecondsRealtime(0.3f);
                    }
                    intelOpen = false;
                    if (NextStageIndex < plan.Count) PickChanges(plan[NextStageIndex]);
                    StartNextStage();
                    if (campaignNotice != null) Debug.Log("[INTEL SHOTS] change refused: " + campaignNotice);
                }

                // lose on purpose with one tower: the warning cracks, then the target breaks
                BackToDeployment();
                foreach (var pad in deployment.Keys.ToList()) TogglePad(pad);
                deploySelected = hold[0].Algorithm; TogglePad(hold[0].Pad);
                StartStage();
                int shownDamage = 0; bool defeatShot = false;
                var dd = campaignAnimation.Data.defeat;
                Debug.Log("[INTEL SHOTS] " + campaignMission.Id + " crystals " + campaignMission.Crystals + ": warning cracks at " + dd.WarnSmall(campaignMission.Crystals) + " and " + dd.WarnBig(campaignMission.Crystals) + " stolen");
                for (int guard = 0; guard < 8; guard++)
                {
                    playback.Speed = 2;
                    float until = Time.realtimeSinceStartup + 240;
                    while (!(playback.Finished && (!stageResult.Defeated || defeatDoneAt >= 0)) && Time.realtimeSinceStartup < until)
                    {
                        if (campaignMap.TowerDamage > shownDamage)
                        {
                            shownDamage = campaignMap.TowerDamage;
                            Debug.Log("[INTEL SHOTS] " + campaignMission.Id + " warning cracks level " + shownDamage + " at " + (campaignMission.Crystals - playback.CrystalsShown) + " stolen");
                            yield return new WaitForSecondsRealtime(0.8f);   // the strips grow in
                            yield return shot(tag + "_cracks_level" + shownDamage);
                        }
                        if (!defeatShot && defeat != null && defeat.Playing && !defeat.Done)
                        {
                            defeatShot = true;
                            Debug.Log("[INTEL SHOTS] " + campaignMission.Id + " defeat seen at age " + defeat.Age.ToString("0.00"));
                            while (defeat.Playing && !defeat.Done && defeat.Age < dd.crackEnd - 0.1f) yield return null;
                            Debug.Log("[INTEL SHOTS] defeat_cracks at age " + defeat.Age.ToString("0.00") + " fade " + defeat.Fade.ToString("0.00")); yield return shot(tag + "_defeat_cracks");
                            while (defeat.Playing && !defeat.Done && defeat.Age < (dd.breakStart + dd.breakEnd) / 2) yield return null;
                            Debug.Log("[INTEL SHOTS] defeat_breaking at age " + defeat.Age.ToString("0.00") + " fade " + defeat.Fade.ToString("0.00")); yield return shot(tag + "_defeat_breaking");
                            while (defeat.Playing && !defeat.Done && defeat.Age < dd.collapseStart + 0.1f) yield return null;
                            Debug.Log("[INTEL SHOTS] defeat_collapse at age " + defeat.Age.ToString("0.00") + " fade " + defeat.Fade.ToString("0.00")); yield return shot(tag + "_defeat_collapse");
                        }
                        yield return null;
                    }
                    if (stageResult.Defeated) { yield return new WaitForSecondsRealtime(1.0f); yield return shot(tag + "_defeat_end"); break; }
                    if (NextStageIndex >= campaignMission.Stages.Count) { yield return shot(tag + "_one_tower_won"); break; }
                    ShowAnalysis(); ShowChange();
                    while (WeaponIntroOpen) { NextWeaponIntro(); yield return null; }
                    intelOpen = false;
                    StartNextStage();
                }
                Debug.Log("[INTEL SHOTS] " + campaignMission.Id + " target broken models: " + (campaignMap.FracturedModel != null ? campaignMap.FracturedModel.name : "none") + ", " + (campaignMap.CracksModel != null ? campaignMap.CracksModel.name : "none"));
                LeaveCampaign();
                yield return new WaitForSecondsRealtime(0.5f);
                Launch("campaign");
                yield return new WaitForSecondsRealtime(1.0f);
            }
            Debug.Log("[INTEL SHOTS] DONE");
            Application.Quit();
        }

        // Mission select -> fly-down -> intro (skipped) -> briefing.
        IEnumerator OpenMissionForShots(int index)
        {
            float until = Time.realtimeSinceStartup + 20;
            while (campaignPhase != CampaignPhase.Select && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(selectSceneData.File.intro.seconds + 0.5f);
            foreach (var m in campaignCatalog.Missions) campaignProgress.Record(m.id, true, 3, 0);   // open every mission (temp file)
            selectIndex = index;
            PlaySelectedMission();
            until = Time.realtimeSinceStartup + 30;
            while (campaignPhase != CampaignPhase.Intro && campaignPhase != CampaignPhase.Briefing && Time.realtimeSinceStartup < until) yield return null;
            if (campaignPhase == CampaignPhase.Intro) EndIntro();
            yield return new WaitForSecondsRealtime(1.0f);
        }

        // The towers of every stage for the run that shows every wave: Missions 2 and 3 use the best runs the balance
        // tests check (KernelSiegeMission2Tests / KernelSiegeMission3Tests), Mission 1 one placement that holds.
        List<List<TowerPlacement>> ShotPlan(MissionDefinition m)
        {
            string[] plan = null;
            if (m.Id == "mission2_kernel_core") plan = new[] { "2:F 3:F 4:F 7:F 8:F", "2:F 4:F 6:R 7:F 8:F", "2:F 4:P 6:R 7:F 8:F", "1:P 2:F 4:P 5:F 7:F" };
            if (m.Id == "mission3_overclock") plan = new[] { "1:F 2:F 4:F 6:P", "1:P 2:F 4:W 6:P", "1:P 3:F 4:W 5:C" };
            if (plan == null) return new List<List<TowerPlacement>> { HoldingPlacement() };
            var types = new Dictionary<string, SchedulingAlgorithm> { { "F", SchedulingAlgorithm.FCFS }, { "J", SchedulingAlgorithm.SJF }, { "R", SchedulingAlgorithm.SRTF }, { "P", SchedulingAlgorithm.Priority }, { "W", SchedulingAlgorithm.PriorityPreemptive }, { "C", SchedulingAlgorithm.RoundRobin } };
            return plan.Select(line => line.Split(' ').Select(t => new TowerPlacement(int.Parse(t.Split(':')[0]), types[t.Split(':')[1]])).ToList()).ToList();
        }

        // Sets the change screen's switches and moves so the next stage gets these towers (kept pads first, then
        // the left-over towers move to the new pads in order).
        void PickChanges(List<TowerPlacement> target)
        {
            pending.Clear(); pendingMove.Clear(); movingPad = 0;
            var played = stageResult.Placements.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList();
            var added = target.Where(t => !played.Any(p => p.Pad == t.Pad)).ToList();
            foreach (var p in played)
            {
                var keep = target.Find(t => t.Pad == p.Pad);
                if (keep == null) { keep = added[0]; added.RemoveAt(0); pendingMove[p.Pad] = keep.Pad; }
                if (keep.Algorithm != p.Algorithm) pending[p.Pad] = keep.Algorithm;
            }
        }

        // Towers that hold every wave without changes (display only; found with the simulator): each tower type
        // allowed in every wave on the pads that cover the most tiles, or the first pads.
        List<TowerPlacement> HoldingPlacement()
        {
            var m = campaignMission;
            var orders = new[] { m.Pads.OrderByDescending(p => p.TileCount).ThenBy(p => p.Number).ToList(), m.Pads.ToList() };
            List<TowerPlacement> fallback = null;
            foreach (var t in m.TowerTypes.Where(t => m.Stages.All(s => s.Allows(t.Algorithm))))
                foreach (var order in orders)
                {
                    var place = order.Take(m.TowerBudget).Select(p => new TowerPlacement(p.Number, t.Algorithm)).ToList();
                    if (fallback == null) fallback = place;
                    try
                    {
                        var run = MissionSimulator.RunMissionPlacements(m, Enumerable.Repeat(place, m.Stages.Count).ToList());
                        if (run.Stages.Count == m.Stages.Count && !run.Stages.Any(s => s.Defeated)) return place;
                    }
                    catch (ArgumentException) { }
                }
            return fallback ?? new List<TowerPlacement> { new TowerPlacement(m.Pads[0].Number, m.TowerTypes[0].Algorithm) };
        }
    }
}
