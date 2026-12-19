using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // A checked, read-only mission. Built only by MissionValidator.Build, so every number in it is valid.
    // Pure C#: no UnityEngine (the JSON parsing lives in MissionLoader).
    public sealed class MissionDefinition
    {
        public string Id, Name, Campaign, Level, Goal;
        public int RoadLength;                                          // length of the first road (Mission 1: the only road)
        IReadOnlyList<MissionRoad> roads;
        // At least one; index = MissionEnemy.Road. Not set (hand-made definitions) = one road of RoadLength tiles.
        public IReadOnlyList<MissionRoad> Roads
        {
            get { return roads ?? new List<MissionRoad> { new MissionRoad { Index = 0, Id = "A", Length = RoadLength } }.AsReadOnly(); }
            set { roads = value; }
        }
        public bool StealCarried;                                       // a miss steals CrystalsPerMiss + carried crystals
        public int ChangesPerStage = 1;                                 // towers that may change between stages
        public bool AllowMoves;                                         // a change may move a tower to a free pad (Mission 2)
        public int BestStolen = -1;                                     // display only: best run found by the balance search (-1 = unknown)
        public int Crystals;
        public int CrystalsPerMiss;
        public int TowerBudget;
        public int PromotionThreshold;
        public IReadOnlyList<MissionTowerType> TowerTypes;              // allowed tower types, file order
        public IReadOnlyDictionary<EnemyPreset, MissionEnemyType> EnemyTypes;
        public IReadOnlyList<MissionStarBand> Stars;                    // ascending MaxStolen
        public IReadOnlyList<MissionPad> Pads;                          // ascending pad number = tower order
        public IReadOnlyList<MissionStage> Stages;
        public MissionPresentation Presentation;                        // null = the file has no presentation block

        public MissionPad Pad(int number) { return Pads.FirstOrDefault(p => p.Number == number); }
        public int RoadLengthOf(int road) { return road >= 0 && road < Roads.Count ? Roads[road].Length : RoadLength; }
        public int MaxRoadLength { get { return Roads.Max(r => r.Length); } }
        public bool MultiRoad { get { return Roads.Count > 1; } }
        // Crystals a missed enemy takes from the Crystal Tower / Core.
        public int StealOf(MissionEnemy e) { return CrystalsPerMiss + (StealCarried && e != null ? e.Crystals : 0); }
        public MissionTowerType TowerType(SchedulingAlgorithm a) { return TowerTypes.FirstOrDefault(t => t.Algorithm == a); }
        public bool Allows(SchedulingAlgorithm a) { return TowerType(a) != null; }
        public bool Allows(SchedulingAlgorithm a, int stageIndex) { return stageIndex >= 0 && stageIndex < Stages.Count && Stages[stageIndex].Allows(a); }
        // First stage (0-based) where this tower type may be used; -1 = never.
        public int UnlockStage(SchedulingAlgorithm a) { for (int i = 0; i < Stages.Count; i++) if (Stages[i].Allows(a)) return i; return -1; }

        // Stars for crystals stolen over the whole mission; 0 = defeat (all crystals stolen).
        public int StarsFor(int stolen)
        {
            if (stolen >= Crystals) return 0;
            foreach (var band in Stars) if (stolen <= band.MaxStolen) return band.Stars;
            return 0;
        }
    }

    public sealed class MissionTowerType
    {
        public string Name;
        public SchedulingAlgorithm Algorithm;
        public string Line;
    }

    public sealed class MissionEnemyType
    {
        public EnemyPreset Type;
        public int HP, Crystals, Speed;
        public float Scale = 1;    // display only
    }

    public sealed class MissionStarBand
    {
        public int MaxStolen, Stars;
    }

    public sealed class MissionPad
    {
        public int Number;
        public IReadOnlyList<int> RangeTiles;   // sorted, first road (Mission 1: the only road)
        public IReadOnlyList<IReadOnlyList<int>> Ranges;   // sorted tiles per road index (Ranges[0] == RangeTiles)
        public bool Covers(int tile) { return Covers(0, tile); }
        public bool Covers(int road, int tile)
        {
            if (Ranges == null) { if (road != 0) return false; foreach (int t in RangeTiles) if (t == tile) return true; return false; }
            if (road < 0 || road >= Ranges.Count) return false;
            foreach (int t in Ranges[road]) if (t == tile) return true;
            return false;
        }
        public IReadOnlyList<int> TilesOn(int road) { return Ranges == null ? (road == 0 ? RangeTiles : new int[0]) : road >= 0 && road < Ranges.Count ? Ranges[road] : new int[0]; }
        public int TileCount { get { return Ranges == null ? RangeTiles.Count : Ranges.Sum(r => r.Count); } }
    }

    public sealed class MissionRoad
    {
        public int Index;
        public string Id;
        public int Length;
    }

    public sealed class MissionPresentation
    {
        public float CloudsOpenSeconds, CameraSeconds, StartZoom, StartYaw, TowerLightSeconds, TitleFadeSeconds, TitleHoldSeconds;
        public int CloudCount;
        public float DeployPitch, DeployYaw, DeployRoll;
        public float SecondsPerTurn, MinZoom;
        public int ConvoyMinHp = 4, ConvoyMinWaiting = 2, StarveTurns = 5;
        public float IdleUtilization = 0.3f;
        public float TowerLightStart { get { return Math.Max(CloudsOpenSeconds, CameraSeconds); } }
        public float TitleStart { get { return TowerLightStart + TowerLightSeconds; } }
        public float IntroEnd { get { return TitleStart + TitleFadeSeconds + TitleHoldSeconds; } }
    }

    public sealed class MissionStage
    {
        public int Index;                       // 0-based
        public string Name, Workload, Hint;
        public IReadOnlyList<SchedulingAlgorithm> AllowedTowers;   // tower types usable in this stage, towerTypes order
        public IReadOnlyList<MissionEnemy> Enemies;   // ascending id
        public bool Allows(SchedulingAlgorithm a) { return AllowedTowers.Contains(a); }

        // Count per type, in EnemyPreset order (for the briefing).
        public IEnumerable<KeyValuePair<EnemyPreset, int>> CountByType()
        {
            foreach (EnemyPreset t in Enum.GetValues(typeof(EnemyPreset)))
            {
                int n = Enemies.Count(e => e.Type == t);
                if (n > 0) yield return new KeyValuePair<EnemyPreset, int>(t, n);
            }
        }
    }

    public sealed class MissionEnemy
    {
        public int Id, Spawn, HP, Crystals, Speed;
        public int Road;                         // road index (0 = first road)
        public EnemyPreset Type;
        // The process seen by the schedulers' Compare: arrival = spawn turn, burst = HP, priority = crystals.
        public ProcessData Process { get { return new ProcessData(Id, Spawn, HP, Crystals); } }
    }

    // Thrown for a mission file that cannot be used. Message lists every problem found, one per line.
    public sealed class MissionDataException : ArgumentException
    {
        public IReadOnlyList<string> Problems { get; private set; }
        public MissionDataException(string source, List<string> problems)
            : base("Data file '" + source + "' is invalid:\n- " + string.Join("\n- ", problems.ToArray()))
        { Problems = problems.AsReadOnly(); }
    }

    public static class MissionValidator
    {
        public const string Format = "kernel-siege-mission/1";
        public const string Format2 = "kernel-siege-mission/2";   // several roads, carried crystals stolen, N changes
        public const int MaxEnemiesPerStage = 99;
        public const int MaxSpawnTurn = 10000;

        public static MissionDefinition Build(MissionFile f, string source = "mission")
        {
            var errors = new List<string>();
            if (f == null) { errors.Add("the file is empty or is not JSON"); throw new MissionDataException(source, errors); }
            if (f.format != Format && f.format != Format2) errors.Add("format must be \"" + Format + "\" or \"" + Format2 + "\" (found \"" + f.format + "\")");
            bool v2 = f.format == Format2;
            if (!v2 && (f.roads != null && f.roads.Length > 0 || f.stealCarried || f.changesPerStage > 1 || f.allowMoves)) errors.Add("roads, stealCarried, changesPerStage and allowMoves need format \"" + Format2 + "\"");
            if (string.IsNullOrWhiteSpace(f.id)) errors.Add("id is missing");
            if (string.IsNullOrWhiteSpace(f.name)) errors.Add("name is missing");
            // roads: format 2 lists them; otherwise one road of roadLength tiles
            var roads = new List<MissionRoad>();
            if (f.roads != null && f.roads.Length > 0)
            {
                for (int i = 0; i < f.roads.Length; i++)
                {
                    var r = f.roads[i];
                    if (r == null || string.IsNullOrWhiteSpace(r.id)) { errors.Add("roads[" + i + "]: id is missing"); continue; }
                    if (roads.Any(x => x.Id == r.id)) { errors.Add("roads: road " + r.id + " is listed twice"); continue; }
                    if (r.length < 2 || r.length > 500) { errors.Add("road " + r.id + ": length must be 2 to 500 (found " + r.length + ")"); continue; }
                    roads.Add(new MissionRoad { Index = roads.Count, Id = r.id.Trim(), Length = r.length });
                }
                if (roads.Count > 0 && f.roadLength != 0 && f.roadLength != roads[0].Length) errors.Add("roadLength " + f.roadLength + " must match the first road's length " + roads[0].Length + " (or be left out)");
                if (roads.Count > 0) f.roadLength = roads[0].Length;
            }
            else
            {
                if (f.roadLength < 2 || f.roadLength > 500) errors.Add("roadLength must be 2 to 500 (found " + f.roadLength + ")");
                roads.Add(new MissionRoad { Index = 0, Id = "A", Length = f.roadLength });
            }
            if (f.changesPerStage < 0 || f.changesPerStage > 10) errors.Add("changesPerStage must be 0 to 10 (found " + f.changesPerStage + ")");
            if (f.crystals < 1 || f.crystals > 99) errors.Add("crystals must be 1 to 99 (found " + f.crystals + ")");
            if (f.crystalsPerMiss < 1 || f.crystalsPerMiss > Math.Max(1, f.crystals)) errors.Add("crystalsPerMiss must be 1 to crystals (found " + f.crystalsPerMiss + ")");
            if (f.promotionThreshold < 1) errors.Add("promotionThreshold must be 1 or more (found " + f.promotionThreshold + ")");

            // tower types
            var towers = new List<MissionTowerType>();
            if (f.towerTypes == null || f.towerTypes.Length == 0) errors.Add("towerTypes: at least one tower type is needed");
            else
                for (int i = 0; i < f.towerTypes.Length; i++)
                {
                    var t = f.towerTypes[i]; string at = "towerTypes[" + i + "]";
                    if (t == null) { errors.Add(at + " is empty"); continue; }
                    SchedulingAlgorithm a;
                    if (!TryEnum(t.algorithm, out a)) { errors.Add(at + " (" + t.name + "): unknown algorithm \"" + t.algorithm + "\" (use FCFS, SJF, SRTF, Priority, PriorityPreemptive or RoundRobin)"); continue; }
                    if (string.IsNullOrWhiteSpace(t.name)) errors.Add(at + ": name is missing");
                    if (towers.Any(x => x.Algorithm == a)) { errors.Add(at + ": algorithm " + a + " is listed twice"); continue; }
                    towers.Add(new MissionTowerType { Name = t.name, Algorithm = a, Line = t.line ?? "" });
                }

            // enemy types
            var types = new Dictionary<EnemyPreset, MissionEnemyType>();
            if (f.enemyTypes == null || f.enemyTypes.Length == 0) errors.Add("enemyTypes: the enemy type table is missing");
            else
                for (int i = 0; i < f.enemyTypes.Length; i++)
                {
                    var t = f.enemyTypes[i]; string at = "enemyTypes[" + i + "]";
                    if (t == null) { errors.Add(at + " is empty"); continue; }
                    EnemyPreset p;
                    if (!TryEnum(t.type, out p)) { errors.Add(at + ": unknown type \"" + t.type + "\" (use Scout, Swarm, Carrier, Tank or Boss)"); continue; }
                    if (types.ContainsKey(p)) { errors.Add(at + ": type " + p + " is listed twice"); continue; }
                    bool ok = true;
                    if (t.hp < 1 || t.hp > GameRules.MaximumBurst) { errors.Add(at + " (" + p + "): hp must be 1 to " + GameRules.MaximumBurst + " (found " + t.hp + ")"); ok = false; }
                    if (t.crystals < 0 || t.crystals > GameRules.MaximumPriority) { errors.Add(at + " (" + p + "): crystals must be 0 to " + GameRules.MaximumPriority + " (found " + t.crystals + ")"); ok = false; }
                    if (t.speed < 1 || t.speed > 5) { errors.Add(at + " (" + p + "): speed must be 1 to 5 tiles per turn (found " + t.speed + ")"); ok = false; }
                    if (t.scale != 0 && !(t.scale >= 0.3f && t.scale <= 3)) { errors.Add(at + " (" + p + "): scale must be 0.3 to 3 (found " + t.scale + ")"); ok = false; }
                    if (ok) types[p] = new MissionEnemyType { Type = p, HP = t.hp, Crystals = t.crystals, Speed = t.speed, Scale = t.scale > 0 ? t.scale : 1 };
                }

            // stars
            var stars = new List<MissionStarBand>();
            if (f.stars == null || f.stars.Length == 0) errors.Add("stars: the star table is missing");
            else
            {
                int last = -1, lastStars = int.MaxValue;
                for (int i = 0; i < f.stars.Length; i++)
                {
                    var s = f.stars[i]; string at = "stars[" + i + "]";
                    if (s == null) { errors.Add(at + " is empty"); continue; }
                    if (s.maxStolen <= last) errors.Add(at + ": maxStolen must grow from row to row (" + s.maxStolen + " after " + last + ")");
                    if (s.maxStolen >= f.crystals) errors.Add(at + ": maxStolen " + s.maxStolen + " must be below crystals (" + f.crystals + " stolen = defeat)");
                    if (s.stars < 1 || s.stars >= lastStars) errors.Add(at + ": stars must be 1 or more and fall from row to row");
                    last = s.maxStolen; lastStars = s.stars;
                    stars.Add(new MissionStarBand { MaxStolen = s.maxStolen, Stars = s.stars });
                }
                if (f.stars.Length > 0 && f.stars[0] != null && f.stars[0].maxStolen < 0) errors.Add("stars[0]: maxStolen must be 0 or more");
            }

            // pads
            var pads = new List<MissionPad>();
            if (f.pads == null || f.pads.Length == 0) errors.Add("pads: no pads defined");
            else
                for (int i = 0; i < f.pads.Length; i++)
                {
                    var p = f.pads[i]; string at = "pads[" + i + "]";
                    if (p == null) { errors.Add(at + " is empty"); continue; }
                    at = "pad " + p.pad;
                    if (p.pad < 1) { errors.Add("pads[" + i + "]: pad number must be 1 or more (found " + p.pad + ")"); continue; }
                    if (pads.Any(x => x.Number == p.pad)) { errors.Add(at + " is listed twice"); continue; }
                    if (p.ranges != null && p.ranges.Length > 0)
                    {
                        // format 2: tiles per road
                        if (p.rangeTiles != null && p.rangeTiles.Length > 0) { errors.Add(at + ": use either rangeTiles or ranges, not both"); continue; }
                        var per = roads.Select(r => new List<int>()).ToList();
                        bool okR = true;
                        foreach (var rr in p.ranges)
                        {
                            if (rr == null) { errors.Add(at + ": a ranges row is empty"); okR = false; continue; }
                            var road = roads.FirstOrDefault(r => r.Id == (rr.road ?? "").Trim());
                            if (road == null) { errors.Add(at + ": ranges names unknown road \"" + rr.road + "\""); okR = false; continue; }
                            foreach (int tile in rr.tiles ?? new int[0])
                            {
                                if (tile < 0 || tile >= road.Length) { errors.Add(at + ": range tile " + tile + " is off road " + road.Id + " (0-" + (road.Length - 1) + ")"); okR = false; }
                                else if (per[road.Index].Contains(tile)) { errors.Add(at + ": range tile " + tile + " on road " + road.Id + " is listed twice"); okR = false; }
                                else per[road.Index].Add(tile);
                            }
                        }
                        if (okR && per.All(x => x.Count == 0)) { errors.Add(at + ": ranges cover no tile"); okR = false; }
                        if (okR)
                        {
                            var sorted = per.Select(x => (IReadOnlyList<int>)x.OrderBy(t => t).ToList().AsReadOnly()).ToList();
                            pads.Add(new MissionPad { Number = p.pad, RangeTiles = sorted[0], Ranges = sorted.AsReadOnly() });
                        }
                        continue;
                    }
                    if (p.rangeTiles == null || p.rangeTiles.Length == 0) { errors.Add(at + ": rangeTiles is empty"); continue; }
                    bool ok = true;
                    foreach (int tile in p.rangeTiles)
                        if (tile < 0 || tile >= f.roadLength) { errors.Add(at + ": range tile " + tile + " is off the road (0-" + (f.roadLength - 1) + ")"); ok = false; }
                    if (p.rangeTiles.Distinct().Count() != p.rangeTiles.Length) { errors.Add(at + ": a range tile is listed twice"); ok = false; }
                    if (ok) pads.Add(new MissionPad { Number = p.pad, RangeTiles = p.rangeTiles.OrderBy(x => x).ToList().AsReadOnly() });
                }
            pads.Sort((a, b) => a.Number.CompareTo(b.Number));
            if (f.towerBudget < 1 || (pads.Count > 0 && f.towerBudget > pads.Count)) errors.Add("towerBudget must be 1 to the number of pads (" + pads.Count + "), found " + f.towerBudget);

            // stages
            var stages = new List<MissionStage>();
            var ids = new HashSet<int>();
            List<SchedulingAlgorithm> previousAllowed = null;
            if (f.stages == null || f.stages.Length == 0) errors.Add("stages: at least one stage is needed");
            else
                for (int s = 0; s < f.stages.Length; s++)
                {
                    var st = f.stages[s]; string sname = "stage " + (s + 1);
                    if (st == null) { errors.Add(sname + " is empty"); continue; }
                    var allowed = new List<SchedulingAlgorithm>();
                    if (st.allowedTowers == null || st.allowedTowers.Length == 0) errors.Add(sname + ": allowedTowers is missing (list the algorithms that may be used, e.g. [\"FCFS\"])");
                    else
                    {
                        foreach (var name in st.allowedTowers)
                        {
                            SchedulingAlgorithm a;
                            if (!TryEnum(name, out a)) { errors.Add(sname + ": allowedTowers has unknown algorithm \"" + name + "\""); continue; }
                            if (!towers.Any(t => t.Algorithm == a)) { errors.Add(sname + ": allowedTowers has " + a + ", which is not in towerTypes"); continue; }
                            if (allowed.Contains(a)) { errors.Add(sname + ": allowedTowers lists " + a + " twice"); continue; }
                            allowed.Add(a);
                        }
                        if (previousAllowed != null)
                            foreach (var a in previousAllowed)
                                if (!allowed.Contains(a)) errors.Add(sname + ": allowedTowers must keep " + a + " (allowed in stage " + s + "; towers already placed stay)");
                        allowed.Sort((x, y) => towers.FindIndex(t => t.Algorithm == x).CompareTo(towers.FindIndex(t => t.Algorithm == y)));
                        previousAllowed = allowed;
                    }
                    if (st.enemies == null || st.enemies.Length == 0) { errors.Add(sname + ": no enemies"); continue; }
                    if (st.enemies.Length > MaxEnemiesPerStage) errors.Add(sname + ": at most " + MaxEnemiesPerStage + " enemies (found " + st.enemies.Length + ")");
                    var list = new List<MissionEnemy>();
                    for (int i = 0; i < st.enemies.Length; i++)
                    {
                        var e = st.enemies[i];
                        if (e == null) { errors.Add(sname + ", enemy row " + (i + 1) + " is empty"); continue; }
                        string at = sname + ", enemy " + e.id;
                        if (e.id < 1) { errors.Add(sname + ", enemy row " + (i + 1) + ": id must be 1 or more (found " + e.id + ")"); continue; }
                        if (!ids.Add(e.id)) { errors.Add(at + ": id is used twice in the mission"); continue; }
                        EnemyPreset p;
                        if (!TryEnum(e.type, out p)) { errors.Add(at + ": unknown type \"" + e.type + "\""); continue; }
                        MissionEnemyType et;
                        if (!types.TryGetValue(p, out et)) { errors.Add(at + ": type " + p + " is not in enemyTypes"); continue; }
                        if (e.spawn < 0 || e.spawn > MaxSpawnTurn) { errors.Add(at + ": spawn turn must be 0 to " + MaxSpawnTurn + " (found " + e.spawn + ")"); continue; }
                        int roadIndex = 0;
                        if (!string.IsNullOrWhiteSpace(e.road))
                        {
                            var road = roads.FirstOrDefault(r => r.Id == e.road.Trim());
                            if (road == null) { errors.Add(at + ": unknown road \"" + e.road + "\""); continue; }
                            roadIndex = road.Index;
                        }
                        list.Add(new MissionEnemy { Id = e.id, Type = p, Spawn = e.spawn, HP = et.HP, Crystals = et.Crystals, Speed = et.Speed, Road = roadIndex });
                    }
                    list.Sort((a, b) => a.Id.CompareTo(b.Id));
                    stages.Add(new MissionStage { Index = s, Name = string.IsNullOrWhiteSpace(st.name) ? "Stage " + (s + 1) : st.name, Workload = st.workload ?? "", Hint = st.hint ?? "", AllowedTowers = allowed.AsReadOnly(), Enemies = list.AsReadOnly() });
                }
            if (stages.Count > 0)
                foreach (var t in towers)
                    if (!stages.Any(st => st.Allows(t.Algorithm))) errors.Add("towerTypes: " + t.Name + " (" + t.Algorithm + ") is not allowed in any stage");

            MissionPresentation look = null;
            // (JsonUtility fills a missing block with zeros: treat an all-empty block as absent)
            bool hasLook = f.presentation != null && !(f.presentation.introCloudCount == 0 && (f.presentation.deployCameraRotation == null || f.presentation.deployCameraRotation.Length == 0));
            if (hasLook)
            {
                var pr = f.presentation;
                Action<string, float, float, float> range = (name, v, lo, hi) => { if (!(v >= lo && v <= hi)) errors.Add("presentation." + name + " must be " + lo + " to " + hi + " (found " + v + ")"); };
                range("introCloudsOpenSeconds", pr.introCloudsOpenSeconds, 0.2f, 20);
                range("introCameraSeconds", pr.introCameraSeconds, 0.2f, 20);
                range("introStartZoom", pr.introStartZoom, 1, 10);
                range("introStartYaw", pr.introStartYaw, -180, 180);
                range("introCloudCount", pr.introCloudCount, 4, 64);
                range("introTowerLightSeconds", pr.introTowerLightSeconds, 0, 10);
                range("introTitleFadeSeconds", pr.introTitleFadeSeconds, 0, 10);
                range("introTitleHoldSeconds", pr.introTitleHoldSeconds, 0, 20);
                range("playbackSecondsPerTurn", pr.playbackSecondsPerTurn, 0.1f, 5);
                range("playbackMinZoom", pr.playbackMinZoom, 0.2f, 1);
                range("hintConvoyMinHp", pr.hintConvoyMinHp, 2, 30);
                range("hintConvoyMinWaiting", pr.hintConvoyMinWaiting, 1, 20);
                range("hintStarveTurns", pr.hintStarveTurns, 2, 100);
                range("hintIdleUtilization", pr.hintIdleUtilization, 0, 1);
                if (pr.deployCameraRotation == null || pr.deployCameraRotation.Length != 3) errors.Add("presentation.deployCameraRotation must be [pitch, yaw, roll]");
                else range("deployCameraRotation pitch", pr.deployCameraRotation[0], 20, 90);
                look = new MissionPresentation
                {
                    CloudsOpenSeconds = pr.introCloudsOpenSeconds, CameraSeconds = pr.introCameraSeconds, StartZoom = pr.introStartZoom, StartYaw = pr.introStartYaw,
                    SecondsPerTurn = pr.playbackSecondsPerTurn, MinZoom = pr.playbackMinZoom,
                    ConvoyMinHp = pr.hintConvoyMinHp, ConvoyMinWaiting = pr.hintConvoyMinWaiting, StarveTurns = pr.hintStarveTurns, IdleUtilization = pr.hintIdleUtilization,
                    CloudCount = pr.introCloudCount, TowerLightSeconds = pr.introTowerLightSeconds, TitleFadeSeconds = pr.introTitleFadeSeconds, TitleHoldSeconds = pr.introTitleHoldSeconds,
                    DeployPitch = pr.deployCameraRotation != null && pr.deployCameraRotation.Length == 3 ? pr.deployCameraRotation[0] : 0,
                    DeployYaw = pr.deployCameraRotation != null && pr.deployCameraRotation.Length == 3 ? pr.deployCameraRotation[1] : 0,
                    DeployRoll = pr.deployCameraRotation != null && pr.deployCameraRotation.Length == 3 ? pr.deployCameraRotation[2] : 0
                };
            }

            if (errors.Count > 0) throw new MissionDataException(source, errors);
            return new MissionDefinition
            {
                Id = f.id, Name = f.name, Campaign = f.campaign ?? "", Level = f.level ?? "", Goal = f.goal ?? "",
                RoadLength = f.roadLength, Roads = roads.AsReadOnly(), StealCarried = f.stealCarried, ChangesPerStage = f.changesPerStage > 0 ? f.changesPerStage : 1, AllowMoves = f.allowMoves, BestStolen = f.bestStolen > 0 ? f.bestStolen : -1,
                Crystals = f.crystals, CrystalsPerMiss = f.crystalsPerMiss,
                TowerBudget = f.towerBudget, PromotionThreshold = f.promotionThreshold,
                TowerTypes = towers.AsReadOnly(), EnemyTypes = types, Stars = stars.AsReadOnly(),
                Pads = pads.AsReadOnly(), Stages = stages.AsReadOnly(), Presentation = look
            };
        }

        static bool TryEnum<T>(string text, out T value) where T : struct
        {
            value = default(T);
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (T v in Enum.GetValues(typeof(T)))
                if (string.Equals(v.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase)) { value = v; return true; }
            return false;
        }
    }
}
