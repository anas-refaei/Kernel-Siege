using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // Everything the stage HUD shows, read from the simulation records of one stage (Phase 4).
    // Pure C#, deterministic: the HUD never decides anything, it only looks up turn k of the records.
    // "Turn k" is the record index being played; ended = turn k has been played to its end.
    public sealed class MissionHud
    {
        public sealed class TowerCard
        {
            public int Pad;
            public SchedulingAlgorithm Algorithm;
            public string Name;            // "Sentinel-2"
            public int? Target;            // enemy shot this turn (null = idle)
            public int TargetHp, TargetBurst;
            public int BusyTurns, TurnsSoFar;
            public double Utilization;     // busy turns / turns so far
            public int CompletedTotal;     // promotion progress (earlier stages included)
            public int Threshold;
            public bool Promoted;          // tier 2, as the 3D tower shows it
            public int QueueLength;        // waiting enemies (target excluded)
        }

        public sealed class EnemyInfo
        {
            public int Id;
            public EnemyPreset Type;
            public ProcessState State;
            public int Hp, Burst, Priority, Arrival, Tile;
            public int Waited;             // turns since arrival not being shot (New or Ready) = WT so far
            public int WaitedInQueue;      // of those, turns spent in a ready queue (Ready)
        }

        public enum Section { Running, Ready, Coming, Done }

        public sealed class QueueRow
        {
            public Section Section;
            public EnemyInfo Enemy;
        }

        public sealed class TypeCount { public EnemyPreset Type; public int Left, Total; }

        public readonly MissionDefinition Mission;
        public readonly StageResult Stage;
        public IReadOnlyList<int> Pads { get { return pads; } }
        public int TurnCount { get { return Stage.Turns.Count; } }

        readonly List<int> pads;
        readonly Dictionary<int, EnemyMetrics> metrics;
        readonly List<Dictionary<int, EnemyTurn>> enemyAt = new List<Dictionary<int, EnemyTurn>>();
        readonly List<Dictionary<int, TowerTurn>> towerAt = new List<Dictionary<int, TowerTurn>>();
        readonly Dictionary<int, int[]> busySoFar = new Dictionary<int, int[]>();     // pad -> busy turns in 0..k
        readonly Dictionary<int, int[]> waited = new Dictionary<int, int[]>(), waitedQueue = new Dictionary<int, int[]>();
        readonly Dictionary<int, int> finishedAt = new Dictionary<int, int>();         // enemy -> turn it was destroyed or missed
        readonly Dictionary<int, int> startDone = new Dictionary<int, int>();          // pad -> completed before the stage

        public MissionHud(MissionDefinition m, StageResult s)
        {
            Mission = m; Stage = s;
            pads = s.Placements.Select(p => p.Pad).OrderBy(p => p).ToList();
            metrics = s.Enemies.ToDictionary(e => e.Id);
            foreach (var turn in s.Turns)
            {
                enemyAt.Add(turn.Enemies.ToDictionary(e => e.Id));
                towerAt.Add(turn.Towers.ToDictionary(t => t.Pad));
            }
            int n = s.Turns.Count;
            foreach (int pad in pads)
            {
                var b = busySoFar[pad] = new int[n];
                for (int t = 0; t < n; t++) b[t] = (t > 0 ? b[t - 1] : 0) + (Tower(pad, t) != null && Tower(pad, t).Target.HasValue ? 1 : 0);
                int first = n > 0 && Tower(pad, 0) != null ? Tower(pad, 0).CompletedTotal - s.Turns[0].Events.Count(ev => ev.Kind == MissionEventKind.Destroyed && ev.Pad == pad) : 0;
                startDone[pad] = first;
            }
            foreach (var e in s.Enemies)
            {
                var w = waited[e.Id] = new int[n]; var q = waitedQueue[e.Id] = new int[n];
                for (int t = 0; t < n; t++)
                {
                    EnemyTurn et; var st = enemyAt[t].TryGetValue(e.Id, out et) ? et.State : ProcessState.NotArrived;
                    w[t] = (t > 0 ? w[t - 1] : 0) + (st == ProcessState.New || st == ProcessState.Ready ? 1 : 0);
                    q[t] = (t > 0 ? q[t - 1] : 0) + (st == ProcessState.Ready ? 1 : 0);
                }
            }
            for (int t = 0; t < n; t++)
                foreach (var ev in s.Turns[t].Events)
                    if ((ev.Kind == MissionEventKind.Destroyed || ev.Kind == MissionEventKind.Missed) && !finishedAt.ContainsKey(ev.EnemyId)) finishedAt[ev.EnemyId] = t;
        }

        TowerTurn Tower(int pad, int k) { TowerTurn t; return k >= 0 && k < towerAt.Count && towerAt[k].TryGetValue(pad, out t) ? t : null; }
        int Clamp(int k) { return Math.Max(0, Math.Min(TurnCount - 1, k)); }
        public string TowerName(int pad) { var p = Stage.Placements.FirstOrDefault(x => x.Pad == pad); return p != null ? MissionAnalysis.TowerName(Mission, pad, p.Algorithm) : "pad " + pad; }
        public SchedulingAlgorithm Algorithm(int pad) { var p = Stage.Placements.FirstOrDefault(x => x.Pad == pad); return p != null ? p.Algorithm : SchedulingAlgorithm.FCFS; }

        // An enemy is gone once it was destroyed or reached the Crystal Tower in an earlier turn
        // (or in turn k itself, once that turn has been played to its end).
        public bool Gone(int id, int k, bool ended)
        {
            int t;
            return finishedAt.TryGetValue(id, out t) && (t < k || (ended && t <= k));
        }

        public int EnemiesLeft(int k, bool ended) { return Stage.Enemies.Count(e => !Gone(e.Id, k, ended)); }

        // Counts left per enemy type, in the enum order (Scout, Swarm, Carrier, Tank, Boss); types not in the stage are left out.
        public List<TypeCount> LeftByType(int k, bool ended)
        {
            var list = new List<TypeCount>();
            foreach (EnemyPreset type in Enum.GetValues(typeof(EnemyPreset)))
            {
                var of = Stage.Enemies.Where(e => e.Type == type).ToList();
                if (of.Count > 0) list.Add(new TypeCount { Type = type, Total = of.Count, Left = of.Count(e => !Gone(e.Id, k, ended)) });
            }
            return list;
        }

        // The next enemies to appear, by spawn turn (then id), that have not arrived by turn k.
        public List<EnemyMetrics> ArrivingNext(int k, int count)
        {
            k = Clamp(k);
            return Stage.Enemies.Where(e => State(e.Id, k) == ProcessState.NotArrived).OrderBy(e => e.Arrival).ThenBy(e => e.Id).Take(count).ToList();
        }

        public ProcessState State(int id, int k)
        {
            EnemyTurn e;
            return TurnCount > 0 && enemyAt[Clamp(k)].TryGetValue(id, out e) ? e.State : ProcessState.NotArrived;
        }

        public EnemyInfo Enemy(int id, int k)
        {
            EnemyMetrics m;
            if (!metrics.TryGetValue(id, out m) || TurnCount == 0) return null;
            k = Clamp(k);
            EnemyTurn e; enemyAt[k].TryGetValue(id, out e);
            return new EnemyInfo
            {
                Id = id, Type = m.Type, Burst = m.Burst, Priority = m.Crystals, Arrival = m.Arrival,
                State = e != null ? e.State : ProcessState.NotArrived,
                Hp = e != null ? e.HP : m.Burst, Tile = e != null ? e.Tile : -1,
                Waited = waited[id][k], WaitedInQueue = waitedQueue[id][k]
            };
        }

        public TowerCard Card(int pad, int k)
        {
            if (TurnCount == 0) return null;
            k = Clamp(k);
            var t = Tower(pad, k);
            if (t == null) return null;
            int busy = busySoFar[pad][k];
            var card = new TowerCard
            {
                Pad = pad, Algorithm = t.Algorithm, Name = MissionAnalysis.TowerName(Mission, pad, t.Algorithm), Target = t.Target,
                BusyTurns = busy, TurnsSoFar = k + 1, Utilization = busy / (double)(k + 1),
                CompletedTotal = t.CompletedTotal, Threshold = Mission.PromotionThreshold, Promoted = Tier(pad, k) >= 2,
                QueueLength = t.ReadyQueue.Count
            };
            if (t.Target.HasValue) { var e = Enemy(t.Target.Value, k); card.TargetHp = e.Hp; card.TargetBurst = e.Burst; }
            return card;
        }

        // The tower's tier during turn k, as the 3D tower shows it: the completions before this turn decide it.
        public int Tier(int pad, int k)
        {
            if (TurnCount == 0) return 1;
            k = Clamp(k);
            int done = k > 0 ? Tower(pad, k - 1).CompletedTotal : startDone[pad];
            return done >= Mission.PromotionThreshold ? 2 : 1;
        }

        // The selected tower's ready queue: the running enemy, the waiting ones in the algorithm's order,
        // the next ones on the road before its range (New), and the latest ones that finished in its range.
        public List<QueueRow> Queue(int pad, int k, int coming = 3, int done = 4)
        {
            var rows = new List<QueueRow>();
            if (TurnCount == 0) return rows;
            k = Clamp(k);
            var t = Tower(pad, k);
            if (t == null) return rows;
            if (t.Target.HasValue) rows.Add(new QueueRow { Section = Section.Running, Enemy = Enemy(t.Target.Value, k) });
            foreach (int id in t.ReadyQueue) rows.Add(new QueueRow { Section = Section.Ready, Enemy = Enemy(id, k) });
            var range = Mission.Pad(pad);
            // on the pad's own road(s) only (Mission 2 has two), before its first range tile there
            System.Func<int, int> firstOn = road => { var tiles = range != null ? range.TilesOn(road) : null; return tiles != null && tiles.Count > 0 ? tiles[0] : -1; };
            System.Func<int, int> roadOf = id => { EnemyMetrics em; return metrics.TryGetValue(id, out em) ? em.Road : 0; };
            foreach (var e in enemyAt[k].Values.Where(e => e.State == ProcessState.New && firstOn(roadOf(e.Id)) >= 0 && e.Tile < firstOn(roadOf(e.Id))).OrderByDescending(e => e.Tile).ThenBy(e => e.Id).Take(coming))
                rows.Add(new QueueRow { Section = Section.Coming, Enemy = Enemy(e.Id, k) });
            // finished in an earlier turn after being in this tower's queue (destroyed here, or missed)
            var seen = new HashSet<int>();
            for (int i = 0; i < k; i++) { var ti = Tower(pad, i); if (ti == null) continue; if (ti.Target.HasValue) seen.Add(ti.Target.Value); foreach (int id in ti.ReadyQueue) seen.Add(id); }
            var finished = seen.Where(id => { var st = State(id, k); return st == ProcessState.Terminated || st == ProcessState.Missed; })
                .Where(id => State(id, k) == ProcessState.Missed || KilledBy(id) == pad)
                .OrderByDescending(id => finishedAt[id]).ThenBy(id => id).Take(done);
            foreach (int id in finished) rows.Add(new QueueRow { Section = Section.Done, Enemy = Enemy(id, k) });
            return rows;
        }

        int? KilledBy(int id) { EnemyMetrics m; return metrics.TryGetValue(id, out m) ? m.KilledBy : null; }

        // Gantt cell: the enemy a tower shot in turn t, 0 = idle, -1 = no such tower/turn.
        public int GanttCell(int pad, int t)
        {
            var tt = Tower(pad, t);
            return tt == null ? -1 : tt.Target ?? 0;
        }

        // ------------------------------------------------------------------ labels
        public static string StateLabel(ProcessState s) { return s == ProcessState.NotArrived ? "Not arrived" : s.ToString(); }

        public static string OrderRule(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "earliest arrival first";
                case SchedulingAlgorithm.SJF: return "shortest burst (total HP) first";
                case SchedulingAlgorithm.SRTF: return "least HP left first";
                case SchedulingAlgorithm.RoundRobin: return "first come, first served in turns of " + GameRules.RoundRobinQuantum;
                case SchedulingAlgorithm.PriorityPreemptive: return "most crystals first, switches at once";
                default: return "most crystals (priority) first";
            }
        }

        // The value the algorithm sorts on, for one queue row.
        public static string OrderKey(SchedulingAlgorithm a, EnemyInfo e)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "arrived t=" + e.Arrival;
                case SchedulingAlgorithm.SJF: return "burst " + e.Burst;
                case SchedulingAlgorithm.SRTF: return "left " + e.Hp;
                case SchedulingAlgorithm.RoundRobin: return "arrived t=" + e.Arrival;
                default: return "priority " + e.Priority;
            }
        }
    }
}
