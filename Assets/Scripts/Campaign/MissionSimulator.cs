using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // Defense Campaign simulation: several CPUs (towers) on fixed pads, processes (enemies) walking a road.
    // Pure C#, deterministic: fixed loops in pad / id order, integer time, no randomness, no Unity.
    //
    // One turn t:
    //  1. Enemies whose spawn turn is t appear on tile 0.
    //  2. Range: an enemy is in a pad's range when it stands on one of the pad's range tiles OR passed over
    //     one during its last move (tiles FromTile+1 .. Tile), so fast enemies cannot skip a range.
    //  3. Locks first (non-preemptive): a tower keeps its locked target while that target is alive and in its
    //     range; otherwise the lock is released ("left range" event when the target is still alive).
    //  4. Free towers in pad order: ready queue = alive enemies in range not already targeted this turn;
    //     pick with SchedulerEngine.Compare (FCFS earliest spawn, SJF smallest total HP; ties spawn, id).
    //  5. Each tower deals exactly 1 damage to its target. HP 0 = destroyed: CT = t + 1, completed by that tower.
    //  6. Survivors move `speed` tiles. Reaching tile >= RoadLength = the Crystal Tower: steal CrystalsPerMiss,
    //     removed, MISSED (no CT, not in averages, not counted for promotion). 0 crystals = defeat, stop at once.
    public static class MissionSimulator
    {
        // ------------------------------------------------------------------ placement rules
        // stageIndex: the stage these towers will play (each stage lists the tower types it allows).
        public static List<TowerPlacement> ValidatePlacement(MissionDefinition m, IEnumerable<TowerPlacement> placements, int stageIndex = 0)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (placements == null) throw new ArgumentException("No tower placement given.");
            var list = new List<TowerPlacement>();
            foreach (var p in placements)
            {
                if (p == null) throw new ArgumentException("A tower placement is empty.");
                if (m.Pad(p.Pad) == null) throw new ArgumentException("Pad " + p.Pad + " does not exist in mission " + m.Id + ".");
                if (list.Any(x => x.Pad == p.Pad)) throw new ArgumentException("Pad " + p.Pad + " has two towers.");
                if (!m.Allows(p.Algorithm)) throw new ArgumentException("Tower type " + p.Algorithm + " is not available in this mission.");
                CheckUnlocked(m, p.Algorithm, stageIndex);
                list.Add(new TowerPlacement(p.Pad, p.Algorithm));
            }
            if (list.Count < 1) throw new ArgumentException("Place at least one tower.");
            if (list.Count > m.TowerBudget) throw new ArgumentException("At most " + m.TowerBudget + " towers (found " + list.Count + ").");
            list.Sort((a, b) => a.Pad.CompareTo(b.Pad));
            return list;
        }

        static void CheckUnlocked(MissionDefinition m, SchedulingAlgorithm a, int stageIndex)
        {
            if (stageIndex < 0 || stageIndex >= m.Stages.Count) throw new ArgumentException("Stage " + (stageIndex + 1) + " does not exist.");
            if (m.Allows(a, stageIndex)) return;
            int unlock = m.UnlockStage(a);
            string name = m.TowerType(a).Name + " (" + a + ")";
            throw new ArgumentException(unlock > stageIndex ? name + " is locked in " + m.Stages[stageIndex].Name + ": it unlocks after Stage " + unlock + "."
                                                            : name + " cannot be used in " + m.Stages[stageIndex].Name + ".");
        }

        // Between stages (before stage stageIndex): the same pads, and at most ONE tower changes its algorithm.
        public static void ValidateChange(MissionDefinition m, IEnumerable<TowerPlacement> before, IEnumerable<TowerPlacement> after, int stageIndex = 1)
        {
            var a = ValidatePlacement(m, before, stageIndex - 1);
            var b = ValidatePlacement(m, after, stageIndex);
            if (a.Count != b.Count || a.Where((p, i) => p.Pad != b[i].Pad).Any())
                throw new ArgumentException("Between stages the towers stay on their pads: only one tower's algorithm may change.");
            int changed = a.Where((p, i) => p.Algorithm != b[i].Algorithm).Count();
            if (changed > 1) throw new ArgumentException("Only ONE tower may change its algorithm between stages (found " + changed + ").");
        }

        // The one allowed change: pad 0 = keep all towers as they are.
        public static List<TowerPlacement> ApplyChange(MissionDefinition m, IEnumerable<TowerPlacement> before, int pad, SchedulingAlgorithm algorithm, int stageIndex = 1)
        {
            var list = ValidatePlacement(m, before, stageIndex - 1);
            if (pad == 0) return list;
            var t = list.Find(x => x.Pad == pad);
            if (t == null) throw new ArgumentException("There is no tower on pad " + pad + " to change.");
            if (!m.Allows(algorithm)) throw new ArgumentException("Tower type " + algorithm + " is not available in this mission.");
            CheckUnlocked(m, algorithm, stageIndex);
            t.Algorithm = algorithm;
            return list;
        }

        // ------------------------------------------------------------------ whole mission
        // changes[i] is applied before stage i + 1 (pad 0 = keep all). Missing changes = keep all.
        public static MissionResult RunMission(MissionDefinition m, IEnumerable<TowerPlacement> firstStage, params TowerPlacement[] changes)
        {
            var placements = ValidatePlacement(m, firstStage);
            var result = new MissionResult { CrystalsStart = m.Crystals };
            int crystals = m.Crystals;
            var completed = new Dictionary<int, int>();
            for (int s = 0; s < m.Stages.Count; s++)
            {
                if (s > 0)
                {
                    var change = changes != null && s - 1 < changes.Length ? changes[s - 1] : null;
                    var next = change == null ? ValidatePlacement(m, placements, s) : ApplyChange(m, placements, change.Pad, change.Algorithm, s);
                    ValidateChange(m, placements, next, s);
                    placements = next;
                }
                var stage = RunStage(m, s, placements, crystals, completed);
                result.Stages.Add(stage);
                crystals = stage.CrystalsLeft;
                foreach (var t in stage.Towers) completed[t.Pad] = t.CompletedTotal;   // carried per pad
                if (stage.Defeated) { result.Defeated = true; break; }
            }
            result.CrystalsLeft = crystals;
            result.TotalStolen = m.Crystals - crystals;
            result.Stars = result.Defeated ? 0 : m.StarsFor(result.TotalStolen);
            return result;
        }

        // ------------------------------------------------------------------ one stage
        sealed class Live
        {
            public MissionEnemy E; public ProcessData P;
            public bool Spawned, Done, SpawnedNow;
            public int Tile = -1, From = -1, HP;
            public EnemyMetrics M;
            public int LastPad;
            public bool Alive { get { return Spawned && !Done; } }
        }

        sealed class Cpu
        {
            public TowerPlacement Place; public MissionPad Pad;
            public int? Lock, LastTarget;
            public TowerMetrics M; public long QueueSum;
        }

        public static StageResult RunStage(MissionDefinition m, int stageIndex, IEnumerable<TowerPlacement> placements, int crystalsAtStart, IReadOnlyDictionary<int, int> completedBefore = null)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (stageIndex < 0 || stageIndex >= m.Stages.Count) throw new ArgumentException("Stage " + (stageIndex + 1) + " does not exist.");
            if (crystalsAtStart < 1 || crystalsAtStart > m.Crystals) throw new ArgumentException("Crystals at the start of a stage must be 1 to " + m.Crystals + ".");
            var stage = m.Stages[stageIndex];
            var towers = ValidatePlacement(m, placements, stageIndex);

            var result = new StageResult { StageIndex = stageIndex, StageName = stage.Name, CrystalsAtStart = crystalsAtStart };
            foreach (var p in towers) result.Placements.Add(new TowerPlacement(p.Pad, p.Algorithm));

            var live = new List<Live>();
            foreach (var e in stage.Enemies)
            {
                var metrics = new EnemyMetrics { Id = e.Id, Type = e.Type, Arrival = e.Spawn, Burst = e.HP, Crystals = e.Crystals, Speed = e.Speed };
                live.Add(new Live { E = e, P = e.Process, HP = e.HP, M = metrics });
                result.Enemies.Add(metrics);
            }
            var byId = live.ToDictionary(x => x.E.Id);
            var cpus = new List<Cpu>();
            foreach (var p in towers)
            {
                int before = 0;
                if (completedBefore != null) completedBefore.TryGetValue(p.Pad, out before);
                var tm = new TowerMetrics { Pad = p.Pad, Algorithm = p.Algorithm, CompletedTotal = before };
                cpus.Add(new Cpu { Place = p, Pad = m.Pad(p.Pad), M = tm });
                result.Towers.Add(tm);
            }

            int crystals = crystalsAtStart, open = live.Count;
            int lastSpawn = live.Max(x => x.E.Spawn);
            int limit = lastSpawn + m.RoadLength + 2;   // every enemy moves >= 1 tile per turn
            bool defeat = false;
            for (int t = 0; open > 0 && !defeat; t++)
            {
                if (t > limit) throw new InvalidOperationException("Mission simulation did not finish (internal error).");
                var turn = new MissionTurn { Turn = t };

                // 1. spawn
                foreach (var x in live)
                {
                    x.SpawnedNow = false;
                    if (!x.Spawned && x.E.Spawn == t)
                    {
                        x.Spawned = true; x.SpawnedNow = true; x.Tile = 0; x.From = 0;
                        turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Arrived, EnemyId = x.E.Id });
                    }
                }

                // 3. locks first
                var target = new Dictionary<Cpu, Live>();
                var keptLock = new HashSet<Cpu>();
                var claimed = new HashSet<int>();
                foreach (var c in cpus)
                {
                    if (!c.Lock.HasValue) continue;
                    var x = byId[c.Lock.Value];
                    if (x.Alive && InRange(x, c.Pad)) { target[c] = x; keptLock.Add(c); claimed.Add(x.E.Id); }
                    else
                    {
                        if (x.Alive) { turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.LeftRange, EnemyId = x.E.Id, Pad = c.Place.Pad }); c.M.LeftRangeReleases++; }
                        c.Lock = null;
                    }
                }
                var lockClaims = new HashSet<int>(claimed);

                // 4. free towers pick in pad order; ready queues
                var queues = new Dictionary<Cpu, List<Live>>();
                foreach (var c in cpus)
                {
                    List<Live> queue;
                    if (keptLock.Contains(c))
                        queue = live.Where(x => x.Alive && InRange(x, c.Pad) && x != target[c] && !lockClaims.Contains(x.E.Id)).ToList();
                    else
                    {
                        var candidates = live.Where(x => x.Alive && InRange(x, c.Pad) && !claimed.Contains(x.E.Id)).ToList();
                        Live best = null;
                        foreach (var x in candidates)
                            if (best == null || SchedulerEngine.Compare(x.P, x.HP, best.P, best.HP, c.Place.Algorithm) < 0) best = x;
                        if (best != null)
                        {
                            target[c] = best; claimed.Add(best.E.Id); c.Lock = best.E.Id;
                            turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Dispatched, EnemyId = best.E.Id, Pad = c.Place.Pad });
                        }
                        queue = candidates.Where(x => x != best).ToList();
                    }
                    var alg = c.Place.Algorithm;
                    queue.Sort((a, b) => SchedulerEngine.Compare(a.P, a.HP, b.P, b.HP, alg));
                    queues[c] = queue;
                }

                // states during the turn (before damage changes anything)
                var inAnyRange = new HashSet<int>();
                foreach (var x in live) if (x.Alive && cpus.Any(c => InRange(x, c.Pad))) inAnyRange.Add(x.E.Id);

                // 5. damage, in pad order
                foreach (var c in cpus)
                {
                    Live x;
                    int qn = queues[c].Count;
                    c.QueueSum += qn; c.M.MaxQueue = Math.Max(c.M.MaxQueue, qn);
                    if (!target.TryGetValue(c, out x)) { c.M.IdleTurns++; continue; }
                    int pad = c.Place.Pad;
                    c.M.BusyTurns++;
                    if (c.LastTarget.HasValue && c.LastTarget.Value != x.E.Id) c.M.TargetSwitches++;
                    c.LastTarget = x.E.Id;
                    x.HP -= GameRules.DamagePerTurn;
                    if (!x.M.FirstHit.HasValue) x.M.FirstHit = t;
                    if (!x.M.TowersHit.Contains(pad)) x.M.TowersHit.Add(pad);
                    if (x.LastPad != 0 && x.LastPad != pad)
                    {
                        x.M.Migrations++;
                        turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Migrated, EnemyId = x.E.Id, Pad = pad, FromPad = x.LastPad });
                    }
                    x.LastPad = pad;
                    if (x.HP <= 0)
                    {
                        x.HP = 0; x.Done = true; open--;
                        x.M.CompletionTime = t + 1; x.M.KilledBy = pad;
                        c.M.Completed++; c.M.CompletedTotal++; c.Lock = null;
                        turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Destroyed, EnemyId = x.E.Id, Pad = pad });
                    }
                }

                // tower records
                foreach (var c in cpus)
                {
                    Live x; target.TryGetValue(c, out x);
                    var tt = new TowerTurn { Pad = c.Place.Pad, Algorithm = c.Place.Algorithm, Target = x == null ? (int?)null : x.E.Id, LockKept = keptLock.Contains(c), CompletedTotal = c.M.CompletedTotal };
                    foreach (var q in queues[c]) tt.ReadyQueue.Add(q.E.Id);
                    turn.Towers.Add(tt);
                }

                // enemy records (state during the turn, HP after the shot); then 6. move
                var running = new HashSet<int>(target.Values.Select(x => x.E.Id));
                foreach (var x in live)
                {
                    var et = new EnemyTurn { Id = x.E.Id, Tile = x.Tile, FromTile = x.From, HP = x.HP };
                    bool wasAlive = x.Spawned && (!x.Done || running.Contains(x.E.Id));
                    if (!x.Spawned) et.State = ProcessState.NotArrived;
                    else if (running.Contains(x.E.Id)) et.State = ProcessState.Running;
                    else if (!wasAlive) et.State = x.M.Missed ? ProcessState.Missed : ProcessState.Terminated;
                    else et.State = inAnyRange.Contains(x.E.Id) ? ProcessState.Ready : ProcessState.New;
                    et.NextTile = x.Tile;
                    turn.Enemies.Add(et);
                }
                foreach (var x in live)
                {
                    if (!x.Alive) continue;
                    x.From = x.Tile; x.Tile += x.E.Speed;
                    turn.Enemies.Find(e => e.Id == x.E.Id).NextTile = Math.Min(x.Tile, m.RoadLength);
                    if (x.Tile < m.RoadLength) continue;
                    x.Tile = m.RoadLength; x.Done = true; open--;
                    x.M.Missed = true; x.M.MissedTurn = t;
                    foreach (var c in cpus) if (c.Lock == x.E.Id) c.Lock = null;
                    int steal = Math.Min(crystals, m.CrystalsPerMiss);
                    crystals -= steal; result.CrystalsStolen += steal;
                    turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Missed, EnemyId = x.E.Id });
                    if (crystals <= 0)
                    {
                        defeat = true;
                        turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Defeat });
                        break;   // stop at once
                    }
                }
                turn.CrystalsLeft = crystals;
                result.Turns.Add(turn);
            }

            // stage totals
            result.CrystalsLeft = crystals;
            result.Defeated = defeat;
            foreach (var x in live)
            {
                if (x.M.Completed) result.CompletedCount++;
                else if (x.M.Missed) result.MissedCount++;
                else { x.M.Unresolved = true; result.UnresolvedCount++; }
                result.Migrations += x.M.Migrations;
            }
            var done = result.Enemies.Where(e => e.Completed).ToList();
            if (done.Count > 0)
            {
                result.AverageCompletion = done.Average(e => (double)e.CompletionTime.Value);
                result.AverageTurnaround = done.Average(e => (double)e.Turnaround.Value);
                result.AverageWaiting = done.Average(e => (double)e.Waiting.Value);
                result.AverageResponse = done.Average(e => (double)e.Response.Value);
            }
            int turns = Math.Max(1, result.Turns.Count);
            foreach (var c in cpus)
            {
                c.M.Utilization = c.M.BusyTurns / (double)turns;
                c.M.AverageQueue = c.QueueSum / (double)turns;
            }
            return result;
        }

        // Stands on a range tile, or passed over one during its last move (FromTile+1 .. Tile).
        public static bool InRange(int fromTile, int tile, bool spawnedThisTurn, MissionPad pad)
        {
            int lo = spawnedThisTurn ? tile : fromTile + 1;
            for (int k = Math.Min(lo, tile); k <= tile; k++) if (pad.Covers(k)) return true;
            return false;
        }

        static bool InRange(Live x, MissionPad pad) { return InRange(x.From, x.Tile, x.SpawnedNow, pad); }
    }
}
