using System.Collections.Generic;
using UnityEngine;

// Shared smooth meshes and assembly helpers for the animated enemy models.
internal static class CreatureMesh
{
    static Mesh smoothMesh;
    static Mesh fineMesh;
    static Mesh taperedMesh;

    public static Transform Pivot(Transform parent, string name, Vector3 position)
    {
        Transform pivot = new GameObject(name).transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = position;
        return pivot;
    }

    public static Mesh Compact => fineMesh != null ? fineMesh : fineMesh = MakeEllipsoid(16, 10, false);

    public static Mesh Tapered => taperedMesh != null ? taperedMesh : taperedMesh = MakeEllipsoid(26, 18, true);

    static Mesh MakeEllipsoid(int sides, int rings, bool tapered)
    {
        var points = new List<Vector3> { new Vector3(0f, 0.5f, tapered ? -0.24f : 0f) };
        var triangles = new List<int>();
        for (int ring = 1; ring < rings; ring++)
        {
            float latitude = ring * Mathf.PI / rings;
            float y = Mathf.Cos(latitude) * 0.5f;
            float radius = Mathf.Sin(latitude) * (tapered ? Mathf.Lerp(0.18f, 0.69f, 0.5f - y) : 0.5f);
            float shift = tapered ? -0.24f * Mathf.Pow(y + 0.5f, 2f) : 0f;
            for (int side = 0; side < sides; side++)
            {
                float angle = side * Mathf.PI * 2f / sides;
                points.Add(new Vector3(radius * Mathf.Sin(angle), y, shift + radius * Mathf.Cos(angle)));
            }
        }
        int bottom = points.Count;
        points.Add(Vector3.down * 0.5f);
        for (int side = 0; side < sides; side++)
        {
            int next = (side + 1) % sides;
            triangles.AddRange(new[] { 0, 1 + side, 1 + next });
            for (int ring = 0; ring < rings - 2; ring++)
            {
                int upper = 1 + ring * sides;
                int lower = upper + sides;
                triangles.AddRange(new[] { upper + side, lower + side, lower + next, upper + side, lower + next, upper + next });
            }
            int last = bottom - sides;
            triangles.AddRange(new[] { last + side, bottom, last + next });
        }
        return BuildMesh("Dragon Smooth Surface", points, triangles);
    }

    public static Mesh BuildMesh(string name, List<Vector3> points, List<int> triangles)
    {
        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(points);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Transform Part(Transform parent, string name, float x, float y, float z,
        float width, float height, float depth, Color color, Material material, Mesh mesh = null)
    {
        Transform part = Pivot(parent, name, new Vector3(x, y, z));
        part.localScale = new Vector3(width, height, depth);
        if (mesh == null)
        {
            bool small = Mathf.Max(width, height, depth) < 0.23f;
            if (!small && smoothMesh == null) smoothMesh = MakeEllipsoid(38, 24, false);
            mesh = small ? Compact : smoothMesh;
        }
        SetSurface(part, mesh, material, color);
        return part;
    }

    public static void SetSurface(Transform part, Mesh mesh, Material material, Color color)
    {
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        Renderer renderer = part.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(block);
    }
}
