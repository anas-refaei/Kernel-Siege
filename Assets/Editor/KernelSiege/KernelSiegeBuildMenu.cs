#if UNITY_EDITOR
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Kernel Siege > Build Windows Player: builds the scenes in the build settings for Windows 64-bit into
// Builds/KernelSiege/KernelSiege.exe (Builds/ is git-ignored), without needing a build profile asset.
public static class KernelSiegeBuildMenu
{
    public const string Output = "Builds/KernelSiege/KernelSiege.exe";

    [MenuItem("Kernel Siege/Build Windows Player")]
    public static void BuildWindows()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) { Debug.LogError("Build: no scene is enabled in the build settings."); return; }
        var options = new BuildPlayerOptions { scenes = scenes, locationPathName = Output, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None };
        var report = BuildPipeline.BuildPlayer(options);
        var s = report.summary;
        if (s.result == BuildResult.Succeeded)
        {
            Debug.Log("Build: succeeded, " + (s.totalSize / (1024 * 1024)) + " MB in " + s.totalTime.TotalSeconds.ToString("0") + " s: " + System.IO.Path.GetFullPath(Output));
            EditorUtility.RevealInFinder(Output);
        }
        else Debug.LogError("Build: " + s.result + " with " + s.totalErrors + " errors (see the Console).");
    }
}
#endif
