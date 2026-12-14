using UnityEngine;

// Три угла по порядку вдоль края стола. Начало координат — второй угол.
internal struct ManualTable
{
    internal const float MinEdge = 0.15f;

    public Vector3 Origin { get; private set; }
    public Vector3 Right { get; private set; }
    public Vector3 Forward { get; private set; }
    public Vector3 Normal { get; private set; }
    public Vector2 Size { get; private set; }
    public bool IsDefined => Size.x > 0f;

    public static bool TryCreate(Vector3 first, Vector3 second, Vector3 third, out ManualTable table)
    {
        table = default;
        Vector3 firstEdge = first - second;
        Vector3 secondEdge = third - second;
        if (firstEdge.sqrMagnitude < MinEdge * MinEdge || secondEdge.sqrMagnitude < MinEdge * MinEdge)
        {
            return false;
        }

        Vector3 right = firstEdge.normalized;
        if (Mathf.Abs(Vector3.Dot(right, secondEdge.normalized)) > 0.35f)
        {
            return false;
        }

        Vector3 forward = Vector3.ProjectOnPlane(secondEdge, right);
        Vector3 normal = Vector3.Cross(right, forward.normalized);
        if (normal.y < 0f) normal = -normal;
        if (forward.sqrMagnitude < MinEdge * MinEdge || normal.y < 0.95f)
        {
            return false;
        }

        table = new ManualTable
        {
            Origin = second,
            Right = right,
            Forward = forward.normalized,
            Normal = normal,
            Size = new Vector2(firstEdge.magnitude, forward.magnitude)
        };
        return true;
    }

    public Vector2 ToTableVector(Vector3 worldVector)
    {
        return new Vector2(Vector3.Dot(worldVector, Right), Vector3.Dot(worldVector, Forward));
    }

    public bool Raycast(Ray ray, float maxDistance, out RaycastHit hit)
    {
        hit = default;
        Plane plane = new Plane(Normal, Origin);
        if (Vector3.Dot(ray.direction, Normal) >= 0f ||
            !plane.Raycast(ray, out float distance) || distance > maxDistance)
        {
            return false;
        }

        Vector3 point = ray.GetPoint(distance);
        if (!new Rect(Vector2.zero, Size).Contains(ToTableVector(point - Origin)))
        {
            return false;
        }

        hit.point = point;
        hit.normal = Normal;
        hit.distance = distance;
        return true;
    }
}
