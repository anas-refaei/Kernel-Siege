using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // WAVE INTEL: the facts about the next wave, read from the mission data only (no rules, no simulation, no advice):
    // what comes, on which road, when, how strong and how valuable. Built once when the Changes phase opens.
    // Pure C#: no UnityEngine.
    public sealed class WaveIntel
    {
        public sealed class Enemy
        {
            public int Id, Spawn, HP, Crystals, Speed, Steal;
            public EnemyPreset Type;
            public int Arrival;            // the turn it would get through if never stopped (the simulator's miss turn)
        }

        public sealed class TypeInfo
        {
            public EnemyPreset Type;
            public int Count, HP, Speed, Crystals, Steal;   // the numbers of its first enemy in the wave
            public bool New;
        }

        public sealed class Road
        {
            public int Index, Length;
            public string Id;
            public readonly List<Enemy> Enemies = new List<Enemy>();                                     // spawn order
            public readonly List<KeyValuePair<EnemyPreset, int>> Counts = new List<KeyValuePair<EnemyPreset, int>>();   // enum order
            public int TotalHP, Carried, AtRisk;
            public int FirstSpawn = -1, LastSpawn = -1;
            public int FirstArrival = -1;  // -1 = no enemy on this road
            public bool Used { get { return Enemies.Count > 0; } }
        }

        public int StageIndex;
        public string Name, Workload, Hint;
        public readonly List<Road> Roads = new List<Road>();                         // every road of the mission, road order
        public readonly List<KeyValuePair<EnemyPreset, int>> Counts = new List<KeyValuePair<EnemyPreset, int>>();   // enum order
        public int EnemyCount, TotalHP, Carried, AtRisk;
        public int BusyStart, BusyEnd, BusyCount;       // the busiest window of BusyTurns turns (earliest on a tie)
        public int BusyTurns;
        public int LastSpawn, LongestRoadTime, TimelineEnd;   // timeline: turn 0 .. last spawn + the longest road time
        public readonly List<TypeInfo> Types = new List<TypeInfo>();                // one per enemy type in the wave, enum order
        public readonly List<EnemyPreset> NewTypes = new List<EnemyPreset>();       // not in any earlier wave
        public readonly List<MissionTowerType> NewTowers = new List<MissionTowerType>();   // allowed now, not in the wave before
        public IEnumerable<Road> UsedRoads { get { return Roads.Where(r => r.Used); } }

        // Turns an enemy needs to get through a road: it moves Speed tiles at the end of every turn from its spawn
        // turn on and is through once it reaches the road's end.
        public static int RoadTurns(int length, int speed) { return (length + Math.Max(1, speed) - 1) / Math.Max(1, speed); }

        // The turn the simulator records the miss of an unstopped enemy: spawn + ceil(length / speed) - 1.
        public static int ArrivalTurn(int spawn, int length, int speed) { return spawn + RoadTurns(length, speed) - 1; }

        public static WaveIntel For(MissionDefinition m, int stageIndex, int busyTurns = 3)
        {
            if (m == null) throw new ArgumentNullException("m");
            if (stageIndex < 0 || stageIndex >= m.Stages.Count) throw new ArgumentOutOfRangeException("stageIndex");
            var st = m.Stages[stageIndex];
            var w = new WaveIntel { StageIndex = stageIndex, Name = st.Name, Workload = st.Workload, Hint = st.Hint, BusyTurns = Math.Max(1, busyTurns) };
            for (int i = 0; i < m.Roads.Count; i++) w.Roads.Add(new Road { Index = i, Id = m.Roads[i].Id, Length = m.Roads[i].Length });
            var types = new int[Enum.GetValues(typeof(EnemyPreset)).Length];
            foreach (var e in st.Enemies.OrderBy(e => e.Spawn).ThenBy(e => e.Id))
            {
                int road = e.Road >= 0 && e.Road < w.Roads.Count ? e.Road : 0;
                var r = w.Roads[road];
                var x = new Enemy { Id = e.Id, Type = e.Type, Spawn = e.Spawn, HP = e.HP, Crystals = e.Crystals, Speed = e.Speed, Steal = m.StealOf(e), Arrival = ArrivalTurn(e.Spawn, r.Length, e.Speed) };
                r.Enemies.Add(x);
                r.TotalHP += x.HP; r.Carried += x.Crystals; r.AtRisk += x.Steal;
                if (r.FirstSpawn < 0) r.FirstSpawn = x.Spawn;
                r.LastSpawn = x.Spawn;
                if (r.FirstArrival < 0 || x.Arrival < r.FirstArrival) r.FirstArrival = x.Arrival;
                types[(int)x.Type]++;
                w.LongestRoadTime = Math.Max(w.LongestRoadTime, RoadTurns(r.Length, x.Speed));
                w.LastSpawn = Math.Max(w.LastSpawn, x.Spawn);
            }
            foreach (var r in w.Roads)
            {
                var c = new int[types.Length];
                foreach (var x in r.Enemies) c[(int)x.Type]++;
                for (int i = 0; i < c.Length; i++) if (c[i] > 0) r.Counts.Add(new KeyValuePair<EnemyPreset, int>((EnemyPreset)i, c[i]));
                w.EnemyCount += r.Enemies.Count; w.TotalHP += r.TotalHP; w.Carried += r.Carried; w.AtRisk += r.AtRisk;
            }
            for (int i = 0; i < types.Length; i++) if (types[i] > 0) w.Counts.Add(new KeyValuePair<EnemyPreset, int>((EnemyPreset)i, types[i]));
            w.TimelineEnd = w.LastSpawn + w.LongestRoadTime;

            // the busiest moment: the window of BusyTurns turns with the most spawns (all roads)
            w.BusyCount = -1;
            for (int s = 0; s <= w.LastSpawn; s++)
            {
                int n = st.Enemies.Count(e => e.Spawn >= s && e.Spawn < s + w.BusyTurns);
                if (n > w.BusyCount) { w.BusyCount = n; w.BusyStart = s; }
            }
            if (w.BusyCount < 0) w.BusyCount = 0;
            w.BusyEnd = w.BusyStart + w.BusyTurns - 1;

            // new this wave
            var seen = new HashSet<EnemyPreset>();
            for (int i = 0; i < stageIndex; i++) foreach (var e in m.Stages[i].Enemies) seen.Add(e.Type);
            foreach (var kv in w.Counts)
            {
                var first = st.Enemies.Where(e => e.Type == kv.Key).OrderBy(e => e.Spawn).ThenBy(e => e.Id).First();
                bool fresh = !seen.Contains(kv.Key);
                if (fresh) w.NewTypes.Add(kv.Key);
                w.Types.Add(new TypeInfo { Type = kv.Key, Count = kv.Value, HP = first.HP, Speed = first.Speed, Crystals = first.Crystals, Steal = m.StealOf(first), New = fresh });
            }
            if (stageIndex > 0)
                foreach (var t in m.TowerTypes)
                    if (st.Allows(t.Algorithm) && !m.Stages[stageIndex - 1].Allows(t.Algorithm)) w.NewTowers.Add(t);
            return w;
        }

    }

    // The icons of one road's timeline: spawns of the same type on the same turn share one icon ("x3"), icons are
    // packed into lanes so none overlaps another, and they shrink before more lanes are needed. Only when even the
    // smallest icons do not fit are neighbouring turns grouped too. Pure C#: positions are plain floats.
    public static class WaveIntelTimeline
    {
        public struct Icon
        {
            public EnemyPreset Type;
            public int Turn, Count, Crystals, Lane;
            public float X, Y, Size;         // inside the row: X from the timeline's left, Y from the row's top
        }

        public struct Result
        {
            public Icon[] Icons;
            public float Size;
            public int Lanes, Bin;          // Bin = turns grouped into one icon (1 = same turn only)
            public bool Mixed;              // types share icons (only when per-type icons cannot fit)
        }

        // X of a turn on a timeline of the given width (turn 0 at 0, end at width - size).
        public static float XOf(int turn, int end, float width, float size) { return end <= 0 ? 0 : turn * (width - size) / end; }

        public static Result Layout(WaveIntel.Road road, int end, float width, float height, float maxSize, float minSize, float gap)
        {
            // first per type; only if that cannot fit, mixed types share an icon (the most common type, the total count)
            for (int pass = 0; pass < 2; pass++)
                for (int bin = 1; bin <= end + 1; bin++)
                {
                    var groups = Groups(road, bin, pass == 1);
                    for (float size = maxSize; size >= minSize - 0.01f; size -= 2)
                    {
                        var r = Place(groups, end, width, height, size, gap);
                        if (r.Icons != null) { r.Bin = bin; r.Mixed = pass == 1; return r; }
                    }
                }
            return new Result { Icons = new Icon[0], Size = minSize, Bin = end + 1 };   // not even one icon fits
        }

        static List<Icon> Groups(WaveIntel.Road road, int bin, bool mixed)
        {
            var list = new List<Icon>();
            var perType = new Dictionary<long, int>();
            foreach (var e in road.Enemies)
            {
                int t = e.Spawn / bin * bin;
                int i = list.FindIndex(g => g.Turn == t && (mixed || g.Type == e.Type));
                if (i >= 0) { var g = list[i]; g.Count++; g.Crystals += e.Crystals; list[i] = g; }
                else { i = list.Count; list.Add(new Icon { Type = e.Type, Turn = t, Count = 1, Crystals = e.Crystals }); }
                if (mixed)
                {
                    long key = (long)t * 16 + (int)e.Type; int n; perType.TryGetValue(key, out n); perType[key] = ++n;
                    long best = (long)t * 16 + (int)list[i].Type; int bn; perType.TryGetValue(best, out bn);
                    if (n > bn) { var g = list[i]; g.Type = e.Type; list[i] = g; }
                }
            }
            list.Sort((a, b) => a.Turn != b.Turn ? a.Turn.CompareTo(b.Turn) : a.Type.CompareTo(b.Type));
            return list;
        }

        static Result Place(List<Icon> groups, int end, float width, float height, float size, float gap)
        {
            int lanes = (int)((height + gap) / (size + gap));
            if (lanes < 1) return new Result();
            var right = new float[lanes];
            for (int i = 0; i < lanes; i++) right[i] = float.MinValue;
            var icons = new Icon[groups.Count];
            int used = 0;
            for (int k = 0; k < groups.Count; k++)
            {
                var g = groups[k];
                float x = XOf(g.Turn, end, width, size);
                int lane = -1;
                for (int i = 0; i < lanes; i++) if (right[i] + gap <= x + 0.001f) { lane = i; break; }
                if (lane < 0) return new Result();
                right[lane] = x + size;
                g.Lane = lane; g.X = x; g.Y = lane * (size + gap); g.Size = size;
                icons[k] = g;
                used = Math.Max(used, lane + 1);
            }
            return new Result { Icons = icons, Size = size, Lanes = used };
        }
    }
}
