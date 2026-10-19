using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Menu: Pocket Rift > Build Quest APK  (batchmode: -executeMethod PocketRiftBuild.BuildQuest)</summary>
public static class PocketRiftBuild
{
    [MenuItem("Pocket Rift/Build Quest APK")]
    public static void BuildQuest()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        Directory.CreateDirectory("Builds");
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds/PocketRift.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        var s = report.summary;
        Debug.Log($"[PocketRiftBuild] {s.result}: {s.outputPath}, {s.totalSize / (1024f * 1024f):F1} MB, " +
                  $"{s.totalErrors} errors, {s.totalTime.TotalSeconds:F0}s");
        if (Application.isBatchMode)
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
