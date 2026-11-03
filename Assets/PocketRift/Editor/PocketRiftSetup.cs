using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Настройка проекта: импорт моделей, материалы, префабы и сцена для просмотра карты.
// Меню: Pocket Rift > Setup Project
public static class PocketRiftSetup
{
    const string Root = "Assets/PocketRift";
    const string TexDir = Root + "/Textures";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    const string MainScene = "Assets/Scenes/PocketRift_Main.unity";
    const string MRScene = "Assets/Scenes/PocketRift_MR.unity";

    static string[] materialNames =
    {
        "TD_Palette", "Water", "Tower_Palette", "Crystal", "FrostTower_Palette",
        "FrostCrystal", "CannonTower_Palette", "GoldWell_Palette", "GoldLiquid",
        "Goblin_Palette", "Orc_Palette", "Skeleton_Palette", "Dragon_Palette", "Ogre_Palette", "KingTower_Palette"
    };

    // мобы (модели в Models/Enemies)
    static string[] enemyNames = { "Goblin", "Orc", "Skeleton", "Dragon", "Ogre" };

    // ядро пушки (своей модели нет, только материал)
    const string CannonballMaterial = "Cannonball";
    const string TrailMaterial = "ProjectileTrail";

    [MenuItem("Pocket Rift/Setup Project")]
    public static void Run()
    {
        SetupTextures();
        CreateMaterials();
        SetupModels();
        CreateMapPrefab();
        CreateAllTowers();
        CreateEnemyPrefabs();
        CreateMainScene();
        AssetDatabase.SaveAssets();
        Debug.Log("Проект настроен");
    }

    // пересобрать модели и префабы башен, сцены не трогаем
    [MenuItem("Pocket Rift/Update Towers (no scene changes)")]
    public static void UpdateTowers()
    {
        SetupTextures();
        CreateMaterials();
        SetupModels();
        CreateAllTowers();
        CreateEnemyPrefabs();
        AssetDatabase.SaveAssets();
        Debug.Log("Башни обновлены");
    }

    static void CreateAllTowers()
    {
        CreateTowerPrefab("MageTower");
        CreateTowerPrefab("FrostTower");
        CreateTowerPrefab("CannonTower");
        CreateTowerPrefab("GoldWell");
    }

    // палитры: без сглаживания и mip-уровней, иначе цвета смешиваются
    static void SetupTextures()
    {
        foreach (string file in Directory.GetFiles(TexDir, "*.png"))
        {
            string path = file.Replace('\\', '/');
            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }

    static Material CreateMaterial(string name, string hexColor, string texture, float smoothness, float emission)
    {
        string path = MatDir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }

        Color color;
        ColorUtility.TryParseHtmlString(hexColor, out color);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);

        if (texture != null)
        {
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/" + texture + ".png"));
        }

        // светящиеся материалы (кристаллы, золото)
        if (emission > 0f)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    // след снарядов: без освещения, цвет берётся из самого следа
    static void CreateTrailMaterial()
    {
        string path = MatDir + "/" + TrailMaterial + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", Color.white);
        EditorUtility.SetDirty(mat);
    }

    static void CreateMaterials()
    {
        CreateMaterial("TD_Palette", "#FFFFFF", "TD_Palette", 0.1f, 0f);
        CreateMaterial("Water", "#4CBDEB", null, 0.3f, 0f);
        CreateMaterial("Tower_Palette", "#FFFFFF", "Tower_Palette", 0.1f, 0f);
        CreateMaterial("Crystal", "#C45CFF", null, 0.8f, 1.6f);
        CreateMaterial("FrostTower_Palette", "#FFFFFF", "FrostTower_Palette", 0.1f, 0f);
        CreateMaterial("FrostCrystal", "#8FE3FF", null, 0.85f, 1.2f);
        CreateMaterial("CannonTower_Palette", "#FFFFFF", "CannonTower_Palette", 0.1f, 0f);
        CreateMaterial("GoldWell_Palette", "#FFFFFF", "GoldWell_Palette", 0.1f, 0f);
        CreateMaterial("GoldLiquid", "#FFC63A", null, 0.7f, 1.3f);
        CreateMaterial(CannonballMaterial, "#33333B", null, 0.5f, 0f);
        foreach (string name in enemyNames)
        {
            CreateMaterial(name + "_Palette", "#FFFFFF", name + "_Palette", 0.1f, 0f);
        }
        CreateMaterial("KingTower_Palette", "#FFFFFF", "KingTower_Palette", 0.1f, 0f);
        CreateTrailMaterial();
        AssetDatabase.SaveAssets();
    }

    static void SetupModels()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.globalScale = 1f;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            // коллайдеры только у карты (для луча)
            importer.addCollider = path.Contains("/Map/");

            // подменяем материалы из FBX на наши
            foreach (string name in materialNames)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat);
            }
            importer.SaveAndReimport();
        }
    }

    // поиск дочернего объекта по началу имени
    static Transform FindChild(Transform parent, string namePrefix)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith(namePrefix))
            {
                return child;
            }
        }
        return null;
    }

    static void CreateMapPrefab()
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Map/TD_Map_Final.fbx");
        GameObject map = (GameObject)PrefabUtility.InstantiatePrefab(model);
        map.name = "PocketRift_Map";

        MapPlacement placement = map.AddComponent<MapPlacement>();
        placement.baseMarker = FindChild(map.transform, "Base");
        map.AddComponent<BuildGrid>();

        PathWaypoints waypoints = FindChild(map.transform, "Waypoints").gameObject.AddComponent<PathWaypoints>();

        // точки маршрута приходят из Blender с его осями (Z вверх), переводим в оси Unity (Y вверх).
        // переводим позицию относительно корня доски (родитель Waypoints без поворота)
        Vector3 parentPos = waypoints.transform.localPosition;
        foreach (Transform point in waypoints.transform)
        {
            Vector3 p = parentPos + point.localPosition;
            Vector3 fixedPos = new Vector3(p.x, p.z, -p.y);
            point.localPosition = fixedPos - parentPos;
        }

        waypoints.mapRoot = map.transform;
        waypoints.Collect();

        foreach (MeshRenderer r in map.GetComponentsInChildren<MeshRenderer>())
        {
            if (r.name == "Water")
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            // доска двигается в MR, поэтому не static
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
        }

        PrefabUtility.SaveAsPrefabAsset(map, PrefabDir + "/PocketRift_Map.prefab");
        Object.DestroyImmediate(map);
    }

    // префаб башни: три уровня внутри + скрипты
    static void CreateTowerPrefab(string name)
    {
        GameObject root = new GameObject(name);
        TowerUpgrade upgrade = root.AddComponent<TowerUpgrade>();
        upgrade.levels = new GameObject[3];

        for (int i = 0; i < 3; i++)
        {
            string modelPath = Root + "/Models/" + name + "/" + name + "_L" + (i + 1) + ".fbx";
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            GameObject level = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            level.name = "Level" + (i + 1);
            level.transform.localPosition = Vector3.zero;

            if (name == "MageTower")
            {
                CrystalSpin spin = FindChild(level.transform, "Crystal_L").gameObject.AddComponent<CrystalSpin>();
                spin.spinSpeed = 60f + 15f * i;
                spin.bobHeight = 0.06f;
            }

            if (name == "FrostTower")
            {
                CrystalSpin spin = FindChild(level.transform, "Head_L").gameObject.AddComponent<CrystalSpin>();
                spin.spinSpeed = 70f + 15f * i;
                spin.bobHeight = 0f;
            }

            if (name == "CannonTower")
            {
                TurretAim aim = FindChild(level.transform, "Turret_L").gameObject.AddComponent<TurretAim>();
                aim.turnSpeed = 140f + 30f * i;
            }

            if (name == "GoldWell")
            {
                SetupGoldWell(level, i);
            }

            // осколки на 3 уровне крутятся в обратную сторону
            Transform shards = FindChild(level.transform, "Shards_L");
            if (shards != null)
            {
                CrystalSpin spin = shards.gameObject.AddComponent<CrystalSpin>();
                spin.spinSpeed = -90f;
                spin.bobHeight = 0f;
            }

            level.SetActive(i == 0);
            upgrade.levels[i] = level;
        }

        SetupAttack(root, name);

        PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
    }

    // урон, перезарядка и снаряд башни по уровням
    static void SetupAttack(GameObject root, string name)
    {
        if (name == "GoldWell")
        {
            return;
        }

        TowerAttack attack = root.AddComponent<TowerAttack>();
        attack.trailMaterial = LoadMaterial(TrailMaterial);

        // пушка: ядро дугой, взрыв по площади, только наземных
        if (name == "CannonTower")
        {
            attack.damage = new float[] { 30f, 45f, 65f };
            attack.reload = new float[] { 1.3f, 1.15f, 1f };
            attack.splash = new float[] { 1f, 1.2f, 1.4f };
            attack.hitsFlying = false;
            attack.projectileMaterial = LoadMaterial(CannonballMaterial);
            attack.projectileSize = 0.25f;
            attack.projectileSpeed = 7f;
            attack.projectileArc = 1.2f;
            attack.effectColor = new Color(0.55f, 0.52f, 0.5f);
        }

        // маг: пробивает броню, бьёт и летающих
        if (name == "MageTower")
        {
            attack.damage = new float[] { 20f, 30f, 42f };
            attack.reload = new float[] { 0.7f, 0.6f, 0.5f };
            attack.ignoreArmor = true;
            attack.projectileMaterial = LoadMaterial("Crystal");
            attack.effectColor = new Color(0.8f, 0.45f, 1f);
            attack.projectileSize = 0.2f;
            attack.projectileSpeed = 10f;
        }

        // лёд: слабый урон, замедляет, бьёт и летающих
        if (name == "FrostTower")
        {
            attack.damage = new float[] { 6f, 9f, 13f };
            attack.reload = new float[] { 0.9f, 0.8f, 0.7f };
            attack.slow = new float[] { 0.35f, 0.45f, 0.55f };
            attack.slowSeconds = 1.5f;
            attack.projectileMaterial = LoadMaterial("FrostCrystal");
            attack.effectColor = new Color(0.6f, 0.9f, 1f);
            attack.projectileSize = 0.18f;
            attack.projectileSpeed = 9f;
        }
    }

    // префабы мобов и королевской башни: пустой корень + модель внутри
    static void CreateEnemyPrefabs()
    {
        foreach (string name in enemyNames)
        {
            GameObject root = new GameObject(name);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Enemies/" + name + ".fbx");
            PrefabUtility.InstantiatePrefab(model, root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/Enemy_" + name + ".prefab");
            Object.DestroyImmediate(root);
        }

        GameObject king = new GameObject("KingTower");
        GameObject kingModel = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/KingTower/KingTower.fbx");
        PrefabUtility.InstantiatePrefab(kingModel, king.transform);
        king.AddComponent<KingTower>();
        PrefabUtility.SaveAsPrefabAsset(king, PrefabDir + "/KingTower.prefab");
        Object.DestroyImmediate(king);
    }

    static Material LoadMaterial(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/" + name + ".mat");
    }

    static void SetupGoldWell(GameObject level, int index)
    {
        int[] goldPerTick = { 5, 8, 12 };
        float[] tickSeconds = { 4f, 3.5f, 3f };
        int[] capacity = { 40, 80, 150 };
        float[] spinSpeed = { 90f, 120f, 70f };

        GoldWell well = level.AddComponent<GoldWell>();
        well.goldPerTick = goldPerTick[index];
        well.tickSeconds = tickSeconds[index];
        well.capacity = capacity[index];
        well.spinSpeed = spinSpeed[index];

        // коллайдер, чтобы луч попадал в колодец
        Bounds bounds = new Bounds(level.transform.position, Vector3.zero);
        foreach (Renderer r in level.GetComponentsInChildren<Renderer>())
        {
            bounds.Encapsulate(r.bounds);
        }
        BoxCollider box = level.AddComponent<BoxCollider>();
        box.center = level.transform.InverseTransformPoint(bounds.center);
        box.size = bounds.size;
    }

    // сцена для просмотра карты на ПК (камера как в Clash Royale)
    static void CreateMainScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        GameObject mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/PocketRift_Map.prefab");
        GameObject map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab);

        Light light = Object.FindFirstObjectByType<Light>();
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.intensity = 1.3f;
        light.shadows = LightShadows.Soft;

        // камера со стороны базы, вдоль длинной стороны доски
        Camera cam = Camera.main;
        Bounds bounds = new Bounds(map.transform.position, Vector3.zero);
        foreach (Renderer r in map.GetComponentsInChildren<Renderer>())
        {
            bounds.Encapsulate(r.bounds);
        }
        Vector3 basePos = map.GetComponent<MapPlacement>().baseMarker.position;
        Vector3 dir = new Vector3(0f, 0f, Mathf.Sign(basePos.z - bounds.center.z));
        if (bounds.size.x > bounds.size.z)
        {
            dir = new Vector3(Mathf.Sign(basePos.x - bounds.center.x), 0f, 0f);
        }

        cam.transform.position = bounds.center + dir * 25f + Vector3.up * 34f;
        cam.transform.LookAt(bounds.center + dir * 2.5f);
        cam.fieldOfView = 50f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.81f, 0.91f, 0.96f);

        EditorSceneManager.SaveScene(scene, MainScene);

        // MR-сцена первая, она запускается на очках
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MRScene, true),
            new EditorBuildSettingsScene(MainScene, true)
        };
    }
}
