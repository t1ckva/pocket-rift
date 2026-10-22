using UnityEngine;

// Поворот пушки к ближайшему врагу в радиусе. Висит на Turret_L#.
public class TurretAim : MonoBehaviour
{
    // радиус в клетках
    public float range = 4.5f;
    public float turnSpeed = 160f;
    // медленный поворот, когда врагов нет
    public float idleSpeed = 12f;
    public Transform firePoint;

    public Transform target;

    // направление ствола в локальных координатах
    Vector3 barrelDirection = Vector3.forward;

    void Start()
    {
        if (firePoint == null)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>())
            {
                if (child.name.StartsWith("FirePoint"))
                {
                    firePoint = child;
                    break;
                }
            }
        }

        // ствол смотрит туда, где точка выстрела
        if (firePoint != null)
        {
            Vector3 dir = transform.InverseTransformPoint(firePoint.position);
            dir.y = 0f;
            if (dir.magnitude > 0.001f)
            {
                barrelDirection = dir.normalized;
            }
        }
    }

    void Update()
    {
        target = FindTarget();

        if (target == null)
        {
            transform.Rotate(0f, idleSpeed * Time.deltaTime, 0f);
            return;
        }

        // угол между стволом и врагом
        Vector3 barrel = transform.TransformDirection(barrelDirection);
        Vector3 toTarget = target.position - transform.position;
        barrel = Vector3.ProjectOnPlane(barrel, transform.up);
        toTarget = Vector3.ProjectOnPlane(toTarget, transform.up);
        float angle = Vector3.SignedAngle(barrel, toTarget, transform.up);

        float step = Mathf.Clamp(angle, -turnSpeed * Time.deltaTime, turnSpeed * Time.deltaTime);
        transform.Rotate(transform.up, step, Space.World);
    }

    Transform FindTarget()
    {
        // радиус переводим в метры с учётом размера доски
        float maxDistance = range * transform.lossyScale.x;
        Transform nearest = null;

        foreach (Enemy enemy in Enemy.All)
        {
            // пушка не стреляет по летающим
            if (enemy.def.flying)
            {
                continue;
            }
            float distance = Vector3.Distance(enemy.transform.position, transform.position);
            if (distance < maxDistance)
            {
                maxDistance = distance;
                nearest = enemy.transform;
            }
        }
        return nearest;
    }
}
