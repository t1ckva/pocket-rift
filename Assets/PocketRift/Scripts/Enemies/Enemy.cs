using System.Collections.Generic;
using UnityEngine;

// Моб: идёт по маршруту и, дойдя до королевской башни, снимает жизни.
// Моб - дочерний объект доски, поэтому всё считается в клетках.
public class Enemy : MonoBehaviour
{
    // все мобы на доске (по этому списку башни будут выбирать цель)
    public static List<Enemy> All = new List<Enemy>();

    public EnemyDef def;
    public float health;
    // сколько клеток прошёл по маршруту
    public float progress;

    WaveManager waves;
    PathWaypoints path;
    int nextPoint;
    // сдвиг вбок от центра дорожки, чтобы мобы не шли одной линией
    float sideOffset;
    float speedMultiplier;

    public void Setup(EnemyDef enemyDef, float healthMultiplier, PathWaypoints wayPoints, WaveManager manager)
    {
        def = enemyDef;
        path = wayPoints;
        waves = manager;
        health = def.health * healthMultiplier;
        progress = 0f;
        nextPoint = 1;
        sideOffset = Random.Range(-0.35f, 0.35f);
        speedMultiplier = Random.Range(0.9f, 1.1f);

        transform.localPosition = PointOnPath(0);
        transform.localRotation = Quaternion.identity;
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

    void Update()
    {
        if (WaveManager.Paused)
        {
            return;
        }

        Vector3 target = PointOnPath(nextPoint);
        float speed = def.speed * speedMultiplier;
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

        // дошли до точки - идём к следующей, последняя точка - башня
        if (Vector3.Distance(newPos, target) < 0.02f)
        {
            nextPoint++;
            if (nextPoint >= path.Count())
            {
                waves.LoseLives(def.lives);
                Remove();
            }
        }
    }

    public void Remove()
    {
        All.Remove(this);
        gameObject.SetActive(false);
    }
}
