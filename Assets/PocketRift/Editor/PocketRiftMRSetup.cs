using System.IO;
using System.Threading.Tasks;
using Meta.XR.MRUtilityKit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.OpenXR;

// Настройка MR под Quest: OpenXR, разрешения Meta, MR-сцена со строительством.
// Меню: Pocket Rift > Setup MR (Quest)
public static class PocketRiftMRSetup
{
    const string MRScene = "Assets/Scenes/PocketRift_MR.unity";
    const string MainScene = "Assets/Scenes/PocketRift_Main.unity";
    const string MatDir = "Assets/PocketRift/Materials";
    const string PrefabDir = "Assets/PocketRift/Prefabs";
    const string XRSettingsKey = "com.unity.xr.management.loader_settings";

    static Task androidFix;
    static Task pcFix;
    static bool exitAfterFix;

    [MenuItem("Pocket Rift/Setup MR (Quest)")]
    public static void Run()
    {
        SetupXR();
        SetupMetaConfig();
        SetupQuality();
        CreateMRScene();
        AssetDatabase.SaveAssets();

        // мастер настройки Meta (Fix All) для Android и ПК
        androidFix = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Android);
        pcFix = null;
        EditorApplication.update += WaitForMetaFix;
    }

    // для запуска из командной строки
    public static void RunBatch()
    {
        exitAfterFix = true;
        Run();
    }

    [MenuItem("Pocket Rift/Open MR Scene")]
    public static void OpenMRScene()
    {
        EditorSceneManager.OpenScene(MRScene);
    }

    static void WaitForMetaFix()
    {
        if (!androidFix.IsCompleted)
        {
            return;
        }
        if (pcFix == null)
        {
            pcFix = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Standalone);
            return;
        }
        if (!pcFix.IsCompleted)
        {
            return;
        }

        EditorApplication.update -= WaitForMetaFix;
        AssetDatabase.SaveAssets();
        Debug.Log("MR настроен");
        if (exitAfterFix)
        {
            EditorApplication.Exit(0);
        }
    }

    // OpenXR + Meta для Android (Quest) и ПК (Quest Link)
    static void SetupXR()
    {
        XRGeneralSettingsPerBuildTarget settings;
        EditorBuildSettings.TryGetConfigObject(XRSettingsKey, out settings);
        if (settings == null)
        {
            Directory.CreateDirectory("Assets/XR");
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRSettingsKey, settings, true);
        }

        SetupXRForPlatform(settings, BuildTargetGroup.Android);
        SetupXRForPlatform(settings, BuildTargetGroup.Standalone);
        EditorUtility.SetDirty(settings);
    }

    static void SetupXRForPlatform(XRGeneralSettingsPerBuildTarget settings, BuildTargetGroup platform)
    {
        if (!settings.HasSettingsForBuildTarget(platform))
        {
            settings.CreateDefaultSettingsForBuildTarget(platform);
        }
        if (!settings.HasManagerSettingsForBuildTarget(platform))
        {
            settings.CreateDefaultManagerSettingsForBuildTarget(platform);
        }

        var general = settings.SettingsForBuildTarget(platform);
        general.InitManagerOnStart = true;
        XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", platform);

        // настройки OpenXR создаются через внутренний класс, поэтому через reflection
        var packageSettings = typeof(FeatureHelpers).Assembly.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings");
        var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        packageSettings.GetMethod("GetOrCreateInstance", flags).Invoke(null, null);
        FeatureHelpers.RefreshFeatures(platform);

        OpenXRSettings openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(platform);
        if (openXR == null)
        {
            Debug.LogWarning(platform + ": нет настроек OpenXR (не установлен модуль платформы?)");
            return;
        }

        // включаем Meta XR, контроллеры Touch и поддержку Quest
        foreach (var feature in openXR.GetFeatures())
        {
            string name = feature.GetType().Name;
            if (name == "MetaXRFeature" || name == "OculusTouchControllerProfile")
            {
                feature.enabled = true;
            }
            if (name == "MetaQuestFeature" && platform == BuildTargetGroup.Android)
            {
                feature.enabled = true;
            }
        }
        EditorUtility.SetDirty(openXR);
        EditorUtility.SetDirty(general);
    }

    // разрешения в манифесте: пасстру, скан комнаты, только контроллеры
    static void SetupMetaConfig()
    {
        OVRProjectConfig config = OVRProjectConfig.CachedProjectConfig;
        config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        config.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
        config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersOnly;
        OVRProjectConfig.CommitProjectConfig(config);
    }

    // полное разрешение (в шаблоне было 0.8)
    static void SetupQuality()
    {
        string[] assets = { "Assets/Settings/Mobile_RPAsset.asset", "Assets/Settings/PC_RPAsset.asset" };
        foreach (string path in assets)
        {
            UniversalRenderPipelineAsset urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            urp.renderScale = 1f;
            EditorUtility.SetDirty(urp);
        }
    }

    static Transform FindChild(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
            {
                return child;
            }
        }
        return null;
    }

    static Material CreateMaterial(string name, Color color, string shader)
    {
        string path = MatDir + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // полупрозрачный материал для призрака башни
    static Material CreateGhostMaterial()
    {
        Material mat = CreateMaterial("MR_Ghost", new Color(0.3f, 1f, 0.45f, 0.45f), "Universal Render Pipeline/Unlit");
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }

    static void CreateMRScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Color green = new Color(0.35f, 1f, 0.55f);

        // свет для доски
        Light light = new GameObject("Directional Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
        light.intensity = 1.2f;
        light.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.85f, 0.92f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.7f, 0.75f, 0.8f);
        RenderSettings.ambientGroundColor = new Color(0.45f, 0.45f, 0.4f);
        RenderSettings.skybox = null;

        // камера Meta с пасстру
        GameObject rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab");
        GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
        rig.name = "OVRCameraRig";
        OVRManager manager = rig.GetComponent<OVRManager>();
        manager.isInsightPassthroughEnabled = true;
        manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
        if (rig.GetComponent<OVRPassthroughLayer>() == null)
        {
            rig.AddComponent<OVRPassthroughLayer>();
        }

        Transform centerEye = FindChild(rig.transform, "CenterEyeAnchor");
        Transform rightHand = FindChild(rig.transform, "RightControllerAnchor");
        Transform leftHand = FindChild(rig.transform, "LeftControllerAnchor");

        Camera cam = centerEye.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        // прозрачный фон - видно реальную комнату
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.nearClipPlane = 0.03f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;

        // модели контроллеров
        GameObject controllerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.sdk.core/Prefabs/OVRControllerPrefab.prefab");
        GameObject leftModel = (GameObject)PrefabUtility.InstantiatePrefab(controllerPrefab, leftHand);
        leftModel.GetComponent<OVRControllerHelper>().m_controller = OVRInput.Controller.LTouch;
        GameObject rightModel = (GameObject)PrefabUtility.InstantiatePrefab(controllerPrefab, rightHand);
        rightModel.GetComponent<OVRControllerHelper>().m_controller = OVRInput.Controller.RTouch;

        // MR Utility Kit - скан комнаты (столы, пол)
        GameObject mrukPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab");
        GameObject mrukObject = (GameObject)PrefabUtility.InstantiatePrefab(mrukPrefab);
        MRUK mruk = mrukObject.GetComponent<MRUK>();
        mruk.SceneSettings.LoadSceneOnStartup = true;
        mrukObject.AddComponent<MRRoomSource>();

        // доска
        GameObject mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/PocketRift_Map.prefab");
        GameObject map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab);
        map.transform.position = new Vector3(0f, 0f, 1.2f);

        // установка доски: луч и кружок-прицел
        GameObject placerObject = new GameObject("BoardPlacer");
        MRBoardPlacer placer = placerObject.AddComponent<MRBoardPlacer>();
        placer.board = map.GetComponent<MapPlacement>();
        placer.rayOrigin = rightHand;
        placer.viewer = centerEye;

        LineRenderer line = placerObject.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.006f;
        line.endWidth = 0.002f;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.sharedMaterial = CreateMaterial("MR_Ray", green, "Universal Render Pipeline/Unlit");
        placer.line = line;

        GameObject reticle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        reticle.name = "PlacementReticle";
        Object.DestroyImmediate(reticle.GetComponent<Collider>());
        reticle.transform.SetParent(placerObject.transform);
        reticle.transform.localScale = new Vector3(0.08f, 0.001f, 0.08f);
        reticle.GetComponent<MeshRenderer>().sharedMaterial = CreateMaterial("MR_Reticle", green, "Universal Render Pipeline/Unlit");
        placer.reticle = reticle.transform;

        // тест без очков: серая тестовая комната
        GameObject testObject = new GameObject("DesktopTestMode");
        EffectMesh roomMesh = testObject.AddComponent<EffectMesh>();
        roomMesh.SpawnOnStart = MRUK.RoomFilter.None;
        roomMesh.Labels = (MRUKAnchor.SceneLabels)~0 & ~MRUKAnchor.SceneLabels.CEILING;
        roomMesh.MeshMaterial = CreateMaterial("MR_RoomPreview", new Color(0.78f, 0.76f, 0.72f), "Universal Render Pipeline/Lit");

        DesktopTestMode test = testObject.AddComponent<DesktopTestMode>();
        test.rig = rig.transform;
        test.eyeCamera = cam;
        test.roomVisual = roomMesh;
        test.placer = placer;

        // строительство
        BuildManager build = new GameObject("BuildSystem").AddComponent<BuildManager>();
        build.board = map.GetComponent<MapPlacement>();
        build.grid = map.GetComponent<BuildGrid>();
        build.placer = placer;
        build.rayOrigin = rightHand;
        build.leftHand = leftHand;
        build.viewerCamera = cam;
        build.uiMaterial = CreateMaterial("MR_UI", Color.white, "Universal Render Pipeline/Unlit");
        build.ghostMaterial = CreateGhostMaterial();
        build.towers = new TowerDef[]
        {
            CreateTowerDef("MageTower", "Mage", new int[] { 70, 105, 175 }, new float[] { 4.5f, 5f, 5.5f }, "#8E5CF5"),
            CreateTowerDef("FrostTower", "Frost", new int[] { 60, 90, 150 }, new float[] { 3.5f, 4f, 4.5f }, "#4FB8E8"),
            CreateTowerDef("CannonTower", "Cannon", new int[] { 50, 75, 125 }, new float[] { 4f, 4.75f, 5.5f }, "#D9663A"),
            CreateTowerDef("GoldWell", "Gold Well", new int[] { 80, 120, 200 }, new float[] { 0f, 0f, 0f }, "#E3A92B")
        };

        // волны мобов
        WaveManager waves = new GameObject("WaveManager").AddComponent<WaveManager>();
        waves.board = map.GetComponent<MapPlacement>();
        waves.path = map.GetComponentInChildren<PathWaypoints>();
        waves.placer = placer;
        waves.uiMaterial = build.uiMaterial;
        waves.enemyMaterial = CreateMaterial("MR_Enemy", Color.white, "Universal Render Pipeline/Lit");
        waves.kingTowerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/KingTower.prefab");
        waves.grid = map.GetComponent<BuildGrid>();
        // здоровье, броня, скорость, жизни, награда, размер, цвет
        waves.enemies = new EnemyDef[]
        {
            CreateEnemyDef("Goblin", 70f, 0f, 1.6f, 1, 5, 0.3f, "#B8D94A", false),
            CreateEnemyDef("Orc", 140f, 0f, 1.1f, 1, 8, 0.4f, "#D9483B", false),
            CreateEnemyDef("Skeleton", 170f, 0.5f, 0.8f, 2, 12, 0.4f, "#B8C4D6", false),
            CreateEnemyDef("Dragon", 125f, 0f, 1.2f, 2, 12, 0.45f, "#F28C28", true),
            CreateEnemyDef("Ogre", 1000f, 0.25f, 0.55f, 5, 60, 0.65f, "#8E4FC9", false)
        };
        build.waves = waves;

        EditorSceneManager.SaveScene(scene, MRScene);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(MRScene, true),
            new EditorBuildSettingsScene(MainScene, true)
        };
    }

    static EnemyDef CreateEnemyDef(string id, float health, float armor, float speed, int lives, int reward, float size, string hexColor, bool flying)
    {
        EnemyDef def = new EnemyDef();
        def.id = id;
        def.health = health;
        def.armor = armor;
        def.speed = speed;
        def.lives = lives;
        def.reward = reward;
        def.size = size;
        def.flying = flying;
        def.flyHeight = 1.3f;
        def.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Enemy_" + id + ".prefab");
        ColorUtility.TryParseHtmlString(hexColor, out def.color);
        return def;
    }

    static TowerDef CreateTowerDef(string prefab, string label, int[] costs, float[] range, string hexColor)
    {
        TowerDef def = new TowerDef();
        def.id = prefab;
        def.label = label;
        def.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + prefab + ".prefab");
        def.costs = costs;
        def.range = range;
        ColorUtility.TryParseHtmlString(hexColor, out def.color);
        return def;
    }
}
