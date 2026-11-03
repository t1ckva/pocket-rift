using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

// Простые эффекты из кубиков и шаров: осколки при смерти, искры от попаданий, взрыв ядра, надпись золота.
// Всё создаётся на доске, координаты в клетках.
public static class Effects
{
    // общий материал и доска (задаёт WaveManager при старте)
    public static Material material;
    public static Transform board;

    // разлетающиеся кубики
    public static void Burst(Vector3 position, Color color, int count, float size, float power)
    {
        if (board == null)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            EffectPiece piece = MakePiece(PrimitiveType.Cube, position, size * Random.Range(0.6f, 1.2f), color);
            piece.transform.localRotation = Random.rotation;

            // летят вверх и в стороны
            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) + 0.3f;
            piece.velocity = dir.normalized * power * Random.Range(0.6f, 1.2f);
            piece.spin = Random.Range(-360f, 360f);
            piece.life = Random.Range(0.4f, 0.7f);
        }
    }

    // взрыв ядра: приплюснутый шар быстро растёт и пропадает, вокруг искры
    public static void Blast(Vector3 position, float radius, Color color)
    {
        if (board == null)
        {
            return;
        }

        EffectPiece piece = MakePiece(PrimitiveType.Sphere, position, 0.2f, color);
        piece.transform.localScale = new Vector3(0.2f, 0.09f, 0.2f);
        piece.gravity = 0f;
        piece.grow = radius;
        piece.life = 0.22f;

        Burst(position, new Color(1f, 0.85f, 0.3f), 6, 0.08f, 3f);
    }

    // "+5" золотом над убитым мобом
    public static void GoldText(Vector3 position, int amount)
    {
        if (board == null)
        {
            return;
        }

        TextMeshPro text = UIHelpers.MakeText(board, "+" + amount, 0.45f, position, new Color(1f, 0.85f, 0.25f));
        // тёмная обводка, чтобы читалось на траве
        text.outlineWidth = 0.25f;
        text.outlineColor = new Color32(70, 45, 0, 255);
        EffectPiece piece = text.gameObject.AddComponent<EffectPiece>();
        piece.velocity = Vector3.up * 1.2f;
        piece.gravity = 0f;
        piece.life = 0.8f;
        piece.text = text;
        piece.shrink = false;
    }

    static EffectPiece MakePiece(PrimitiveType type, Vector3 position, float size, Color color)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        Object.Destroy(obj.GetComponent<Collider>());
        obj.name = "Effect";
        obj.transform.SetParent(board, false);
        obj.transform.localPosition = position;
        obj.transform.localScale = Vector3.one * size;

        Renderer renderer = obj.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        // цвет через блок свойств, чтобы не плодить материалы
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(block);

        return obj.AddComponent<EffectPiece>();
    }
}
