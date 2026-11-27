# Kernel Siege - Project Structure

## Scope and source
This is a STRUCTURE milestone, not a finished game. Based on actual PDF pages 2-3 of PpppROJ01_CIE302.pdf (proposal) and the course requirements in Operating System Project.pdf. Proposal: Unity 6 LTS/URP/C#, deterministic 3D turn-based tower defense. Installed Editor currently 6000.6.11f1; do not change versions during this milestone.

## Start here
- Existing SampleScene + attached GameManager still run the FCFS Console demo.
- Unity menu: Kernel Siege > Create Structure Preview Scene.
- This creates a NEW additive UNSAVED scene with blockout geometry and placeholder hierarchy. It does not automatically edit SampleScene or save/overwrite any assets.
- Save the new scene separately as Assets/Scenes/KernelSiege/KernelSiegePreview.unity. Close other scenes before testing it to avoid duplicate cameras/listeners.
- Preview is NOT gameplay: UI children are empty RectTransforms, all panels initially inactive, no actual Buttons/Text/Dropdowns or callbacks yet. Towers/enemies are inactive scene templates, NOT saved prefabs.
- FCFS Console demo and structure preview are separate; the preview does not attach legacy GameManager.

## Current files and responsibility
Assets/Scripts/
  ProcessData.cs                     Existing input DTO; ID/arrival/burst/priority
  SchedulerResult.cs                 Existing process metrics + [start,end) execution segments
  FCFSScheduler.cs                   Working pure C# FCFS
  GameManager.cs                     Existing FCFS Console demo only
  Core/
    GameTypes.cs                     Mode/algorithm/enemy/playback enums
    GameRules.cs                     Shared proposal constants
  Data/
    WaveDefinition.cs                ScriptableObject wave + independent input copy
    TowerDefinition.cs               Algorithm/name/equal range and cost/visual color
    LevelDefinition.cs               Mode/wave/path/budget/win target
  Scheduling/
    IScheduler.cs                    Shared single CPU scheduler interface
    FCFSAdapter.cs                   Adapts existing FCFS without moving existing files
    SJFScheduler.cs                  EXPLICIT NOT-IMPLEMENTED scaffold
    SRTFScheduler.cs                 EXPLICIT NOT-IMPLEMENTED scaffold
    PriorityScheduler.cs             EXPLICIT NOT-IMPLEMENTED scaffold
    SchedulerFactory.cs              Algorithm selection; only FCFS works today
  Simulation/
    SimulationModels.cs              Enemy/tower state, per-turn action, replay snapshots
    ICampaignSimulator.cs            Contract only; separate multi-tower simulation
  Modes/
    GameFlowController.cs            Inspector wiring; mode navigation not implemented
  Presentation/
    SceneBindings.cs                 Scene roots, path nodes and future prefab references
    EnemyView.cs                     Visual/HP/label anchors only
    TowerView.cs                     Turret/muzzle/range anchors only
    TowerSlotView.cs                 Slot ID and build anchor only
    PlaybackController.cs            Wiring/state shell; no playback implemented
  UI/
    ScreenRouter.cs                  References to screens; routing not implemented
    WaveEditorController.cs          Row/preset references; input/save not implemented
    ResultsPresenter.cs              Row references; tables/Gantt not implemented
  Infrastructure/
    IWaveStorage.cs                  Save/load contract only
  Validation/                        Future shared parsing and wave validation
Assets/Editor/KernelSiege/
  KernelSiegeStructureBuilder.cs     Editor-only preview generator
Assets/GameData/{Waves,Towers,Levels}/
Assets/Prefabs/{Enemies,Towers,World,UI,Effects}/
Assets/Art/{Materials,Models,Textures}/
Assets/Audio/{Music,SFX}/
Assets/Tests/{EditMode,PlayMode}/
Assets/Documentation/                This architecture, object setup, next-chat handoff and plan

Existing scripts remain at their old paths to preserve .meta GUIDs/scene references. Unity generates metadata for newly added files; commit those .meta files with sources. No assemblies or package dependencies were changed. Namespaces for new code: KernelSiege and KernelSiege.UI. Existing DTO/scheduler classes stay global for compatibility.

## Data flow
Wave editor -> parse + validate -> independent ProcessData copies -> scheduler -> metrics + execution timeline -> immutable per-turn replay -> 3D playback + Gantt + tables.
Campaign: validated wave + tower placements + level rules -> separate integer campaign simulator -> deep-copied snapshots -> same presentation layer.
Unity frame time MUST NOT determine scheduling results. Playback speed changes animation duration only.

## Proposal rules
- 1 turn = 1 CPU time unit; arrival is integer >=0, burst is 1..30, priority is 0..3, 1..15 tasks.
- FCFS: earliest arrival, lock target until completion.
- SJF: smallest ORIGINAL burst among arrived jobs; non-preemptive.
- SRTF: smallest REMAINING HP every turn; preemptive.
- Priority: greatest priority number; non-preemptive.
- Ties: earlier arrival, then smaller numeric process ID.
- All towers: damage=1 per turn, identical range/cost. Sentinel=FCFS, Sniper=SJF, Finisher=SRTF, Guardian=Priority.
- At most one tower targets an enemy in a turn.
- Per turn: spawn arrivals -> update ready queues -> assign targets -> apply damage -> advance surviving enemies -> record snapshot. Destroyed enemies do not move. Record completions at end boundary t+1.
- CT = exclusive end time. TAT=CT-arrival; WT=TAT-original burst; RT=first shot-arrival.
- Trials and Lab use ONE tower with full coverage and no losses: every process must finish to allow fair comparisons.
- Campaign starts with 20 crystals. Win if at least target remains when wave ends. Wave ends when every enemy is destroyed or escaped.

## Explicit campaign design decisions for next implementation
The proposal leaves details to resolve. Suggested deterministic rules (not claimed as PDF requirements):
1. Allocate towers by increasing stable TowerId; reserve target IDs before assigning another tower.
2. Retain a non-preemptive target lock while it lives. To reconcile locking with finite range, PAUSE fire when out of range; do not silently switch. Release on destruction/escape. Confirm playability in level design.
3. For SRTF reconsider eligible unreserved targets each turn.
4. Mark escaped jobs separately; no CT, TAT or full-burst WT is defined for them. Display campaign completion-only averages with explicit completed/escaped counts; compare pure schedulers only in Lab.
5. Use priority/crystals carried as the crystal loss on escape and clamp vault crystals to >=0. This couples priority and loss as in the proposal; test zero-priority escapes.
6. Comparison recommendation: lowest average WT, deterministic tie order FCFS/SJF/SRTF/Priority; show ties rather than claiming a unique winner.

## Scenes
Plan a single gameplay scene with screen panels for the first playable version. Do not split into many scenes before routing works. Later optional MainMenu scene can load gameplay. Keep SampleScene as the demo during migration.

## Not implemented
SJF/SRTF/Priority, campaign engine, wave editor input/presets/JSON, placement/budget, moving/spawning enemies, shots/turret animation, actual UI widgets, screen navigation, audio, comparisons and highlighting, replay player, saved prefab assets, level/wave/tower ScriptableObject assets, final styling and report. Stubs throw on missing algorithm implementation; never show fabricated results.

## Structure verification completed
All existing and new runtime scripts plus the editor builder compiled successfully using Unity's Roslyn compiler against the installed Unity 6000.6.11f1 engine/editor/UI/InputSystem assemblies (UNITY_EDITOR defined). Compiler output was written to a temporary path outside Assets. This is a compile check, NOT a Play Mode or visual scene test. The structure preview generator has not been run. No existing scene, package manifest, prefab, .meta GUID or input DTO was overwritten for this milestone. Existing GameManager remains the previously implemented FCFS demo.
