using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Meta.XR.MRUtilityKit;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Автотест MR-сцены без очков: доска, постройка башен, улучшение, продажа, волны мобов,
// бой (урон, броня, замедление, выстрелы башен), жизни, победа и поражение. Скриншоты в Docs/Screenshots. Результат в Console (строки "Тест:").
// Меню: Pocket Rift > Run Smoke Test
[InitializeOnLoad]
public static class PocketRiftSmokeTest
{
    const string RunningKey = "PocketRiftTestRunning";
    const string StartKey = "PocketRiftTestStart";

    static int step;
    static int errors;
    static float savedProgress;
    static Vector3 savedBoardPosition;
    static Quaternion savedBoardRotation;
    static Vector3 savedBoardScale;
    static int goldBeforeFight;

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
        errors = 0;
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
        if (stackTrace.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup")) return;
        if (!UnityEngine.XR.XRSettings.isDeviceActive &&
            (message.Contains("XR") || message.Contains("OVR") || message.Contains("Oculus"))) return;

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
        if (step == 7 && time > 18f) { DamageTest(); step++; }
        if (step == 8 && time > 19f) { BuildFightTowers(); step++; }
        if (step == 9 && time > 21f) { CheckShooting(); step++; }
        if (step == 10 && time > 22f) { EffectsDemo(); step++; }
        if (step == 11 && time > 22.2f) { EffectsShot(); step++; }
        if (step == 12 && time > 26f) { CheckFight(); step++; }
        if (step == 13 && time > 27f) { CheckWaves(); step++; }
        if (step == 14 && time > 28f) { WinTest(); step++; }
        if (step == 15 && time > 29f) { LoseTest(); step++; }
        if (step == 16 && time > 30f) { RestartGame(); step++; }
        if (step == 17 && time > 31f) { CheckRestart(); Finish(); step++; }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) Debug.LogError("Тест: " + message);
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
        MRBoardPlacer placer = Object.FindAnyObjectByType<MRBoardPlacer>();
        Transform eye = placer.viewer;

        CheckManualTable(placer);

        // Направляем луч на стол в загруженной тестовой комнате.
        MRUKRoom room = MRRoomSource.GetLoadedRoom();
        if (room != null)
        {
            CheckSurface(placer, room.FloorAnchors.Count > 0 ? room.FloorAnchors[0] : null, 0.05f, "пол");
            MRUKAnchor bed = room.Anchors.Find(anchor => (anchor.Label & MRUKAnchor.SceneLabels.BED) != 0);
            CheckSurface(placer, bed, 1f, "кровать");
        }
        MRUKAnchor table = room?.Anchors.Find(anchor => (anchor.Label & MRUKAnchor.SceneLabels.TABLE) != 0);
        Check(table != null, "в тестовой комнате должен быть стол");
        Vector3 point = eye.position + eye.forward * 1.1f + Vector3.down * 0.6f;
        if (table != null)
        {
            Ray ray = new Ray(table.GetAnchorCenter() + Vector3.up, Vector3.down);
            object[] args = { ray, default(RaycastHit), null };
            bool found = (bool)Call(placer, "FindSurface", args);
            bool hitTable = found && (MRUKAnchor)args[2] == table;
            Check(hitTable, "луч должен попасть в столешницу тестовой комнаты");
            if (hitTable)
            {
                RaycastHit middle = (RaycastHit)args[1];
                Check((bool)Call(placer, "PreviewBoard", middle, table), "карта должна помещаться в центре стола");
                float middleScale = placer.board.transform.localScale.x;
                Vector3 side = Vector3.ProjectOnPlane(table.transform.right, Vector3.up).normalized;
                float offset = table.VolumeBounds.Value.extents.x * 0.8f;
                args[0] = new Ray(ray.origin + side * offset, Vector3.down);
                bool hitEdge = (bool)Call(placer, "FindSurface", args) && (MRUKAnchor)args[2] == table;
                Check(hitEdge, "луч должен попадать и ближе к краю стола");
                if (hitEdge)
                {
                    RaycastHit edge = (RaycastHit)args[1];
                    Check((bool)Call(placer, "PreviewBoard", edge, table), "карта должна помещаться у края");
                    Check(placer.board.transform.position == edge.point, "карта должна следовать за лучом");
                    Check(placer.board.transform.localScale.x < middleScale, "у края стола карта должна уменьшаться");
                }

                point = middle.point;
            }
        }

        placer.board.Place(point, false, eye);
        Call(placer, "Confirm");
        Check(!placer.IsPlacing && placer.board.GetComponent<BuildGrid>().ready, "доска и сетка должны быть готовы");
        Check(placer.board.GetComponentInChildren<KingTower>() != null, "после установки нет королевской башни");
        Debug.Log("Тест: доска поставлена");
    }

    static void CheckManualTable(MRBoardPlacer placer)
    {
        Vector3 corner = new Vector3(1f, 0.8f, 2f);
        Quaternion tilt = Quaternion.Euler(6f, 35f, 0f);
        Vector3 right = tilt * Vector3.right * 1.2f;
        Vector3 forward = tilt * Vector3.forward * 0.8f;
        Vector3 normal = tilt * Vector3.up;
        Check(!(bool)Call(placer, "TrySetManualTable", corner + right, corner, corner + right * 0.5f),
            "нельзя размечать стол тремя точками на одной линии");
        bool marked = (bool)Call(placer, "TrySetManualTable", corner + right, corner, corner + forward);
        Check(marked, "три соседних угла должны размечать стол");
        if (!marked) return;

        try
        {
            Vector3 center = corner + (right + forward) * 0.5f;
            object[] args = { new Ray(center + normal, -normal), default(RaycastHit), null };
            bool hitCenter = (bool)Call(placer, "FindSurface", args);
            Check(hitCenter && args[2] == null, "луч должен попадать в центр ручной разметки");
            if (!hitCenter) return;

            var centerHit = (RaycastHit)args[1];
            Check((bool)Call(placer, "PreviewBoard", centerHit, null), "карта должна помещаться на размеченном столе");
            Check(Vector3.Dot(placer.board.transform.up, normal) > 0.999f, "карта должна лежать в плоскости стола");
            float centerScale = placer.board.transform.localScale.x;

            args[0] = new Ray(center + right * 0.4f + normal, -normal);
            bool hitEdge = (bool)Call(placer, "FindSurface", args);
            Check(hitEdge, "луч должен попадать в разметку рядом с краем");
            if (hitEdge)
            {
                var edgeHit = (RaycastHit)args[1];
                Check((bool)Call(placer, "PreviewBoard", edgeHit, null), "карта должна помещаться у края разметки");
                Check(placer.board.transform.position == edgeHit.point && placer.board.transform.localScale.x < centerScale,
                    "карта должна следовать за лучом и уменьшаться у края разметки");
            }

            args[0] = new Ray(center + right + normal, -normal);
            Check(!(bool)Call(placer, "FindSurface", args), "за границей размеченного стола карты быть не должно");
        }
        finally
        {
            SetField(placer, "manualTable", null);
        }
    }

    static void CheckSurface(MRBoardPlacer placer, MRUKAnchor surface, float rayHeight, string name)
    {
        Check(surface != null, "нет поверхности тестовой комнаты: " + name);
        if (surface == null) return;

        Ray ray = new Ray(surface.GetAnchorCenter() + Vector3.up * rayHeight, Vector3.down);
        object[] args = { ray, default(RaycastHit), null };
        bool found = (bool)Call(placer, "FindSurface", args) && (MRUKAnchor)args[2] == surface;
        Check(found, "луч должен попадать на поверхность: " + name);
        if (found) Check((bool)Call(placer, "PreviewBoard", args[1], surface), "карта должна помещаться: " + name);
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
        BuildManager build = Object.FindAnyObjectByType<BuildManager>();
        build.grid.EnsureReady();
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Transform hand = (Transform)typeof(BuildManager).GetField("hand", fields).GetValue(build);
        foreach (BuildCard card in hand.GetComponentsInChildren<BuildCard>(true))
        {
            Check(card.background.sharedMaterial.shader.name == "Pocket Rift/Glossy Enamel",
                "глянцевый материал карточки не загружен");
        }
        WorldButton wave = (WorldButton)typeof(BuildManager).GetField("waveButton", fields).GetValue(build);
        Check(wave.background.sharedMaterial.shader.name == "Pocket Rift/Glossy Enamel",
            "глянцевый материал кнопки волны не загружен");
        CaptureHand(build, hand);

        // карта 2 - пушка, карта 3 - колодец
        Call(build, "BeginDrag", 2);
        SetField(build, "ghostCell", FindFreeCell(build.grid, 40));
        SetField(build, "ghostValid", true);
        Call(build, "TryBuild");

        Call(build, "BeginDrag", 3);
        SetField(build, "ghostCell", FindFreeCell(build.grid, 140));
        SetField(build, "ghostValid", true);
        Call(build, "TryBuild");

        int count = Object.FindObjectsByType<PlacedTower>().Length;
        Check(count == 2 && GoldBank.Gold == 20, "неверное количество башен или золота");
        Debug.Log("Тест: построено " + count + ", золото " + GoldBank.Gold + " (ожидается 2 и 20)");
    }

    static void CaptureHand(BuildManager build, Transform hand)
    {
        Transform eye = build.placer.viewer;
        Vector3 position = hand.position;
        Quaternion rotation = hand.rotation;
        Vector3 scale = hand.localScale;
        bool visible = hand.gameObject.activeSelf;
        try
        {
            Call(build, "UpdateCards");
            hand.gameObject.SetActive(true);
            hand.localScale = Vector3.one;
            hand.SetPositionAndRotation(eye.position + eye.forward * 0.40f, eye.rotation);
            TakeScreenshot(hand, "Docs/Screenshots/SmokeTest_GlossyCards.png", -hand.forward * 0.30f);
        }
        finally
        {
            hand.SetPositionAndRotation(position, rotation);
            hand.localScale = scale;
            hand.gameObject.SetActive(visible);
        }
    }

    static PlacedTower FindTower(string id)
    {
        foreach (PlacedTower tower in Object.FindObjectsByType<PlacedTower>())
        {
            if (tower.def.id == id) return tower;
        }
        return null;
    }

    static void UpgradeAndSell()
    {
        BuildManager build = Object.FindAnyObjectByType<BuildManager>();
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
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        // пушка пока не стреляет, чтобы проверить ходьбу; включим перед боем
        FindTower("CannonTower").GetComponent<TowerAttack>().enabled = false;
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
        TakeCloseUp(ground.transform, "Docs/Screenshots/SmokeTest_Mob_Close.png", 2.2f, 0.5f);
        TakeCloseUp(dragon.transform, "Docs/Screenshots/SmokeTest_Dragon_Close.png", 2.5f, 0f);
        CheckCastleApproach(ground.def);
        CheckGroundModels();
    }

    static void CheckGroundModels()
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        foreach (EnemyDef definition in waves.enemies)
        {
            if (definition.flying) continue;
            Call(waves, "Spawn", definition, 1f);
            Enemy sample = Enemy.All[Enemy.All.Count - 1];
            string modelPath = "Assets/PocketRift/Models/Enemies/" + definition.id + ".fbx";
            var importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            bool originalNormals = definition.id == "Skeleton";
            bool correctNormals = importer != null && (originalNormals
                ? importer.importNormals == ModelImporterNormals.Import
                : importer.importNormals == ModelImporterNormals.Calculate &&
                    importer.normalSmoothingSource == ModelImporterNormalSmoothingSource.FromAngle);
            Check(correctNormals, "неверные настройки нормалей: " + definition.id);
            Transform model = sample.transform.GetChild(0);
            MeshFilter mesh = model.GetComponentInChildren<MeshFilter>();
            Check(mesh != null && AssetDatabase.GetAssetPath(mesh.sharedMesh) == modelPath &&
                sample.GetComponent<EnemyAnimator>() != null, "не загружена прежняя модель: " + definition.id);
            if (mesh != null)
            {
                model.localScale = Vector3.one;
                int showcase = Mathf.Min(12, waves.path.Count() - 2);
                sample.transform.localPosition = waves.path.GetMapPoint(showcase);
                Vector3 heading = waves.path.GetMapPoint(showcase + 1) - sample.transform.localPosition;
                heading.y = 0f;
                if (heading.sqrMagnitude > 0.0001f) sample.transform.localRotation = Quaternion.LookRotation(heading);
                TakeCloseUp(sample.transform, "Docs/Screenshots/SmokeTest_SmoothFBX_" + definition.id + ".png",
                    definition.size * 3.8f, definition.size);
            }
            sample.Remove();
        }
    }

    static void CheckCastleApproach(EnemyDef definition)
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        int livesBefore = waves.lives;
        Call(waves, "Spawn", definition, 1f);
        Enemy probe = Enemy.All[Enemy.All.Count - 1];
        BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        Vector3 arrival = (Vector3)typeof(Enemy).GetField("arrivalPoint", fields).GetValue(probe);
        int last = (int)typeof(Enemy).GetField("lastPoint", fields).GetValue(probe);
        int end = waves.path.Count() - 1;
        Vector3 routeEnd = waves.path.GetMapPoint(end);
        Vector3 heading = routeEnd - waves.path.GetMapPoint(end - 1);
        heading.y = 0f;
        Check(Vector3.Dot(routeEnd - arrival, heading.normalized) > waves.GateSetback,
            "моб останавливается за порогом ворот");
        SetField(probe, "nextPoint", last);
        probe.transform.localPosition = arrival;
        Call(probe, "Update");
        Check(!probe.gameObject.activeSelf && !Enemy.All.Contains(probe), "дошедший моб остался активен");
        Check(waves.lives == livesBefore - definition.lives, "попадание моба неверно списало жизни");
        KingTower castle = waves.board.GetComponentInChildren<KingTower>();
        Check((bool)typeof(KingTower).GetField("flashing", fields).GetValue(castle), "замок не краснеет при уроне");
        Transform arch = waves.board.transform.Find("SpawnGate");
        Check(arch != null && arch.Find("SealedStoneBody") != null && arch.Find("OpaquePortalSeal") != null,
            "арка появления мобов не закрыта");
        if (arch != null)
        {
            TakeCloseUp(arch, "Docs/Screenshots/SmokeTest_SealedGate.png", 5f, 1.15f);
            Vector3 look = arch.position + arch.up * arch.lossyScale.y * 1.1f;
            Vector3 rear = (-arch.forward * 4f + arch.up * 2f + arch.right * 2f) * arch.lossyScale.x;
            TakeScreenshot(look, "Docs/Screenshots/SmokeTest_SealedGateRear.png", rear);
        }
        waves.lives = livesBefore;
    }

    static void PauseStart()
    {
        MRBoardPlacer placer = Object.FindAnyObjectByType<MRBoardPlacer>();
        savedProgress = FirstGroundEnemy().progress;
        Transform map = placer.board.transform;
        savedBoardPosition = map.position;
        savedBoardRotation = map.rotation;
        savedBoardScale = map.localScale;
        placer.BeginPlacement();
        Check(!FindTower("CannonTower").GetComponent<Collider>().enabled, "коллайдер построенной башни остался включён");
        Check(FindTower("CannonTower").GetComponentInChildren<Renderer>().forceRenderingOff, "построенная башня осталась видимой");
    }

    static void PauseCheck()
    {
        float moved = FirstGroundEnemy().progress - savedProgress;
        Check(Mathf.Approximately(moved, 0f), "противник двигался во время перестановки");
        Debug.Log("Тест: пока доска поднята, моб прошёл " + moved.ToString("F2") + " (ожидается 0)");

        MRBoardPlacer placer = Object.FindAnyObjectByType<MRBoardPlacer>();
        Transform map = placer.board.transform;
        map.position += Vector3.right;
        map.Rotate(0f, 90f, 0f);
        map.localScale *= 2f;
        Call(placer, "CancelPlacement");
        Check(!placer.IsPlacing && map.position == savedBoardPosition && map.rotation == savedBoardRotation &&
            map.localScale == savedBoardScale, "отмена не восстановила положение доски");
        Check(FindTower("CannonTower").GetComponent<Collider>().enabled, "после отмены коллайдер не восстановился");
        Check(!FindTower("CannonTower").GetComponentInChildren<Renderer>().forceRenderingOff, "после отмены башня не видна");
    }

    static Enemy SpawnTestEnemy(int index)
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        Call(waves, "Spawn", waves.enemies[index], 1f);
        return Enemy.All[Enemy.All.Count - 1];
    }

    // урон, броня, магия сквозь броню, золото за убийство, замедление
    static void DamageTest()
    {
        Enemy skeleton = SpawnTestEnemy(2);
        skeleton.TakeDamage(100f, false);
        Debug.Log("Тест: скелет после 100 урона по броне - здоровье " + skeleton.health + " (ожидается " + (skeleton.maxHealth - 50f) + ")");

        int gold = GoldBank.Gold;
        skeleton.TakeDamage(skeleton.health, true);
        bool dead = !Enemy.All.Contains(skeleton);
        Debug.Log("Тест: скелет после магии убит " + dead + ", золото +" + (GoldBank.Gold - gold) + " (ожидается True, +12)");

        Enemy goblin = SpawnTestEnemy(0);
        goblin.Slow(0.5f, 1.5f);
        Debug.Log("Тест: гоблин замедлен " + goblin.IsSlowed() + " (ожидается True)");
        goblin.Remove();
    }

    // свободная клетка ближе всего к точке на доске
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

    static void BuildAt(BuildManager build, int card, Vector3 mapPoint)
    {
        Call(build, "BeginDrag", card);
        SetField(build, "ghostCell", FindCellNear(build.grid, mapPoint));
        SetField(build, "ghostValid", true);
        Call(build, "TryBuild");
    }

    // маг и лёд у дороги перед мобами
    static void BuildFightTowers()
    {
        BuildManager build = Object.FindAnyObjectByType<BuildManager>();
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        GoldBank.Add(500);
        FindTower("CannonTower").GetComponent<TowerAttack>().enabled = true;

        // точка дороги чуть впереди первого моба
        Enemy leader = FirstGroundEnemy();
        foreach (Enemy enemy in Enemy.All)
        {
            if (enemy.progress > leader.progress) leader = enemy;
        }
        int ahead = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < waves.path.Count(); i++)
        {
            float distance = Vector3.Distance(waves.path.GetMapPoint(i), leader.transform.localPosition);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                ahead = i;
            }
        }
        ahead = Mathf.Min(ahead + 6, waves.path.Count() - 1);
        Vector3 point = waves.path.GetMapPoint(ahead);

        BuildAt(build, 0, point);
        BuildAt(build, 1, point);
        Call(build, "Deselect");

        // ещё мобов для боя, вместе с дракончиком
        for (int i = 0; i < 4; i++) SpawnTestEnemy(1);
        SpawnTestEnemy(3);

        goldBeforeFight = GoldBank.Gold;
        Debug.Log("Тест: маг и лёд построены у точки " + ahead + ", башен на доске " + Object.FindObjectsByType<PlacedTower>().Length);
    }

    static void CheckShooting()
    {
        int projectiles = Object.FindObjectsByType<Projectile>().Length;
        int hurt = 0;
        foreach (Enemy enemy in Enemy.All)
        {
            if (enemy.health < enemy.maxHealth) hurt++;
        }

        // кто во что целится
        string targets = "";
        foreach (TowerAttack attack in Object.FindObjectsByType<TowerAttack>())
        {
            PlacedTower placed = attack.GetComponent<PlacedTower>();
            if (placed == null) continue;
            string targetName = "нет";
            if (attack.target != null) targetName = attack.target.def.id;
            targets += placed.def.id + " -> " + targetName + "; ";
        }
        Debug.Log("Тест: снарядов в воздухе " + projectiles + ", раненых мобов " + hurt + ", цели: " + targets);

        PlacedTower mage = FindTower("MageTower");
        TakeScreenshot(mage.transform, "Docs/Screenshots/SmokeTest_Fight.png", new Vector3(0.3f, 0.25f, -0.3f));
    }

    static Vector3 demoPoint;

    // эффекты рядом с башней мага: взрыв ядра, осколки, искры, надпись золота
    static void EffectsDemo()
    {
        PlacedTower mage = FindTower("MageTower");
        demoPoint = mage.transform.localPosition + new Vector3(1.5f, 0.6f, 0f);
        Effects.Blast(demoPoint + new Vector3(0f, 0f, 1.2f), 1.2f, new Color(1f, 0.6f, 0.2f));
        Effects.Burst(demoPoint, new Color(0.72f, 0.85f, 0.29f), 12, 0.08f, 2.5f);
        Effects.Burst(demoPoint + new Vector3(0f, 0.4f, -1f), new Color(0.8f, 0.45f, 1f), 6, 0.07f, 1.8f);
        Effects.GoldText(demoPoint + Vector3.up * 0.5f, 5);
    }

    static void EffectsShot()
    {
        PlacedTower mage = FindTower("MageTower");
        TakeCloseUp(mage.transform, "Docs/Screenshots/SmokeTest_Effects.png", 5f, 0.8f);
    }

    static void CheckFight()
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        int slowed = 0;
        foreach (Enemy enemy in Enemy.All)
        {
            if (enemy.IsSlowed()) slowed++;
        }
        Debug.Log("Тест: после боя мобов осталось " + Enemy.All.Count + ", замедлено " + slowed + ", золото за убийства +" + (GoldBank.Gold - goldBeforeFight) + ", жизней " + waves.lives);

        // пушка не целится в летающих
        PlacedTower cannon = FindTower("CannonTower");
        PlacedTower mage = FindTower("MageTower");
        Enemy dragon = SpawnTestEnemy(3);
        bool cannonHits = (bool)Call(cannon.GetComponent<TowerAttack>(), "CanHit", dragon);
        bool mageHits = (bool)Call(mage.GetComponent<TowerAttack>(), "CanHit", dragon);
        Debug.Log("Тест: по дракончику пушка " + cannonHits + ", маг " + mageHits + " (ожидается False, True)");
        dragon.Remove();

        KingTower king = Object.FindAnyObjectByType<KingTower>();
        Debug.Log("Тест: королевская башня есть " + (king != null));
        if (king != null)
        {
            TakeCloseUp(king.transform, "Docs/Screenshots/SmokeTest_KingTower.png", 7f, 2f);
        }
    }

    static void CheckWaves()
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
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
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();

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
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        waves.gameOver = false;
        waves.won = false;
        waves.lives = waves.startLives;

        waves.LoseLives(25);
        Debug.Log("Тест: поражение - жизней " + waves.lives + ", конец игры " + waves.gameOver + ", победа " + waves.won + " (ожидается 0, True, False)");
    }

    // снимок вблизи: камера спереди объекта, расстояние и высота в клетках доски
    static void TakeCloseUp(Transform target, string fileName, float distance, float lookHeight)
    {
        float tile = target.parent.lossyScale.x;
        Vector3 up = target.parent.up;
        Vector3 look = target.position + up * lookHeight * tile;
        Vector3 offset = (target.forward * distance + up * distance * 0.45f + target.right * distance * 0.35f) * tile;
        TakeScreenshot(look, fileName, offset);
    }

    static void TakeScreenshot(Transform target, string fileName, Vector3 offset)
    {
        TakeScreenshot(target.position, fileName, offset);
    }

    static void TakeScreenshot(Vector3 target, string fileName, Vector3 offset)
    {
        Camera mainCamera = Object.FindAnyObjectByType<MRBoardPlacer>().viewer.GetComponent<Camera>();

        Camera cam = new GameObject("TestCamera").AddComponent<Camera>();
        cam.CopyFrom(mainCamera);
        cam.transform.position = target + offset;
        cam.transform.LookAt(target);
        cam.nearClipPlane = 0.002f;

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

    static void RestartGame()
    {
        Object.FindAnyObjectByType<WaveManager>().OnWaveButton();
    }

    static void CheckRestart()
    {
        WaveManager waves = Object.FindAnyObjectByType<WaveManager>();
        BuildManager build = Object.FindAnyObjectByType<BuildManager>();
        Check(waves.placer.IsPlacing && !waves.gameOver && waves.currentWave == 0 &&
            waves.lives == waves.startLives && GoldBank.Gold == build.startGold &&
            Enemy.All.Count == 0 && Object.FindAnyObjectByType<PlacedTower>() == null,
            "после перезапуска сохранилось состояние старой партии");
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
