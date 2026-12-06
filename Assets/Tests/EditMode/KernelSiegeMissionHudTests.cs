using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;

// Phase 4: the stage HUD reads everything from the simulation records (MissionHud). These tests check that
// every number it shows equals the records or the end-of-stage metrics, and that the toasts follow the
// mission file's thresholds. Called from KernelSiegeMissionTests.Run. Pure C#.
public static class KernelSiegeMissionHudTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: hud " + label); }

    const SchedulingAlgorithm F = SchedulingAlgorithm.FCFS, S = SchedulingAlgorithm.SJF;

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        HandChecked();
        Thresholds(real);
        var pads = real.Pads.Select(p => p.Number).ToArray();
        var layouts = new[]
        {
            new[] { pads[0], pads[2], pads[4], pads[6] },
            new[] { pads[1], pads[3], pads[5], pads[6] },
            new[] { pads[0], pads[1], pads[2], pads[3] },
            new[] { pads[3] },
        };
        foreach (var c in layouts)
            for (int stage = 0; stage < real.Stages.Count; stage++)
                foreach (var alg in stage == 0 ? new[] { F } : new[] { F, S })
                {
                    var place = c.Select((p, i) => new TowerPlacement(p, i == 0 ? alg : F)).ToList();
                    var s = MissionSimulator.RunStage(real, stage, place, real.Crystals);
                    AgreesWithRecords(real, s, "stage " + (stage + 1) + " pads " + string.Join(",", c) + " " + alg);
                }
        return assertions;
    }

    static MissionPresentation Look(int idle, int starve, int convoyHp, int convoyWait)
    {
        return new MissionPresentation { SecondsPerTurn = 0.5f, MinZoom = 0.4f, IdleTurns = idle, StarveTurns = starve, ConvoyMinHp = convoyHp, ConvoyMinWaiting = convoyWait, IdleUtilization = 0.3f, ToastSeconds = 3 };
    }

    static MissionDefinition With(MissionDefinition m, MissionPresentation look, int? promotion = null)
    {
        return new MissionDefinition
        {
            Id = m.Id, Name = m.Name, Campaign = m.Campaign, Level = m.Level, Goal = m.Goal, RoadLength = m.RoadLength, Crystals = m.Crystals,
            CrystalsPerMiss = m.CrystalsPerMiss, TowerBudget = m.TowerBudget, PromotionThreshold = promotion ?? m.PromotionThreshold,
            TowerTypes = m.TowerTypes, EnemyTypes = m.EnemyTypes, Stars = m.Stars, Pads = m.Pads, Stages = m.Stages, Presentation = look
        };
    }

    static MissionDefinition Small()
    {
        // road of 12 tiles, one pad covering tiles 3..6, Tank (6 HP) first, then two Scouts (2 HP) right behind it
        var f = new MissionFile
        {
            format = MissionValidator.Format, id = "hud", name = "Hud", roadLength = 12, crystals = 10, crystalsPerMiss = 1, towerBudget = 2, promotionThreshold = 2,
            towerTypes = new[] { new MissionTowerTypeData { name = "Sentinel", algorithm = "FCFS" }, new MissionTowerTypeData { name = "Sniper", algorithm = "SJF" } },
            enemyTypes = new[] { new MissionEnemyTypeData { type = "Tank", hp = 6, crystals = 0, speed = 1 }, new MissionEnemyTypeData { type = "Scout", hp = 2, crystals = 0, speed = 1 } },
            stars = new[] { new MissionStarData { maxStolen = 1, stars = 3 }, new MissionStarData { maxStolen = 4, stars = 2 }, new MissionStarData { maxStolen = 9, stars = 1 } },
            pads = new[] { new MissionPadData { pad = 1, rangeTiles = new[] { 3, 4, 5, 6 } }, new MissionPadData { pad = 2, rangeTiles = new[] { 9, 10 } } },
            stages = new[] { new MissionStageData { name = "Stage 1", allowedTowers = new[] { "FCFS", "SJF" }, enemies = new[]
            {
                new MissionEnemyData { id = 1, type = "Tank", spawn = 0 }, new MissionEnemyData { id = 2, type = "Scout", spawn = 1 }, new MissionEnemyData { id = 3, type = "Scout", spawn = 2 },
            } } }
        };
        return MissionValidator.Build(f);
    }

    // A small stage worked out by hand from the records.
    static void HandChecked()
    {
        var m = With(Small(), Look(3, 2, 4, 2), 2);
        var s = MissionSimulator.RunStage(m, 0, new List<TowerPlacement> { new TowerPlacement(1, F), new TowerPlacement(2, F) }, m.Crystals);
        var hud = new MissionHud(m, s);
        Check(hud.Pads.SequenceEqual(new[] { 1, 2 }) && hud.TurnCount == s.Turns.Count, "hand: pads and turns");
        Check(hud.EnemiesLeft(0, false) == 3 && hud.EnemiesLeft(s.Turns.Count - 1, true) == s.Enemies.Count(e => !e.Completed && !e.Missed), "hand: enemies left at start and end");
        var next = hud.ArrivingNext(0, 5);
        Check(next.Select(e => e.Id).SequenceEqual(s.Enemies.Where(e => e.Arrival > s.Turns[0].Turn).OrderBy(e => e.Arrival).Select(e => e.Id)), "hand: arriving next by spawn turn");
        // the Tank is shot first by the FCFS tower while both Scouts wait behind it: a convoy (Tank burst 6 >= 4, two Scouts 2*2 <= 6)
        int convoyTurn = -1;
        for (int k = 0; k < s.Turns.Count && convoyTurn < 0; k++)
        {
            var t = s.Turns[k].Towers.First(x => x.Pad == 1);
            if (t.Target == 1 && t.ReadyQueue.Count(id => id != 1) >= 2) convoyTurn = k;
        }
        Check(convoyTurn >= 0, "hand: the Tank blocks both Scouts at pad 1");
        var convoy = hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Convoy).ToList();
        Check(convoy.Count == 1 && convoy[0].Turn == convoyTurn && convoy[0].Pad == 1 && convoy[0].EnemyId == 1 && convoy[0].Text.Contains("E1") && convoy[0].Text.Contains("Sentinel-1"), "hand: one convoy toast when it starts: " + string.Join(" | ", convoy));
        var q = hud.Queue(1, convoyTurn);
        Check(q[0].Section == MissionHud.Section.Running && q[0].Enemy.Id == 1 && q[0].Enemy.State == ProcessState.Running, "hand: queue panel shows the running Tank first");
        var ready = q.Where(r => r.Section == MissionHud.Section.Ready).Select(r => r.Enemy.Id).ToList();
        Check(ready.SequenceEqual(s.Turns[convoyTurn].Towers.First(x => x.Pad == 1).ReadyQueue), "hand: ready rows in the recorded algorithm order");
        Check(q.Where(r => r.Section == MissionHud.Section.Ready).All(r => r.Enemy.State == ProcessState.Ready), "hand: waiting rows are Ready");
        // the Scouts wait 2 turns in a row -> starving toast (threshold 2 here)
        Check(hud.Toasts.Any(x => x.Kind == MissionHud.ToastKind.Starving), "hand: starving toast with threshold 2");
        // pad 2 has nothing to do at the start -> idle toast after 3 idle turns
        var idle = hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Idle && x.Pad == 2).ToList();
        Check(idle.Count >= 1 && idle[0].Turn == 2, "hand: pad 2 idle toast after 3 idle turns (t index 2): " + string.Join(" | ", idle));
        // promotion threshold 2: pad 1 completes its second process, the 3D tower (and the toast) promote the next turn
        int second = -1, done = 0;
        for (int k = 0; k < s.Turns.Count; k++) { done += s.Turns[k].Events.Count(e => e.Kind == MissionEventKind.Destroyed && e.Pad == 1); if (done >= 2 && second < 0) second = k; }
        var promo = hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Promotion && x.Pad == 1).ToList();
        if (second >= 0 && second + 1 < s.Turns.Count)
        {
            Check(promo.Count == 1 && promo[0].Turn == second + 1, "hand: promotion toast the turn after the 2nd completion");
            Check(hud.Tier(1, second) == 1 && hud.Tier(1, second + 1) == 2 && hud.Card(1, second + 1).Promoted, "hand: tier rises the turn after");
        }
        else Check(promo.Count == 0, "hand: no promotion toast without a later turn");
        // hover: HP left / burst and waiting so far
        var tank = hud.Enemy(1, convoyTurn);
        var rec = s.Turns[convoyTurn].Enemies.First(e => e.Id == 1);
        Check(tank.Type == EnemyPreset.Tank && tank.Burst == 6 && tank.Hp == rec.HP && tank.Priority == 0 && tank.State == ProcessState.Running, "hand: hover info of the Tank");
        Check(MissionHud.OrderKey(F, tank) == "arrived t=" + tank.Arrival && MissionHud.OrderKey(S, tank) == "burst 6" && MissionHud.StateLabel(ProcessState.NotArrived) == "Not arrived", "hand: labels");
    }

    // Thresholds come from the mission file (real values, and a changed copy).
    static void Thresholds(MissionDefinition real)
    {
        var look = real.Presentation;
        Check(look.IdleTurns == 8 && look.ToastSeconds == 3.5f && look.StarveTurns == 5 && look.ConvoyMinHp == 4 && look.ConvoyMinWaiting == 2, "mission 1: HUD thresholds from the file");
        var place = real.Pads.Take(4).Select(p => new TowerPlacement(p.Number, F)).ToList();
        var s = MissionSimulator.RunStage(real, 1, place, real.Crystals);
        var a = new MissionHud(real, s);
        Check(a.IdleTurns == 8 && a.StarveTurns == 5, "hud uses the file's thresholds");
        var b = new MissionHud(With(real, Look(3, 2, 4, 2)), s);
        Check(b.Toasts.Count(x => x.Kind == MissionHud.ToastKind.Idle) >= a.Toasts.Count(x => x.Kind == MissionHud.ToastKind.Idle) &&
              b.Toasts.Count(x => x.Kind == MissionHud.ToastKind.Starving) >= a.Toasts.Count(x => x.Kind == MissionHud.ToastKind.Starving), "lower thresholds give at least as many toasts");
        var c = new MissionHud(With(real, Look(100, 100, 30, 20)), s);
        Check(!c.Toasts.Any(x => x.Kind == MissionHud.ToastKind.Idle || x.Kind == MissionHud.ToastKind.Starving || x.Kind == MissionHud.ToastKind.Convoy), "very high thresholds: no convoy/starving/idle toasts");
    }

    // Every HUD number equals the records (turn by turn) and, at the end, the stage metrics.
    static void AgreesWithRecords(MissionDefinition m, StageResult s, string label)
    {
        var hud = new MissionHud(m, s);
        int n = s.Turns.Count, last = n - 1;
        Check(n > 0, label + ": turns");
        for (int k = 0; k < n; k++)
        {
            var turn = s.Turns[k];
            int left = hud.EnemiesLeft(k, false);
            Check(hud.LeftByType(k, false).Sum(c => c.Left) == left && hud.LeftByType(k, false).Sum(c => c.Total) == s.Enemies.Count, label + ": per-type counts add up at t" + k);
            Check(left == s.Enemies.Count - turn.Enemies.Count(e => e.State == ProcessState.Terminated || e.State == ProcessState.Missed), label + ": enemies left = not Terminated/Missed at t" + k);
            var next = hud.ArrivingNext(k, 6);
            Check(next.All(e => turn.Enemies.First(x => x.Id == e.Id).State == ProcessState.NotArrived), label + ": arriving next not arrived at t" + k);
            for (int i = 1; i < next.Count; i++) Check(next[i - 1].Arrival <= next[i].Arrival, label + ": arriving next sorted by spawn turn");
            foreach (var tt in turn.Towers)
            {
                var card = hud.Card(tt.Pad, k);
                Check(card.Target == tt.Target && card.QueueLength == tt.ReadyQueue.Count && card.CompletedTotal == tt.CompletedTotal && card.Threshold == m.PromotionThreshold, label + ": card = records at t" + k);
                Check(card.BusyTurns == s.Turns.Take(k + 1).Count(t => t.Towers.First(x => x.Pad == tt.Pad).Target.HasValue) && card.TurnsSoFar == k + 1, label + ": busy so far at t" + k);
                Check(hud.GanttCell(tt.Pad, k) == (tt.Target ?? 0), label + ": Gantt cell at t" + k);
                var q = hud.Queue(tt.Pad, k, 3, 4);
                Check(q.Count(r => r.Section == MissionHud.Section.Running) == (tt.Target.HasValue ? 1 : 0) && (!tt.Target.HasValue || q[0].Enemy.Id == tt.Target.Value), label + ": running row");
                Check(q.Where(r => r.Section == MissionHud.Section.Ready).Select(r => r.Enemy.Id).SequenceEqual(tt.ReadyQueue), label + ": ready rows in algorithm order");
                int first = m.Pad(tt.Pad).RangeTiles[0];
                Check(q.Where(r => r.Section == MissionHud.Section.Coming).All(r => r.Enemy.State == ProcessState.New && r.Enemy.Tile < first), label + ": coming rows are New, before the range");
                Check(q.Where(r => r.Section == MissionHud.Section.Done).All(r => r.Enemy.State == ProcessState.Terminated || r.Enemy.State == ProcessState.Missed), label + ": done rows are Terminated or Missed");
                foreach (var r in q) Check(r.Enemy.State == turn.Enemies.First(e => e.Id == r.Enemy.Id).State && r.Enemy.Hp == turn.Enemies.First(e => e.Id == r.Enemy.Id).HP, label + ": row state and HP = records");
            }
        }
        Check(hud.EnemiesLeft(last, true) == s.Enemies.Count(e => !e.Completed && !e.Missed), label + ": enemies left at the end");
        foreach (var tm in s.Towers)
        {
            var card = hud.Card(tm.Pad, last);
            Check(card.BusyTurns == tm.BusyTurns && Math.Abs(card.Utilization - tm.Utilization) < 1e-9 && card.CompletedTotal == tm.CompletedTotal, label + ": final card = tower metrics (pad " + tm.Pad + ")");
            Check(Enumerable.Range(0, n).Count(t => hud.GanttCell(tm.Pad, t) == 0) == tm.IdleTurns, label + ": idle Gantt blocks = idle turns");
        }
        // waiting so far reaches the recorded WT on the completion turn
        foreach (var e in s.Enemies.Where(e => e.Completed))
        {
            int k = s.Turns.FindIndex(t => t.Turn == e.CompletionTime.Value - 1);
            Check(k >= 0 && hud.Enemy(e.Id, k).Waited == e.Waiting.Value, label + ": E" + e.Id + " waited so far = WT at completion (" + (k >= 0 ? hud.Enemy(e.Id, k).Waited : -1) + " vs " + e.Waiting + ")");
        }
        // toasts: ordered, one per migration event, and the same convoy/starvation verdict as the analysis
        for (int i = 1; i < hud.Toasts.Count; i++) Check(hud.Toasts[i - 1].Turn <= hud.Toasts[i].Turn, label + ": toasts in turn order");
        var migrations = s.Turns.SelectMany((t, k) => t.Events.Where(e => e.Kind == MissionEventKind.Migrated).Select(e => k + ":" + e.EnemyId + ":" + e.FromPad + ">" + e.Pad)).ToList();
        var mt = hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Migration).Select(x => x.Turn + ":" + x.EnemyId + ":" + x.FromPad + ">" + x.Pad).ToList();
        Check(migrations.SequenceEqual(mt), label + ": one migration toast per Migrated event");
        var hints = MissionAnalysis.Hints(m, s);
        Check(hints.Any(h => h.StartsWith("Convoy")) == hud.Toasts.Any(x => x.Kind == MissionHud.ToastKind.Convoy), label + ": convoy toast iff the analysis finds a convoy");
        Check(hints.Any(h => h.StartsWith("Starvation")) == hud.Toasts.Any(x => x.Kind == MissionHud.ToastKind.Starving), label + ": starving toast iff the analysis finds starvation");
        foreach (var x in hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Idle))
            Check(Enumerable.Range(x.Turn - hud.IdleTurns + 1, hud.IdleTurns).All(t => t >= 0 && hud.GanttCell(x.Pad, t) == 0), label + ": idle toast after " + hud.IdleTurns + " idle turns");
        var stageHint = m.Stages[s.StageIndex].Hint;
        Check(hud.Toasts.Count(x => x.Kind == MissionHud.ToastKind.Stage) == (string.IsNullOrWhiteSpace(stageHint) ? 0 : 1) && hud.Toasts.Where(x => x.Kind == MissionHud.ToastKind.Stage).All(x => x.Turn == 0 && x.Text == stageHint), label + ": the stage hint opens the stage");
        Check(hud.ToastsBetween(-1, last).Count() == hud.Toasts.Count && !hud.ToastsBetween(last, last).Any(), label + ": toasts between turns");
    }
}
