using UnityEngine;

// Снаряд башни: летит к мобу (догоняет его), при попадании наносит урон.
// Ядро пушки летит дугой и взрывается по площади.
public class Projectile : MonoBehaviour
{
    public Enemy target;
    public float damage;
    public float splash;
    public float slow;

    // настройки башни копируем: башню могут продать, пока снаряд летит
    bool hitsGround;
    bool hitsFlying;
    bool ignoreArmor;
    float slowSeconds;
    float arc;

    Vector3 start;
    Vector3 end;
    // 0 - вылетел, 1 - долетел
    float t;
    float flightTime;

    public void Launch(TowerAttack tower, Vector3 from, Vector3 to)
    {
        hitsGround = tower.hitsGround;
        hitsFlying = tower.hitsFlying;
        ignoreArmor = tower.ignoreArmor;
        slowSeconds = tower.slowSeconds;
        arc = tower.projectileArc;

        start = from;
        end = to;
        t = 0f;
        flightTime = Mathf.Max(Vector3.Distance(from, to) / tower.projectileSpeed, 0.1f);
    }

    void Update()
    {
        if (WaveManager.Paused)
        {
            return;
        }

        // пока цель жива, летим туда, где она сейчас
        if (target != null && target.gameObject.activeSelf)
        {
            end = target.HitPoint();
        }

        t += Time.deltaTime / flightTime;
        Vector3 pos = Vector3.Lerp(start, end, t);
        // дуга: выше всего в середине пути
        pos.y += arc * 4f * t * (1f - t);
        transform.localPosition = pos;

        if (t >= 1f)
        {
            Hit();
        }
    }

    void Hit()
    {
        if (splash > 0f)
        {
            // взрыв: задеваем всех рядом (копия списка, мобы могут умереть)
            foreach (Enemy enemy in Enemy.All.ToArray())
            {
                if (enemy.def.flying && !hitsFlying) continue;
                if (!enemy.def.flying && !hitsGround) continue;

                if (Vector3.Distance(enemy.HitPoint(), end) <= splash)
                {
                    HitEnemy(enemy);
                }
            }
        }
        else if (target != null && target.gameObject.activeSelf)
        {
            HitEnemy(target);
        }

        Destroy(gameObject);
    }

    void HitEnemy(Enemy enemy)
    {
        if (slow > 0f)
        {
            enemy.Slow(slow, slowSeconds);
        }
        enemy.TakeDamage(damage, ignoreArmor);
    }
}
