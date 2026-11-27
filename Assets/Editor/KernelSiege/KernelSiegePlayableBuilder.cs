#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using KernelSiege;

public static class KernelSiegePlayableBuilder
{
    [MenuItem("Kernel Siege/Create Playable Scene")]
    public static void Create()
    {
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var app=new GameObject("KernelSiegeApp");app.AddComponent<KernelSiegeApp>();
        EditorSceneManager.MarkSceneDirty(scene);Selection.activeGameObject=app;
        Debug.Log("Playable scene created. Save it in Assets/Scenes/KernelSiege, then press Play. Existing SampleScene also works through GameManager.");
    }
}
#endif
