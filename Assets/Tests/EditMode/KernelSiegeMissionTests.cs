using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// Defense Campaign, Mission 1 "Power On": data validation and the multi-tower simulation.
// Called from KernelSiegeSelfTests.Run (one PASS line for everything). Pure C# apart from the loader test.
public static class KernelSiegeMissionTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: mission " + label); }
    static void Near(double actual, double expected, string label) { Check(Math.Abs(actual - expected) < 1e-6, label + " expected " + expected + ", got " + actual); }
    static void Reject(Action action, string label, string mustContain = null)
    {
        string message = null;
        try { action(); } catch (ArgumentException e) { message = e.Message; }
        Check(message != null, label + " (no error raised)");
        if (mustContain != null) Check(message.Contains(mustContain), label + ": message should mention '" + mustContain + "' but was: " + message);
    }

    const SchedulingAlgorithm F = SchedulingAlgorithm.FCFS, S = SchedulingAlgorithm.SJF;

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        HandCheckedScenario();
        NonPreemptiveAndReservedLocks();
        FastEnemiesCannotSkipARange();
        StarsAndDefeat();
        PlacementAndChangeRules(real);
        ValidatorMessages();
        RealMissionData(real);
        RealMissionInvariants(real);
        CompletedCountsCarryAcrossStages(real);
        Stage2ConvoyLesson(real);
        StageTowerRules(real);
        assertions += KernelSiegeMissionHudTests.Run(real);
#if UNITY_5_3_OR_NEWER
        LevelMatchesMission(real);
        assertions += KernelSiegeCampaignAnimationTests.Run(real);
        assertions += KernelSiegeCampaignHudTests.Run(real);
#endif
        return assertions;
    }

    // ------------------------------------------------------------------ helpers
    static MissionFile Small(int roadLength, int crystals, MissionPadData[] pads, MissionEnemyTypeData[] types, params MissionEnemyData[][] stages)
    {
        return new MissionFile
        {
            format = MissionValidator.Format, id = "test", name = "Test", roadLength = roadLength, crystals = crystals, crystalsPerMiss = 1,
            towerBudget = pads.Length, promotionThreshold = 10,
            towerTypes = new[] { new MissionTowerTypeData { name = "Sentinel", algorithm = "FCFS" }, new MissionTowerTypeData { name = "Sniper", algorithm = "SJF" } },
            enemyTypes = types,
            stars = new[] { new MissionStarData { maxStolen = 1, stars = 3 }, new MissionStarData { maxStolen = 4, stars = 2 }, new MissionStarData { maxStolen = Math.Min(9, crystals - 1), stars = 1 } },
            pads = pads,
            stages = stages.Select((e, i) => new MissionStageData { name = "Stage " + (i + 1), allowedTowers = new[] { "FCFS", "SJF" }, enemies = e }).ToArray()
        };
    }
    static MissionPadData Pad(int n, params int[] tiles) { return new MissionPadData { pad = n, rangeTiles = tiles }; }
    static MissionEnemyTypeData Type(string t, int hp, int speed) { return new MissionEnemyTypeData { type = t, hp = hp, crystals = 0, speed = speed }; }
    static MissionEnemyData E(int id, string type, int spawn) { return new MissionEnemyData { id = id, type = type, spawn = spawn }; }
    static List<TowerPlacement> Place(params object[] padAlg)
    {
        var list = new List<TowerPlacement>();
        for (int i = 0; i + 1 < padAlg.Length; i += 2) list.Add(new TowerPlacement((int)padAlg[i], (SchedulingAlgorithm)padAlg[i + 1]));
        return list;
    }
    static int? Shot(StageResult r, int turn, int pad) { return r.Turns[turn].Towers.First(t => t.Pad == pad).Target; }
    static bool Has(StageResult r, int turn, MissionEventKind kind, int enemy, int pad = 0)
    { return r.Turns[turn].Events.Any(e => e.Kind == kind && e.EnemyId == enemy && (pad == 0 || e.Pad == pad)); }

    // ------------------------------------------------------------------ 1. hand-checked scenario
    // Road of 8 tiles (0-7, tile 8 = Crystal Tower). Pad 1 = Sentinel (FCFS) covers tiles 1-2,
    // pad 2 = Sniper (SJF) covers tiles 4-5.
    //   E1 HP 3 speed 1 spawn 0 | E2 HP 1 speed 2 spawn 1 | E3 HP 2 speed 1 spawn 1 | E4 HP 4 speed 2 spawn 4
    // Turn by turn (pad 1, pad 2):
    //   t0 -, -   E1 on tile 0 (New)
    //   t1 E1, -  E1 on 1. E2, E3 spawn on 0 (outside both ranges)
    //   t2 E1, -  pad 1 keeps its lock on E1 although E2 and E3 wait in its queue [E2, E3]
    //   t3 E3, E2 E1 on 3 left pad 1's range -> lock released; E2 passed tile 4 -> pad 2 destroys it (CT 4)
    //   t4 -, E1  E3 on 3 left pad 1; E1 on 4 -> pad 2 destroys it (CT 5, migration 1 -> 2)
    //   t5 E4, E3 E4 passed tiles 1-2 -> pad 1 hits it; pad 2 destroys E3 (CT 6, migration)
    //   t6 -, E4  E4 left pad 1 (on 4) -> pad 2 (migration)
    //   t7 -, E4  E4 STANDS on 6 but PASSED tile 5 -> still in pad 2's range, lock kept (HP 1);
    //             then it moves to 8 = Crystal Tower: missed deadline, 1 crystal stolen.
    // Metrics:      CT  TAT  WT  RT
    //   E1 (arr 0)   5    5   2   1
    //   E2 (arr 1)   4    3   2   2
    //   E3 (arr 1)   6    5   3   2
    //   E4 missed: no CT, not in the averages, not a completion for pad 2
    //   averages over 3 completed: CT 5.00, TAT 4.33, WT 2.33, RT 1.67
    //   pad 1: busy 4 / idle 4 (50 %), completed 0, switches 2, left-range releases 3, queue avg 0.25 max 2
    //   pad 2: busy 5 / idle 3 (62.5 %), completed 3, switches 3, queue avg 0 max 0
    static void HandCheckedScenario()
    {
        var file = Small(8, 10, new[] { Pad(1, 1, 2), Pad(2, 4, 5) },
            new[] { Type("Tank", 3, 1), Type("Swarm", 1, 2), Type("Carrier", 2, 1), Type("Scout", 4, 2) },
            new[] { E(1, "Tank", 0), E(2, "Swarm", 1), E(3, "Carrier", 1), E(4, "Scout", 4) });
        var m = MissionValidator.Build(file, "hand scenario");
        var r = MissionSimulator.RunStage(m, 0, Place(1, F, 2, S), 10);

        int?[] pad1 = { null, 1, 1, 3, null, 4, null, null };
        int?[] pad2 = { null, null, null, 2, 1, 3, 4, 4 };
        Check(r.TotalTurns == 8, "hand: 8 turns (t0-t7), got " + r.TotalTurns);
        for (int t = 0; t < 8; t++)
        {
            Check(Shot(r, t, 1) == pad1[t], "hand: pad 1 target at t" + t + " expected " + pad1[t] + ", got " + Shot(r, t, 1));
            Check(Shot(r, t, 2) == pad2[t], "hand: pad 2 target at t" + t + " expected " + pad2[t] + ", got " + Shot(r, t, 2));
        }
        Check(r.Turns[2].Towers[0].LockKept && r.Turns[2].Towers[0].ReadyQueue.SequenceEqual(new[] { 2, 3 }), "hand: t2 lock kept, FCFS queue [E2, E3]");
        Check(Has(r, 3, MissionEventKind.LeftRange, 1, 1) && Has(r, 4, MissionEventKind.LeftRange, 3, 1) && Has(r, 6, MissionEventKind.LeftRange, 4, 1), "hand: left-range releases at t3 (E1), t4 (E3), t6 (E4)");
        Check(Has(r, 4, MissionEventKind.Migrated, 1, 2) && Has(r, 5, MissionEventKind.Migrated, 3, 2) && Has(r, 6, MissionEventKind.Migrated, 4, 2), "hand: migrations pad 1 -> 2");
        Check(r.Turns[7].Towers[1].LockKept, "hand: t7 pad 2 keeps E4 (passed over tile 5)");
        Check(Has(r, 7, MissionEventKind.Missed, 4) && r.CrystalsLeft == 9 && r.CrystalsStolen == 1, "hand: E4 missed at t7, 1 crystal stolen");

        int[][] expect = { new[] { 1, 5, 5, 2, 1 }, new[] { 2, 4, 3, 2, 2 }, new[] { 3, 6, 5, 3, 2 } };   // id, CT, TAT, WT, RT
        foreach (var x in expect)
        {
            var e = r.Enemy(x[0]);
            Check(e.CompletionTime == x[1] && e.Turnaround == x[2] && e.Waiting == x[3] && e.Response == x[4],
                "hand: E" + x[0] + " CT/TAT/WT/RT expected " + x[1] + "/" + x[2] + "/" + x[3] + "/" + x[4] + ", got " + e.CompletionTime + "/" + e.Turnaround + "/" + e.Waiting + "/" + e.Response);
        }
        var e4 = r.Enemy(4);
        Check(e4.Missed && e4.MissedTurn == 7 && !e4.CompletionTime.HasValue && !e4.Turnaround.HasValue && e4.FirstHit == 5, "hand: E4 missed, no CT");
        Check(r.Enemy(1).TowersHit.SequenceEqual(new[] { 1, 2 }) && r.Enemy(1).KilledBy == 2 && r.Enemy(2).TowersHit.SequenceEqual(new[] { 2 }), "hand: towers hit / credited");
        Check(r.Migrations == 3 && r.CompletedCount == 3 && r.MissedCount == 1, "hand: 3 migrations, 3 completed, 1 missed");
        Near(r.AverageCompletion, 5.0, "hand: average CT"); Near(r.AverageTurnaround, 13 / 3.0, "hand: average TAT");
        Near(r.AverageWaiting, 7 / 3.0, "hand: average WT"); Near(r.AverageResponse, 5 / 3.0, "hand: average RT");

        var t1 = r.Tower(1); var t2 = r.Tower(2);
        Check(t1.BusyTurns == 4 && t1.IdleTurns == 4 && t1.Completed == 0 && t1.TargetSwitches == 2 && t1.LeftRangeReleases == 3 && t1.MaxQueue == 2, "hand: pad 1 metrics");
        Near(t1.Utilization, 0.5, "hand: pad 1 utilization"); Near(t1.AverageQueue, 0.25, "hand: pad 1 average queue");
        Check(t2.BusyTurns == 5 && t2.IdleTurns == 3 && t2.Completed == 3 && t2.CompletedTotal == 3 && t2.TargetSwitches == 3 && t2.MaxQueue == 0, "hand: pad 2 metrics (missed E4 not completed)");
        Near(t2.Utilization, 0.625, "hand: pad 2 utilization");

        // process states
        Func<int, int, ProcessState> st = (turn, id) => r.Turns[turn].Enemies.First(e => e.Id == id).State;
        Check(st(0, 1) == ProcessState.New && st(0, 2) == ProcessState.NotArrived, "hand: t0 states");
        Check(st(2, 1) == ProcessState.Running && st(2, 2) == ProcessState.Ready && st(2, 3) == ProcessState.Ready, "hand: t2 states Running / Ready");
        Check(st(4, 2) == ProcessState.Terminated && st(4, 3) == ProcessState.New && st(4, 4) == ProcessState.New, "hand: t4 states Terminated / New");
        Check(st(7, 4) == ProcessState.Running && r.Turns[7].Enemies.First(e => e.Id == 4).NextTile == 8, "hand: t7 E4 running, then at the Crystal Tower");
        Check(r.Turns[7].Enemies.First(e => e.Id == 4).Tile == 6 && r.Turns[7].Enemies.First(e => e.Id == 4).FromTile == 4, "hand: t7 E4 stands on 6, came from 4");
    }

    // ------------------------------------------------------------------ 2. locks
    static void NonPreemptiveAndReservedLocks()
    {
        // SJF keeps a long job once started, even when a 1-HP job enters its range (non-preemptive).
        var a = MissionValidator.Build(Small(10, 10, new[] { Pad(1, 0, 1, 2, 3, 4, 5) },
            new[] { Type("Tank", 3, 1), Type("Swarm", 1, 1) }, new[] { E(1, "Tank", 0), E(2, "Swarm", 1) }));
        var ra = MissionSimulator.RunStage(a, 0, Place(1, S), 10);
        Check(Shot(ra, 0, 1) == 1 && Shot(ra, 1, 1) == 1 && Shot(ra, 2, 1) == 1 && Shot(ra, 3, 1) == 2, "lock: SJF finishes E1 before the shorter E2");
        Check(ra.Turns[1].Towers[0].LockKept && ra.Turns[1].Towers[0].ReadyQueue.SequenceEqual(new[] { 2 }), "lock: E2 waits in the queue");

        // A locked target is reserved for its tower: an earlier (lower-numbered) free pad that also covers it
        // may not take it.
        var b = MissionValidator.Build(Small(10, 10, new[] { Pad(1, 2, 3, 4, 5), Pad(2, 0, 1, 2, 3) },
            new[] { Type("Tank", 6, 1) }, new[] { E(1, "Tank", 0) }));
        var rb = MissionSimulator.RunStage(b, 0, Place(1, F, 2, F), 10);
        Check(Shot(rb, 0, 2) == 1 && Shot(rb, 1, 2) == 1 && Shot(rb, 2, 2) == 1 && Shot(rb, 3, 2) == 1, "reserve: pad 2 keeps E1 on tiles 0-3");
        Check(Shot(rb, 2, 1) == null && Shot(rb, 3, 1) == null && rb.Turns[2].Towers[0].ReadyQueue.Count == 0, "reserve: pad 1 does not take pad 2's locked target");
        Check(Shot(rb, 4, 1) == 1 && Has(rb, 4, MissionEventKind.LeftRange, 1, 2) && Has(rb, 4, MissionEventKind.Migrated, 1, 1), "reserve: after leaving pad 2, E1 migrates to pad 1");
        Check(rb.Enemy(1).CompletionTime == 6 && rb.Enemy(1).KilledBy == 1, "reserve: completion credited to the killing pad");
    }

    // ------------------------------------------------------------------ 3. swept range
    static void FastEnemiesCannotSkipARange()
    {
        var pad = new MissionPad { Number = 1, RangeTiles = new List<int> { 3 } };
        Check(MissionSimulator.InRange(2, 4, false, pad) && MissionSimulator.InRange(3, 4, false, pad) == false && MissionSimulator.InRange(1, 3, false, pad), "range: passed over / stands on / left");
        Check(MissionSimulator.InRange(0, 0, true, new MissionPad { Number = 1, RangeTiles = new List<int> { 0 } }) && !MissionSimulator.InRange(0, 0, true, pad), "range: spawn turn = tile 0 only");

        // A speed-2 Scout only stands on even tiles; a pad covering only the odd tile 1 still gets it.
        var m = MissionValidator.Build(Small(10, 10, new[] { Pad(1, 1) }, new[] { Type("Scout", 2, 2) }, new[] { E(1, "Scout", 0) }));
        var r = MissionSimulator.RunStage(m, 0, Place(1, F), 10);
        Check(Shot(r, 0, 1) == null && Shot(r, 1, 1) == 1 && r.Turns[1].Enemies[0].Tile == 2, "range: scout on tile 2 passed tile 1 -> shot");
        Check(Shot(r, 2, 1) == null && Has(r, 2, MissionEventKind.LeftRange, 1, 1) && r.Enemy(1).Missed, "range: next turn it is out of range (lock released)");
    }

    // ------------------------------------------------------------------ 4. stars and defeat
    static void StarsAndDefeat()
    {
        var swarm = new List<MissionEnemyData>();
        for (int i = 1; i <= 12; i++) swarm.Add(E(i, "Swarm", 0));
        var file = Small(4, 10, new[] { Pad(1, 3) }, new[] { Type("Swarm", 1, 2) }, swarm.ToArray(), new[] { E(20, "Swarm", 0) });
        var m = MissionValidator.Build(file);
        int[] stolen = { 0, 1, 2, 4, 5, 9, 10, 11 }, stars = { 3, 3, 2, 2, 1, 1, 0, 0 };
        for (int i = 0; i < stolen.Length; i++) Check(m.StarsFor(stolen[i]) == stars[i], "stars: " + stolen[i] + " stolen -> " + stars[i]);

        // 12 Swarm units on a 4-tile road: tile 0, then 2 (passing 1), then 4 = the Crystal Tower; the pad on
        // tile 3 never sees them. All reach the tower on turn 1: the run stops at the 10th stolen crystal.
        var run = MissionSimulator.RunMission(m, Place(1, F));
        var s = run.Stages[0];
        Check(run.Defeated && run.Stars == 0 && run.CrystalsLeft == 0 && run.TotalStolen == 10, "defeat: all 10 crystals stolen");
        Check(s.MissedCount == 10 && s.UnresolvedCount + s.CompletedCount == 2, "defeat: stops at the 10th miss (" + s.MissedCount + " missed)");
        Check(s.Turns.Last().Events.Last().Kind == MissionEventKind.Defeat, "defeat: last event");
        Check(run.Stages.Count == 1, "defeat: stage 2 is not played");
    }

    // ------------------------------------------------------------------ 5. placement and the one-change rule
    static void PlacementAndChangeRules(MissionDefinition m)
    {
        var four = Place(2, F, 3, F, 4, F, 5, F);
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(1, F, 2, F, 3, F, 4, F, 5, F)), "too many towers", "At most 4");
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(2, F, 2, S)), "two towers on one pad", "two towers");
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(8, F)), "unknown pad", "Pad 8");
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(1, SchedulingAlgorithm.SRTF)), "tower type not in this mission", "not available");
        Reject(() => MissionSimulator.ValidatePlacement(m, new List<TowerPlacement>()), "no towers", "at least one");
        var changed = MissionSimulator.ApplyChange(m, four, 3, S);
        Check(changed.Single(t => t.Pad == 3).Algorithm == S && four.Single(t => t.Pad == 3).Algorithm == F, "change: applied to a copy");
        MissionSimulator.ValidateChange(m, four, changed);
        MissionSimulator.ValidateChange(m, four, MissionSimulator.ApplyChange(m, four, 0, S));
        Reject(() => MissionSimulator.ValidateChange(m, four, Place(2, S, 3, S, 4, F, 5, F)), "change: two towers", "ONE tower");
        Reject(() => MissionSimulator.ValidateChange(m, four, Place(1, F, 3, F, 4, F, 5, F)), "change: moving a tower", "stay on their pads");
        Reject(() => MissionSimulator.ApplyChange(m, four, 7, S), "change: empty pad", "no tower on pad 7");
        Reject(() => MissionSimulator.RunMission(m, four, new TowerPlacement(6, S)), "mission: change on an empty pad");
    }

    // ------------------------------------------------------------------ 6. validation messages
    static void ValidatorMessages()
    {
        var bad = Small(10, 10, new[] { Pad(1, 3, 47) }, new[] { Type("Scout", 2, 2), Type("Tank", 40, 1) },
            new[] { E(1, "Scout", 0), E(1, "Scout", 2), E(2, "Tnak", 1), E(3, "Scout", -1) });
        bad.towerTypes[1].algorithm = "LIFO";
        bad.stages[0].allowedTowers = new[] { "FCFS" };   // SJF is no longer a tower type here
        bad.stars[1].stars = 5;
        var e = Catch(() => MissionValidator.Build(bad, "bad.json"));
        Check(e != null, "validator rejects a broken file");
        string[] mentions = { "bad.json", "range tile 47 is off the road (0-9)", "hp must be 1 to 30 (found 40)", "enemy 1: id is used twice", "unknown type \"Tnak\"", "spawn turn must be 0", "unknown algorithm \"LIFO\"", "stars must be 1 or more and fall" };
        foreach (var s in mentions) Check(e.Message.Contains(s), "validator message mentions '" + s + "': " + e.Message);
        Check(e.Problems.Count == mentions.Length - 1, "validator lists every problem (" + e.Problems.Count + ")");
        Check(Catch(() => MissionValidator.Build(null)) != null, "validator: null file");
        var noFormat = Small(10, 10, new[] { Pad(1, 3) }, new[] { Type("Scout", 2, 2) }, new[] { E(1, "Scout", 0) });
        noFormat.format = "kernel-siege-level/2";
        Check(Catch(() => MissionValidator.Build(noFormat)).Message.Contains("format must be"), "validator: wrong format");
#if UNITY_5_3_OR_NEWER
        Check(Catch(() => MissionLoader.FromJson("{ not json", "broken.json")) != null, "loader: broken JSON gives a mission error");
        Check(Catch(() => MissionLoader.FromJson("", "empty.json")).Message.Contains("empty"), "loader: empty file");
#endif
    }

    static MissionDataException Catch(Action a) { try { a(); } catch (MissionDataException e) { return e; } return null; }

    // ------------------------------------------------------------------ 7. the real mission file
    static void RealMissionData(MissionDefinition m)
    {
        Check(m.Id == "mission1_power_on" && m.Crystals == 10 && m.CrystalsPerMiss == 1 && m.TowerBudget == 4 && m.PromotionThreshold == 10 && m.RoadLength == 46, "mission 1: header values");
        Check(m.TowerTypes.Count == 2 && m.TowerTypes[0].Name == "Sentinel" && m.TowerTypes[0].Algorithm == F && m.TowerTypes[1].Name == "Sniper" && m.TowerTypes[1].Algorithm == S, "mission 1: Sentinel = FCFS, Sniper = SJF");
        int[,] types = { { 2, 0, 2 }, { 1, 0, 2 }, { 4, 3, 1 }, { 8, 1, 1 }, { 14, 3, 1 } };   // Scout, Swarm, Carrier, Tank, Boss: hp, crystals, speed
        foreach (EnemyPreset p in Enum.GetValues(typeof(EnemyPreset)))
        {
            var t = m.EnemyTypes[p]; int i = (int)p;
            Check(t.HP == types[i, 0] && t.Crystals == types[i, 1] && t.Speed == types[i, 2], "mission 1: " + p + " stats");
        }
        int[][] ranges = { new[] { 0, 1, 25, 26 }, new[] { 8, 12, 13, 14, 18 }, new[] { 4, 5, 21, 22 }, new[] { 23, 24, 36, 37 }, new[] { 18, 19, 20, 41 }, new[] { 33, 34, 35, 36, 37 }, new[] { 39, 40, 41, 45 } };
        Check(m.Pads.Count == 7, "mission 1: 7 pads");
        for (int i = 0; i < 7; i++) Check(m.Pads[i].Number == i + 1 && m.Pads[i].RangeTiles.SequenceEqual(ranges[i]), "mission 1: pad " + (i + 1) + " range tiles");
        Check(m.Stages.Count == 2 && m.Stages.All(s => s.Enemies.Count == 20), "mission 1: two stages of 20 enemies");
        var c1 = m.Stages[0].CountByType().ToDictionary(x => x.Key, x => x.Value);
        Check(c1[EnemyPreset.Scout] == 8 && c1[EnemyPreset.Swarm] == 6 && c1[EnemyPreset.Carrier] == 4 && c1[EnemyPreset.Tank] == 2 && !c1.ContainsKey(EnemyPreset.Boss), "mission 1: stage 1 = 8 Scouts, 6 Swarm, 4 Carriers, 2 Tanks");
        var s2 = m.Stages[1].Enemies;
        var boss = s2.Single(e => e.Type == EnemyPreset.Boss);
        Check(boss.Spawn == s2.Max(e => e.Spawn) && s2.Count(e => e.Spawn == boss.Spawn) == 1, "mission 1: stage 2 ends with one Boss");
        Check(s2.Where(e => e.Type == EnemyPreset.Tank).All(tk => s2.Any(e => e.Type != EnemyPreset.Tank && e.Type != EnemyPreset.Boss && e.Spawn > tk.Spawn && e.Spawn <= tk.Spawn + 6)), "mission 1: every stage 2 Tank is followed closely by small units");
        Check(s2.First().Type == EnemyPreset.Tank && s2.First().Spawn == 0, "mission 1: a Tank arrives first in stage 2");
        Check(m.Stages[1].Hint.Contains("heavy processes incoming"), "mission 1: stage 2 hint");
        Check(new HashSet<int>(m.Stages.SelectMany(s => s.Enemies).Select(e => e.Id)).Count == 40, "mission 1: 40 unique enemy ids");
        Check(m.Stages[0].AllowedTowers.SequenceEqual(new[] { F }) && m.Stages[1].AllowedTowers.SequenceEqual(new[] { F, S }), "mission 1: Stage 1 = Sentinel only, Stage 2 = Sentinel + Sniper");
        var look = m.Presentation;
        Check(look != null && look.CloudsOpenSeconds == 3 && look.DeployPitch == 90 && look.SecondsPerTurn == 0.5f && m.EnemyTypes[EnemyPreset.Scout].Scale == 1.35f && m.EnemyTypes[EnemyPreset.Tank].Scale == 1.5f && m.EnemyTypes[EnemyPreset.Boss].Scale == 1.7f && look.MinZoom == 0.4f && look.TowerLightStart >= look.CloudsOpenSeconds && look.IntroEnd > look.TitleStart, "mission 1: intro timings and top-down deployment camera");
        var badLook = Small(10, 10, new[] { Pad(1, 3) }, new[] { Type("Scout", 2, 2) }, new[] { E(1, "Scout", 0) });
        badLook.presentation = new MissionPresentationData { introCloudsOpenSeconds = 3, introCameraSeconds = 3, introStartZoom = 0.5f, introCloudCount = 20, deployCameraRotation = new float[] { 90, 0 } };
        var le = Catch(() => MissionValidator.Build(badLook));
        Check(le != null && le.Message.Contains("presentation.introStartZoom must be 1 to 10") && le.Message.Contains("deployCameraRotation must be [pitch, yaw, roll]"), "validator: presentation block is checked");
        Check(m.UnlockStage(F) == 0 && m.UnlockStage(S) == 1 && m.UnlockStage(SchedulingAlgorithm.SRTF) == -1, "mission 1: Sniper unlocks for Stage 2");
    }

    // One enemy per tower per turn, one tower per enemy per turn, exact damage, deterministic, records complete.
    static void RealMissionInvariants(MissionDefinition m)
    {
        var layouts = new[] { new[] { 2, 3, 4, 5 }, new[] { 1, 2, 3, 4 }, new[] { 4, 5, 6, 7 }, new[] { 1, 3, 5, 7 } };
        foreach (var pads in layouts)
            for (int mask = 0; mask < 16; mask += 5)
            {
                var place = pads.Select((p, i) => new TowerPlacement(p, (mask >> i & 1) == 1 ? S : F)).ToList();
                string label = string.Join(",", place.Select(p => p.Pad + p.Algorithm.ToString()).ToArray());
                for (int stage = 0; stage < 2; stage++)
                {
                    var sim = place.Any(p => !m.Allows(p.Algorithm, stage)) ? AllTowersOpen(m) : m;   // engine checks also cover Sniper on the Stage 1 workload
                    var r = MissionSimulator.RunStage(sim, stage, place, 10);
                    var damage = new Dictionary<int, int>();
                    foreach (var turn in r.Turns)
                    {
                        var shots = turn.Towers.Where(t => t.Target.HasValue).Select(t => t.Target.Value).ToList();
                        Check(shots.Distinct().Count() == shots.Count, "invariant " + label + ": one tower per enemy per turn (t" + turn.Turn + ")");
                        Check(turn.Towers.Count == place.Count && turn.Enemies.Count == 20, "invariant " + label + ": complete turn record");
                        foreach (var id in shots) { damage[id] = damage.ContainsKey(id) ? damage[id] + 1 : 1; }
                        foreach (var t in turn.Towers) Check(!t.Target.HasValue || !t.ReadyQueue.Contains(t.Target.Value), "invariant: target not in its own queue");
                        Check(turn.Enemies.Where(e => e.State == ProcessState.Running).Count() == shots.Count, "invariant: Running = shot this turn");
                        Check(turn.Enemies.All(e => e.HP >= 0), "invariant: HP never negative");
                    }
                    foreach (var e in r.Enemies)
                    {
                        int dealt = damage.ContainsKey(e.Id) ? damage[e.Id] : 0;
                        Check(e.Completed ? dealt == e.Burst : dealt < e.Burst, "invariant " + label + ": E" + e.Id + " got exactly its HP in damage when destroyed");
                        Check(e.Completed || e.Missed, "invariant: every enemy resolved");
                        Check(!e.Completed || (e.Waiting >= 0 && e.Response >= 0), "invariant: WT and RT non-negative");
                    }
                    Check(r.Towers.Sum(t => t.Completed) == r.CompletedCount, "invariant " + label + ": completions per tower = destroyed (missed excluded)");
                    Check(r.Towers.All(t => t.BusyTurns + t.IdleTurns == r.TotalTurns), "invariant: busy + idle = stage turns");
                    var again = MissionSimulator.RunStage(sim, stage, place, 10);
                    Check(Fingerprint(again) == Fingerprint(r), "invariant " + label + ": deterministic");
                }
            }
    }

    // Test-only copy of a mission where every tower type is allowed in every stage.
    static MissionDefinition AllTowersOpen(MissionDefinition m)
    {
        var all = m.TowerTypes.Select(t => t.Algorithm).ToList().AsReadOnly();
        return new MissionDefinition
        {
            Id = m.Id, Name = m.Name, Campaign = m.Campaign, Level = m.Level, Goal = m.Goal, RoadLength = m.RoadLength, Crystals = m.Crystals,
            CrystalsPerMiss = m.CrystalsPerMiss, TowerBudget = m.TowerBudget, PromotionThreshold = m.PromotionThreshold,
            TowerTypes = m.TowerTypes, EnemyTypes = m.EnemyTypes, Stars = m.Stars, Pads = m.Pads, Presentation = m.Presentation,
            Stages = m.Stages.Select(s => new MissionStage { Index = s.Index, Name = s.Name, Workload = s.Workload, Hint = s.Hint, AllowedTowers = all, Enemies = s.Enemies }).ToList().AsReadOnly()
        };
    }

    static string Fingerprint(StageResult r)
    {
        return string.Join(";", r.Turns.Select(t => t.Turn + ":" + string.Join(",", t.Towers.Select(x => x.Target + "/" + string.Join(".", x.ReadyQueue.Select(q => q.ToString()).ToArray())).ToArray())
            + "|" + string.Join(",", t.Enemies.Select(e => e.Tile + "/" + e.HP + "/" + e.State).ToArray()) + "|" + t.CrystalsLeft).ToArray());
    }

    // ------------------------------------------------------------------ 8. carry-over
    static void CompletedCountsCarryAcrossStages(MissionDefinition m)
    {
        var place = Place(2, F, 3, F, 4, F, 5, F);
        var run = MissionSimulator.RunMission(m, place, new TowerPlacement(2, S));
        Check(run.Stages.Count == 2 && !run.Defeated, "carry: both stages played");
        var s1 = run.Stages[0]; var s2 = run.Stages[1];
        Check(s2.Placements.Single(p => p.Pad == 2).Algorithm == S && s2.Placements.Count(p => p.Algorithm == S) == 1, "carry: the one change is applied in stage 2");
        foreach (var t in s2.Towers)
        {
            int before = s1.Tower(t.Pad).CompletedTotal;
            Check(t.CompletedTotal == before + t.Completed, "carry: pad " + t.Pad + " completed " + before + " + " + t.Completed);
            Check(s2.Turns[0].Towers.First(x => x.Pad == t.Pad).CompletedTotal >= before, "carry: stage 2 records start from stage 1's count (pad " + t.Pad + ")");
        }
        Check(s1.Tower(2).CompletedTotal > 0, "carry: the switched pad had completions to keep");
        Check(s2.CrystalsAtStart == s1.CrystalsLeft && run.TotalStolen == s1.CrystalsStolen + s2.CrystalsStolen, "carry: crystals carry over");
        Check(run.Stars == m.StarsFor(run.TotalStolen), "carry: stars from the whole mission");
        int promoted = s2.Turns.Last().Towers.Count(t => t.CompletedTotal >= m.PromotionThreshold);
        Check(promoted >= 1, "carry: at least one tower reaches the promotion threshold over two stages");
    }

    // ------------------------------------------------------------------ 9. Stage 2 = convoy: SJF beats FCFS
    // Reference placement pads 2, 3, 4, 5. Numbers are reported in the CHANGELOG handoff.
    public static readonly int[] ReferencePads = { 2, 3, 4, 5 };

    static void Stage2ConvoyLesson(MissionDefinition m)
    {
        var allF = ReferencePads.Select(p => new TowerPlacement(p, F)).ToList();
        var allS = ReferencePads.Select(p => new TowerPlacement(p, S)).ToList();
        var rf = MissionSimulator.RunStage(m, 1, allF, 10);
        var rs = MissionSimulator.RunStage(m, 1, allS, 10);
        var ones = ReferencePads.Select(p => MissionSimulator.RunStage(m, 1, ReferencePads.Select(q => new TowerPlacement(q, q == p ? S : F)).ToList(), 10)).ToList();
        int best = ones.Min(r => r.MissedCount);
        Check(rf.MissedCount == 3 && best == 1 && rs.MissedCount == 0, "convoy: missed all-FCFS 3 / best one switch 1 / all-SJF 0, got " + rf.MissedCount + " / " + best + " / " + rs.MissedCount);
        Check(ones[0].MissedCount == 1, "convoy: switching pad 2 (the busiest) to SJF is the best change");
        Check(rs.AverageWaiting < rf.AverageWaiting, "convoy: SJF lowers the average waiting time");
        // Stage 1 is bursty: over the 35 Sentinel-only placements best 0-1 missed, median 2, worst 4+.
        var s1 = Combinations(m.Pads.Select(p => p.Number).ToArray(), m.TowerBudget).Select(c => MissionSimulator.RunStage(m, 0, c.Select(p => new TowerPlacement(p, F)).ToList(), 10).MissedCount).OrderBy(x => x).ToList();
        Check(s1.Count == 35 && s1[0] <= 1 && s1[17] == 2 && s1[34] >= 4, "stage 1 balance: best " + s1[0] + " / median " + s1[17] + " / worst " + s1[34] + " (want 0-1 / 2 / 4+)");

        // Over every 4-pad placement: all-SJF never loses more than all-FCFS, and usually fewer.
        int better = 0, worse = 0, total = 0;
        var numbers = m.Pads.Select(p => p.Number).ToArray();
        for (int a = 0; a < numbers.Length; a++) for (int b = a + 1; b < numbers.Length; b++) for (int c = b + 1; c < numbers.Length; c++) for (int d = c + 1; d < numbers.Length; d++)
        {
            var pads = new[] { numbers[a], numbers[b], numbers[c], numbers[d] };
            int mf = MissionSimulator.RunStage(m, 1, pads.Select(p => new TowerPlacement(p, F)).ToList(), 10).MissedCount;
            int ms = MissionSimulator.RunStage(m, 1, pads.Select(p => new TowerPlacement(p, S)).ToList(), 10).MissedCount;
            total++; if (ms < mf) better++; if (ms > mf) worse++;
        }
        Check(total == 35 && worse == 0 && better >= 30, "convoy: all-SJF better in " + better + "/35 placements, worse in " + worse);
    }

    // ------------------------------------------------------------------ 10. towers allowed per stage
    static void StageTowerRules(MissionDefinition m)
    {
        // Stage 1: Sentinel only; the Sniper unlocks for the one change before Stage 2.
        Reject(() => MissionSimulator.ValidatePlacement(m, Place(2, F, 3, S)), "stage 1: Sniper is locked", "unlocks after Stage 1");
        Reject(() => MissionSimulator.RunStage(m, 0, Place(2, S), 10), "stage 1 run: Sniper is locked", "locked in Stage 1");
        Reject(() => MissionSimulator.RunMission(m, Place(2, S, 3, S, 4, S, 5, S)), "mission: all-Sniper start is not allowed", "unlocks after Stage 1");
        Check(MissionSimulator.ValidatePlacement(m, Place(2, S, 3, F), 1).Count == 2, "stage 2: Sniper allowed");
        var four = Place(2, F, 3, F, 4, F, 5, F);
        Reject(() => MissionSimulator.ApplyChange(m, four, 2, S, 0), "change into stage 1: Sniper still locked", "Stage 0 does not exist");

        // Validator: allowedTowers present, known, in towerTypes, no duplicates, never shrinks; every tower type used somewhere.
        var bad = Small(10, 10, new[] { Pad(1, 3) }, new[] { Type("Scout", 2, 2) }, new[] { E(1, "Scout", 0) }, new[] { E(2, "Scout", 0) }, new[] { E(3, "Scout", 0) });
        bad.stages[0].allowedTowers = new[] { "SJF", "SJF", "LIFO", "SRTF" };
        bad.stages[1].allowedTowers = new[] { "FCFS" };
        bad.stages[2].allowedTowers = null;
        var e = Catch(() => MissionValidator.Build(bad, "stages.json"));
        string[] mentions = { "stage 1: allowedTowers lists SJF twice", "unknown algorithm \"LIFO\"", "SRTF, which is not in towerTypes", "stage 2: allowedTowers must keep SJF", "stage 3: allowedTowers is missing" };
        Check(e != null, "validator rejects bad allowedTowers");
        foreach (var t in mentions) Check(e.Message.Contains(t), "validator message mentions '" + t + "': " + e.Message);
        var never = Small(10, 10, new[] { Pad(1, 3) }, new[] { Type("Scout", 2, 2) }, new[] { E(1, "Scout", 0) });
        never.stages[0].allowedTowers = new[] { "FCFS" };
        Check(Catch(() => MissionValidator.Build(never)).Message.Contains("Sniper (SJF) is not allowed in any stage"), "validator: a tower type no stage allows");

        // The design goal: with Stage 1 on Sentinels only, the one switch is what earns 3 stars.
        int none3 = 0, best3 = 0, total = 0, worse = 0;
        foreach (var pads in Combinations(m.Pads.Select(p => p.Number).ToArray(), m.TowerBudget))
        {
            var allF = pads.Select(p => new TowerPlacement(p, F)).ToList();
            int none = MissionSimulator.RunMission(m, allF).Stars, best = none;
            foreach (int p in pads) best = Math.Max(best, MissionSimulator.RunMission(m, allF, new TowerPlacement(p, S)).Stars);
            total++; if (none == 3) none3++; if (best == 3) best3++; if (best < none) worse++;
        }
        Check(total == 35 && none3 == 0 && best3 == 8 && worse == 0, "stage rule: 3 stars with no switch " + none3 + "/35, with the best single switch " + best3 + "/35 (expected 0 and 8)");
        AnalysisChecks(m);
    }

    // ------------------------------------------------------------------ 10b. analysis helpers (Phase 3B)
    static void AnalysisChecks(MissionDefinition m)
    {
        var four = Place(2, F, 3, F, 4, F, 5, F);
        var keep = MissionSimulator.RunMission(m, four);
        var sw = MissionSimulator.RunMission(m, four, new TowerPlacement(2, S));
        var same = MissionAnalysis.FairComparison(keep, keep);
        int done = keep.Stages.Sum(s => s.CompletedCount);
        Check(same.Count == done && same.WaitA == same.WaitB && same.TurnaroundA == same.TurnaroundB, "fair: a run against itself uses all its completed enemies");
        var fair = MissionAnalysis.FairComparison(keep, sw);
        var ka = keep.Stages.SelectMany(s => s.Enemies).Where(e => e.Completed).Select(e => e.Id);
        var kb = sw.Stages.SelectMany(s => s.Enemies).Where(e => e.Completed).Select(e => e.Id);
        Check(fair.Count == ka.Intersect(kb).Count() && fair.Count > 0, "fair: only enemies destroyed in both runs (" + fair.Count + ")");
        Check(MissionAnalysis.Missed(sw) < MissionAnalysis.Missed(keep), "what if: switching pad 2 to SJF misses fewer (" + MissionAnalysis.Missed(sw) + " < " + MissionAnalysis.Missed(keep) + ")");
        var st2 = MissionSimulator.RunStage(m, 1, four, 10);
        var hints = MissionAnalysis.Hints(m, st2);
        Check(hints.Any(h => h.StartsWith("Convoy effect: at t=") && h.Contains("Sentinel-")), "hints: the Stage 2 convoy is detected under FCFS: " + string.Join(" | ", hints.ToArray()));
        foreach (var t in keep.Stages[0].Towers)
        {
            var sv = MissionAnalysis.ServedWaiting(keep.Stages[0], t.Pad);
            Check(sv.HasValue == (t.Completed > 0), "served WT exists exactly for towers that completed something (pad " + t.Pad + ")");
        }
        var idleStage = MissionSimulator.RunStage(m, 0, Place(1, F, 6, F, 7, F, 2, F), 10);
        Check(MissionAnalysis.Hints(m, idleStage).Count > 0, "hints: always at least one line");
    }

    static IEnumerable<int[]> Combinations(int[] items, int k)
    {
        if (k == 0) { yield return new int[0]; yield break; }
        for (int i = 0; i <= items.Length - k; i++)
            foreach (var rest in Combinations(items.Skip(i + 1).ToArray(), k - 1))
                yield return new[] { items[i] }.Concat(rest).ToArray();
    }

#if UNITY_5_3_OR_NEWER
    // ------------------------------------------------------------------ 11. level map file (Phase 2A)
    // The level JSON and the mission agree, the stored range tiles follow the agreed rule
    // (nearest 4 road tiles + ties, at most 5), and every model the map needs is in the art library.
    static void LevelMatchesMission(MissionDefinition m)
    {
        var level = LevelLoader.FromAssetsFile(LevelLoader.Level1Path);
        LevelLoader.CheckAgainst(level, m);
        Check(level.road.length == 46 && level.platforms.Length == 7 && level.level.id == "level1_power_on", "level: 46 road tiles, 7 platforms");
        foreach (var p in level.platforms)
        {
            var ranked = level.road.waypoints.Select(w => new { w.i, d = Math.Round(Math.Sqrt((w.x - p.position[0]) * (w.x - p.position[0]) + (w.z - p.position[2]) * (w.z - p.position[2])), 6) })
                .OrderBy(x => x.d).ThenBy(x => x.i).ToList();
            var picked = ranked.Take(4).ToList();
            var ties = ranked.Skip(4).Where(x => x.d == picked[3].d).ToList();
            if (picked.Count + ties.Count <= 5) picked.AddRange(ties);
            Check(picked.Select(x => x.i).OrderBy(i => i).SequenceEqual(m.Pad(p.spot).RangeTiles), "level: pad " + p.spot + " range tiles follow the nearest-tiles rule");
        }
        var art = KernelSiegeArt.Load();
        var names = level.road.waypoints.Select(w => w.piece).Concat(level.platforms.Select(p => p.rock))
            .Concat(level.ground.Select(g => g.model)).Concat(level.island_edges.Select(g => g.model))
            .Concat(level.decorations.Select(g => g.model)).Concat(level.background.items.Select(g => g.model)).Distinct().ToList();
        foreach (var n in names) Check(art.MapModel(n) != null, "level: model " + n + " is in the art library");
        Check(art.SkyTexture != null && art.FogTexture != null && art.Mission1 != null && art.Level1 != null && art.DataVault != null && art.SpawnPortal != null, "level: sky, fog, data files, vault and gate in the art library");
        Check(MissionLoader.FromJson(art.Mission1.text).Id == m.Id && LevelLoader.FromJson(art.Level1.text).road.length == 46, "level: the art library's data files load");
        Check(Catch(() => LevelLoader.FromJson("{\"format\":\"kernel-siege-level/2\"}", "x.json")).Message.Contains("road.waypoints"), "level: missing road is reported");
    }
#endif
}
