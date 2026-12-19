#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using KernelSiege;

// Keeps Assets/Resources/KernelSiegeArt.asset pointing at the FBX models in Assets/Art/Models.
[InitializeOnLoad]
public class KernelSiegeArtLibraryBuilder : AssetPostprocessor
{
    const string AssetPath = "Assets/Resources/KernelSiegeArt.asset";

    static KernelSiegeArtLibraryBuilder()
    {
        EditorApplication.delayCall += () => { if (AssetDatabase.LoadAssetAtPath<KernelSiegeArt>(AssetPath) == null) Rebuild(); };
    }

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        foreach (var path in imported)
        {
            var p = path.Replace('\\', '/');
            // new models, sounds or mission / level files: the library must reference them for player builds
            if (p.StartsWith("Assets/Art/Models/") || p.StartsWith("Assets/Audio/") || p.StartsWith("Assets/GameData/Missions/") || p.StartsWith("Assets/GameData/Levels/")) { EditorApplication.delayCall += Rebuild; return; }
        }
    }

    [MenuItem("Kernel Siege/Rebuild Art Library")]
    public static void Rebuild()
    {
        var art = AssetDatabase.LoadAssetAtPath<KernelSiegeArt>(AssetPath);
        if (art == null)
        {
            Directory.CreateDirectory("Assets/Resources");
            art = ScriptableObject.CreateInstance<KernelSiegeArt>();
            AssetDatabase.CreateAsset(art, AssetPath);
        }
        KernelSiegeArt.EditorFill(art);
        EditorUtility.SetDirty(art);
        AssetDatabase.SaveAssets();
    }
}
#endif
