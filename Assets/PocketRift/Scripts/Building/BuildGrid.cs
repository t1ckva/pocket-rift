using UnityEngine;

// Сетка для строительства. Висит на корне доски.
// Поле делится на клетки 1x1, башня занимает 2x2.
// Можно строить только на траве, это проверяется лучами сверху вниз.
public class BuildGrid : MonoBehaviour
{
    public string groundName = "Ground";
    public string[] buildableSurfaces = { "Ground", "Pebbles" };

    public int width;
    public int height;
    public float minX;
    public float minZ;
    public float topY;
    public bool ready;

    bool[,] buildable;
    GameObject[,] buildings;

    // точки внутри клетки, которые проверяем
    Vector2[] samples =
    {
        new Vector2(0.5f, 0.5f),
        new Vector2(0.12f, 0.12f),
        new Vector2(0.88f, 0.12f),
        new Vector2(0.12f, 0.88f),
        new Vector2(0.88f, 0.88f)
    };

    // считает сетку один раз, когда доска уже поставлена
    public bool EnsureReady()
    {
        if (ready)
        {
            return true;
        }

        // ищем траву по имени
        Transform ground = null;
        foreach (Transform child in GetComponentsInChildren<Transform>())
        {
            if (child.name == groundName)
            {
                ground = child;
                break;
            }
        }
        if (ground == null)
        {
            return false;
        }

        // размер берём из коллайдера травы (меш у рендера может склеиться батчингом)
        MeshCollider groundCollider = ground.GetComponent<MeshCollider>();
        if (groundCollider == null || !groundCollider.enabled)
        {
            return false;
        }

        // углы поля в координатах доски
        Bounds bounds = groundCollider.sharedMesh.bounds;
        Vector3 a = transform.InverseTransformPoint(ground.TransformPoint(bounds.min));
        Vector3 b = transform.InverseTransformPoint(ground.TransformPoint(bounds.max));
        Vector3 min = Vector3.Min(a, b);
        Vector3 max = Vector3.Max(a, b);

        minX = min.x;
        minZ = min.z;
        topY = max.y;
        width = Mathf.RoundToInt(max.x - min.x);
        height = Mathf.RoundToInt(max.z - min.z);

        buildable = new bool[width, height];
        buildings = new GameObject[width, height];
        Physics.SyncTransforms();

        for (int x = 0; x < width; x++)
        {
            for (int z = 0; z < height; z++)
            {
                buildable[x, z] = IsGrassCell(x, z);
            }
        }

        ready = true;
        return true;
    }

    bool IsGrassCell(int x, int z)
    {
        foreach (Vector2 s in samples)
        {
            Vector3 start = transform.TransformPoint(new Vector3(minX + x + s.x, topY + 3f, minZ + z + s.y));
            if (!IsGrass(start))
            {
                return false;
            }
        }
        return true;
    }

    // что под точкой: трава или нет
    bool IsGrass(Vector3 start)
    {
        float rayLength = 6f * transform.lossyScale.y;
        RaycastHit[] hits = Physics.RaycastAll(start, -transform.up, rayLength);

        // берём ближайшее попадание по самой доске (не по башням и не по интерфейсу)
        Collider nearest = null;
        float nearestDistance = float.MaxValue;
        Vector3 nearestPoint = Vector3.zero;
        foreach (RaycastHit hit in hits)
        {
            if (!hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<PlacedTower>() != null) continue;

            if (hit.distance < nearestDistance)
            {
                nearestDistance = hit.distance;
                nearest = hit.collider;
                nearestPoint = hit.point;
            }
        }

        if (nearest == null)
        {
            return false;
        }

        bool surfaceOk = System.Array.IndexOf(buildableSurfaces, nearest.name) >= 0;
        // в русле реки трава ниже уровня поля
        float y = transform.InverseTransformPoint(nearestPoint).y;
        return surfaceOk && y >= topY - 0.05f;
    }

    // плоскость травы, по ней двигается призрак башни
    public Plane BoardPlane()
    {
        return new Plane(transform.up, transform.TransformPoint(new Vector3(0f, topY, 0f)));
    }

    // левая нижняя клетка квадрата 2x2, ближайшего к точке
    public Vector2Int FootprintAt(Vector3 worldPoint)
    {
        Vector3 p = transform.InverseTransformPoint(worldPoint);
        int x = Mathf.RoundToInt(p.x - minX - 1f);
        int z = Mathf.RoundToInt(p.z - minZ - 1f);
        x = Mathf.Clamp(x, 0, width - 2);
        z = Mathf.Clamp(z, 0, height - 2);
        return new Vector2Int(x, z);
    }

    public bool IsInsideField(Vector3 worldPoint)
    {
        Vector3 p = transform.InverseTransformPoint(worldPoint);
        return p.x >= minX && p.x <= minX + width && p.z >= minZ && p.z <= minZ + height;
    }

    public Vector3 FootprintCenter(Vector2Int cell)
    {
        return new Vector3(minX + cell.x + 1f, topY, minZ + cell.y + 1f);
    }

    public bool CanBuild(Vector2Int cell)
    {
        if (!ready || cell.x < 0 || cell.y < 0 || cell.x > width - 2 || cell.y > height - 2)
        {
            return false;
        }

        for (int dx = 0; dx < 2; dx++)
        {
            for (int dz = 0; dz < 2; dz++)
            {
                int x = cell.x + dx;
                int z = cell.y + dz;
                if (!buildable[x, z] || buildings[x, z] != null)
                {
                    return false;
                }
            }
        }
        return true;
    }

    public void Occupy(Vector2Int cell, GameObject building)
    {
        for (int dx = 0; dx < 2; dx++)
        {
            for (int dz = 0; dz < 2; dz++)
            {
                buildings[cell.x + dx, cell.y + dz] = building;
            }
        }
    }

    public void Release(Vector2Int cell)
    {
        Occupy(cell, null);
    }

    // запретить строить в квадрате вокруг точки (под королевской башней)
    public void BlockArea(Vector3 center, float halfSize)
    {
        for (int x = 0; x < width; x++)
        {
            for (int z = 0; z < height; z++)
            {
                float cellX = minX + x + 0.5f;
                float cellZ = minZ + z + 0.5f;
                if (Mathf.Abs(cellX - center.x) < halfSize && Mathf.Abs(cellZ - center.z) < halfSize)
                {
                    buildable[x, z] = false;
                }
            }
        }
    }

    // карта сетки текстом для проверки: . трава, # нельзя, T башня
    public string DebugText()
    {
        if (!ready)
        {
            return "сетка не готова";
        }

        string text = "";
        for (int z = height - 1; z >= 0; z--)
        {
            for (int x = 0; x < width; x++)
            {
                if (buildings[x, z] != null) text += "T";
                else if (buildable[x, z]) text += ".";
                else text += "#";
            }
            text += "\n";
        }
        return text;
    }
}
