using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Сборка игры для Quest.
// Build Quest APK - только собрать, Build and Run on Quest - собрать, поставить на очки по USB и запустить.
public static class PocketRiftBuild
{
    [MenuItem("Pocket Rift/Build Quest APK")]
    public static void BuildQuest()
    {
        Build(false);
    }

    [MenuItem("Pocket Rift/Build and Run on Quest")]
    public static void BuildAndRun()
    {
        Build(true);
    }

    static void Build(bool runOnHeadset)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        }

        // берём сцены из Build Settings
        List<string> scenes = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled)
            {
                scenes.Add(scene.path);
            }
        }

        Directory.CreateDirectory("Builds");
        BuildPlayerOptions options = new BuildPlayerOptions();
        options.scenes = scenes.ToArray();
        options.locationPathName = "Builds/PocketRift.apk";
        options.target = BuildTarget.Android;
        options.options = BuildOptions.None;
        if (runOnHeadset)
        {
            // Unity сам ставит APK на подключённые очки и запускает
            options.options = BuildOptions.AutoRunPlayer;
        }

        BuildReport report = BuildPipeline.BuildPlayer(options);
        bool success = report.summary.result == BuildResult.Succeeded;
        Debug.Log("Сборка: " + report.summary.result + ", ошибок: " + report.summary.totalErrors);

        if (runOnHeadset && !success)
        {
            EditorUtility.DisplayDialog("Pocket Rift",
                "Не получилось. Проверьте: очки подключены кабелем, включён режим разработчика, " +
                "в очках разрешена отладка по USB. Подробности в Console.", "OK");
        }

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}
