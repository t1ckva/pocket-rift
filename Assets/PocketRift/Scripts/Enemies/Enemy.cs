using System.Collections.Generic;
using UnityEngine;

// Моб: идёт по маршруту, получает урон от башен, за убийство даёт золото.
// Дойдя до королевской башни, снимает жизни.
// Моб - дочерний объект доски, поэтому всё считается в клетках.
public class Enemy : MonoBehaviour
{
    // все мобы на доске (по этому списку башни выбирают цель)
    public static List<Enemy> All = new List<Enemy>();

    public EnemyDef def;
    public float health;
    public float maxHealth;
    // сколько клеток прошёл по маршруту
    public float progress;

    WaveManager waves;
    PathWaypoints path;
    int nextPoint;
    int lastPoint;
    Vector3 arrivalPoint;
    // сдвиг вбок от центра дорожки, чтобы мобы не шли одной линией
    float sideOffset;
    float speedMultiplier;

    // замедление от ледяной башни
    float slowAmount;
    float slowTimer;

    EnemyAnimator animator;

    // полоска здоровья
    Transform healthBar;
    Transform healthFill;
    Renderer healthFillRenderer;
    const float BarWidth = 0.8f;

    public void Setup(EnemyDef enemyDef, float healthMultiplier, PathWaypoints wayPoints, WaveManager manager)
    {
        def = enemyDef;
        path = wayPoints;
        waves = manager;
        maxHealth = def.health * healthMultiplier;
        health = maxHealth;
        progress = 0f;
        nextPoint = 1;
        sideOffset = Random.Range(-0.35f, 0.35f);
        float approachOffset = waves.GateSetback + def.size * 0.65f + 0.12f;
        lastPoint = path.Count() - 1;
        while (lastPoint > 1)
        {
            float length = Vector3.Distance(PointOnPath(lastPoint - 1), PointOnPath(lastPoint));
            if (approachOffset < length) break;
            approachOffset -= length;
            lastPoint--;
        }
        arrivalPoint = Vector3.MoveTowards(PointOnPath(lastPoint), PointOnPath(lastPoint - 1), approachOffset);
        speedMultiplier = Random.Range(0.9f, 1.1f);
        slowAmount = 0f;
        slowTimer = 0f;

        transform.localPosition = PointOnPath(0);
        Vector3 heading = PointOnPath(1) - transform.localPosition;
        heading.y = 0f;
        transform.localRotation = heading.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(heading) : Quaternion.identity;

        if (healthBar == null)
        {
            CreateHealthBar();
        }
        UpdateHealthBar();

        // у моба с моделью есть анимация (у заглушки нет)
        animator = GetComponent<EnemyAnimator>();
        if (animator != null)
        {
            animator.Setup(this);
        }
        All.Add(this);
    }

    // точка маршрута со сдвигом вбок, у летуна - выше
    Vector3 PointOnPath(int index)
    {
        Vector3 point = path.GetMapPoint(index);

        // направление дорожки в этой точке
        int before = Mathf.Max(index - 1, 0);
        int after = Mathf.Min(index + 1, path.Count() - 1);
        Vector3 forward = path.GetMapPoint(after) - path.GetMapPoint(before);
        forward.y = 0f;
        Vector3 side = Vector3.Cross(Vector3.up, forward.normalized);

        point += side * sideOffset;
        if (def.flying)
        {
            point.y += def.flyHeight;
        }
        return point;
    }

    // середина тела в координатах доски (сюда летят снаряды)
    public Vector3 HitPoint()
    {
        if (def.flying)
        {
            return transform.localPosition;
        }
        return transform.localPosition + Vector3.up * def.size;
    }

    void Update()
    {
        if (WaveManager.Paused)
        {
            return;
        }

        // замедление проходит со временем
        if (slowTimer > 0f)
        {
            slowTimer -= Time.deltaTime;
            if (slowTimer <= 0f)
            {
                slowAmount = 0f;
            }
        }

        Vector3 target = nextPoint == lastPoint ? arrivalPoint : PointOnPath(nextPoint);
        float speed = def.speed * speedMultiplier * (1f - slowAmount);
        if (animator != null)
        {
            animator.speed = speedMultiplier * (1f - slowAmount);
        }
        Vector3 newPos = Vector3.MoveTowards(transform.localPosition, target, speed * Time.deltaTime);
        progress += Vector3.Distance(transform.localPosition, newPos);

        // поворот в сторону движения
        Vector3 dir = target - newPos;
        dir.y = 0f;
        if (dir.magnitude > 0.01f)
        {
            Quaternion look = Quaternion.LookRotation(dir);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, look, 10f * Time.deltaTime);
        }
        transform.localPosition = newPos;

        // полоска всегда лицом к игроку
        if (healthBar.gameObject.activeSelf && Camera.main != null)
        {
            UIHelpers.FaceViewer(healthBar, Camera.main.transform);
        }

        // дошли до точки - идём к следующей, последняя точка - башня
        if (Vector3.Distance(newPos, target) < 0.02f)
        {
            nextPoint++;
            if (nextPoint > lastPoint)
            {
                Remove();
                waves.LoseLives(def.lives);
            }
        }
    }

    // урон от башни. ignoreArmor - магия, броня не помогает
    public void TakeDamage(float amount, bool ignoreArmor)
    {
        if (health <= 0f)
        {
            return;
        }

        if (!ignoreArmor)
        {
            amount = amount * (1f - def.armor);
        }
        health -= amount;
        UpdateHealthBar();
        if (animator != null)
        {
            animator.Hit();
        }

        if (health <= 0f)
        {
            GoldBank.Add(def.reward);
            // осколки цвета моба и надпись золота
            Effects.Burst(HitPoint(), def.color, 12, def.size * 0.25f, 2.5f);
            Effects.GoldText(HitPoint() + Vector3.up * def.size, def.reward);
            Remove();
        }
    }

    // замедление: берём самое сильное и продлеваем время
    public void Slow(float amount, float seconds)
    {
        slowAmount = Mathf.Max(slowAmount, amount);
        slowTimer = Mathf.Max(slowTimer, seconds);
    }

    public bool IsSlowed()
    {
        return slowTimer > 0f;
    }

    public void Remove()
    {
        All.Remove(this);
        gameObject.SetActive(false);
    }

    void CreateHealthBar()
    {
        // над головой (у летуна - над спиной)
        float height = def.size * 2f + 0.3f;
        if (def.flying)
        {
            height = def.size + 0.35f;
        }

        healthBar = new GameObject("HealthBar").transform;
        healthBar.SetParent(transform, false);
        healthBar.localPosition = new Vector3(0f, height, 0f);

        // тёмная подложка и зелёная полоска чуть ближе к игроку
        UIHelpers.MakeBox(healthBar, new Vector3(BarWidth + 0.06f, 0.16f, 0.02f), Vector3.zero, new Color(0.1f, 0.1f, 0.12f), waves.uiMaterial);
        healthFillRenderer = UIHelpers.MakeBox(healthBar, new Vector3(BarWidth, 0.1f, 0.02f), new Vector3(0f, 0f, -0.02f), Color.green, waves.uiMaterial);
        healthFill = healthFillRenderer.transform;
    }

    void UpdateHealthBar()
    {
        float part = Mathf.Clamp01(health / maxHealth);

        // полную полоску не показываем, чтобы не мешала
        healthBar.gameObject.SetActive(part < 1f);

        // полоска уменьшается к левому краю
        healthFill.localScale = new Vector3(BarWidth * part, 0.1f, 0.02f);
        healthFill.localPosition = new Vector3(-BarWidth * (1f - part) / 2f, 0f, -0.02f);

        // зелёная -> жёлтая -> красная
        Color color = Color.Lerp(Color.red, Color.yellow, part * 2f);
        if (part > 0.5f)
        {
            color = Color.Lerp(Color.yellow, Color.green, (part - 0.5f) * 2f);
        }
        healthFillRenderer.material.SetColor("_BaseColor", color);
    }
}
