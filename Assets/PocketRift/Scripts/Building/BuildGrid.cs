using System.Text;
using UnityEngine;

/// <summary>
/// Build grid on the board (put on the map root, next to MapPlacement).
/// The field is split into 1x1 tile cells in map space; a building takes 2x2 cells.
/// Buildable cells are found once by casting rays down onto the map colliders:
/// only grass ("Ground" / "Pebbles" at grass height) is buildable; path, water, bridge and walls are not.
/// </summary>
public class BuildGrid : MonoBehaviour
{
    public string groundName = "Ground";
    public string[] buildableSurfaces = { "Ground", "Pebbles" };

    public int Width { get; private set; }
    public int Height { get; private set; }
    public float MinX { get; private set; }
    public float MinZ { get; private set; }
    public float TopY { get; private set; }
    public bool Ready { get; private set; }

    bool[,] buildable;
    GameObject[,] occupant;

    static readonly Vector2[] Samples =
        { new(0.5f, 0.5f), new(0.12f, 0.12f), new(0.88f, 0.12f), new(0.12f, 0.88f), new(0.88f, 0.88f) };

    /// <summary>Computes the grid (needs the map colliders enabled). Returns false if not possible yet.</summary>
    public bool EnsureReady()
    {
        if (Ready) return true;

        Transform ground = null;
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name == groundName) { ground = t; break; }
        // use the collider mesh: MeshFilter meshes may be replaced by static batching at runtime
        if (ground == null || !ground.TryGetComponent<MeshCollider>(out var gc) || gc.sharedMesh == null) return false;
        if (!gc.enabled) return false;   // board still being placed

        // field rectangle in map space from the ground mesh bounds
        var b = gc.sharedMesh.bounds;
        Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                                (i & 4) == 0 ? b.min.z : b.max.z);
            var p = transform.InverseTransformPoint(ground.TransformPoint(c));
            lo = Vector3.Min(lo, p);
            hi = Vector3.Max(hi, p);
        }
        MinX = lo.x;
        MinZ = lo.z;
        TopY = hi.y;
        Width = Mathf.RoundToInt(hi.x - lo.x);
        Height = Mathf.RoundToInt(hi.z - lo.z);

        buildable = new bool[Width, Height];
        occupant = new GameObject[Width, Height];
        Physics.SyncTransforms();
        float scale = transform.lossyScale.y;
        for (int i = 0; i < Width; i++)
            for (int j = 0; j < Height; j++)
            {
                bool ok = true;
                foreach (var s in Samples)
                {
                    var top = transform.TransformPoint(new Vector3(MinX + i + s.x, TopY + 3f, MinZ + j + s.y));
                    if (!SurfaceIsGrass(top, -transform.up, 6f * scale)) { ok = false; break; }
                }
                buildable[i, j] = ok;
            }
        Ready = true;
        Debug.Log($"[BuildGrid] {Width}x{Height} cells, top {TopY:F2}, scale {transform.lossyScale.x:F3}");
        return true;
    }

    /// <summary>Recompute the buildable cells (e.g. if the map geometry changed).</summary>
    public void Invalidate() => Ready = false;

    bool SurfaceIsGrass(Vector3 origin, Vector3 dir, float dist)
    {
        var hits = Physics.RaycastAll(origin, dir, dist);
        RaycastHit? best = null;
        foreach (var h in hits)
        {
            if (!h.collider.transform.IsChildOf(transform)) continue;                 // other boards / UI
            if (h.collider.GetComponentInParent<PlacedTower>() != null) continue;    // buildings
            if (best == null || h.distance < best.Value.distance) best = h;
        }
        if (best == null) return false;
        var hit = best.Value;
        bool surfaceOk = System.Array.IndexOf(buildableSurfaces, hit.collider.name) >= 0;
        float localY = transform.InverseTransformPoint(hit.point).y;
        return surfaceOk && localY >= TopY - 0.05f;
    }

    // ------------------------------------------------------------------ footprints (2x2)
    public Plane BoardPlane => new Plane(transform.up, transform.TransformPoint(new Vector3(0, TopY, 0)));

    /// <summary>2x2 footprint (lower-left cell) whose center is closest to a world point.</summary>
    public Vector2Int FootprintAt(Vector3 worldPoint)
    {
        var p = transform.InverseTransformPoint(worldPoint);
        int i = Mathf.Clamp(Mathf.RoundToInt(p.x - MinX - 1f), 0, Width - 2);
        int j = Mathf.Clamp(Mathf.RoundToInt(p.z - MinZ - 1f), 0, Height - 2);
        return new Vector2Int(i, j);
    }

    public bool IsInsideField(Vector3 worldPoint)
    {
        var p = transform.InverseTransformPoint(worldPoint);
        return p.x >= MinX && p.x <= MinX + Width && p.z >= MinZ && p.z <= MinZ + Height;
    }

    public Vector3 FootprintCenterLocal(Vector2Int o) => new(MinX + o.x + 1f, TopY, MinZ + o.y + 1f);

    public bool CanBuild(Vector2Int o)
    {
        if (!Ready || o.x < 0 || o.y < 0 || o.x > Width - 2 || o.y > Height - 2) return false;
        for (int di = 0; di < 2; di++)
            for (int dj = 0; dj < 2; dj++)
                if (!buildable[o.x + di, o.y + dj] || occupant[o.x + di, o.y + dj] != null) return false;
        return true;
    }

    public void Occupy(Vector2Int o, GameObject building)
    {
        for (int di = 0; di < 2; di++)
            for (int dj = 0; dj < 2; dj++)
                occupant[o.x + di, o.y + dj] = building;
    }

    public void Release(Vector2Int o) => Occupy(o, null);

    /// <summary>Text map of the grid for debugging: '.' grass, '#' blocked, 'T' building.</summary>
    public string DebugAscii()
    {
        if (!Ready) return "(grid not ready)";
        var sb = new StringBuilder();
        for (int j = Height - 1; j >= 0; j--)
        {
            for (int i = 0; i < Width; i++)
                sb.Append(occupant[i, j] != null ? 'T' : buildable[i, j] ? '.' : '#');
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
