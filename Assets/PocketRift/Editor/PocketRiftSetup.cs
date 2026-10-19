using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-click project setup: import settings, URP materials, prefabs and the main scene.
/// Menu: Pocket Rift > Setup Project   (or batchmode: -executeMethod PocketRiftSetup.Run)
/// </summary>
public static class PocketRiftSetup
{
    const string Root = "Assets/PocketRift";
    const string TexDir = Root + "/Textures";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    const string ScenePath = "Assets/Scenes/PocketRift_Main.unity";

    [MenuItem("Pocket Rift/Setup Project")]
    public static void Run()
    {
        ConfigureTextures();
        CreateMaterials();
        ConfigureModels();
        BuildMapPrefab();
        BuildAllTowers();
        BuildScene();
        AssetDatabase.SaveAssets();
        Debug.Log("[PocketRift] Setup complete");
    }

    /// <summary>Re-import models and rebuild tower prefabs without touching any scene.</summary>
    [MenuItem("Pocket Rift/Update Towers (no scene changes)")]
    public static void UpdateTowers()
    {
        ConfigureTextures();
        CreateMaterials();
        ConfigureModels();
        BuildAllTowers();
        AssetDatabase.SaveAssets();
        Debug.Log("[PocketRift] Towers updated");
    }

    static void BuildAllTowers()
    {
        BuildTowerPrefab("MageTower", spinTarget: "Crystal", spin: 60f, bob: 0.06f);
        BuildTowerPrefab("FrostTower", spinTarget: "Head", spin: 70f, bob: 0f);
        BuildTowerPrefab("CannonTower", spinTarget: null, spin: 0f, bob: 0f, aimTarget: "Turret");
        BuildTowerPrefab("GoldWell", spinTarget: null, spin: 0f, bob: 0f, goldWell: true);
    }

    // ------------------------------------------------------------------ textures
    static void ConfigureTextures()
    {
        foreach (var path in Directory.GetFiles(TexDir, "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path.Replace('\\', '/'));
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Point;      // palette cells must not blend
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.sRGBTexture = true;
            ti.SaveAndReimport();
        }
    }

    // ------------------------------------------------------------------ materials
    static Material Lit(string name, string hex = "#FFFFFF", string baseMap = null, float smooth = 0.1f,
                        float emission = 0f)
    {
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        ColorUtility.TryParseHtmlString(hex, out var col);
        mat.SetColor("_BaseColor", col);
        if (baseMap != null)
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{baseMap}.png"));
        mat.SetFloat("_Smoothness", smooth);
        mat.SetFloat("_SpecularHighlights", smooth > 0.5f ? 1f : 0f);
        if (emission > 0)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", col * emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void CreateMaterials()
    {
        Lit("TD_Palette", baseMap: "TD_Palette");
        Lit("Water", "#4CBDEB", smooth: 0.3f);
        Lit("Tower_Palette", baseMap: "Tower_Palette");
        Lit("Crystal", "#C45CFF", smooth: 0.8f, emission: 1.6f);
        Lit("FrostTower_Palette", baseMap: "FrostTower_Palette");
        Lit("FrostCrystal", "#8FE3FF", smooth: 0.85f, emission: 1.2f);
        Lit("CannonTower_Palette", baseMap: "CannonTower_Palette");
        Lit("GoldWell_Palette", baseMap: "GoldWell_Palette");
        Lit("GoldLiquid", "#FFC63A", smooth: 0.7f, emission: 1.3f);
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ models
    static void ConfigureModels()
    {
        var guids = AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models" });
        foreach (var g in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importBlendShapes = false;
            mi.isReadable = false;
            mi.addCollider = path.Contains("/Map/");          // raycasts for placing towers
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;

            foreach (var name in new[] { "TD_Palette", "Water", "Tower_Palette", "Crystal",
                                         "FrostTower_Palette", "FrostCrystal", "CannonTower_Palette",
                                         "GoldWell_Palette", "GoldLiquid" })
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
            }
            mi.SaveAndReimport();
        }
    }

    static Transform Find(Transform t, string prefix)
    {
        return t.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name.StartsWith(prefix));
    }

    // ------------------------------------------------------------------ prefabs
    static GameObject BuildMapPrefab()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Map/TD_Map_Final.fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        go.name = "PocketRift_Map";

        var placement = go.AddComponent<MapPlacement>();
        go.AddComponent<BuildGrid>();
        placement.baseMarker = Find(go.transform, "Base");

        var wp = Find(go.transform, "Waypoints").gameObject.AddComponent<PathWaypoints>();
        wp.mapRoot = go.transform;
        wp.Collect();

        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
        {
            r.shadowCastingMode = r.name == "Water" ? ShadowCastingMode.Off : ShadowCastingMode.On;
            // NOT static: in MR the board is moved and scaled at runtime (static batching would freeze it)
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + "/PocketRift_Map.prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    static GameObject BuildTowerPrefab(string name, string spinTarget, float spin, float bob,
                                       string aimTarget = null, bool goldWell = false)
    {
        var root = new GameObject(name);
        var upgrade = root.AddComponent<TowerUpgrade>();
        upgrade.levels = new GameObject[3];
        for (int i = 0; i < 3; i++)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/{name}/{name}_L{i + 1}.fbx");
            var lvl = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            lvl.name = $"Level{i + 1}";
            lvl.transform.localPosition = Vector3.zero;

            if (spinTarget != null)
            {
                var top = Find(lvl.transform, $"{spinTarget}_L");
                var s = top.gameObject.AddComponent<CrystalSpin>();
                s.spinSpeed = spin + 15f * i;
                s.bobHeight = bob;
            }
            if (aimTarget != null)
            {
                var turret = Find(lvl.transform, $"{aimTarget}_L");
                var aim = turret.gameObject.AddComponent<TurretAim>();
                aim.range = 4f + 0.75f * i;
                aim.turnSpeed = 140f + 30f * i;
            }
            if (goldWell)
            {
                var well = lvl.AddComponent<GoldWell>();
                well.goldPerTick = new[] { 5, 8, 12 }[i];
                well.tickSeconds = new[] { 4f, 3.5f, 3f }[i];
                well.capacity = new[] { 40, 80, 150 }[i];
                well.spinSpeed = new[] { 90f, 120f, 70f }[i];
                // collider so the controller ray can hit the well
                var b = new Bounds(lvl.transform.position, Vector3.zero);
                foreach (var r in lvl.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                var col = lvl.AddComponent<BoxCollider>();
                col.center = lvl.transform.InverseTransformPoint(b.center);
                col.size = b.size;
            }

            var shards = Find(lvl.transform, "Shards_L");
            if (shards != null)
            {
                var ss = shards.gameObject.AddComponent<CrystalSpin>();
                ss.spinSpeed = -90f;
                ss.bobHeight = 0f;
            }
            upgrade.levels[i] = lvl;
        }
        upgrade.currentLevel = 0;
        foreach (var l in upgrade.levels) l.SetActive(l == upgrade.levels[0]);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/{name}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ------------------------------------------------------------------ scene
    static void BuildScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/PocketRift_Map.prefab");
        var map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab);
        map.transform.position = Vector3.zero;

        // light
        var light = Object.FindFirstObjectByType<Light>();
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.intensity = 1.3f;
        light.color = new Color(1f, 0.96f, 0.9f);
        light.shadows = LightShadows.Soft;

        // camera: behind the base (player side), looking at the field like Clash Royale
        var cam = Camera.main;
        var b = map.GetComponent<MapPlacement>().baseMarker.position;
        var bounds = new Bounds(map.transform.position, Vector3.zero);
        foreach (var r in map.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
        Vector3 center = bounds.center;
        // look along the long axis of the board, from the base side
        Vector3 dir = bounds.size.x > bounds.size.z
            ? new Vector3(Mathf.Sign(b.x - center.x), 0, 0)
            : new Vector3(0, 0, Mathf.Sign(b.z - center.z));
        cam.transform.position = center + dir * 25f + Vector3.up * 34f;
        cam.transform.LookAt(center + dir * 2.5f);
        cam.fieldOfView = 50f;
        cam.farClipPlane = 300f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        ColorUtility.TryParseHtmlString("#CFE8F5", out var sky);
        cam.backgroundColor = sky;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.85f, 0.92f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.7f, 0.75f, 0.8f);
        RenderSettings.ambientGroundColor = new Color(0.45f, 0.45f, 0.4f);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

        Directory.CreateDirectory("Docs/Screenshots");
        Capture(cam, "Docs/Screenshots/Unity_Scene_Landscape.png", 1920, 1080);
        Capture(cam, "Docs/Screenshots/Unity_Scene_Portrait.png", 1080, 1920);
    }

    static void Capture(Camera cam, string path, int w, int h)
    {
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = prev;
        RenderTexture.active = null;
        Object.DestroyImmediate(tex);
        rt.Release();
        Debug.Log("[PocketRift] screenshot " + path);
    }
}
