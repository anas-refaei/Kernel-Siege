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
    //     Preemptive towers (SRTF, the Finisher) keep no lock: they pick again every turn in step 4, so a weaker
    //     enemy entering the range takes the CPU at once ("preempted" event for the one it left).
    //  4. Free towers in pad order: ready queue = alive enemies in range not already targeted this turn;
    //     pick with SchedulerEngine.Compare (FCFS earliest spawn, SJF smallest total HP; ties spawn, id).
    //  5. Each tower deals exactly 1 damage to its target. HP 0 = destroyed: CT = t + 1, completed by that tower.
    //  6. Survivors move `speed` tiles along their own road. Reaching tile >= that road's length = the Crystal
    //     Tower / Core: steal CrystalsPerMiss (+ the carried crystals when the mission says stealCarried),
    //     removed, MISSED (no CT, not in averages, not counted for promotion). 0 crystals = defeat, stop at once.
    //  Several roads (Mission 2): a pad has range tiles per road; an enemy is only ever on its own road.
    //  Round Robin (the Carousel, Mission 3): the tower keeps its own FIFO ready queue. Each turn, enemies that
    //  entered its range join the back (spawn, id order); it serves the head for at most GameRules.RoundRobinQuantum
    //  turns (kept like a lock), then puts that enemy at the back - behind the arrivals of that quantum - and
    //  the next one gets the CPU ("preempted" event). Enemies another tower already took this turn are skipped,
    //  not moved.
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

        // Preemptive towers re-pick every turn instead of keeping a lock (SRTF = the Finisher, Preemptive Priority = the Warden).
        public static bool Preemptive(SchedulingAlgorithm a) { return a == SchedulingAlgorithm.SRTF || a == SchedulingAlgorithm.PriorityPreemptive; }

        // Between stages (before stage stageIndex): the same pads, and at most m.ChangesPerStage towers change
        // their algorithm (Mission 1: ONE).
        public static void ValidateChange(MissionDefinition m, IEnumerable<TowerPlacement> before, IEnumerable<TowerPlacement> after, int stageIndex = 1)
        {
            var a = ValidatePlacement(m, before, stageIndex - 1);
            var b = ValidatePlacement(m, after, stageIndex);
            if (m.AllowMoves)
            {
                // a change = a tower that is new on its pad or has a new type (a move counts once)
                if (a.Count != b.Count) throw new ArgumentException("Between waves you keep the same number of towers (" + a.Count + ").");
                int diff = ChangedTowers(a, b);
                if (diff > m.ChangesPerStage) throw new ArgumentException("Only " + m.ChangesPerStage + " towers may change between waves (found " + diff + ").");
                return;
            }
            string limit = m.ChangesPerStage == 1 ? "only one tower's algorithm" : "only the algorithms of up to " + m.ChangesPerStage + " towers";
            if (a.Count != b.Count || a.Where((p, i) => p.Pad != b[i].Pad).Any())
                throw new ArgumentException("Between stages the towers stay on their pads: " + limit + " may change.");
            int changed = a.Where((p, i) => p.Algorithm != b[i].Algorithm).Count();
            if (changed > m.ChangesPerStage)
                throw new ArgumentException((m.ChangesPerStage == 1 ? "Only ONE tower" : "Only " + m.ChangesPerStage + " towers") + " may change its algorithm between stages (found " + changed + ").");
        }

        // Towers of `after` that are not in `before` with the same pad AND type (a moved or switched tower counts once).
        public static int ChangedTowers(IEnumerable<TowerPlacement> before, IEnumerable<TowerPlacement> after)
        {
            var old = before.ToList();
            return after.Count(p => !old.Any(o => o.Pad == p.Pad && o.Algorithm == p.Algorithm));
        }

        // A whole run from the towers of every stage (placements[0] = first stage; a missing stage keeps the previous towers).
        // Each step is checked with ValidateChange (Mission 2: up to ChangesPerStage switches or moves).
        public static MissionResult RunMissionPlacements(MissionDefinition m, IList<List<TowerPlacement>> placements)
        {
            if (placements == null || placements.Count == 0) throw new ArgumentException("No tower placement given.");
            var current = ValidatePlacement(m, placements[0]);
            var result = new MissionResult { CrystalsStart = m.Crystals };
            int crystals = m.Crystals;
            var completed = new Dictionary<int, int>();
            for (int s = 0; s < m.Stages.Count; s++)
            {
                if (s > 0)
                {
                    var next = s < placements.Count && placements[s] != null ? placements[s] : current;
                    ValidateChange(m, current, next, s);
                    current = ValidatePlacement(m, next, s);
                }
                var stage = RunStage(m, s, current, crystals, completed);
                result.Stages.Add(stage);
                crystals = stage.CrystalsLeft;
                foreach (var t in stage.Towers) completed[t.Pad] = t.CompletedTotal;
                if (stage.Defeated) { result.Defeated = true; break; }
            }
            result.CrystalsLeft = crystals;
            result.TotalStolen = m.Crystals - crystals;
            result.Stars = result.Defeated ? 0 : m.StarsFor(result.TotalStolen);
            return result;
        }

        // Several changes before stage stageIndex (each: pad + new algorithm; pad 0 rows are ignored).
        public static List<TowerPlacement> ApplyChanges(MissionDefinition m, IEnumerable<TowerPlacement> before, IEnumerable<TowerPlacement> changes, int stageIndex)
        {
            var start = ValidatePlacement(m, before, stageIndex - 1);
            var list = start.Select(p => new TowerPlacement(p.Pad, p.Algorithm)).ToList();
            if (changes != null)
                foreach (var c in changes)
                {
                    if (c == null || c.Pad == 0) continue;
                    var t = list.Find(x => x.Pad == c.Pad);
                    if (t == null) throw new ArgumentException("There is no tower on pad " + c.Pad + " to change.");
                    if (!m.Allows(c.Algorithm)) throw new ArgumentException("Tower type " + c.Algorithm + " is not available in this mission.");
                    CheckUnlocked(m, c.Algorithm, stageIndex);
                    t.Algorithm = c.Algorithm;
                }
            ValidateChange(m, start, list, stageIndex);
            return list;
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
        // Several changes per stage: changes[i] = the changes applied before stage i + 1 (null / empty = keep all).
        public static MissionResult RunMission(MissionDefinition m, IEnumerable<TowerPlacement> firstStage, IList<TowerPlacement[]> changes)
        {
            var placements = ValidatePlacement(m, firstStage);
            var result = new MissionResult { CrystalsStart = m.Crystals };
            int crystals = m.Crystals;
            var completed = new Dictionary<int, int>();
            for (int s = 0; s < m.Stages.Count; s++)
            {
                if (s > 0)
                {
                    var c = changes != null && s - 1 < changes.Count ? changes[s - 1] : null;
                    placements = ApplyChanges(m, placements, c, s);
                }
                var stage = RunStage(m, s, placements, crystals, completed);
                result.Stages.Add(stage);
                crystals = stage.CrystalsLeft;
                foreach (var t in stage.Towers) completed[t.Pad] = t.CompletedTotal;
                if (stage.Defeated) { result.Defeated = true; break; }
            }
            result.CrystalsLeft = crystals;
            result.TotalStolen = m.Crystals - crystals;
            result.Stars = result.Defeated ? 0 : m.StarsFor(result.TotalStolen);
            return result;
        }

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
            public int Road { get { return E.Road; } }
            public bool Alive { get { return Spawned && !Done; } }
        }

        sealed class Cpu
        {
            public TowerPlacement Place; public MissionPad Pad;
            public int? Lock, LastTarget;
            public TowerMetrics M; public long QueueSum;
            public int Quantum;                              // Round Robin: turns left in the running quantum
            public List<int> RrQueue = new List<int>();      // Round Robin: waiting enemies, FIFO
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
                var metrics = new EnemyMetrics { Id = e.Id, Type = e.Type, Arrival = e.Spawn, Burst = e.HP, Crystals = e.Crystals, Speed = e.Speed, Road = e.Road };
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
            int limit = lastSpawn + m.MaxRoadLength + 2;   // every enemy moves >= 1 tile per turn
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
                var preemptFrom = new Dictionary<Cpu, int>();
                foreach (var c in cpus)
                {
                    if (c.Place.Algorithm == SchedulingAlgorithm.RoundRobin)
                    {
                        // its own FIFO queue: drop the gone, append newcomers (the running enemy is not queued)
                        c.RrQueue.RemoveAll(id => !byId[id].Alive || !InRange(byId[id], c.Pad));
                        foreach (var y in live.Where(y => y.Alive && InRange(y, c.Pad)).OrderBy(y => y.E.Spawn).ThenBy(y => y.E.Id))
                            if (c.Lock != y.E.Id && !c.RrQueue.Contains(y.E.Id)) c.RrQueue.Add(y.E.Id);
                        if (!c.Lock.HasValue) continue;
                        var r = byId[c.Lock.Value];
                        if (r.Alive && InRange(r, c.Pad) && c.Quantum > 0) { target[c] = r; keptLock.Add(c); claimed.Add(r.E.Id); }
                        else
                        {
                            if (r.Alive) { turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.LeftRange, EnemyId = r.E.Id, Pad = c.Place.Pad }); c.M.LeftRangeReleases++; }
                            c.Lock = null; c.Quantum = 0;
                        }
                        continue;
                    }
                    if (!c.Lock.HasValue) continue;
                    var x = byId[c.Lock.Value];
                    if (Preemptive(c.Place.Algorithm))
                    {
                        // no lock kept: it competes again in step 4 (and may be preempted by a weaker enemy)
                        if (x.Alive && InRange(x, c.Pad)) preemptFrom[c] = x.E.Id;
                        else if (x.Alive) { turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.LeftRange, EnemyId = x.E.Id, Pad = c.Place.Pad }); c.M.LeftRangeReleases++; }
                        c.Lock = null;
                        continue;
                    }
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
                    if (c.Place.Algorithm == SchedulingAlgorithm.RoundRobin)
                    {
                        if (!keptLock.Contains(c))
                        {
                            int head = c.RrQueue.FindIndex(id => !claimed.Contains(id));
                            if (head >= 0)
                            {
                                var h = byId[c.RrQueue[head]];
                                c.RrQueue.RemoveAt(head);
                                target[c] = h; claimed.Add(h.E.Id); c.Lock = h.E.Id; c.Quantum = GameRules.RoundRobinQuantum;
                                turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Dispatched, EnemyId = h.E.Id, Pad = c.Place.Pad });
                            }
                        }
                        var runningNow = target.ContainsKey(c) ? target[c] : null;
                        queues[c] = c.RrQueue.Select(id => byId[id]).Where(y => y != runningNow && !lockClaims.Contains(y.E.Id)).ToList();   // FIFO order, not sorted
                        continue;
                    }
                    if (keptLock.Contains(c))
                        queue = live.Where(x => x.Alive && InRange(x, c.Pad) && x != target[c] && !lockClaims.Contains(x.E.Id)).ToList();
                    else
                    {
                        var candidates = live.Where(x => x.Alive && InRange(x, c.Pad) && !claimed.Contains(x.E.Id)).ToList();
                        Live best = null;
                        foreach (var x in candidates)
                            if (best == null || SchedulerEngine.Compare(x.P, x.HP, best.P, best.HP, c.Place.Algorithm) < 0) best = x;
                        int was;
                        bool had = preemptFrom.TryGetValue(c, out was);
                        if (best != null)
                        {
                            target[c] = best; claimed.Add(best.E.Id); c.Lock = best.E.Id;
                            if (!had || was != best.E.Id)
                                turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Dispatched, EnemyId = best.E.Id, Pad = c.Place.Pad });
                        }
                        if (had && (best == null || was != best.E.Id))
                            turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Preempted, EnemyId = was, Pad = c.Place.Pad });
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
                        c.M.Completed++; c.M.CompletedTotal++; c.Lock = null; c.Quantum = 0;
                        turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Destroyed, EnemyId = x.E.Id, Pad = pad });
                    }
                    else if (c.Place.Algorithm == SchedulingAlgorithm.RoundRobin && --c.Quantum <= 0)
                    {
                        // quantum over: to the back of its queue, behind this quantum's arrivals
                        bool others = c.RrQueue.Any(id => byId[id].Alive);
                        c.RrQueue.Add(x.E.Id); c.Lock = null; c.Quantum = 0;
                        if (others) turn.Events.Add(new MissionEvent { Turn = t, Kind = MissionEventKind.Preempted, EnemyId = x.E.Id, Pad = pad });
                    }
                }

                // tower records
                foreach (var c in cpus)
                {
                    Live x; target.TryGetValue(c, out x);
                    var tt = new TowerTurn { Pad = c.Place.Pad, Algorithm = c.Place.Algorithm, Target = x == null ? (int?)null : x.E.Id, LockKept = keptLock.Contains(c), CompletedTotal = c.M.CompletedTotal, QuantumLeft = c.Quantum };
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
                    int end = m.RoadLengthOf(x.Road);
                    turn.Enemies.Find(e => e.Id == x.E.Id).NextTile = Math.Min(x.Tile, end);
                    if (x.Tile < end) continue;
                    x.Tile = end; x.Done = true; open--;
                    x.M.Missed = true; x.M.MissedTurn = t;
                    foreach (var c in cpus) if (c.Lock == x.E.Id) { c.Lock = null; c.Quantum = 0; }
                    int steal = Math.Min(crystals, m.StealOf(x.E));
                    x.M.Stolen = steal;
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
        public static bool InRange(int fromTile, int tile, bool spawnedThisTurn, MissionPad pad) { return InRange(fromTile, tile, spawnedThisTurn, pad, 0); }

        // On road `road` (Mission 2 has two).
        public static bool InRange(int fromTile, int tile, bool spawnedThisTurn, MissionPad pad, int road)
        {
            int lo = spawnedThisTurn ? tile : fromTile + 1;
            for (int k = Math.Min(lo, tile); k <= tile; k++) if (pad.Covers(road, k)) return true;
            return false;
        }

        static bool InRange(Live x, MissionPad pad) { return InRange(x.From, x.Tile, x.SpawnedNow, pad, x.Road); }
    }
}
