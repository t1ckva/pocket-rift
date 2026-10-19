using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Put on the imported "Waypoints" object (inside TD_Map).
/// Its children WP_000, WP_001, ... are the enemy route from Spawn to Base.
/// Points are also given in MAP space (TD_Map root), so gameplay works at any MR scale.
/// </summary>
public class PathWaypoints : MonoBehaviour
{
    [Tooltip("Map root (object with MapPlacement). If empty, it is found automatically.")]
    public Transform mapRoot;
    public List<Transform> points = new List<Transform>();

    public Transform MapRoot
    {
        get
        {
            if (mapRoot == null)
            {
                var placement = GetComponentInParent<MapPlacement>();
                mapRoot = placement != null ? placement.transform : transform.parent;
            }
            return mapRoot;
        }
    }
    public int Count => points.Count;

    void Awake() => Collect();

    [ContextMenu("Collect Points")]
    public void Collect()
    {
        points.Clear();
        foreach (Transform child in transform)
            points.Add(child);
        points.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
    }

    /// <summary>Waypoint position in map space (1 unit = 1 tile, independent of board scale).</summary>
    public Vector3 GetMapPoint(int i) => MapRoot.InverseTransformPoint(points[i].position);

    void OnDrawGizmos()
    {
        if (points.Count != transform.childCount) Collect();
        Gizmos.color = Color.yellow;
        for (int i = 0; i < points.Count - 1; i++)
            Gizmos.DrawLine(points[i].position, points[i + 1].position);
    }
}
