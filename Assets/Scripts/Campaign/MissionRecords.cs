using System.Collections.Generic;
namespace KernelSiege
{
    // Everything the Defense Campaign simulation produces. Pure data, deep-copied, never shared with the
    // running simulation. Turn t means "time unit [t, t+1)"; a destroyed process has CT = t + 1.

    // Process states of an enemy during one turn.
    //   New        : on the road, outside every tower's range (in no ready queue yet)
    //   Ready      : in the range (ready queue) of at least one tower, not shot this turn
    //   Running    : shot by a tower this turn
    //   Terminated : destroyed in an earlier turn (completed)
    //   Missed     : reached the Crystal Tower in an earlier turn (missed deadline)
    public enum ProcessState { NotArrived, New, Ready, Running, Terminated, Missed }

    public enum MissionEventKind
    {
        Arrived,      // enemy appears at the gate (tile 0)
        Dispatched,   // a free tower picks a new target (Pad, EnemyId)
        LeftRange,    // a tower's locked target left its range: the lock is released (Pad, EnemyId)
        Migrated,     // enemy hit by a different tower than its previous hit (FromPad -> Pad)
        Destroyed,    // enemy destroyed = completed process (Pad = the tower credited)
        Missed,       // enemy reached the Crystal Tower and stole crystals (missed deadline)
        Defeat,       // all crystals stolen: the run stops
        Preempted     // a preemptive tower (Finisher, SRTF) dropped this enemy for a weaker one (Pad, EnemyId)
    }

    public sealed class MissionEvent
    {
        public int Turn;
        public MissionEventKind Kind;
        public int EnemyId;    // 0 = none
        public int Pad;        // 0 = none
        public int FromPad;    // Migrated only
        public override string ToString() { return "t" + Turn + " " + Kind + (EnemyId > 0 ? " E" + EnemyId : "") + (FromPad > 0 ? " pad" + FromPad + "->" : "") + (Pad > 0 ? " pad" + Pad : ""); }
    }

    public sealed class TowerPlacement
    {
        public int Pad;                       // also the tower id and its turn order
        public SchedulingAlgorithm Algorithm;
        public TowerPlacement() { }
        public TowerPlacement(int pad, SchedulingAlgorithm algorithm) { Pad = pad; Algorithm = algorithm; }
        public override string ToString() { return "pad " + Pad + " " + Algorithm; }
    }

    // One tower in one turn.
    public sealed class TowerTurn
    {
        public int Pad;
        public SchedulingAlgorithm Algorithm;
        public int? Target;                   // enemy shot this turn (null = idle)
        public bool LockKept;                 // true = kept its locked target (non-preemptive), false = new pick
        public List<int> ReadyQueue = new List<int>();   // waiting enemies (target excluded), in algorithm order
        public int CompletedTotal;            // processes completed by this pad so far (earlier stages included)
        public int QuantumLeft;               // Round Robin: turns left in the running quantum after this turn (0 = none)
    }

    // One enemy in one turn.
    public sealed class EnemyTurn
    {
        public int Id;
        public ProcessState State;
        public int Tile;                      // tile it stands on this turn (-1 = not arrived; RoadLength = at the Crystal Tower)
        public int FromTile;                  // tile it stood on last turn (= Tile on its spawn turn)
        public int HP;                        // HP after this turn's shot
        public int NextTile;                  // tile after this turn's move (= Tile if it did not move)
    }

    public sealed class MissionTurn
    {
        public int Turn;
        public int CrystalsLeft;              // after this turn
        public List<TowerTurn> Towers = new List<TowerTurn>();
        public List<EnemyTurn> Enemies = new List<EnemyTurn>();
        public List<MissionEvent> Events = new List<MissionEvent>();
    }

    public sealed class EnemyMetrics
    {
        public int Id;
        public EnemyPreset Type;
        public int Arrival, Burst, Crystals, Speed;
        public int? FirstHit;                 // turn of the first hit
        public int? CompletionTime;           // CT (destroyed only)
        public bool Missed;                   // reached the Crystal Tower (missed deadline)
        public int? MissedTurn;
        public int Stolen;                    // crystals it took when it reached the Crystal Tower / Core
        public int Road;                      // road index (Mission 2: 0 = A, 1 = B)
        public bool Unresolved;               // still on the road when a defeat stopped the run
        public List<int> TowersHit = new List<int>();   // pads in the order they first hit it
        public int Migrations;                // times the hitting tower changed between consecutive hits
        public int? KilledBy;                 // pad credited with the completion
        public bool Completed { get { return CompletionTime.HasValue; } }
        public int? Turnaround { get { return CompletionTime.HasValue ? CompletionTime - Arrival : null; } }
        public int? Waiting { get { return CompletionTime.HasValue ? CompletionTime - Arrival - Burst : null; } }
        public int? Response { get { return FirstHit.HasValue && CompletionTime.HasValue ? FirstHit - Arrival : null; } }
        public bool Migrated { get { return TowersHit.Count > 1; } }
    }

    public sealed class TowerMetrics
    {
        public int Pad;
        public SchedulingAlgorithm Algorithm;
        public int BusyTurns, IdleTurns;
        public double Utilization;            // busy / stage turns, 0..1
        public int Completed;                 // this stage
        public int CompletedTotal;            // including earlier stages (feeds promotion)
        public double AverageQueue;           // average ready-queue length over the stage's turns
        public int MaxQueue;
        public int TargetSwitches;            // target changed between consecutive busy turns
        public int LeftRangeReleases;         // locks released because the target left the range
    }

    public sealed class StageResult
    {
        public int StageIndex;
        public string StageName;
        public List<TowerPlacement> Placements = new List<TowerPlacement>();
        public List<MissionTurn> Turns = new List<MissionTurn>();
        public List<EnemyMetrics> Enemies = new List<EnemyMetrics>();
        public List<TowerMetrics> Towers = new List<TowerMetrics>();
        public int CrystalsAtStart, CrystalsLeft, CrystalsStolen;
        public int CompletedCount, MissedCount, UnresolvedCount, Migrations;
        public bool Defeated;
        // Averages over COMPLETED processes only; missed deadlines are reported separately.
        public double AverageCompletion, AverageTurnaround, AverageWaiting, AverageResponse;
        public int TotalTurns { get { return Turns.Count; } }
        public TowerMetrics Tower(int pad) { return Towers.Find(t => t.Pad == pad); }
        public EnemyMetrics Enemy(int id) { return Enemies.Find(e => e.Id == id); }
    }

    public sealed class MissionResult
    {
        public List<StageResult> Stages = new List<StageResult>();
        public int CrystalsStart, CrystalsLeft, TotalStolen;
        public bool Defeated;
        public int Stars;                     // 0 on defeat
        public bool Finished { get { return !Defeated; } }
    }
}
