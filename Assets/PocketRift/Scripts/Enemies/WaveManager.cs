using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

// Волны мобов: запуск кнопкой, жизни игрока, победа и поражение.
public class WaveManager : MonoBehaviour
{
    // пауза, пока доску переставляют (мобы и снаряды стоят)
    static WaveManager active;
    public static bool Paused => active != null && (active.placer.IsPlacing || active.gameOver);

    [Header("Ссылки")]
    public MapPlacement board;
    public PathWaypoints path;
    public MRBoardPlacer placer;
    public BuildGrid grid;
    public Material uiMaterial;
    public Material enemyMaterial;
    // модель королевской башни (пусто - простая заглушка)
    public GameObject kingTowerPrefab;

    [Header("Мобы: гоблин, орк, скелет, дракончик, огр")]
    public EnemyDef[] enemies;

    [Header("Игра")]
    public int startLives = 20;
    public int totalWaves = 15;
    // секунд между мобами в волне
    public float spawnInterval = 0.8f;
    // на сколько растёт здоровье мобов с каждой волной (0.3 = +30%)
    public float healthGrowth = 0.3f;

    public int lives;
    public int currentWave;
    public bool waveRunning;
    public bool gameOver;
    public bool won;

    bool spawning;
    List<Enemy> pool = new List<Enemy>();
    TextMeshPro bigText;
    Renderer portal;
    float portalPulse;
    KingTower kingTower;
    public float GateSetback { get; private set; }

    void OnEnable()
    {
        active = this;
        placer.FirstPlacementConfirmed += CreateKingTower;
    }

    void OnDisable()
    {
        placer.FirstPlacementConfirmed -= CreateKingTower;
        if (active == this) active = null;
    }

    void Start()
    {
        lives = startLives;
        currentWave = 0;
        Enemy.All.Clear();
        Effects.board = board.transform;
        Effects.material = enemyMaterial;

        bigText = UIHelpers.MakeText(transform, "", 0.08f, Vector3.zero, Color.white);
        bigText.gameObject.SetActive(false);
    }

    void Update()
    {
        if (portalPulse > 0f)
        {
            portalPulse = Mathf.Max(0f, portalPulse - Time.deltaTime);
            portal.sharedMaterial.SetColor("_EmissionColor", new Color(0.51f, 0.16f, 0.48f) * (0.23f + portalPulse * 1.8f));
        }
        // волна закончилась: все вышли и никого не осталось
        if (!Paused && waveRunning && !spawning && Enemy.All.Count == 0)
        {
            waveRunning = false;
            GoldBank.Add(20 + 5 * currentWave);

            if (currentWave >= totalWaves)
            {
                EndGame(true);
            }
        }

        // надпись победы/поражения над доской
        if (bigText.gameObject.activeSelf)
        {
            bigText.transform.position = board.transform.position + Vector3.up * 0.35f;
            UIHelpers.FaceViewer(bigText.transform, placer.viewer);
        }
    }

    // кнопка "следующая волна" (после конца игры - начать заново)
    public void OnWaveButton()
    {
        if (placer.IsPlacing) return;

        if (gameOver)
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return;
        }
        if (waveRunning)
        {
            return;
        }

        currentWave++;
        waveRunning = true;
        StartCoroutine(SpawnWave(currentWave));
    }

    IEnumerator SpawnWave(int wave)
    {
        spawning = true;
        List<int> list = BuildWave(wave);
        float healthMultiplier = 1f + healthGrowth * (wave - 1);

        foreach (int index in list)
        {
            while (Paused) yield return null;
            Spawn(enemies[index], healthMultiplier);

            // ждём интервал, пауза его не тратит
            float timer = 0f;
            while (timer < spawnInterval)
            {
                if (!Paused)
                {
                    timer += Time.deltaTime;
                }
                yield return null;
            }
        }
        spawning = false;
    }

    // состав волны: номера мобов (0 гоблин, 1 орк, 2 скелет, 3 дракончик, 4 огр)
    List<int> BuildWave(int wave)
    {
        int goblins = 4 + wave;
        int orcs = 0;
        int skeletons = 0;
        int dragons = 0;
        int ogres = 0;

        if (wave >= 2) orcs = wave;
        if (wave >= 4) skeletons = wave / 2;
        if (wave >= 6) dragons = (wave - 4) / 2;
        if (wave == 5 || wave == 10) ogres = 1;
        if (wave == 15) ogres = 2;

        List<int> list = new List<int>();
        for (int i = 0; i < goblins; i++) list.Add(0);
        for (int i = 0; i < orcs; i++) list.Add(1);
        for (int i = 0; i < skeletons; i++) list.Add(2);
        for (int i = 0; i < dragons; i++) list.Add(3);
        // босс выходит последним
        for (int i = 0; i < ogres; i++) list.Add(4);
        return list;
    }

    void Spawn(EnemyDef def, float healthMultiplier)
    {
        // берём свободного моба того же вида из пула (чтобы не создавать заново каждый раз)
        Enemy enemy = null;
        foreach (Enemy e in pool)
        {
            if (!e.gameObject.activeSelf && e.def.id == def.id)
            {
                enemy = e;
                break;
            }
        }

        if (enemy == null)
        {
            enemy = CreateEnemy(def);
            pool.Add(enemy);
        }

        enemy.gameObject.SetActive(true);
        enemy.Setup(def, healthMultiplier, path, this);
        if (portal != null)
        {
            portalPulse = 0.42f;
            Effects.Burst(enemy.transform.localPosition + Vector3.up * 0.25f, new Color(1f, 0.48f, 0.13f), 5, 0.07f, 1.2f);
        }
    }

    public void LoseLives(int amount)
    {
        if (gameOver || amount <= 0 || lives <= 0)
        {
            return;
        }

        lives -= amount;
        if (kingTower != null)
        {
            kingTower.Hit();
        }
        if (lives <= 0)
        {
            lives = 0;
            EndGame(false);
        }
    }

    void EndGame(bool victory)
    {
        gameOver = true;
        won = victory;
        StopAllCoroutines();
        spawning = false;

        if (kingTower != null)
        {
            if (victory) kingTower.Celebrate();
            else kingTower.Collapse();
        }

        bigText.gameObject.SetActive(true);
        if (victory)
        {
            bigText.text = "VICTORY!";
            bigText.color = new Color(1f, 0.85f, 0.3f);
        }
        else
        {
            bigText.text = "DEFEAT";
            bigText.color = new Color(1f, 0.35f, 0.3f);
        }
    }

    Enemy CreateEnemy(EnemyDef def)
    {
        bool isDragon = def.flying && def.id.Equals("Dragon", System.StringComparison.OrdinalIgnoreCase);
        GameObject obj = isDragon ? DragonVisual.Create(board.transform, enemyMaterial)
            : def.prefab != null ? Instantiate(def.prefab, board.transform) : CreatePlaceholder(def);
        obj.name = def.id;
        if (isDragon || def.prefab != null)
        {
            obj.AddComponent<EnemyAnimator>();
        }
        return obj.AddComponent<Enemy>();
    }

    // временная фигура вместо модели: капсула или шар с крыльями (летун)
    GameObject CreatePlaceholder(EnemyDef def)
    {
        GameObject root = new GameObject(def.id);
        root.transform.SetParent(board.transform, false);

        if (def.flying)
        {
            // тело и два крыла
            CreatePart(root, PrimitiveType.Sphere, Vector3.zero, new Vector3(def.size, def.size * 0.8f, def.size * 1.2f), def.color);
            CreatePart(root, PrimitiveType.Cube, new Vector3(def.size * 0.7f, 0.05f, 0f), new Vector3(def.size, 0.05f, def.size * 0.6f), def.color);
            CreatePart(root, PrimitiveType.Cube, new Vector3(-def.size * 0.7f, 0.05f, 0f), new Vector3(def.size, 0.05f, def.size * 0.6f), def.color);
        }
        else
        {
            // капсула высотой 2*size, низ стоит на земле
            CreatePart(root, PrimitiveType.Capsule, new Vector3(0f, def.size, 0f), new Vector3(def.size, def.size, def.size), def.color);
        }
        return root;
    }

    GameObject CreatePart(GameObject parent, PrimitiveType type, Vector3 position, Vector3 scale, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        Destroy(part.GetComponent<Collider>());
        part.transform.SetParent(parent.transform, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;

        Renderer renderer = part.GetComponent<Renderer>();
        renderer.material = new Material(enemyMaterial);
        renderer.material.SetColor("_BaseColor", color);
        return part;
    }

    void CreateSpawnGate()
    {
        Transform arch = new GameObject("SpawnGate").transform;
        arch.SetParent(board.transform, false);
        Vector3 start = path.GetMapPoint(0);
        Vector3 direction = path.GetMapPoint(1) - start;
        direction.y = 0f;
        arch.localRotation = Quaternion.LookRotation(direction);
        arch.localPosition = start - direction.normalized * 0.2f;

        Color stone = new Color(0.26f, 0.33f, 0.43f);
        Color trim = new Color(0.68f, 0.50f, 0.29f);
        // The masonry body is closed on both faces and around its entire perimeter.
        SolidProfile.Create(arch, "SealedStoneBody", new Vector3(0f, 0f, -0.17f),
            ArchOutline(1.19f, 1.25f, -0.06f), 0.65f, enemyMaterial, stone * 0.76f);
        SolidProfile.Create(arch, "BronzeLining", new Vector3(0f, 0f, 0.16f),
            ArchOutline(0.88f, 1.25f, 0.04f), 0.20f, enemyMaterial, trim);
        portal = SolidProfile.Create(arch, "OpaquePortalSeal", new Vector3(0f, 0f, 0.25f),
            ArchOutline(0.79f, 1.23f, 0.055f), 0.045f, enemyMaterial, new Color(0.09f, 0.047f, 0.14f));
        portal.sharedMaterial.EnableKeyword("_EMISSION");
        portal.sharedMaterial.SetColor("_EmissionColor", new Color(0.51f, 0.16f, 0.48f) * 0.23f);
        Color rune = new Color(0.91f, 0.52f, 0.46f);
        foreach (float x in new[] { -0.37f, 0f, 0.37f })
        {
            float size = x == 0f ? 0.25f : 0.105f;
            GameObject inlay = CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(x, 1.07f, 0.28f),
                new Vector3(size, size, 0.024f), rune);
            inlay.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        }
        for (int row = 0; row < 3; row++)
        {
            CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(0f, 0.26f + 0.39f * row, -0.50f),
                new Vector3(2.07f, 0.028f, 0.026f), stone * 0.57f);
        }
        CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0.35f),
            new Vector3(1.83f, 0.10f, 0.40f), stone);

        foreach (float side in new[] { -1f, 1f })
        {
            CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(side * 1.05f, 0.14f, 0.11f),
                new Vector3(0.62f, 0.28f, 0.86f), stone * 0.82f);
            for (int row = 0; row < 3; row++)
            {
                CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(side * 1.05f, 0.46f + 0.34f * row, 0.12f),
                    new Vector3(0.42f, 0.31f, 0.62f), stone * (1f + row * 0.09f));
            }
            CreatePart(arch.gameObject, PrimitiveType.Cube, new Vector3(side * 1.05f, 1.19f, 0.12f),
                new Vector3(0.51f, 0.12f, 0.70f), trim);
        }
        for (int i = 1; i < 10; i++)
        {
            float angle = i * Mathf.PI / 10f;
            Vector3 position = new Vector3(1.035f * Mathf.Cos(angle), 1.23f + 1.035f * Mathf.Sin(angle), 0.11f);
            GameObject block = CreatePart(arch.gameObject, PrimitiveType.Cube, position,
                new Vector3(i == 5 ? 0.49f : 0.41f, 0.305f, i == 5 ? 0.76f : 0.61f),
                i == 5 ? trim : stone * (0.95f + i % 3 * 0.12f));
            block.transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg);
        }
        if (grid != null && grid.EnsureReady()) grid.BlockArea(start, 1.15f);
    }

    static List<Vector2> ArchOutline(float radius, float springHeight, float bottom)
    {
        var points = new List<Vector2> { new Vector2(-radius, bottom), new Vector2(radius, bottom) };
        for (int step = 0; step <= 16; step++)
        {
            float angle = Mathf.PI * step / 16f;
            points.Add(new Vector2(radius * Mathf.Cos(angle), springHeight + radius * Mathf.Sin(angle)));
        }
        return points;
    }

    // королевская башня в конце пути, воротами навстречу мобам
    void CreateKingTower()
    {
        Vector3 end = path.GetMapPoint(path.Count() - 1);
        Vector3 direction = end - path.GetMapPoint(path.Count() - 2);
        direction.y = 0f;
        direction.Normalize();
        CreateSpawnGate();
        if (kingTowerPrefab != null)
        {
            Vector3 dir = direction;

            // Башня стоит у конца дороги, ворота обращены к мобам.
            Vector3 center = end - dir * 0.95f;
            GameObject model = Instantiate(kingTowerPrefab, board.transform);
            model.name = "KingTower";
            model.transform.localPosition = center;
            model.transform.localRotation = Quaternion.LookRotation(-dir);
            model.transform.localScale = Vector3.one * 0.8f;
            kingTower = model.GetComponent<KingTower>();
            Transform gate = System.Array.Find(model.GetComponentsInChildren<Transform>(), part => part.name == "Gate");
            Vector3 gatePoint = gate != null ? board.transform.InverseTransformPoint(gate.position) : center - dir * 0.65f;
            GateSetback = Mathf.Max(0f, Vector3.Dot(end - gatePoint, direction));

            // под башней строить нельзя
            if (grid != null && grid.EnsureReady())
            {
                grid.BlockArea(center, 1.2f);
            }
            return;
        }

        GameObject tower = new GameObject("KingTower");
        GateSetback = 0.8f;
        tower.transform.SetParent(board.transform, false);
        tower.transform.localPosition = end;

        // каменная башня с синей крышей
        CreatePart(tower, PrimitiveType.Cylinder, new Vector3(0f, 1.1f, 0f), new Vector3(1.6f, 1.1f, 1.6f), new Color(0.8f, 0.78f, 0.72f));
        CreatePart(tower, PrimitiveType.Cylinder, new Vector3(0f, 2.35f, 0f), new Vector3(1.9f, 0.15f, 1.9f), new Color(0.25f, 0.45f, 0.9f));
        if (grid != null && grid.EnsureReady()) grid.BlockArea(end, 1.2f);
    }
}
