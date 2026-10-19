using System.IO;
using System.Linq;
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

/// <summary>
/// Quest MR setup: OpenXR + Meta XR features, passthrough / scene permissions,
/// Meta Project Setup Tool fixes and the MR scene with board placement.
/// Menu: Pocket Rift > Setup MR (Quest)   (batchmode: -executeMethod PocketRiftMRSetup.RunBatch, no -quit)
/// </summary>
public static class PocketRiftMRSetup
{
    const string ScenePath = "Assets/Scenes/PocketRift_MR.unity";
    const string MainScenePath = "Assets/Scenes/PocketRift_Main.unity";
    const string MatDir = "Assets/PocketRift/Materials";
    const string XRSettingsKey = "com.unity.xr.management.loader_settings";

    [MenuItem("Pocket Rift/Setup MR (Quest)")]
    public static void Run() => RunInternal(exitWhenDone: false);

    public static void RunBatch() => RunInternal(exitWhenDone: true);

    [MenuItem("Pocket Rift/Open MR Scene")]
    public static void OpenMRScene() => EditorSceneManager.OpenScene(ScenePath);

    static void RunInternal(bool exitWhenDone)
    {
        ConfigureXR();
        ConfigureMetaProjectConfig();
        BuildMRScene();
        AssetDatabase.SaveAssets();
        Debug.Log("[PocketRiftMR] XR, config and scene done, running Meta Project Setup fixes...");

        // Meta Project Setup Tool ("Fix All") for Android (Quest) and Windows (Quest Link)
        Task android = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Android);
        Task standalone = null;
        void Poll()
        {
            if (!android.IsCompleted) return;
            if (standalone == null) { standalone = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Standalone); return; }
            if (!standalone.IsCompleted) return;
            EditorApplication.update -= Poll;
            AssetDatabase.SaveAssets();
            Debug.Log($"[PocketRiftMR] Meta fixes done (android: {android.Status}, standalone: {standalone.Status})");
            if (exitWhenDone) EditorApplication.Exit(0);
        }
        EditorApplication.update += Poll;
    }

    // ------------------------------------------------------------------ XR plug-in management
    static void ConfigureXR()
    {
        EditorBuildSettings.TryGetConfigObject(XRSettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
        if (perTarget == null)
        {
            Directory.CreateDirectory("Assets/XR");
            perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            EditorBuildSettings.AddConfigObject(XRSettingsKey, perTarget, true);
        }

        foreach (var group in new[] { BuildTargetGroup.Android, BuildTargetGroup.Standalone })
        {
            if (!perTarget.HasSettingsForBuildTarget(group))
                perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            var gs = perTarget.SettingsForBuildTarget(group);
            gs.InitManagerOnStart = true;
            bool assigned = XRPackageMetadataStore.AssignLoader(gs.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", group);

            // OpenXRPackageSettings is internal: create it via reflection so per-platform settings exist
            var pkgType = typeof(FeatureHelpers).Assembly.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings");
            pkgType?.GetMethod("GetOrCreateInstance", System.Reflection.BindingFlags.Public |
                               System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                   ?.Invoke(null, null);
            FeatureHelpers.RefreshFeatures(group);
            var ox = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (ox == null)
            {
                Debug.LogWarning($"[PocketRiftMR] {group}: OpenXR settings not available");
                continue;
            }
            var enabled = new System.Collections.Generic.List<string>();
            foreach (var f in ox.GetFeatures())
            {
                string n = f.GetType().Name;
                bool want = n == "MetaXRFeature" || n == "OculusTouchControllerProfile"
                            || (group == BuildTargetGroup.Android && n == "MetaQuestFeature");
                if (want)
                {
                    f.enabled = true;
                    enabled.Add(n);
                }
            }
            EditorUtility.SetDirty(ox);
            EditorUtility.SetDirty(gs);
            Debug.Log($"[PocketRiftMR] {group}: OpenXR loader {(assigned ? "assigned" : "already set")}, features: {string.Join(", ", enabled)}");
        }
        EditorUtility.SetDirty(perTarget);
    }

    // ------------------------------------------------------------------ Meta project config (manifest)
    static void ConfigureMetaProjectConfig()
    {
        var cfg = OVRProjectConfig.CachedProjectConfig;
        cfg.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        cfg.sceneSupport = OVRProjectConfig.FeatureSupport.Required;
        cfg.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        cfg.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersOnly;
        OVRProjectConfig.CommitProjectConfig(cfg);
        Debug.Log("[PocketRiftMR] Meta project config: passthrough + scene required, controllers only");
    }

    // ------------------------------------------------------------------ scene
    static Transform FindDeep(Transform t, string name) =>
        t.GetComponentsInChildren<Transform>(true).FirstOrDefault(c => c.name == name);

    static Material Unlit(string name, Color c)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void BuildMRScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // light for the board
        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
        light.intensity = 1.2f;
        light.color = new Color(1f, 0.96f, 0.9f);
        light.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.85f, 0.92f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.7f, 0.75f, 0.8f);
        RenderSettings.ambientGroundColor = new Color(0.45f, 0.45f, 0.4f);
        RenderSettings.skybox = null;

        // camera rig + passthrough
        var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab");
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
        rig.name = "OVRCameraRig";
        var mgr = rig.GetComponent<OVRManager>() ?? rig.AddComponent<OVRManager>();
        mgr.isInsightPassthroughEnabled = true;
        mgr.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
        if (rig.GetComponent<OVRPassthroughLayer>() == null) rig.AddComponent<OVRPassthroughLayer>();

        var centerEye = FindDeep(rig.transform, "CenterEyeAnchor");
        var cam = centerEye.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0, 0, 0, 0);       // transparent -> passthrough visible
        cam.nearClipPlane = 0.03f;
        var camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = false;

        // controller models
        var ctrlPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.sdk.core/Prefabs/OVRControllerPrefab.prefab");
        foreach (var (anchorName, ctrl) in new[] { ("LeftControllerAnchor", OVRInput.Controller.LTouch),
                                                   ("RightControllerAnchor", OVRInput.Controller.RTouch) })
        {
            var anchor = FindDeep(rig.transform, anchorName);
            var c = (GameObject)PrefabUtility.InstantiatePrefab(ctrlPrefab, anchor);
            var helper = c.GetComponent<OVRControllerHelper>();
            if (helper != null) helper.m_controller = ctrl;
        }

        // MR Utility Kit (room scan: tables, floor). In the Editor it falls back to a prefab room.
        var mrukPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Packages/com.meta.xr.mrutilitykit/Core/Tools/MRUK.prefab");
        var mrukGo = (GameObject)PrefabUtility.InstantiatePrefab(mrukPrefab);
        var mruk = mrukGo.GetComponent<MRUK>();
        mruk.SceneSettings.DataSource = MRUK.SceneDataSource.DeviceWithPrefabFallback;
        mruk.SceneSettings.LoadSceneOnStartup = true;

        // the board
        var mapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PocketRift/Prefabs/PocketRift_Map.prefab");
        var map = (GameObject)PrefabUtility.InstantiatePrefab(mapPrefab);
        map.transform.position = new Vector3(0, 0, 1.2f);

        // placement (ray, reticle)
        var placerGo = new GameObject("BoardPlacer");
        var placer = placerGo.AddComponent<MRBoardPlacer>();
        placer.board = map.GetComponent<MapPlacement>();
        placer.rayOrigin = FindDeep(rig.transform, "RightControllerAnchor");
        placer.viewer = centerEye;

        var line = placerGo.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.006f;
        line.endWidth = 0.002f;
        line.useWorldSpace = true;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sharedMaterial = Unlit("MR_Ray", new Color(0.35f, 1f, 0.55f));
        placer.line = line;

        var reticle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        reticle.name = "PlacementReticle";
        Object.DestroyImmediate(reticle.GetComponent<Collider>());
        reticle.transform.SetParent(placerGo.transform);
        reticle.transform.localScale = new Vector3(0.08f, 0.001f, 0.08f);
        var rr = reticle.GetComponent<MeshRenderer>();
        rr.sharedMaterial = Unlit("MR_Reticle", new Color(0.35f, 1f, 0.55f));
        rr.shadowCastingMode = ShadowCastingMode.Off;
        placer.reticle = reticle.transform;

        // desktop testing without a headset: fly camera + grey sample room
        var testGo = new GameObject("DesktopTestMode");
        var effect = testGo.AddComponent<EffectMesh>();
        effect.SpawnOnStart = MRUK.RoomFilter.None;          // created only in desktop mode
        effect.Labels = (MRUKAnchor.SceneLabels)~0 & ~MRUKAnchor.SceneLabels.CEILING;
        effect.Colliders = false;
        var roomMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/MR_RoomPreview.mat");
        if (roomMat == null)
        {
            roomMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(roomMat, $"{MatDir}/MR_RoomPreview.mat");
        }
        roomMat.SetColor("_BaseColor", new Color(0.78f, 0.76f, 0.72f));
        roomMat.SetFloat("_Smoothness", 0.1f);
        effect.MeshMaterial = roomMat;
        var test = testGo.AddComponent<DesktopTestMode>();
        test.rig = rig.transform;
        test.eyeCamera = cam;
        test.roomVisual = effect;
        test.placer = placer;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true),
            new EditorBuildSettingsScene(MainScenePath, true),
        };
        Debug.Log("[PocketRiftMR] scene saved: " + ScenePath);
    }
}
