# Object hierarchy and Inspector wiring

Generate preview with Kernel Siege > Create Structure Preview Scene, or construct manually:

KernelSiege_StructurePreview
  Systems
    GameFlow              [GameFlowController]
    SceneBindings         [SceneBindings]
    Playback              [PlaybackController]
    ScreenRouter          [ScreenRouter]
    Audio                 [AudioSource; configure clips later]
  World
    Ground                [Cube blockout]
    Path
      Tile_00 ... Tile_23  [Cubes; ordered by index, no physics-driven movement]
    SpawnPoint
    DataVault
      CrystalCounterAnchor
    TowerSlots
      Slot_0 ... Slot_3    [TowerSlotView, BoxCollider]
        BuildAnchor
  Runtime
    Enemies               [Spawned EnemyView instances]
    Towers                [Built TowerView instances]
    Effects               [Shot/impact instances]
  PrefabTemplates_INACTIVE
    EnemyTemplate         [EnemyView, Cube blockout]
      HealthBarAnchor
      LabelAnchor
    TowerTemplate         [TowerView, Cube blockout]
      TurretPivot
        MuzzlePoint
      RangeIndicator
  Main Camera             [Camera, AudioListener]
  Directional Light       [Light]
  UI_Canvas               [Canvas, CanvasScaler 1920x1080, GraphicRaycaster]
    MainMenu
      Title / TrialsButton / LabButton / CampaignButton / QuitButton
    TrialSelect
      LevelList / AlgorithmDropdown / StartButton / BackButton
    WaveEditor            [WaveEditorController]
      TaskRows / AddTaskButton / PresetDropdown / SaveButton / LoadButton / RunAllButton / BackButton
    CampaignSetup
      TowerPalette / BudgetLabel / StartButton / BackButton
    GameplayHUD
      TurnLabel / CrystalLabel / AlgorithmLabel / PlayButton / PauseButton / StepButton / ResetButton / SpeedSlider / GanttRows
    Results               [ResultsPresenter]
      MetricsRows / Averages / OutcomeLabel / ReplayButton / CompareButton / MenuButton
    Comparison
      ComparisonRows / GanttRows / RecommendationLabel / BackButton
    PauseOverlay
      ResumeButton / MenuButton
    ValidationMessages
      MessageList
  EventSystem             [EventSystem, InputSystemUIInputModule]

IMPORTANT: Nodes named Button/Label/Dropdown/Slider are PLACEHOLDER RectTransforms. Add the actual uGUI/TMP widgets, layout and controller callbacks later. All generated panels start inactive. No usable UI is promised by the preview.

## Actual prefab assets to author later
- Enemy.prefab: EnemyView on root, visual child with model/mesh, world-space HP and ID label. Runtime state stays in pure simulation, not this view.
- Tower.prefab: TowerView root, BaseVisual, TurretPivot, Barrel/MuzzlePoint, optional RangeIndicator. Four definitions supply algorithm/name/color; share equal gameplay stats.
- TowerSlot.prefab: collider for click targeting, BuildAnchor, optional highlight mesh.
- TaskRow.prefab: ID label, arrival/burst/priority input fields, validation label, delete button. Numeric validation must reject blank/non-numeric/negative and out-of-range values.
- MetricsRow.prefab: ID/arrival/burst/CT/TAT/WT/RT columns.
- GanttSegment.prefab: colored rect and label, width proportional to duration; idle grey. One row per tower in Campaign.
- ComparisonRow.prefab: algorithm + average WT/TAT/RT; best values highlighted independently.
- Shot/Impact.prefab: cosmetic only; no damage in collision callbacks.

## Inspector references already wired by preview builder
GameFlow.Scene -> Systems/SceneBindings; GameFlow.Playback -> Systems/Playback; GameFlow.Screens -> Systems/ScreenRouter.
Playback.Scene -> SceneBindings.
SceneBindings -> World/Path, ordered tiles, SpawnPoint, DataVault, TowerSlots, and Runtime roots.
ScreenRouter -> nine UI panels. WaveEditorController.TaskRowsRoot -> WaveEditor/TaskRows.
ResultsPresenter -> Results/MetricsRows, Comparison/GanttRows, Comparison/ComparisonRows.
TowerSlotView -> its BuildAnchor and stable SlotIndex. Enemy/TowerView -> template anchors.

## References still requiring authoring
SceneBindings.EnemyPrefab and TowerPrefab; all UI row prefabs; InitialWave; SelectedLevel; TowerView.Definition; actual UI callbacks/text refs. Convert inactive scene templates to real prefab assets before assigning prefab references.
Create assets via Assets > Create > Kernel Siege > Wave/Tower/Level.
Use sample wave: (ID,arrival,burst,priority) = (1,0,6,1), (2,1,2,0), (3,2,8,3), (4,3,3,2).
Create Sentinel/FCFS, Sniper/SJF, Finisher/SRTF, Guardian/Priority definitions with equal cost/range.

## Visual direction (suggestion, not a completed asset)
Low-poly sci-fi board; dark navy ground, cyan Data Vault/path accents; four tower colors with text labels (do not encode algorithms by color alone). HUD: controls top, board center, Gantt bottom, metrics in a readable results panel. Use simple primitive blockout until all algorithms pass tests. Avoid textures/models/packages until needed.
