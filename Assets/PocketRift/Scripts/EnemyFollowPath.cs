using UnityEngine;

// Движение врага по маршруту. Враг - дочерний объект доски,
// поэтому скорость в клетках в секунду и не зависит от размера доски.
public class EnemyFollowPath : MonoBehaviour
{
    public PathWaypoints path;
    public float speed = 1.5f;
    public float turnSpeed = 10f;

    int index;

    void Start()
    {
        if (path == null || path.Count() == 0)
        {
            return;
        }

        transform.SetParent(path.mapRoot, false);
        transform.localPosition = path.GetMapPoint(0);
        index = 1;
    }

    void Update()
    {
        if (path == null || index >= path.Count())
        {
            return;
        }

        Vector3 target = path.GetMapPoint(index);
        Vector3 newPos = Vector3.MoveTowards(transform.localPosition, target, speed * Time.deltaTime);

        // поворот в сторону движения
        Vector3 dir = target - newPos;
        dir.y = 0f;
        if (dir.magnitude > 0.01f)
        {
            Quaternion look = Quaternion.LookRotation(dir);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, look, turnSpeed * Time.deltaTime);
        }

        transform.localPosition = newPos;

        // дошли до точки - идём к следующей
        if (Vector3.Distance(newPos, target) < 0.02f)
        {
            index++;
            if (index >= path.Count())
            {
                ReachBase();
            }
        }
    }

    void ReachBase()
    {
        // TODO: урон базе
        Destroy(gameObject);
    }
}
