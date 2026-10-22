using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

// Общие функции для интерфейса в мире: текст, плашки, линии, мини-модели.
public static class UIHelpers
{
    // текст высотой height метров
    public static TextMeshPro MakeText(Transform parent, string text, float height, Vector3 position, Color color)
    {
        GameObject obj = new GameObject("Text");
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = position;

        TextMeshPro tmp = obj.AddComponent<TextMeshPro>();
        tmp.text = text;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.rectTransform.sizeDelta = new Vector2(0.4f, height * 2f);

        // подбираем размер шрифта под нужную высоту строки
        tmp.fontSize = 1f;
        float lineHeight = tmp.GetPreferredValues("Ag").y;
        tmp.fontSize = height / lineHeight;
        return tmp;
    }

    // плоская плашка (куб без коллайдера)
    public static Renderer MakeBox(Transform parent, Vector3 size, Vector3 position, Color color, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(box.GetComponent<Collider>());
        box.transform.SetParent(parent, false);
        box.transform.localPosition = position;
        box.transform.localScale = size;

        Renderer renderer = box.GetComponent<Renderer>();
        renderer.material = new Material(material);
        renderer.material.SetColor("_BaseColor", color);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        return renderer;
    }

    public static LineRenderer MakeLine(string name, Transform parent, bool worldSpace, Material material)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);

        LineRenderer line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = worldSpace;
        line.positionCount = 2;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.material = new Material(material);
        line.material.SetColor("_BaseColor", Color.white);
        return line;
    }

    // поворачиваем объект лицом к игроку
    public static void FaceViewer(Transform target, Transform eye)
    {
        Vector3 dir = target.position - eye.position;
        if (dir.magnitude > 0.0001f)
        {
            target.rotation = Quaternion.LookRotation(dir, eye.up);
        }
    }

    // убираем у копии башни коллайдеры и скрипты, можно заменить материалы (призрак)
    public static void MakeVisualOnly(GameObject obj, Material newMaterial)
    {
        foreach (Collider c in obj.GetComponentsInChildren<Collider>(true))
        {
            c.enabled = false;
            Object.Destroy(c);
        }

        foreach (MonoBehaviour script in obj.GetComponentsInChildren<MonoBehaviour>(true))
        {
            // вращение кристаллов оставляем, это красиво
            if (!(script is CrystalSpin))
            {
                script.enabled = false;
            }
        }

        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            if (newMaterial != null)
            {
                Material[] materials = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = newMaterial;
                }
                r.sharedMaterials = materials;
            }
        }
    }

    // уменьшить модель до size метров и поставить в точку position внутри parent
    public static void FitModel(Transform model, Transform parent, float size, Vector3 position, Quaternion rotation)
    {
        model.localRotation = rotation;
        model.localScale = Vector3.one;
        model.localPosition = Vector3.zero;

        Bounds bounds = GetLocalBounds(model.gameObject, parent);
        float biggest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        model.localScale = Vector3.one * (size / biggest);

        bounds = GetLocalBounds(model.gameObject, parent);
        model.localPosition += position - bounds.center;
    }

    // габариты всех видимых частей объекта в координатах space
    public static Bounds GetLocalBounds(GameObject obj, Transform space)
    {
        Bounds result = new Bounds();
        bool first = true;

        foreach (Renderer r in obj.GetComponentsInChildren<Renderer>())
        {
            Vector3 min = r.bounds.min;
            Vector3 max = r.bounds.max;
            Vector3[] corners =
            {
                new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(max.x, min.y, max.z),
                new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z)
            };

            foreach (Vector3 corner in corners)
            {
                Vector3 p = space.InverseTransformPoint(corner);
                if (first)
                {
                    result = new Bounds(p, Vector3.zero);
                    first = false;
                }
                else
                {
                    result.Encapsulate(p);
                }
            }
        }
        return result;
    }
}
