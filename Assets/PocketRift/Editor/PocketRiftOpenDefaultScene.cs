using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// When the Editor starts with an empty "Untitled" scene (fresh clone, or after batch builds),
/// opens the main MR scene automatically. Runs once per Editor launch and never in batch mode.
/// </summary>
[InitializeOnLoad]
public static class PocketRiftOpenDefaultScene
{
    const string ScenePath = "Assets/Scenes/PocketRift_MR.unity";
    const string CheckedKey = "PocketRift_DefaultSceneChecked";

    static PocketRiftOpenDefaultScene()
    {
        if (Application.isBatchMode || SessionState.GetBool(CheckedKey, false)) return;
        SessionState.SetBool(CheckedKey, true);
        EditorApplication.delayCall += OpenIfEmpty;
    }

    static void OpenIfEmpty()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var active = EditorSceneManager.GetActiveScene();
        bool untitled = string.IsNullOrEmpty(active.path) && !active.isDirty && EditorSceneManager.sceneCount == 1;
        if (untitled && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("[PocketRift] Opened " + ScenePath);
        }
    }
}
