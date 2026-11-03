using UnityEngine;

// Атака башни: выбирает моба в радиусе и стреляет снарядом.
// Висит на корне префаба башни. Цифры по уровням (индекс 0 - первый уровень).
public class TowerAttack : MonoBehaviour
{
    public float[] damage = { 20f, 30f, 45f };
    // секунд между выстрелами
    public float[] reload = { 1f, 0.9f, 0.8f };
    // радиус взрыва в клетках (0 - бьёт одного)
    public float[] splash = { 0f, 0f, 0f };
    // замедление (0.4 = на 40% медленнее), 0 - без замедления
    public float[] slow = { 0f, 0f, 0f };
    public float slowSeconds = 1.5f;

    public bool hitsGround = true;
    public bool hitsFlying = true;
    // магия: броня не гасит урон
    public bool ignoreArmor;

    [Header("Снаряд")]
    public Material projectileMaterial;
    public float projectileSize = 0.2f;
    // скорость в клетках в секунду
    public float projectileSpeed = 8f;
    // высота дуги (ядро летит дугой, магия - прямо)
    public float projectileArc = 0f;
    // след за снарядом и цвет искр
    public Material trailMaterial;
    public Color effectColor = Color.white;

    public Enemy target;

    PlacedTower placed;
    TowerUpgrade upgrade;
    Transform board;
    Transform[] firePoints;
    float timer;

    void Start()
    {
        placed = GetComponent<PlacedTower>();
        upgrade = GetComponent<TowerUpgrade>();
        board = transform.parent;

        // точка выстрела на каждом уровне (FirePoint_L1, _L2, _L3)
        firePoints = new Transform[upgrade.levels.Length];
        for (int i = 0; i < upgrade.levels.Length; i++)
        {
            foreach (Transform child in upgrade.levels[i].GetComponentsInChildren<Transform>(true))
            {
                if (child.name.StartsWith("FirePoint"))
                {
                    firePoints[i] = child;
                }
            }
        }
    }

    void Update()
    {
        // башня ещё не построена (модель в меню или на сцене просмотра)
        if (placed == null)
        {
            placed = GetComponent<PlacedTower>();
            return;
        }
        if (WaveManager.Paused)
        {
            return;
        }

        target = FindTarget();
        timer -= Time.deltaTime;

        if (target != null && timer <= 0f)
        {
            Shoot();
            timer = reload[placed.Level()];
        }
    }

    // позиция башни в клетках доски
    Vector3 MapPosition()
    {
        return board.InverseTransformPoint(transform.position);
    }

    bool CanHit(Enemy enemy)
    {
        if (enemy.def.flying)
        {
            return hitsFlying;
        }
        return hitsGround;
    }

    // цель - моб, который дальше всех прошёл по дороге (ближе всех к королю)
    Enemy FindTarget()
    {
        float range = placed.Range();
        Vector3 myPos = MapPosition();
        bool isFrost = slow[placed.Level()] > 0f;

        Enemy best = null;
        float bestProgress = -1f;
        foreach (Enemy enemy in Enemy.All)
        {
            if (!CanHit(enemy))
            {
                continue;
            }

            // расстояние считаем по земле, без высоты
            Vector3 offset = enemy.transform.localPosition - myPos;
            offset.y = 0f;
            if (offset.magnitude > range)
            {
                continue;
            }

            // ледяная башня сначала морозит тех, кто ещё не замедлен
            float score = enemy.progress;
            if (isFrost && !enemy.IsSlowed())
            {
                score += 1000f;
            }

            if (score > bestProgress)
            {
                bestProgress = score;
                best = enemy;
            }
        }
        return best;
    }

    void Shoot()
    {
        int level = placed.Level();

        // откуда летит снаряд
        Vector3 start = MapPosition() + Vector3.up;
        if (firePoints[level] != null)
        {
            start = board.InverseTransformPoint(firePoints[level].position);
        }

        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(ball.GetComponent<Collider>());
        ball.name = "Projectile";
        ball.transform.SetParent(board, false);
        ball.transform.localPosition = start;
        ball.transform.localScale = Vector3.one * projectileSize;
        ball.GetComponent<Renderer>().sharedMaterial = projectileMaterial;

        // след за снарядом (ширина в метрах, поэтому умножаем на размер доски)
        if (trailMaterial != null)
        {
            TrailRenderer trail = ball.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMaterial;
            trail.time = 0.25f;
            trail.startWidth = projectileSize * board.lossyScale.x * 0.8f;
            trail.endWidth = 0f;
            trail.startColor = effectColor;
            trail.endColor = new Color(effectColor.r, effectColor.g, effectColor.b, 0f);
            trail.minVertexDistance = 0.002f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        // вспышка у точки выстрела
        Effects.Burst(start, effectColor, 4, 0.07f, 1.5f);

        Projectile projectile = ball.AddComponent<Projectile>();
        projectile.target = target;
        projectile.damage = damage[level];
        projectile.splash = splash[level];
        projectile.slow = slow[level];
        projectile.Launch(this, start, target.HitPoint());
    }
}
