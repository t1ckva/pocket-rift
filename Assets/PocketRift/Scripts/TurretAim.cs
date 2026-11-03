using UnityEngine;

// Поворот пушки к цели башни (цель выбирает TowerAttack). Висит на Turret_L#.
public class TurretAim : MonoBehaviour
{
    public float turnSpeed = 160f;
    // медленный поворот, когда врагов нет
    public float idleSpeed = 12f;
    public Transform firePoint;

    public Transform target;

    // направление ствола в локальных координатах
    Vector3 barrelDirection = Vector3.forward;
    TowerAttack attack;

    void Start()
    {
        attack = GetComponentInParent<TowerAttack>();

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
        target = null;
        if (attack != null && attack.target != null)
        {
            target = attack.target.transform;
        }

        if (WaveManager.Paused)
        {
            return;
        }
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
}
