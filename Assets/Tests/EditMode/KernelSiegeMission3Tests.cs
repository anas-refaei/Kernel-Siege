using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// Mission 3 "Overclock": the Warden (preemptive Priority) on a small hand-made mission, then the real mission file
// (three roads) and its balance: wave 2 is a priority inversion that only the Warden solves.
// Pure C#. Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeMission3Tests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: mission 3 " + label); }

    const SchedulingAlgorithm F = SchedulingAlgorithm.FCFS, J = SchedulingAlgorithm.SJF, R = SchedulingAlgorithm.SRTF,
        P = SchedulingAlgorithm.Priority, W = SchedulingAlgorithm.PriorityPreemptive, C = SchedulingAlgorithm.RoundRobin;

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        Warden();
        CarouselRule();
        if (real != null) RealMission(real);
        return assertions;
    }

    static MissionFile Small()
    {
        return new MissionFile
        {
            format = MissionValidator.Format2, id = "warden", name = "Warden",
            roads = new[] { new MissionRoadData { id = "A", length = 10 } },
            crystals = 20, crystalsPerMiss = 1, stealCarried = true, changesPerStage = 2, towerBudget = 1, promotionThreshold = 10,
            towerTypes = new[] { new MissionTowerTypeData { name = "Sentinel", algorithm = "FCFS" }, new MissionTowerTypeData { name = "Guardian", algorithm = "Priority" },
                                 new MissionTowerTypeData { name = "Warden", algorithm = "PriorityPreemptive" } },
            enemyTypes = new[] { new MissionEnemyTypeData { type = "Tank", hp = 8, crystals = 1, speed = 1 }, new MissionEnemyTypeData { type = "Carrier", hp = 3, crystals = 3, speed = 1 } },
            stars = new[] { new MissionStarData { maxStolen = 1, stars = 3 }, new MissionStarData { maxStolen = 5, stars = 2 }, new MissionStarData { maxStolen = 19, stars = 1 } },
            pads = new[] { new MissionPadData { pad = 1, ranges = new[] { new MissionPadRangeData { road = "A", tiles = new[] { 2, 3, 4, 5, 6 } } } } },
            stages = new[]
            {
                new MissionStageData { name = "Inversion", allowedTowers = new[] { "FCFS", "Priority", "PriorityPreemptive" },
                    enemies = new[] { new MissionEnemyData { id = 1, type = "Tank", spawn = 0, road = "A" }, new MissionEnemyData { id = 2, type = "Carrier", spawn = 2, road = "A" } } }
            }
        };
    }
    static int? Shot(StageResult r, int turn) { var t = r.Turns[turn].Towers.FirstOrDefault(x => x.Pad == 1); return t != null ? t.Target : null; }
    static bool Preempted(StageResult r) { return r.Turns.Any(t => t.Events.Any(e => e.Kind == MissionEventKind.Preempted)); }

    // Priority inversion on one tower: the low-priority Tank (1 crystal) arrives first, the Carrier (3 crystals) after it.
    static void Warden()
    {
        var m = MissionValidator.Build(Small(), "warden");
        Check(MissionSimulator.Preemptive(W) && !MissionSimulator.Preemptive(P), "the Warden is preemptive, the Guardian is not");
        var one = new List<TowerPlacement> { new TowerPlacement(1, W) };
        var ward = MissionSimulator.RunStage(m, 0, one, 20);
        var guard = MissionSimulator.RunStage(m, 0, new List<TowerPlacement> { new TowerPlacement(1, P) }, 20);
        Check(Shot(ward, 2) == 1 && Shot(guard, 2) == 1, "both start on the Tank (alone in range)");
        Check(Shot(ward, 4) == 2 && ward.Turns[4].Events.Any(e => e.Kind == MissionEventKind.Preempted && e.EnemyId == 1), "Warden: the Carrier arrives at t4 and the Tank is preempted");
        Check(Shot(guard, 4) == 1 && !Preempted(guard), "Guardian: keeps the Tank (non-preemptive), never preempts");
        Check(ward.Enemies.First(e => e.Id == 2).Completed && guard.Enemies.First(e => e.Id == 2).Missed, "the Carrier dies under the Warden and gets through under the Guardian");
        Check(ward.CrystalsStolen < guard.CrystalsStolen, "the Warden saves crystals here (" + ward.CrystalsStolen + " vs " + guard.CrystalsStolen + ")");
        var again = MissionSimulator.RunStage(m, 0, one, 20);
        Check(string.Join(",", again.Turns.Select(t => Shot(again, t.Turn)).ToArray()) == string.Join(",", ward.Turns.Select(t => Shot(ward, t.Turn)).ToArray()), "deterministic");
    }

    // Round Robin in the campaign, by hand: one Carousel covering tiles 0-7, E1 (HP 3) at t0, E2 (HP 2) at t1, both speed 1.
    //   t0 E1 (quantum 2 starts)  t1 E1 (quantum over: E1 to the back, behind E2 who arrived during it)
    //   t2 E2  t3 E2 destroyed (CT 4)  t4 E1 destroyed (CT 5).   Gantt 0-2:1 2-4:2 4-5:1 (FCFS would be 0-3:1 3-5:2)
    static void CarouselRule()
    {
        var f = Small();
        f.id = "carousel"; f.name = "Carousel";
        f.towerTypes = new[] { new MissionTowerTypeData { name = "Sentinel", algorithm = "FCFS" }, new MissionTowerTypeData { name = "Carousel", algorithm = "RoundRobin" } };
        f.enemyTypes = new[] { new MissionEnemyTypeData { type = "Tank", hp = 3, crystals = 1, speed = 1 }, new MissionEnemyTypeData { type = "Carrier", hp = 2, crystals = 3, speed = 1 } };
        f.pads[0].ranges[0].tiles = new[] { 0, 1, 2, 3, 4, 5, 6, 7 };
        f.stages[0].allowedTowers = new[] { "FCFS", "RoundRobin" };
        f.stages[0].enemies = new[] { new MissionEnemyData { id = 1, type = "Tank", spawn = 0, road = "A" }, new MissionEnemyData { id = 2, type = "Carrier", spawn = 1, road = "A" } };
        var m = MissionValidator.Build(f, "carousel");
        Check(m.TowerType(SchedulingAlgorithm.RoundRobin).Name == "Carousel", "Round Robin is a campaign tower (the Carousel)");
        var rr = MissionSimulator.RunStage(m, 0, new List<TowerPlacement> { new TowerPlacement(1, SchedulingAlgorithm.RoundRobin) }, 20);
        var fc = MissionSimulator.RunStage(m, 0, new List<TowerPlacement> { new TowerPlacement(1, F) }, 20);
        string Shots(StageResult r) { return string.Join(",", r.Turns.Select(t => Shot(r, t.Turn)?.ToString() ?? "-").ToArray()); }
        Check(Shots(rr) == "1,1,2,2,1", "Carousel shots 1,1,2,2,1 (got " + Shots(rr) + ")");
        Check(Shots(fc) == "1,1,1,2,2", "Sentinel shots 1,1,1,2,2 (got " + Shots(fc) + ")");
        Check(string.Join(",", rr.Turns.Select(t => t.Towers[0].QuantumLeft.ToString()).ToArray()) == "1,0,1,0,0", "quantum left after each shot 1,0,1,0,0");
        Check(rr.Turns[1].Events.Any(e => e.Kind == MissionEventKind.Preempted && e.EnemyId == 1) && rr.Turns[2].Towers[0].ReadyQueue.SequenceEqual(new[] { 1 }), "the quantum ends at t1: E1 preempted, waits behind E2");
        Check(rr.Enemies.First(e => e.Id == 1).CompletionTime == 5 && rr.Enemies.First(e => e.Id == 2).CompletionTime == 4, "Carousel CT: E1 5, E2 4");
        Check(rr.Enemies.First(e => e.Id == 2).FirstHit == 2 && fc.Enemies.First(e => e.Id == 2).FirstHit == 3, "Round Robin answers E2 sooner (RT 1 vs 2)");
        Check(!rr.Turns.Any(t => t.Events.Any(e => e.Kind == MissionEventKind.Preempted && e.EnemyId == 2)), "no preemption when nobody else waits");
    }

    static List<TowerPlacement> Towers(string s)
    {
        return s.Split(' ').Select(t => { var a = t.Split(':'); return new TowerPlacement(int.Parse(a[0]), a[1] == "F" ? F : a[1] == "J" ? J : a[1] == "R" ? R : a[1] == "P" ? P : a[1] == "C" ? C : W); }).ToList();
    }
    static int Stolen(MissionDefinition m, int stage, string towers) { return MissionSimulator.RunStage(m, stage, Towers(towers), m.Crystals).CrystalsStolen; }

    static void RealMission(MissionDefinition m)
    {
        Check(m.Id == "mission3_overclock" && m.Roads.Count == 3 && m.Roads[2].Id == "C", "real: three roads A, B, C");
        Check(m.Roads[0].Length == 24 && m.Roads[1].Length == 23 && m.Roads[2].Length == 10, "real: road lengths match the level (24, 23, 10)");
        Check(m.Stages.Count == 3 && m.TowerBudget == 4 && m.Pads.Count == 8 && m.ChangesPerStage == 2 && m.AllowMoves && m.StealCarried && m.Crystals == 22, "real: 3 waves, 4 towers on 8 pads, 2 changes or moves, 22 crystals");
        Check(m.TowerTypes.Count == 6 && m.UnlockStage(F) == 0 && m.UnlockStage(J) == 0 && m.UnlockStage(P) == 0 && m.UnlockStage(W) == 1 && m.UnlockStage(R) == 2 && m.UnlockStage(C) == 2,
            "real: 6 tower types; Warden for wave 2; the Finisher comes back and the Carousel unlocks for wave 3");
        Check(m.Pads.Count(p => p.TilesOn(2).Count > 0) >= 2, "real: road C is covered by at least two pads");
        Check(m.Stages[0].Enemies.Select(e => e.Road).Distinct().Count() == 3, "real: wave 1 uses all three roads");
        Check(m.BestStolen == 12 && m.StarsFor(15) == 3 && m.StarsFor(16) == 2 && m.StarsFor(18) == 2 && m.StarsFor(19) == 1 && m.StarsFor(22) == 0, "real: best 12, stars 0-15 / 16-18 / 19-21");

        // the best run found (beam search over every pad set, tower type, change and move): 12 stolen (4, 6, 2);
        // waves 1 and 2 cannot do better than 4 and 6 (exhaustive), so it is the best possible run
        var best = new List<List<TowerPlacement>> { Towers("1:F 2:F 4:F 6:P"), Towers("1:P 2:F 4:W 6:P"), Towers("1:P 3:F 4:W 5:C") };
        var run = MissionSimulator.RunMissionPlacements(m, best);
        Check(!run.Defeated && run.TotalStolen == 12 && run.Stars == 3 && run.Stages.Select(s => s.CrystalsStolen).SequenceEqual(new[] { 4, 6, 2 }), "balance: the best run loses 12 (4, 6, 2), got " + run.TotalStolen);
        Check(MissionSimulator.ChangedTowers(best[1], best[2]) == 2, "balance: wave 3 = two changes (a move, and a move + switch to the Carousel)");

        // never adapting always loses: every legal first deployment (wave 1 towers) kept for the whole mission
        var pads = m.Pads.Select(p => p.Number).ToArray();
        var types = new[] { F, J, P };
        int kept = 0, lost = 0;
        foreach (var set in Pick(pads, 4))
            for (int c = 0; c < 81; c++)
            {
                var pl = set.Select((pad, i) => new TowerPlacement(pad, types[(c / Pow3(i)) % 3])).ToList();
                kept++;
                if (MissionSimulator.RunMissionPlacements(m, new List<List<TowerPlacement>> { pl }).Defeated) lost++;
            }
        Check(kept == 5670 && lost == kept, "balance: keeping the first towers all mission always loses (" + lost + " / " + kept + ")");

        // wave 2 (priority inversion): the Warden on pad 4 drops each Tank for the Carrier behind it (6 stolen);
        // a Guardian, Sentinel or Sniper there stays locked on the Tank and both Carriers on road B get through (14)
        Check(Stolen(m, 1, "1:F 2:F 4:W 6:P") == 6, "balance: wave 2 with the Warden on pad 4 loses 6");
        Check(Stolen(m, 1, "1:F 2:F 4:P 6:P") == 14 && Stolen(m, 1, "1:F 2:F 4:F 6:P") == 14 && Stolen(m, 1, "1:F 2:F 4:J 6:P") == 14, "balance: wave 2 without the Warden on pad 4 loses 14");
        int noWarden = int.MaxValue;
        var wave2 = new[] { F, J, P };
        foreach (var set in Pick(pads, 4))
            for (int c = 0; c < 81; c++)
                noWarden = Math.Min(noWarden, MissionSimulator.RunStage(m, 1, set.Select((pad, i) => new TowerPlacement(pad, wave2[(c / Pow3(i)) % 3])).ToList(), m.Crystals).CrystalsStolen);
        Check(noWarden == 10, "balance: without a Warden no wave 2 placement does better than 10 (got " + noWarden + ")");

        // wave 3 (starvation): on the short road C a Tank hogs pad 5 while decoys queue behind it. The Carousel gives
        // every enemy a turn (2 stolen); a Warden, Guardian or Sentinel there starves the last Swarm (3); a Finisher or
        // Sniper picks the Swarms and lets a Carrier through (6)
        Check(Stolen(m, 2, "1:P 3:F 4:W 5:C") == 2, "balance: wave 3 with the Carousel on pad 5 loses 2");
        Check(Stolen(m, 2, "1:P 3:F 4:W 5:W") == 3 && Stolen(m, 2, "1:P 3:F 4:W 5:P") == 3 && Stolen(m, 2, "1:P 3:F 4:W 5:F") == 3, "balance: Warden, Guardian or Sentinel on pad 5 lose 3");
        Check(Stolen(m, 2, "1:P 3:F 4:W 5:R") == 6 && Stolen(m, 2, "1:P 3:F 4:W 5:J") == 6, "balance: Finisher or Sniper on pad 5 lose 6");
        int noCarousel = int.MaxValue;
        var wave3 = new[] { F, J, R, P, W };
        foreach (var set in Pick(pads, 4))
            for (int c = 0; c < 625; c++)
            {
                int x = c;
                var pl = set.Select(pad => { var t = new TowerPlacement(pad, wave3[x % 5]); x /= 5; return t; }).ToList();
                noCarousel = Math.Min(noCarousel, MissionSimulator.RunStage(m, 2, pl, m.Crystals).CrystalsStolen);
            }
        Check(noCarousel == 3, "balance: without a Carousel no wave 3 placement does better than 3 (got " + noCarousel + "), so the best run needs it");
    }

    static int Pow3(int i) { int r = 1; while (i-- > 0) r *= 3; return r; }
    static IEnumerable<int[]> Pick(int[] items, int k, int start = 0)
    {
        if (k == 0) { yield return new int[0]; yield break; }
        for (int i = start; i <= items.Length - k; i++) foreach (var rest in Pick(items, k - 1, i + 1)) yield return new[] { items[i] }.Concat(rest).ToArray();
    }
}
