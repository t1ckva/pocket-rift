using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Проверка баланса: игра сама проходит все 15 волн на ускорении.
// Простой игрок: ставит башни вдоль дороги по плану, остальное золото тратит на улучшения.
// В Console строки "Баланс:" - сколько жизней осталось после каждой волны.
// Меню: Pocket Rift > Run Balance Test
[InitializeOnLoad]
public static class PocketRiftBalanceTest
{
    const string RunningKey = "PocketRiftBalanceRunning";
    const string StartKey = "PocketRiftBalanceStart";
    const float GameSpeed = 8f;

    // план постройки: номер карты (0 маг, 1 лёд, 2 пушка) и точка дороги, у которой ставим
    static int[] planCards = { 2, 0, 1, 0, 2, 0, 1, 2, 0, 0 };
    static int[] planPoints = { 12, 20, 28, 36, 44, 52, 24, 32, 16, 40 };

    static bool started;
    static int planIndex;
    static int lastWave;
    // как далеко прошёл самый успешный моб за волну (в клетках)
    static float maxProgress;

    static PocketRiftBalanceTest()
    {
        if (SessionState.GetBool(RunningKey, false))
        {
            EditorApplication.update += Tick;
        }
    }

    [MenuItem("Pocket Rift/Run Balance Test")]
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PocketRift_MR.unity");
        SessionState.SetBool(RunningKey, true);
        SessionState.SetFloat(StartKey, 0f);
        EditorApplication.update += Tick;
        EditorApplication.EnterPlaymode();
    }

    static object Call(object target, string method, params object[] args)
    {
        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        return target.GetType().GetMethod(method, flags).Invoke(target, args);
    }

    static void SetField(object target, string field, object value)
    {
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }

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
            started = false;
            planIndex = 0;
            lastWave = 0;
            maxProgress = 0f;
            return;
        }

        float time = Time.realtimeSinceStartup - start;
        if (time < 4f)
        {
            return;
        }

        WaveManager waves = Object.FindFirstObjectByType<WaveManager>();
        if (!started)
        {
            PlaceBoard();
            Time.timeScale = GameSpeed;
            started = true;
            return;
        }

        // игра закончилась или идёт слишком долго
        if (waves.gameOver || time > 600f)
        {
            Debug.Log("Баланс: ИТОГ - победа " + waves.won + ", волна " + waves.currentWave + ", жизней " + waves.lives + ", время игры " + (int)(time * GameSpeed) + " с");
            Finish();
            return;
        }

        foreach (Enemy enemy in Enemy.All)
        {
            maxProgress = Mathf.Max(maxProgress, enemy.progress);
        }

        // между волнами: отчёт, покупки и следующая волна
        if (!waves.waveRunning)
        {
            if (waves.currentWave > lastWave)
            {
                lastWave = waves.currentWave;
                Debug.Log("Баланс: после волны " + lastWave + " жизней " + waves.lives + ", дальше всех прошёл " + (int)(100f * maxProgress / PathLength(waves.path)) + "% пути, золото " + GoldBank.Gold + ", башни: " + TowersText());
                maxProgress = 0f;
            }
            Shop(waves);
            waves.OnWaveButton();
        }
    }

    static void PlaceBoard()
    {
        MRBoardPlacer placer = Object.FindFirstObjectByType<MRBoardPlacer>();
        Transform eye = placer.viewer;
        Vector3 point = eye.position + eye.forward * 1.1f + Vector3.down * 0.6f;
        placer.board.Place(point, false, eye);
        Call(placer, "SetBoardVisible", true);
        Call(placer, "Confirm");
    }

    // тратим золото: сначала башни по плану, потом улучшения самых слабых
    static void Shop(WaveManager waves)
    {
        BuildManager build = Object.FindFirstObjectByType<BuildManager>();

        while (planIndex < planCards.Length)
        {
            TowerDef def = build.towers[planCards[planIndex]];
            if (GoldBank.Gold < def.costs[0])
            {
                break;
            }
            Vector3 point = waves.path.GetMapPoint(planPoints[planIndex]);
            Call(build, "BeginDrag", planCards[planIndex]);
            SetField(build, "ghostCell", FindCellNear(build.grid, point));
            SetField(build, "ghostValid", true);
            Call(build, "TryBuild");
            planIndex++;
        }

        // улучшения начинаем, когда план построен
        if (planIndex < planCards.Length)
        {
            return;
        }

        bool bought = true;
        while (bought)
        {
            bought = false;
            PlacedTower weakest = null;
            foreach (PlacedTower tower in Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None))
            {
                if (tower.IsMaxLevel()) continue;
                if (weakest == null || tower.Level() < weakest.Level()) weakest = tower;
            }
            if (weakest != null && GoldBank.Gold >= weakest.NextCost())
            {
                Call(build, "Select", weakest);
                Call(build, "UpgradeSelected");
                Call(build, "Deselect");
                bought = true;
            }
        }
    }

    static Vector2Int FindCellNear(BuildGrid grid, Vector3 mapPoint)
    {
        Vector2Int best = Vector2Int.zero;
        float bestDistance = float.MaxValue;
        for (int z = 0; z < grid.height; z++)
        {
            for (int x = 0; x < grid.width; x++)
            {
                Vector2Int cell = new Vector2Int(x, z);
                if (!grid.CanBuild(cell)) continue;

                float distance = Vector3.Distance(grid.FootprintCenter(cell), mapPoint);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = cell;
                }
            }
        }
        return best;
    }

    static float PathLength(PathWaypoints path)
    {
        float length = 0f;
        for (int i = 1; i < path.Count(); i++)
        {
            length += Vector3.Distance(path.GetMapPoint(i - 1), path.GetMapPoint(i));
        }
        return length;
    }

    static string TowersText()
    {
        string text = "";
        foreach (PlacedTower tower in Object.FindObjectsByType<PlacedTower>(FindObjectsSortMode.None))
        {
            text += tower.def.label + (tower.Level() + 1) + " ";
        }
        return text;
    }

    static void Finish()
    {
        SessionState.SetBool(RunningKey, false);
        EditorApplication.update -= Tick;
        Time.timeScale = 1f;
        EditorApplication.ExitPlaymode();

        if (Application.isBatchMode)
        {
            EditorApplication.Exit(0);
        }
    }
}
