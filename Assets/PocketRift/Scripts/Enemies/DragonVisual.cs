using UnityEngine;
using System.Collections.Generic;
using static CreatureMesh;

// Original model assembled in board units. Named pivots drive EnemyAnimator.
public static class DragonVisual
{
    static readonly Color Amber = new Color(1f, 0.44f, 0.09f);
    static readonly Color Rust = new Color(0.73f, 0.21f, 0.075f);
    static readonly Color Cream = new Color(1f, 0.81f, 0.51f);
    static readonly Color Wing = new Color(1f, 0.64f, 0.31f);
    static readonly Color Iris = new Color(0.33f, 0.58f, 0.31f);
    static readonly Color Ink = new Color(0.13f, 0.075f, 0.06f);
    static Mesh leftWing;
    static Mesh rightWing;

    public static GameObject Create(Transform parent, Material material)
    {
        Transform root = Pivot(parent, "Dragon", Vector3.zero);
        Transform model = Pivot(root, "Model", Vector3.zero);
        Part(model, "Dragon_Body", 0f, -0.069f, -0.13f, 0.77f, 0.72f, 1.03f, Amber, material);
        Part(model, "Belly", 0f, -0.245f, 0.085f, 0.58f, 0.46f, 0.69f, Cream, material);
        for (int rib = 0; rib < 3; rib++)
        {
            Part(model, "BellyPlate", 0f, -0.16f - rib * 0.084f, 0.35f - rib * 0.021f,
                0.40f - rib * 0.05f, 0.068f, 0.19f, Color.Lerp(Cream, Amber, rib * 0.075f), material);
            Part(model, "BackScale", 0f, 0.275f - rib * 0.052f, -0.16f - rib * 0.17f,
                0.14f, 0.21f - rib * 0.031f, 0.16f, Rust, material, Tapered)
                .localRotation = Quaternion.Euler(-22f, 0f, 0f);
        }

        Transform head = Pivot(model, "Dragon_Head", new Vector3(0f, 0.17f, 0.33f));
        Part(head, "Head", 0f, 0.027f, 0.034f, 0.70f, 0.64f, 0.72f, Amber, material);
        Part(head, "Jaw", 0f, -0.174f, 0.306f, 0.49f, 0.19f, 0.37f, Cream, material);
        Part(head, "MouthLine", 0f, -0.129f, 0.333f, 0.51f, 0.073f, 0.351f, Rust, material);
        Part(head, "Snout", 0f, -0.072f, 0.326f, 0.54f, 0.244f, 0.40f, Amber, material);
        Part(head, "NoseBridge", 0f, 0.004f, 0.222f, 0.292f, 0.251f, 0.406f, Amber, material);

        foreach (int side in new[] { -1, 1 })
        {
            Transform face = Pivot(head, "FaceDetail", new Vector3(side * 0.198f, 0.113f, 0.286f));
            face.localRotation = Quaternion.Euler(0f, side * 19f, side * 7f);
            Part(face, "EyeRim", 0f, 0f, 0f, 0.205f, 0.262f, 0.126f, Rust, material);
            Part(face, "EyeWhite", 0f, 0f, 0.024f, 0.179f, 0.228f, 0.108f, new Color(1f, 0.972f, 0.85f), material);
            Part(face, "Iris", -side * 0.012f, -0.01f, 0.071f, 0.113f, 0.151f, 0.048f, Iris, material);
            Part(face, "Pupil", -side * 0.012f, -0.009f, 0.091f, 0.068f, 0.111f, 0.028f, Ink, material);
            Part(face, "Catchlight", -0.022f, 0.027f, 0.104f, 0.028f, 0.031f, 0.012f, Color.white, material);
            Part(face, "LowerGlint", 0.013f, -0.043f, 0.102f, 0.012f, 0.014f, 0.009f, Cream, material);
            Part(face, "Brow", 0.001f, 0.107f, 0.021f, 0.195f, 0.062f, 0.090f, Amber, material);
            Part(head, "Nostril", side * 0.111f, -0.003f, 0.503f, 0.046f, 0.025f, 0.018f, Rust, material)
                .localRotation = Quaternion.Euler(26f, side * 22f, side * 12f);
            Part(head, "Horn", side * 0.204f, 0.301f, -0.104f, 0.178f, 0.32f, 0.183f, Cream, material, Tapered)
                .localRotation = Quaternion.Euler(-23f, 0f, side * -21f);
            Part(head, "CheekScale", side * 0.319f, -0.071f, 0.159f, 0.06f, 0.088f, 0.115f, Wing, material);
            Part(head, "Fang", side * 0.16f, -0.146f, 0.463f, 0.054f, 0.074f, 0.048f, Cream, material, Tapered)
                .localRotation = Quaternion.Euler(0f, 0f, 180f);

            Part(model, "Paw", side * 0.257f, -0.375f, -0.045f, 0.215f, 0.248f, 0.361f, Amber, material)
                .localRotation = Quaternion.Euler(18f, side * 12f, 0f);
            for (int toe = -1; toe <= 1; toe++)
            {
                Part(model, "Claw", side * 0.257f + toe * 0.051f, -0.445f, 0.1f,
                    0.037f, 0.052f, 0.085f, Cream, material);
            }

            CreateWing(model, side, material);
        }

        Transform tail = Pivot(model, "Dragon_Tail", new Vector3(0f, -0.1f, -0.46f));
        Part(tail, "TailBase", 0f, 0f, -0.16f, 0.275f, 0.55f, 0.25f, Amber, material, Tapered)
            .localRotation = Quaternion.Euler(-76f, 0f, 0f);
        Part(tail, "TailFin", 0f, 0.091f, -0.37f, 0.14f, 0.24f, 0.09f, Rust, material, Tapered)
            .localRotation = Quaternion.Euler(-52f, 0f, 0f);
        return root.gameObject;
    }

    static void CreateWing(Transform model, int side, Material material)
    {
        Transform wing = Pivot(model, side < 0 ? "Dragon_Wing_L" : "Dragon_Wing_R",
            new Vector3(side * 0.294f, 0.109f, -0.22f));
        if (side < 0 && leftWing == null) leftWing = MakeWing(-1);
        if (side > 0 && rightWing == null) rightWing = MakeWing(1);
        Transform membrane = Pivot(wing, "ScallopedMembrane", Vector3.zero);
        SetSurface(membrane, side < 0 ? leftWing : rightWing, material, Wing);

        Vector3 joint = new Vector3(side * 0.31f, 0.08f, 0.10f);
        Vector3 tip = new Vector3(side * 0.68f, 0.135f, -0.025f);
        WingRib(wing, Vector3.zero, joint, 0.081f, Amber, material);
        WingRib(wing, joint, tip, 0.062f, Amber, material);
        WingRib(wing, joint, new Vector3(side * 0.46f, 0.06f, -0.406f), 0.039f, Rust, material);
        WingRib(wing, joint, new Vector3(side * 0.19f, 0.021f, -0.355f), 0.033f, Rust, material);
        Part(wing, "WingSpur", joint.x, joint.y + 0.037f, joint.z, 0.071f, 0.112f, 0.078f, Cream, material, Tapered)
            .localRotation = Quaternion.Euler(0f, 0f, side * -22f);
    }

    static void WingRib(Transform wing, Vector3 start, Vector3 end, float width, Color color, Material material)
    {
        Vector3 center = (start + end) * 0.5f;
        Vector3 direction = end - start;
        Part(wing, "WingRib", center.x, center.y, center.z, width, direction.magnitude + width * 0.6f, width,
            color, material).localRotation = Quaternion.FromToRotation(Vector3.up, direction);
    }

    static Mesh MakeWing(int side)
    {
        Vector3[] corners =
        {
            Vector3.zero, new Vector3(0.31f, 0.08f, 0.10f), new Vector3(0.68f, 0.135f, -0.025f),
            new Vector3(0.46f, 0.06f, -0.406f), new Vector3(0.19f, 0.021f, -0.355f),
            new Vector3(0.02f, 0f, -0.22f)
        };
        Vector3[] controls =
        {
            new Vector3(0.14f, 0.04f, 0.071f), new Vector3(0.55f, 0.135f, 0.134f),
            new Vector3(0.5f, 0.1f, -0.16f), new Vector3(0.29f, 0.056f, -0.238f),
            new Vector3(0.086f, 0.01f, -0.237f), new Vector3(0.009f, 0.01f, -0.096f)
        };
        var points = new List<Vector3> { new Vector3(side * 0.23f, 0.097f, -0.11f), new Vector3(side * 0.23f, 0.044f, -0.11f) };
        var triangles = new List<int>();
        for (int edge = 0; edge < corners.Length; edge++)
        {
            Vector3 end = corners[(edge + 1) % corners.Length];
            for (int step = 0; step < 7; step++)
            {
                float t = step / 7f;
                Vector3 point = Vector3.Lerp(Vector3.Lerp(corners[edge], controls[edge], t), Vector3.Lerp(controls[edge], end, t), t);
                point.x *= side;
                points.Add(point);
            }
        }
        for (int i = 2; i < points.Count; i++)
        {
            int next = i + 1 < points.Count ? i + 1 : 2;
            int first = side > 0 ? i : next;
            int second = side > 0 ? next : i;
            triangles.AddRange(new[] { 0, first, second, 1, second, first });
        }
        return BuildMesh("Dragon Wing Membrane", points, triangles);
    }

}
