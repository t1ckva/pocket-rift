using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// При запуске Unity, если открыта пустая сцена, открываем MR-сцену.
[InitializeOnLoad]
public static class PocketRiftOpenDefaultScene
{
    const string ScenePath = "Assets/Scenes/PocketRift_MR.unity";

    static PocketRiftOpenDefaultScene()
    {
        // только один раз за запуск редактора и не при сборке из командной строки
        if (Application.isBatchMode || SessionState.GetBool("PocketRiftSceneChecked", false))
        {
            return;
        }
        SessionState.SetBool("PocketRiftSceneChecked", true);
        EditorApplication.delayCall += OpenIfEmpty;
    }

    static void OpenIfEmpty()
    {
        var scene = EditorSceneManager.GetActiveScene();
        bool isEmpty = scene.path == "" && !scene.isDirty;
        if (isEmpty && !EditorApplication.isPlaying)
        {
            EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
