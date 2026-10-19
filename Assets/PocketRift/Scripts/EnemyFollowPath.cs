using UnityEngine;

/// <summary>
/// Enemy movement along PathWaypoints, computed in MAP space.
/// Spawn the enemy as a child of the TD_Map root: then its size and speed scale together with the board,
/// so the same values work on a table and on the floor. Speed is in tiles per second.
/// </summary>
public class EnemyFollowPath : MonoBehaviour
{
    public PathWaypoints path;
    [Tooltip("Tiles per second")] public float speed = 1.5f;
    public float turnSpeed = 10f;

    int index;

    void Start()
    {
        if (path == null || path.Count == 0) return;
        if (transform.parent != path.MapRoot)
            transform.SetParent(path.MapRoot, false);
        transform.localPosition = path.GetMapPoint(0);
        index = 1;
    }

    void Update()
    {
        if (path == null || index >= path.Count) return;

        Vector3 target = path.GetMapPoint(index);
        Vector3 pos = Vector3.MoveTowards(transform.localPosition, target, speed * Time.deltaTime);

        Vector3 dir = target - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
            transform.localRotation = Quaternion.Slerp(transform.localRotation,
                Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);

        transform.localPosition = pos;

        if ((pos - target).sqrMagnitude < 0.0004f)
        {
            index++;
            if (index >= path.Count)
                OnReachedBase();
        }
    }

    void OnReachedBase()
    {
        // TODO: damage the base
        Destroy(gameObject);
    }
}
