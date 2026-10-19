using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Menu: Pocket Rift > Build Quest APK          (batchmode: -executeMethod PocketRiftBuild.BuildQuest)
///       Pocket Rift > Build and Run on Quest   (headset connected by USB: build, install and start)
/// </summary>
public static class PocketRiftBuild
{
    [MenuItem("Pocket Rift/Build Quest APK")]
    public static void BuildQuest() => Build(run: false);

    [MenuItem("Pocket Rift/Build and Run on Quest")]
    public static void BuildAndRun() => Build(run: true);

    static void Build(bool run)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

        Directory.CreateDirectory("Builds");
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds/PocketRift.apk",
            target = BuildTarget.Android,
            // AutoRunPlayer: Unity installs the APK on the connected headset (adb) and starts it
            options = run ? BuildOptions.AutoRunPlayer : BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        var s = report.summary;
        Debug.Log($"[PocketRiftBuild] {s.result}: {s.outputPath}, {s.totalSize / (1024f * 1024f):F1} MB, " +
                  $"{s.totalErrors} errors, {s.totalTime.TotalSeconds:F0}s" + (run ? " (installed and started on the headset)" : ""));
        if (run && s.result != BuildResult.Succeeded)
            EditorUtility.DisplayDialog("Pocket Rift",
                "Build and Run failed. Check that the headset is connected by USB, developer mode is on " +
                "and USB debugging is allowed in the headset. Details are in the Console.", "OK");
        if (Application.isBatchMode)
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
    }
}
