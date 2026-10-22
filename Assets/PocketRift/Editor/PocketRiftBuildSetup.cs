using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Adds the tower building system to the MR scene.
/// Menu: Pocket Rift > Add Build System to MR Scene   (batchmode: -executeMethod PocketRiftBuildSetup.Run)
///       Pocket Rift > Check Build Grid               (prints the buildable cells map to the Console)
/// </summary>
public static class PocketRiftBuildSetup
{
    const string MRScene = "Assets/Scenes/PocketRift_MR.unity";
    const string MatDir = "Assets/PocketRift/Materials";
    const string PrefabDir = "Assets/PocketRift/Prefabs";

    [MenuItem("Pocket Rift/Add Build System to MR Scene")]
    public static void Run()
    {
        ImportTMPEssentials();
        var ui = UnlitMaterial("MR_UI", Color.white, transparent: false);
        var ghost = UnlitMaterial("MR_Ghost", new Color(0.3f, 1f, 0.45f, 0.45f), transparent: true);
        AddGridToMapPrefab();

        var scene = EditorSceneManager.OpenScene(MRScene, OpenSceneMode.Single);
        var map = Object.FindFirstObjectByType<MapPlacement>();
        var placer = Object.FindFirstObjectByType<MRBoardPlacer>();
        if (map == null || placer == null)
        {
            Debug.LogError("[PocketRiftBuild] MR scene has no map or BoardPlacer - run Pocket Rift > Setup MR (Quest) first");
            return;
        }
        var grid = map.GetComponent<BuildGrid>() ?? map.gameObject.AddComponent<BuildGrid>();

        var bm = Object.FindFirstObjectByType<BuildManager>();
        if (bm == null) bm = new GameObject("BuildSystem").AddComponent<BuildManager>();
        bm.board = map;
        bm.grid = grid;
        bm.placer = placer;
        bm.rayOrigin = placer.rayOrigin;
        bm.leftHand = FindDeep("LeftControllerAnchor");
        bm.viewerCamera = placer.viewer != null ? placer.viewer.GetComponent<Camera>() : Camera.main;
        bm.uiMaterial = ui;
        bm.ghostMaterial = ghost;
        bm.towers = new[]
        {
            Def("MageTower", "Mage", new[] { 70, 105, 175 }, new[] { 4.5f, 5f, 5.5f }, "#8E5CF5"),
            Def("FrostTower", "Frost", new[] { 60, 90, 150 }, new[] { 3.5f, 4f, 4.5f }, "#4FB8E8"),
            Def("CannonTower", "Cannon", new[] { 50, 75, 125 }, new[] { 4f, 4.75f, 5.5f }, "#D9663A"),
            Def("GoldWell", "Gold Well", new[] { 80, 120, 200 }, new[] { 0f, 0f, 0f }, "#E3A92B"),
        };
        EditorUtility.SetDirty(bm);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[PocketRiftBuild] Build system added: {bm.towers.Length} buildings, left hand: {(bm.leftHand ? "ok" : "missing")}");
    }

    static TowerDef Def(string prefab, string label, int[] costs, float[] range, string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out var c);
        var p = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{prefab}.prefab");
        if (p == null) Debug.LogError($"[PocketRiftBuild] prefab not found: {prefab}");
        return new TowerDef { id = prefab, label = label, prefab = p, costs = costs, range = range, color = c };
    }

    static Transform FindDeep(string name) =>
        Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
              .FirstOrDefault(t => t.name == name);

    static void AddGridToMapPrefab()
    {
        string path = $"{PrefabDir}/PocketRift_Map.prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        if (root.GetComponent<BuildGrid>() == null) root.AddComponent<BuildGrid>();
        // the board moves in MR -> no static flags (static batching would freeze the meshes in place)
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    // ------------------------------------------------------------------ materials
    static Material UnlitMaterial(string name, Color color, bool transparent)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        return m;
    }

    // ------------------------------------------------------------------ TextMeshPro essentials (default font)
    static void ImportTMPEssentials()
    {
        if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0) return;
        var pkg = Directory.GetFiles("Library/PackageCache", "TMP Essential Resources.unitypackage", SearchOption.AllDirectories)
                           .FirstOrDefault();
        if (pkg == null)
        {
            Debug.LogError("[PocketRiftBuild] TMP Essential Resources.unitypackage not found");
            return;
        }
        AssetDatabase.ImportPackage(pkg, false);
        AssetDatabase.Refresh();
        Debug.Log("[PocketRiftBuild] imported TMP Essential Resources");
    }

    // ------------------------------------------------------------------ quality + room source
    [MenuItem("Pocket Rift/Fix: Full Resolution + Real Room on Headset")]
    public static void FixQualityAndRoom()
    {
        foreach (var path in new[] { "Assets/Settings/Mobile_RPAsset.asset", "Assets/Settings/PC_RPAsset.asset" })
        {
            var rp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(path);
            if (rp == null) continue;
            rp.renderScale = 1f;
            EditorUtility.SetDirty(rp);
            Debug.Log($"[PocketRiftBuild] {path}: render scale 1.0, MSAA {rp.msaaSampleCount}x");
        }
        AssetDatabase.SaveAssets();

        if (EditorSceneManager.GetActiveScene().path != MRScene)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(MRScene, OpenSceneMode.Single);
        }
        var mruk = Object.FindFirstObjectByType<Meta.XR.MRUtilityKit.MRUK>(FindObjectsInactive.Include);
        if (mruk == null)
        {
            Debug.LogError("[PocketRiftBuild] MRUK not found in the MR scene");
            return;
        }
        if (mruk.GetComponent<MRRoomSource>() == null) mruk.gameObject.AddComponent<MRRoomSource>();
        var scene = EditorSceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[PocketRiftBuild] MRRoomSource added: headset uses the real scanned room, desktop uses the sample room");
    }

    // ------------------------------------------------------------------ grid check
    [MenuItem("Pocket Rift/Check Build Grid")]
    public static void CheckGrid()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/PocketRift_Map.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.position = new Vector3(0, -500, 0);
        var grid = go.GetComponent<BuildGrid>() ?? go.AddComponent<BuildGrid>();
        if (grid.EnsureReady())
        {
            string ascii = grid.DebugAscii();
            int free = ascii.Count(ch => ch == '.');
            Debug.Log($"[PocketRiftBuild] grid {grid.Width}x{grid.Height}, buildable cells: {free}\n{ascii}");
        }
        else Debug.LogError("[PocketRiftBuild] grid not ready (no Ground collider?)");
        Object.DestroyImmediate(go);
    }
}
