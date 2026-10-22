using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Автотест MR-сцены без очков: ставит доску, строит пушку и колодец, улучшает, продаёт,
// делает скриншот в Docs/Screenshots. Результат в Console (строки "Тест:").
// Меню: Pocket Rift > Run Smoke Test
[InitializeOnLoad]
public static class PocketRiftSmokeTest
{
    const string RunningKey = "PocketRiftTestRunning";
    const string StartKey = "PocketRiftTestStart";

    static int step;
    static int errors;

    // после входа в Play Unity перезагружает скрипты - продолжаем тест
    static PocketRiftSmokeTest()
    {
        if (SessionState.GetBool(RunningKey, false))
        {
            EditorApplication.update += Tick;
            Application.logMessageReceived += OnLog;
        }
    }

    [MenuItem("Pocket Rift/Run Smoke Test")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PocketRift_MR.unity");
        SessionState.SetBool(RunningKey, true);
        SessionState.SetFloat(StartKey, 0f);
        EditorApplication.update += Tick;
        Application.logMessageReceived += OnLog;
        EditorApplication.EnterPlaymode();
    }

    // считаем ошибки (ошибки XR без очков не считаем)
    static void OnLog(string message, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception) return;
        if (message.Contains("XR") || message.Contains("OVR") || message.Contains("Oculus")) return;

        errors++;
        Debug.Log("Тест: ошибка - " + message);
    }

    // шаги теста по времени после запуска Play
    static void Tick()
    {
        if (!EditorApplication.isPlaying)
        {
            return;
        }

        float start = SessionState.GetFloat(StartKey, 0f);
        if (start == 0f)
        {
            SessionState.SetFloat(StartKey, Time.realtimeSinceStartup);
            step = 0;
            return;
        }

        float time = Time.realtimeSinceStartup - start;
        if (step == 0 && time > 4f) { PlaceBoard(); step++; }
        if (step == 1 && time > 6f) { BuildTowers(); step++; }
        if (step == 2 && time > 8f) { UpgradeAndSell(); step++; }
        if (step == 3 && time > 10f) { TakeScreenshot(); step++; }
        if (step == 4 && time > 11f) { Finish(); step++; }
    }

    // вызов закрытого метода (как будто игрок нажал кнопку)
    static void Call(object target, string method, params object[] args)
    {
        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        target.GetType().GetMethod(method, flags).Invoke(target, args);
    }

    static void SetField(object target, string field, object value)
    {
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }

    static void PlaceBoard()
    {
        MRBoardPlacer placer = Object.FindFirstObjectByType<MRBoardPlacer>();
        Transform eye = placer.viewer;

        // доска на "столе" перед камерой
        Vector3 point = eye.position + eye.forward * 1.1f + Vector3.down * 0.6f;
        placer.board.Place(point, false, eye);
        Call(placer, "SetBoardVisible", true);
        Call(placer, "Confirm");
        Debug.Log("Тест: доска поставлена");
    }

    static Vector2Int FindFreeCell(BuildGrid grid, int skip)
    {
        int found = 0;
        for (int z = 2; z < grid.height - 2; z++)
        {
            for (int x = 2; x < grid.width - 2; x++)
            {
                Vector2Int cell = new Vector2Int(x, z);
                if (grid.CanBuild(cell))
                {
                    if (found == skip) return cell;
                    found++;
                }
            }
        }
        Debug.LogError("Тест: нет свободных клеток\n" + grid.DebugText());
        return Vector2Int.zero;
    }

    static void BuildTowers()
    {
        BuildManager build = Object.FindFirstObjectByType<BuildManager>();
        build.grid.EnsureReady();

        // карта 2 - пушка, карта 3 - колодец
        Call(build, "BeginDrag", 2);
        SetField(build, "ghostCell", FindFreeCell(build.grid, 40));
        SetField(build, "ghostValid", true);
        Call(build, "TryBuild");

        Call(build, "BeginDrag", 3);
        SetField(build, "ghostCell", FindFreeCell(build.grid, 140));
        SetField(build, "ghostValid", true);
        Call(build, "TryBuild");

        int count = Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None).Length;
        Debug.Log("Тест: построено " + count + ", золото " + GoldBank.Gold + " (ожидается 2 и 20)");
    }

    static PlacedTower FindTower(string id)
    {
        foreach (PlacedTower tower in Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None))
        {
            if (tower.def.id == id) return tower;
        }
        return null;
    }

    static void UpgradeAndSell()
    {
        BuildManager build = Object.FindFirstObjectByType<BuildManager>();
        PlacedTower cannon = FindTower("CannonTower");

        // без золота улучшение не должно пройти
        Call(build, "Select", cannon);
        Call(build, "UpgradeSelected");
        Debug.Log("Тест: без золота уровень " + (cannon.Level() + 1) + " (ожидается 1)");

        GoldBank.Add(300);
        Call(build, "UpgradeSelected");
        Call(build, "UpgradeSelected");
        Debug.Log("Тест: после улучшений уровень " + (cannon.Level() + 1) + ", золото " + GoldBank.Gold + " (ожидается 3 и 120)");

        PlacedTower well = FindTower("GoldWell");
        int before = GoldBank.Gold;
        Call(build, "Select", well);
        Call(build, "SellSelected");
        Debug.Log("Тест: продажа колодца +" + (GoldBank.Gold - before) + " (ожидается +40)");

        // оставляем открытой панель пушки для скриншота
        Call(build, "Select", cannon);
    }

    static void TakeScreenshot()
    {
        PlacedTower tower = Object.FindFirstObjectByType<PlacedTower>();
        Camera mainCamera = Object.FindFirstObjectByType<MRBoardPlacer>().viewer.GetComponent<Camera>();

        // камера крупным планом на башню
        Camera cam = new GameObject("TestCamera").AddComponent<Camera>();
        cam.CopyFrom(mainCamera);
        cam.transform.position = tower.transform.position + new Vector3(0.12f, 0.32f, -0.42f);
        cam.transform.LookAt(tower.transform.position + Vector3.up * 0.06f);

        RenderTexture texture = new RenderTexture(1600, 900, 24);
        cam.targetTexture = texture;
        cam.Render();
        RenderTexture.active = texture;
        Texture2D image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
        image.Apply();

        Directory.CreateDirectory("Docs/Screenshots");
        File.WriteAllBytes("Docs/Screenshots/SmokeTest_Tower.png", image.EncodeToPNG());
        RenderTexture.active = null;
        Object.Destroy(cam.gameObject);
        Debug.Log("Тест: скриншот сохранён");
    }

    static void Finish()
    {
        Debug.Log("Тест: ГОТОВО, ошибок " + errors);
        SessionState.SetBool(RunningKey, false);
        EditorApplication.update -= Tick;
        // сообщения MRUK при выходе из Play уже не считаем
        Application.logMessageReceived -= OnLog;
        EditorApplication.ExitPlaymode();

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(errors == 0 ? 0 : 1);
        }
    }
}
