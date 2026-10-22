using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Автотест MR-сцены без очков: доска, постройка башен, улучшение, продажа, волны мобов,
// жизни, победа и поражение. Скриншоты в Docs/Screenshots. Результат в Console (строки "Тест:").
// Меню: Pocket Rift > Run Smoke Test
[InitializeOnLoad]
public static class PocketRiftSmokeTest
{
    const string RunningKey = "PocketRiftTestRunning";
    const string StartKey = "PocketRiftTestStart";

    static int step;
    static int errors;
    static float savedProgress;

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
        if (step == 3 && time > 9f) { StartWave(); step++; }
        if (step == 4 && time > 14f) { CheckWalking(); step++; }
        if (step == 5 && time > 15f) { PauseStart(); step++; }
        if (step == 6 && time > 17f) { PauseCheck(); step++; }
        if (step == 7 && time > 18f) { CheckWaves(); step++; }
        if (step == 8 && time > 19f) { WinTest(); step++; }
        if (step == 9 && time > 20f) { LoseTest(); step++; }
        if (step == 10 && time > 21f) { Finish(); step++; }
    }

    // вызов закрытого метода (как будто игрок нажал кнопку)
    static object Call(object target, string method, params object[] args)
    {
        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        return target.GetType().GetMethod(method, flags).Invoke(target, args);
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
        Call(build, "Deselect");
    }

    static void StartWave()
    {
        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();
        waves.OnWaveButton();
        // дракончика добавляем вручную, в первой волне его нет
        Call(waves, "Spawn", waves.enemies[3], 1f);
        Debug.Log("Тест: волна " + waves.currentWave + " запущена, идёт волна: " + waves.waveRunning);
    }

    static Enemy FirstGroundEnemy()
    {
        foreach (Enemy enemy in Enemy.All)
        {
            if (!enemy.def.flying) return enemy;
        }
        return null;
    }

    static void CheckWalking()
    {
        Enemy ground = FirstGroundEnemy();
        Enemy dragon = null;
        foreach (Enemy enemy in Enemy.All)
        {
            if (enemy.def.flying) dragon = enemy;
        }

        Debug.Log("Тест: мобов на доске " + Enemy.All.Count + ", первый прошёл " + ground.progress.ToString("F1") + " клеток");

        // дракончик летит выше дорожки примерно на flyHeight
        float dragonHeight = dragon.transform.localPosition.y - ground.transform.localPosition.y;
        Debug.Log("Тест: дракончик выше наземного моба на " + dragonHeight.ToString("F2") + " (ожидается около 1.3)");
        Debug.Log("Тест: позиции - дракончик " + dragon.transform.localPosition + ", моб " + ground.transform.localPosition);

        // мобы идут не по одной линии: разный сдвиг от центра
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        foreach (Enemy enemy in Enemy.All)
        {
            float x = enemy.transform.localPosition.x;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
        }
        Debug.Log("Тест: разброс мобов по ширине " + (maxX - minX).ToString("F2"));

        TakeScreenshot(ground.transform, "Docs/Screenshots/SmokeTest_Mobs.png", new Vector3(0.25f, 0.3f, -0.35f));
    }

    static void PauseStart()
    {
        MRBoardPlacer placer = Object.FindFirstObjectByType<MRBoardPlacer>();
        savedProgress = FirstGroundEnemy().progress;
        placer.BeginPlacement();
    }

    static void PauseCheck()
    {
        float moved = FirstGroundEnemy().progress - savedProgress;
        Debug.Log("Тест: пока доска поднята, моб прошёл " + moved.ToString("F2") + " (ожидается 0)");

        MRBoardPlacer placer = Object.FindFirstObjectByType<MRBoardPlacer>();
        Call(placer, "SetBoardVisible", true);
        Call(placer, "Confirm");
    }

    static void CheckWaves()
    {
        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();
        string text = "";
        int[] checkWaves = { 1, 5, 10, 15 };
        foreach (int wave in checkWaves)
        {
            List<int> list = (List<int>)Call(waves, "BuildWave", wave);
            int ogres = 0;
            foreach (int index in list)
            {
                if (index == 4) ogres++;
            }
            text += "волна " + wave + ": мобов " + list.Count + ", огров " + ogres + "; ";
        }
        Debug.Log("Тест: " + text + "(огры ожидаются на 5, 10 и 15)");
    }

    static void WinTest()
    {
        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();

        // как будто прошли 15-ю волну: мобов нет, волна идёт
        waves.StopAllCoroutines();
        SetField(waves, "spawning", false);
        List<Enemy> copy = new List<Enemy>(Enemy.All);
        foreach (Enemy enemy in copy)
        {
            enemy.Remove();
        }
        waves.currentWave = waves.totalWaves;
        waves.waveRunning = true;
        Call(waves, "Update");
        Debug.Log("Тест: победа - конец игры " + waves.gameOver + ", победа " + waves.won + " (ожидается True, True)");
    }

    static void LoseTest()
    {
        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();
        waves.gameOver = false;
        waves.won = false;
        waves.lives = waves.startLives;

        waves.LoseLives(25);
        Debug.Log("Тест: поражение - жизней " + waves.lives + ", конец игры " + waves.gameOver + ", победа " + waves.won + " (ожидается 0, True, False)");
    }

    static void TakeScreenshot(Transform target, string fileName, Vector3 offset)
    {
        Camera mainCamera = Object.FindFirstObjectByType<MRBoardPlacer>().viewer.GetComponent<Camera>();

        Camera cam = new GameObject("TestCamera").AddComponent<Camera>();
        cam.CopyFrom(mainCamera);
        cam.transform.position = target.position + offset;
        cam.transform.LookAt(target.position);

        RenderTexture texture = new RenderTexture(1600, 900, 24);
        cam.targetTexture = texture;
        cam.Render();
        RenderTexture.active = texture;
        Texture2D image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
        image.Apply();

        Directory.CreateDirectory("Docs/Screenshots");
        File.WriteAllBytes(fileName, image.EncodeToPNG());
        RenderTexture.active = null;
        Object.Destroy(cam.gameObject);
        Debug.Log("Тест: скриншот " + fileName);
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
