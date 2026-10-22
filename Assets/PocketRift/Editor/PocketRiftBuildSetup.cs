using UnityEditor;
using UnityEngine;

// Проверка сетки строительства: выводит в консоль карту клеток.
// Меню: Pocket Rift > Check Build Grid
public static class PocketRiftBuildSetup
{
    [MenuItem("Pocket Rift/Check Build Grid")]
    public static void CheckGrid()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PocketRift/Prefabs/PocketRift_Map.prefab");
        GameObject map = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        // ставим подальше, чтобы лучи не задевали другие объекты сцены
        map.transform.position = new Vector3(0f, -500f, 0f);

        BuildGrid grid = map.GetComponent<BuildGrid>();
        if (grid.EnsureReady())
        {
            Debug.Log("Сетка " + grid.width + "x" + grid.height + "\n" + grid.DebugText());
        }
        else
        {
            Debug.LogError("Сетка не посчиталась (нет коллайдера травы?)");
        }

        Object.DestroyImmediate(map);
    }
}
