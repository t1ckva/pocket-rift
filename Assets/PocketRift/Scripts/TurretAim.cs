using UnityEngine;

/// <summary>
/// Rotating turret (cannon): turns around its up axis towards the nearest enemy in range.
/// Put on Turret_L#. The barrel direction is taken from the FirePoint child, so the model's
/// forward axis does not matter. Range is in map tiles (scales with the MR board).
/// </summary>
public class TurretAim : MonoBehaviour
{
    public float range = 4.5f;          // tiles
    public float turnSpeed = 160f;      // degrees per second
    public float idleSweepSpeed = 12f;  // slow look-around without a target
    public Transform firePoint;

    public Transform Target { get; private set; }
    public float AimError { get; private set; } = 180f;   // degrees, fire when small
    public bool IsAimed => Target != null && AimError < 4f;

    Vector3 localBarrelDir;

    void Start()
    {
        if (firePoint == null)
            foreach (var t in GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("FirePoint")) { firePoint = t; break; }

        Vector3 d = firePoint != null ? transform.InverseTransformPoint(firePoint.position) : Vector3.forward;
        d.y = 0f;
        localBarrelDir = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
    }

    void Update()
    {
        Target = FindTarget();
        Vector3 up = transform.up;
        Vector3 barrel = transform.TransformDirection(localBarrelDir);

        if (Target == null)
        {
            AimError = 180f;
            transform.Rotate(up, idleSweepSpeed * Time.deltaTime, Space.World);
            return;
        }

        Vector3 to = Vector3.ProjectOnPlane(Target.position - transform.position, up);
        float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(barrel, up), to, up);
        float step = Mathf.Clamp(angle, -turnSpeed * Time.deltaTime, turnSpeed * Time.deltaTime);
        transform.Rotate(up, step, Space.World);
        AimError = Mathf.Abs(angle - step);
    }

    Transform FindTarget()
    {
        float worldRange = range * transform.lossyScale.x;
        float best = worldRange * worldRange;
        Transform result = null;
        foreach (var e in FindObjectsByType<EnemyFollowPath>(FindObjectsSortMode.None))
        {
            float d = (e.transform.position - transform.position).sqrMagnitude;
            if (d < best) { best = d; result = e.transform; }
        }
        return result;
    }
}
