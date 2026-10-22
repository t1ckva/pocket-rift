using System.Collections.Generic;
using UnityEngine;

// Точки маршрута врагов. Висит на объекте Waypoints, точки - его дочерние объекты WP_000, WP_001...
public class PathWaypoints : MonoBehaviour
{
    public Transform mapRoot;
    public List<Transform> points = new List<Transform>();

    void Awake()
    {
        Collect();
    }

    // собрать точки по порядку имён
    public void Collect()
    {
        points.Clear();
        foreach (Transform child in transform)
        {
            points.Add(child);
        }
        points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        // координаты считаем от корня доски (там, где MapPlacement): у него ось Y смотрит вверх
        mapRoot = GetComponentInParent<MapPlacement>().transform;
    }

    public int Count()
    {
        return points.Count;
    }

    // позиция точки в координатах доски (1 единица = 1 клетка)
    public Vector3 GetMapPoint(int index)
    {
        return mapRoot.InverseTransformPoint(points[index].position);
    }

    // линия маршрута в редакторе
    void OnDrawGizmos()
    {
        if (points.Count != transform.childCount)
        {
            Collect();
        }

        Gizmos.color = Color.yellow;
        for (int i = 0; i < points.Count - 1; i++)
        {
            Gizmos.DrawLine(points[i].position, points[i + 1].position);
        }
    }
}
