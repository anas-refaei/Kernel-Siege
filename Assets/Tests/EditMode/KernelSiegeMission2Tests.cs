using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// Mission 2 "Kernel Core": the new rules (two roads, preemptive Finisher, carried crystals stolen, several changes
// between waves) on small hand-made missions, then the real mission file and its balance (the challenge).
// Pure C#. Called from KernelSiegeSelfTests.Run.
public static class KernelSiegeMission2Tests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: mission 2 " + label); }
    static void Reject(Action action, string label, string mustContain = null)
    {
        string message = null;
        try { action(); } catch (ArgumentException e) { message = e.Message; }
        Check(message != null, label + " (expected a refusal)");
        if (mustContain != null) Check(message.Contains(mustContain), label + ": message should mention '" + mustContain + "' but was: " + message);
    }
    const SchedulingAlgorithm F = SchedulingAlgorithm.FCFS, J = SchedulingAlgorithm.SJF, R = SchedulingAlgorithm.SRTF, P = SchedulingAlgorithm.Priority;

    static MissionFile Two(params MissionStageData[] stages)
    {
        return new MissionFile
        {
            format = MissionValidator.Format2, id = "two", name = "Two roads",
            roads = new[] { new MissionRoadData { id = "A", length = 10 }, new MissionRoadData { id = "B", length = 4 } },
            crystals = 20, crystalsPerMiss = 1, stealCarried = true, changesPerStage = 2, towerBudget = 3, promotionThreshold = 10,
            towerTypes = new[] { new MissionTowerTypeData { name = "Sentinel", algorithm = "FCFS" }, new MissionTowerTypeData { name = "Sniper", algorithm = "SJF" },
                                 new MissionTowerTypeData { name = "Finisher", algorithm = "SRTF" }, new MissionTowerTypeData { name = "Guardian", algorithm = "Priority" } },
            enemyTypes = new[] { new MissionEnemyTypeData { type = "Tank", hp = 8, crystals = 1, speed = 1 }, new MissionEnemyTypeData { type = "Swarm", hp = 1, crystals = 0, speed = 2 },
                                 new MissionEnemyTypeData { type = "Carrier", hp = 3, crystals = 3, speed = 1 } },
            stars = new[] { new MissionStarData { maxStolen = 1, stars = 3 }, new MissionStarData { maxStolen = 5, stars = 2 }, new MissionStarData { maxStolen = 19, stars = 1 } },
            pads = new[]
            {
                new MissionPadData { pad = 1, ranges = new[] { new MissionPadRangeData { road = "A", tiles = new[] { 2, 3, 4, 5, 6 } } } },
                new MissionPadData { pad = 2, ranges = new[] { new MissionPadRangeData { road = "B", tiles = new[] { 1 } } } },
                new MissionPadData { pad = 3, ranges = new[] { new MissionPadRangeData { road = "A", tiles = new[] { 8 } }, new MissionPadRangeData { road = "B", tiles = new[] { 2 } } } },
            },
            stages = stages
        };
    }
    static MissionStageData Stage(string[] allowed, params MissionEnemyData[] e) { return new MissionStageData { name = "Wave", allowedTowers = allowed, enemies = e }; }
    static MissionEnemyData E(int id, string type, int spawn, string road) { return new MissionEnemyData { id = id, type = type, spawn = spawn, road = road }; }
    static string[] All = { "FCFS", "SJF", "SRTF", "Priority" };
    static List<TowerPlacement> Place(params object[] padAlg)
    {
        var list = new List<TowerPlacement>();
        for (int i = 0; i + 1 < padAlg.Length; i += 2) list.Add(new TowerPlacement((int)padAlg[i], (SchedulingAlgorithm)padAlg[i + 1]));
        return list;
    }
    static int? Shot(StageResult r, int turn, int pad) { var t = r.Turns[turn].Towers.FirstOrDefault(x => x.Pad == pad); return t != null ? t.Target : null; }
    static bool Has(StageResult r, int turn, MissionEventKind kind, int enemy, int pad = 0) { return r.Turns[turn].Events.Any(e => e.Kind == kind && e.EnemyId == enemy && (pad == 0 || e.Pad == pad)); }

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        Roads();
        Preemption();
        StealCarried();
        Changes();
        Validator();
        if (real != null) RealMission(real);
        return assertions;
    }

    // Two roads: each pad only sees the tiles of the road it covers; each road has its own length (= the Core).
    static void Roads()
    {
        var m = MissionValidator.Build(Two(Stage(All, E(1, "Carrier", 0, "B"), E(2, "Swarm", 0, "A"))), "roads");
        Check(m.MultiRoad && m.Roads.Count == 2 && m.RoadLengthOf(0) == 10 && m.RoadLengthOf(1) == 4 && m.MaxRoadLength == 10, "two roads with their own lengths");
        Check(m.Stages[0].Enemies[0].Road == 1 && m.Stages[0].Enemies[1].Road == 0, "enemies keep their road");
        Check(m.Pad(3).Covers(0, 8) && m.Pad(3).Covers(1, 2) && !m.Pad(3).Covers(0, 2) && !m.Pad(1).Covers(1, 2), "range tiles are per road");
        var r = MissionSimulator.RunStage(m, 0, Place(1, F, 2, F), 20);
        // E1 (road B, speed 1): t0 tile 0, t1 tile 1 = pad 2's range, t2 tile 2, t3 tile 3, moves to 4 = the Core
        Check(Shot(r, 1, 2) == 1 && r.Turns.All(t => Shot(r, t.Turn, 1) != 1), "pad 2 (road B) shoots E1, pad 1 (road A) never does");
        var e1 = r.Enemies.First(e => e.Id == 1);
        Check(e1.Missed && e1.MissedTurn == 3 && e1.Road == 1, "E1 reaches the end of the SHORT road B at t3, got " + e1.MissedTurn);
        // E2 (road A, Swarm speed 2) passes pad 1's range: shot down there
        Check(r.Enemies.First(e => e.Id == 2).Completed, "E2 is destroyed on road A");
    }

    // The Finisher (SRTF) keeps no lock: a weaker enemy entering its range takes the CPU at once, then it returns.
    // Road A, pad 1 covers tiles 2-6. Tank (8 HP, speed 1) spawns t0, Swarm (1 HP, speed 2) spawns t3.
    //   t2, t3: Tank hit (8 -> 6).  t4: the Swarm stands on tile 2 with 1 HP < 6: preempted, the Swarm is destroyed (CT 5).
    //   t5: back on the Tank. A Sentinel (FCFS) stays on the Tank and the Swarm runs through.
    static void Preemption()
    {
        var m = MissionValidator.Build(Two(Stage(All, E(1, "Tank", 0, "A"), E(2, "Swarm", 3, "A"))), "preemption");
        Check(MissionSimulator.Preemptive(R) && !MissionSimulator.Preemptive(F) && !MissionSimulator.Preemptive(J) && !MissionSimulator.Preemptive(P), "only the Finisher is preemptive");
        var srtf = MissionSimulator.RunStage(m, 0, Place(1, R), 20);
        Check(Shot(srtf, 2, 1) == 1 && Shot(srtf, 3, 1) == 1, "SRTF: on the Tank at t2, t3");
        Check(Shot(srtf, 4, 1) == 2 && Has(srtf, 4, MissionEventKind.Preempted, 1, 1) && Has(srtf, 4, MissionEventKind.Destroyed, 2, 1), "SRTF: t4 preempts the Tank for the Swarm and destroys it");
        Check(Shot(srtf, 5, 1) == 1 && Has(srtf, 5, MissionEventKind.Dispatched, 1, 1), "SRTF: t5 back on the Tank");
        Check(!srtf.Turns.Take(4).Any(t => t.Events.Any(e => e.Kind == MissionEventKind.Preempted)), "SRTF: no preemption before a weaker enemy arrives");
        Check(srtf.Enemies.First(e => e.Id == 2).CompletionTime == 5, "SRTF: Swarm CT 5");
        var fcfs = MissionSimulator.RunStage(m, 0, Place(1, F), 20);
        Check(Enumerable.Range(2, 5).All(t => Shot(fcfs, t, 1) == 1) && fcfs.Enemies.First(e => e.Id == 2).Missed, "FCFS keeps the Tank and the Swarm gets through");
        Check(!fcfs.Turns.Any(t => t.Events.Any(e => e.Kind == MissionEventKind.Preempted)), "FCFS never preempts");
        // one tower per enemy per turn still holds with preemptive towers (determinism too)
        var both = MissionSimulator.RunStage(m, 0, Place(1, R, 3, R), 20);
        foreach (var t in both.Turns) { var ids = t.Towers.Where(x => x.Target.HasValue).Select(x => x.Target.Value).ToList(); Check(ids.Distinct().Count() == ids.Count, "one tower per enemy t" + t.Turn); }
        Check(Fingerprint(both) == Fingerprint(MissionSimulator.RunStage(m, 0, Place(1, R, 3, R), 20)), "deterministic");
    }

    static string Fingerprint(StageResult r) { return string.Join(";", r.Turns.Select(t => string.Join(",", t.Towers.Select(x => x.Pad + ":" + x.Target).ToArray()) + "|" + t.CrystalsLeft).ToArray()); }

    // stealCarried: a missed Carrier (3 crystals) takes 1 + 3; a Swarm (0) takes 1. Mission 1 (format 1) still takes 1.
    static void StealCarried()
    {
        var m = MissionValidator.Build(Two(Stage(All, E(1, "Carrier", 0, "B"), E(2, "Swarm", 0, "B"))), "steal");
        Check(m.StealOf(m.Stages[0].Enemies[0]) == 4 && m.StealOf(m.Stages[0].Enemies[1]) == 1, "steal = 1 + carried");
        var r = MissionSimulator.RunStage(m, 0, Place(1, F), 20);   // nothing covers road B
        Check(r.CrystalsStolen == 5 && r.CrystalsLeft == 15 && r.Enemies.First(e => e.Id == 1).Stolen == 4, "Carrier steals 4, Swarm 1, got " + r.CrystalsStolen);
        var low = MissionSimulator.RunStage(m, 0, Place(1, F), 3);
        Check(low.Defeated && low.CrystalsLeft == 0, "a steal larger than what is left is a defeat");
    }

    // Up to changesPerStage (2) towers may change between waves; they stay on their pads.
    static void Changes()
    {
        var m = MissionValidator.Build(Two(Stage(new[] { "FCFS", "SJF" }, E(1, "Swarm", 0, "A")), Stage(All, E(2, "Swarm", 0, "B")), Stage(All, E(3, "Tank", 0, "A"))), "changes");
        Check(m.ChangesPerStage == 2, "changesPerStage read");
        var first = Place(1, F, 2, F, 3, J);
        MissionSimulator.ValidateChange(m, first, Place(1, R, 2, P, 3, J), 1);
        Reject(() => MissionSimulator.ValidateChange(m, first, Place(1, R, 2, P, 3, F), 1), "three changes", "Only 2 towers");
        Reject(() => MissionSimulator.ValidateChange(m, first, Place(1, F, 2, F), 1), "a tower removed", "stay on their pads");
        Reject(() => MissionSimulator.ApplyChanges(m, first, new[] { new TowerPlacement(1, R) }, 0), "changes into the first wave", "does not exist");
        var after = MissionSimulator.ApplyChanges(m, first, new[] { new TowerPlacement(1, R), new TowerPlacement(3, P) }, 1);
        Check(after.Single(p => p.Pad == 1).Algorithm == R && after.Single(p => p.Pad == 3).Algorithm == P && after.Single(p => p.Pad == 2).Algorithm == F, "two changes applied");
        Reject(() => MissionSimulator.ApplyChanges(m, first, new[] { new TowerPlacement(1, R), new TowerPlacement(2, P), new TowerPlacement(3, R) }, 1), "ApplyChanges refuses 3", "Only 2 towers");
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(1, R), 0), "Finisher locked in wave 1", "unlocks after Stage 1");
        var run = MissionSimulator.RunMission(m, first, new List<TowerPlacement[]> { new[] { new TowerPlacement(1, R), new TowerPlacement(3, P) }, new TowerPlacement[0] });
        Check(run.Stages.Count == 3 && run.Stages[1].Placements.Single(p => p.Pad == 1).Algorithm == R && run.Stages[2].Placements.Single(p => p.Pad == 3).Algorithm == P, "changes carry over to later waves");
        var keep = MissionSimulator.RunMission(m, first, new List<TowerPlacement[]>());
        Check(keep.Stages.All(s => s.Placements.Select(p => p.Algorithm).SequenceEqual(first.Select(p => p.Algorithm))), "no changes = the first towers all mission");
        Reject(() => MissionSimulator.ValidateChange(m, Place(1, F, 2, F), Place(1, F, 3, F), 1), "no moves unless the mission allows them", "stay on their pads");

        // allowMoves: a tower may move to a free pad; a move (or a move + switch) counts as one change
        var f = Two(Stage(new[] { "FCFS", "SJF" }, E(1, "Swarm", 0, "A")), Stage(All, E(2, "Swarm", 0, "B")));
        f.allowMoves = true; f.towerBudget = 2;
        f.pads = f.pads.Concat(new[] { new MissionPadData { pad = 4, ranges = new[] { new MissionPadRangeData { road = "B", tiles = new[] { 3 } } } } }).ToArray();
        var mm = MissionValidator.Build(f, "moves");
        var two = Place(1, F, 2, J);
        Check(MissionSimulator.ChangedTowers(two, Place(1, F, 4, J)) == 1 && MissionSimulator.ChangedTowers(two, Place(3, R, 4, J)) == 2, "a move counts once, a move + a switch of another tower twice");
        MissionSimulator.ValidateChange(mm, two, Place(3, R, 4, P), 1);
        Reject(() => MissionSimulator.ValidateChange(mm, two, Place(1, F), 1), "moves keep the tower count", "same number of towers");
        var moved = MissionSimulator.RunMissionPlacements(mm, new List<List<TowerPlacement>> { two, Place(1, F, 4, J) });
        Check(moved.Stages[1].Placements.Any(p => p.Pad == 4) && !moved.Stages[1].Placements.Any(p => p.Pad == 2), "the moved tower plays wave 2 on its new pad");
        Reject(() => MissionSimulator.RunMissionPlacements(mm, new List<List<TowerPlacement>> { two, Place(1, R) }), "a run with an illegal step is refused", "same number of towers");
    }

    static void Validator()
    {
        Func<Func<MissionFile, MissionFile>, Action> build = edit => () => MissionValidator.Build(edit(Two(Stage(All, E(1, "Swarm", 0, "A")))), "bad");
        Reject(build(f => { f.format = MissionValidator.Format; return f; }), "roads need format 2", "need format");
        Reject(build(f => { f.stages[0].enemies[0].road = "C"; return f; }), "unknown road", "unknown road");
        Reject(build(f => { f.pads[0].ranges[0].road = "Z"; return f; }), "range on an unknown road", "unknown road");
        Reject(build(f => { f.pads[0].ranges[0].tiles = new[] { 10 }; return f; }), "range tile off the road", "off road A");
        Reject(build(f => { f.pads[1].rangeTiles = new[] { 1 }; return f; }), "rangeTiles and ranges together", "not both");
        Reject(build(f => { f.roads = new[] { f.roads[0], new MissionRoadData { id = "A", length = 5 } }; return f; }), "a road listed twice", "listed twice");
        Reject(build(f => { f.towerTypes[0].algorithm = "Lottery"; return f; }), "an unknown algorithm is refused", "unknown algorithm");
        Reject(build(f => { f.changesPerStage = 11; return f; }), "changesPerStage limit", "changesPerStage");
    }

    // ------------------------------------------------------------------ the real mission file and its balance
    static void RealMission(MissionDefinition m)
    {
        Check(m.Id == "mission2_kernel_core" && m.Roads.Count == 2 && m.Roads[0].Id == "A" && m.Roads[1].Id == "B", "real: two roads A and B");
        Check(m.Roads[0].Length == 24 && m.Roads[1].Length == 23, "real: road lengths match the level (24, 23)");
        Check(m.Stages.Count == 4 && m.TowerBudget == 5 && m.Pads.Count == 8 && m.ChangesPerStage == 2 && m.StealCarried, "real: 4 waves, 5 towers on 8 pads, 2 changes, carried crystals stolen");
        Check(m.UnlockStage(F) == 0 && m.UnlockStage(J) == 0 && m.UnlockStage(R) == 1 && m.UnlockStage(P) == 2, "real: Finisher unlocks for wave 2, Guardian for wave 3");
        foreach (var pad in m.Pads) Check(pad.TileCount >= 4 && pad.TileCount <= 5, "real: pad " + pad.Number + " covers 4-5 tiles");
        Check(m.Pads.Count(p => p.TilesOn(0).Count > 0) == 4 && m.Pads.Count(p => p.TilesOn(1).Count > 0) == 4, "real: four pads per road");
        foreach (var st in m.Stages) Check(st.Enemies.Any(e => e.Road == 0) && st.Enemies.Any(e => e.Road == 1), "real: " + st.Name + " uses both roads");
        Check(m.AllowMoves && m.BestStolen == 7 && m.StarsFor(8) == 3 && m.StarsFor(9) == 2 && m.StarsFor(13) == 2 && m.StarsFor(14) == 1 && m.StarsFor(20) == 0, "real: moves allowed, best 7, stars 0-8 / 9-13 / 14-19");
        Balance(m);
    }

    static List<TowerPlacement> Towers(string s)
    {
        return s.Split(' ').Select(t => new TowerPlacement(int.Parse(t.Split(':')[0]), t.Split(':')[1] == "F" ? F : t.Split(':')[1] == "J" ? J : t.Split(':')[1] == "R" ? R : P)).ToList();
    }
    static int Stolen(MissionDefinition m, int stage, string towers) { return MissionSimulator.RunStage(m, stage, Towers(towers), m.Crystals).CrystalsStolen; }

    // The balance (found by an exhaustive search over every 5-pad set, tower type and change of up to 2 towers per wave,
    // ArtSource/maps/mission2_balance notes in REPORT_NOTES.md): the challenge is real and every new tower has a job.
    static void Balance(MissionDefinition m)
    {
        // the best run: 7 crystals stolen (3 stars), changing or moving at most 2 towers before each wave
        var best = new List<List<TowerPlacement>> { Towers("2:F 3:F 4:F 7:F 8:F"), Towers("2:F 4:F 6:R 7:F 8:F"), Towers("2:F 4:P 6:R 7:F 8:F"), Towers("1:P 2:F 4:P 5:F 7:F") };
        var run = MissionSimulator.RunMissionPlacements(m, best);
        Check(run.TotalStolen == 7 && run.Stars == 3 && run.Stages.Select(s => s.CrystalsStolen).SequenceEqual(new[] { 0, 4, 0, 3 }), "balance: the best run loses 7 (0, 4, 0, 3), got " + run.TotalStolen);
        Check(MissionSimulator.ChangedTowers(best[2], best[3]) == 2, "balance: wave 4 needs a move (two towers change pads)");
        // never adapting always loses: every legal first deployment kept for the whole mission ends in KERNEL PANIC
        var pads = m.Pads.Select(p => p.Number).ToArray();
        int kept = 0, lost = 0, bestNoFinisher = int.MaxValue;
        foreach (var set in Pick(pads, 5))
            for (int c = 0; c < 32; c++)
            {
                var pl = set.Select((pad, i) => new TowerPlacement(pad, ((c >> i) & 1) == 0 ? F : J)).ToList();
                kept++;
                if (MissionSimulator.RunMissionPlacements(m, new List<List<TowerPlacement>> { pl }).Defeated) lost++;
                bestNoFinisher = Math.Min(bestNoFinisher, MissionSimulator.RunStage(m, 1, pl, m.Crystals).CrystalsStolen);
            }
        Check(kept == 1792 && lost == kept, "balance: keeping the first towers all mission always loses (" + lost + " / " + kept + ")");
        // wave 2 (interrupts): Finishers reach 2 stolen; without a Finisher no placement does better than 4
        Check(Stolen(m, 1, "2:F 3:F 4:J 6:R 8:R") == 2 && bestNoFinisher == 4, "balance: wave 2 needs the Finisher (2 vs at best " + bestNoFinisher + ")");
        // wave 3 (hostage data): the Guardian on pad 4 keeps every crystal; any other tower there loses 4 or more
        Check(Stolen(m, 2, "2:F 4:P 6:R 7:F 8:F") == 0, "balance: wave 3 with the Guardian on pad 4 loses nothing");
        Check(Stolen(m, 2, "2:F 4:F 6:R 7:F 8:F") == 8 && Stolen(m, 2, "2:F 4:J 6:R 7:F 8:F") == 4 && Stolen(m, 2, "2:F 4:R 6:R 7:F 8:F") == 8, "balance: wave 3 without the Guardian loses 4-8");
        // wave 4 (Boss): the Guardian on pad 1 meets the Boss first (3 stolen); Sentinel / Sniper 5, Finisher 9
        Check(Stolen(m, 3, "1:P 2:F 4:P 5:F 7:F") == 3 && Stolen(m, 3, "1:F 2:F 4:P 5:F 7:F") == 5 && Stolen(m, 3, "1:J 2:F 4:P 5:F 7:F") == 5 && Stolen(m, 3, "1:R 2:F 4:P 5:F 7:F") == 9, "balance: wave 4 Guardian vs the Boss");
    }

    static IEnumerable<int[]> Pick(int[] items, int k, int start = 0)
    {
        if (k == 0) { yield return new int[0]; yield break; }
        for (int i = start; i <= items.Length - k; i++) foreach (var rest in Pick(items, k - 1, i + 1)) yield return new[] { items[i] }.Concat(rest).ToArray();
    }
}
