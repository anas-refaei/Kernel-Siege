#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using KernelSiege;
using KernelSiege.UI;

// Creates a NEW additive scene. Never rewrites the user's SampleScene or existing assets.
public static class KernelSiegeStructureBuilder
{
    [MenuItem("Kernel Siege/Create Structure Preview Scene")]
    public static void CreatePreview()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var root = Node("KernelSiege_StructurePreview");
        var systems = Node("Systems", root.transform);
        var world = Node("World", root.transform);
        var runtime = Node("Runtime", root.transform);
        var templates = Node("PrefabTemplates_INACTIVE", root.transform);
        var flow = Node("GameFlow", systems.transform).AddComponent<GameFlowController>();
        var bindings = Node("SceneBindings", systems.transform).AddComponent<SceneBindings>();
        var playback = Node("Playback", systems.transform).AddComponent<PlaybackController>();
        Node("Audio", systems.transform).AddComponent<AudioSource>();
        flow.Scene = bindings; flow.Playback = playback; playback.Scene = bindings;
        bindings.PathRoot = Node("Path", world.transform).transform;
        bindings.PathTiles = new Transform[24];
        Cube("Ground", world.transform, new Vector3(11.5f, -0.3f, 0), new Vector3(28,0.4f,10));
        for (int i = 0; i < 24; i++)
            bindings.PathTiles[i] = Cube("Tile_" + i.ToString("00"), bindings.PathRoot,
                new Vector3(i,0,0), new Vector3(0.94f,0.12f,0.94f)).transform;
        bindings.SpawnPoint = Node("SpawnPoint", world.transform).transform;
        bindings.SpawnPoint.position = new Vector3(0,0.6f,0);
        bindings.VaultPoint = Cube("DataVault", world.transform,
            new Vector3(24,0.7f,0), new Vector3(1.5f,1.5f,1.5f)).transform;
        Node("CrystalCounterAnchor", bindings.VaultPoint).transform.localPosition = Vector3.up * 1.5f;
        bindings.TowerSlotsRoot = Node("TowerSlots", world.transform).transform;
        for (int i = 0; i < 4; i++)
        {
            var slot = Cube("Slot_" + i, bindings.TowerSlotsRoot,
                new Vector3(4 + i*5,0.15f,i%2==0 ? 2 : -2), new Vector3(1.5f,0.3f,1.5f));
            var view = slot.AddComponent<TowerSlotView>(); view.SlotIndex = i;
            view.BuildAnchor = Node("BuildAnchor", slot.transform).transform;
            view.BuildAnchor.localPosition = Vector3.up*0.7f;
        }
        bindings.EnemiesRoot = Node("Enemies", runtime.transform).transform;
        bindings.TowersRoot = Node("Towers", runtime.transform).transform;
        bindings.EffectsRoot = Node("Effects", runtime.transform).transform;
        var enemy = Cube("EnemyTemplate", templates.transform, Vector3.zero, Vector3.one*0.6f);
        var enemyView = enemy.AddComponent<EnemyView>(); enemyView.VisualRoot = enemy.transform;
        enemyView.HealthBarAnchor = Node("HealthBarAnchor", enemy.transform).transform;
        enemyView.LabelAnchor = Node("LabelAnchor", enemy.transform).transform;
        enemyView.HealthBarAnchor.localPosition = Vector3.up;
        enemyView.LabelAnchor.localPosition = Vector3.up*1.3f;
        var tower = Cube("TowerTemplate", templates.transform, Vector3.zero, Vector3.one);
        var towerView = tower.AddComponent<TowerView>();
        towerView.TurretPivot = Node("TurretPivot", tower.transform).transform;
        towerView.MuzzlePoint = Node("MuzzlePoint", towerView.TurretPivot).transform;
        towerView.RangeIndicator = Node("RangeIndicator", tower.transform).transform;
        // Scene templates are not prefab assets; convert them later before assigning prefab fields.
        templates.SetActive(false);
        var camera = Node("Main Camera", root.transform).AddComponent<Camera>();
        camera.tag = "MainCamera"; camera.orthographic = true; camera.orthographicSize = 15;
        camera.transform.position = new Vector3(11.5f,20,-16);
        camera.transform.LookAt(new Vector3(11.5f,0,0));
        camera.gameObject.AddComponent<AudioListener>();
        var light = Node("Directional Light", root.transform).AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(50,-30,0);
        var canvas = Node("UI_Canvas", root.transform).AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920,1080);
        canvas.gameObject.AddComponent<GraphicRaycaster>();
        var router = Node("ScreenRouter", systems.transform).AddComponent<ScreenRouter>();
        flow.Screens = router;
        router.MainMenu = Panel("MainMenu", canvas.transform, "Title", "TrialsButton", "LabButton", "CampaignButton", "QuitButton");
        router.TrialSelect = Panel("TrialSelect", canvas.transform, "LevelList", "AlgorithmDropdown", "StartButton", "BackButton");
        router.WaveEditor = Panel("WaveEditor", canvas.transform, "TaskRows", "AddTaskButton", "PresetDropdown", "SaveButton", "LoadButton", "RunAllButton", "BackButton");
        router.CampaignSetup = Panel("CampaignSetup", canvas.transform, "TowerPalette", "BudgetLabel", "StartButton", "BackButton");
        router.GameplayHUD = Panel("GameplayHUD", canvas.transform, "TurnLabel", "CrystalLabel", "AlgorithmLabel", "PlayButton", "PauseButton", "StepButton", "ResetButton", "SpeedSlider", "GanttRows");
        router.Results = Panel("Results", canvas.transform, "MetricsRows", "Averages", "OutcomeLabel", "ReplayButton", "CompareButton", "MenuButton");
        router.Comparison = Panel("Comparison", canvas.transform, "ComparisonRows", "GanttRows", "RecommendationLabel", "BackButton");
        router.PauseOverlay = Panel("PauseOverlay", canvas.transform, "ResumeButton", "MenuButton");
        router.ValidationMessages = Panel("ValidationMessages", canvas.transform, "MessageList");
        var editor = router.WaveEditor.AddComponent<WaveEditorController>();
        editor.TaskRowsRoot = router.WaveEditor.transform.Find("TaskRows");
        var results = router.Results.AddComponent<ResultsPresenter>();
        results.MetricsRowsRoot = router.Results.transform.Find("MetricsRows");
        results.GanttRowsRoot = router.Comparison.transform.Find("GanttRows");
        results.ComparisonRowsRoot = router.Comparison.transform.Find("ComparisonRows");
        var eventSystem = Node("EventSystem", root.transform);
        eventSystem.AddComponent<EventSystem>(); eventSystem.AddComponent<InputSystemUIInputModule>();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;
        Debug.Log("Structure preview created in a NEW additive unsaved scene. UI nodes are layout placeholders, not working controls. Save separately in Assets/Scenes/KernelSiege; do not overwrite SampleScene. Other open scenes may have cameras/listeners: close them before testing this preview.");
    }
    static GameObject Node(string name, Transform parent = null)
    {
        var node = new GameObject(name); node.transform.SetParent(parent, false); return node;
    }
    static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = name; cube.transform.SetParent(parent, false);
        cube.transform.localPosition = position; cube.transform.localScale = scale; return cube;
    }
    static GameObject Panel(string name, Transform parent, params string[] children)
    {
        var panel = new GameObject(name, typeof(RectTransform)); panel.transform.SetParent(parent, false);
        var rect = (RectTransform)panel.transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        foreach (string child in children)
        {
            var node = new GameObject(child, typeof(RectTransform)); node.transform.SetParent(panel.transform, false);
        }
        panel.SetActive(false); return panel;
    }
}
#endif
