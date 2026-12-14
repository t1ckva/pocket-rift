using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Extrudes a counterclockwise, convex outline in the local XY plane.
public sealed class SolidProfile : MonoBehaviour
{
    Mesh mesh;
    Material material;

    public static Renderer Create(Transform parent, string name, Vector3 position, IReadOnlyList<Vector2> outline,
        float depth, Material source, Color color, Shader shader = null)
    {
        GameObject part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        SolidProfile solid = part.AddComponent<SolidProfile>();
        solid.mesh = BuildMesh(outline, depth);
        part.AddComponent<MeshFilter>().sharedMesh = solid.mesh;
        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        solid.material = new Material(source);
        if (shader != null) solid.material.shader = shader;
        solid.material.SetColor("_BaseColor", color);
        renderer.sharedMaterial = solid.material;
        return renderer;
    }

    static Mesh BuildMesh(IReadOnlyList<Vector2> outline, float depth)
    {
        int count = outline.Count;
        var points = new List<Vector3>(count * 6);
        var uvs = new List<Vector2>(points.Capacity);
        var triangles = new List<int>(count * 12);
        Vector2 min = outline[0];
        Vector2 max = min;
        foreach (Vector2 point in outline)
        {
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }

        for (int face = 0; face < 2; face++)
        {
            int offset = face * count;
            foreach (Vector2 point in outline)
            {
                points.Add(new Vector3(point.x, point.y, (face - 0.5f) * depth));
                uvs.Add((point - min) / (max - min));
            }
            for (int i = 1; i < count - 1; i++)
            {
                triangles.Add(offset);
                triangles.Add(offset + (face == 0 ? i + 1 : i));
                triangles.Add(offset + (face == 0 ? i : i + 1));
            }
        }

        for (int i = 0; i < count; i++)
        {
            int next = (i + 1) % count;
            int start = points.Count;
            points.Add(points[i]);
            points.Add(points[next]);
            points.Add(points[next + count]);
            points.Add(points[i + count]);
            for (int j = 0; j < 4; j++) uvs.Add(Vector2.zero);
            triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        Mesh mesh = new Mesh { name = "Extruded Profile" };
        mesh.SetVertices(points);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Renderer RoundedPanel(Transform parent, string name, Vector3 position, Vector2 size,
        float radius, float depth, Material source, Color color, Shader gloss = null)
    {
        Vector2 half = size * 0.5f;
        var outline = new List<Vector2>(28);
        for (int corner = 0; corner < 4; corner++)
        {
            Vector2 center = new Vector2(corner == 0 || corner == 3 ? half.x - radius : radius - half.x,
                corner < 2 ? half.y - radius : radius - half.y);
            for (int segment = 0; segment <= 6; segment++)
            {
                float angle = (corner + segment / 6f) * Mathf.PI * 0.5f;
                outline.Add(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
        }
        Renderer renderer = Create(parent, name, position, outline, depth, source, color, gloss);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    void OnDestroy()
    {
        Destroy(mesh);
        Destroy(material);
    }
}
