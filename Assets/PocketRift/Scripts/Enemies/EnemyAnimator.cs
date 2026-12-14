using UnityEngine;

// Анимация моба кодом: шаги, взмахи крыльев, появление, вздрагивание от удара, синий цвет при заморозке.
// Части модели ищем по концу имени: _Body, _Head, _Arm_L, _Arm_R, _Leg_L, _Leg_R, _Wing_L, _Wing_R, _Tail.
// Повороты частей в модели нулевые, поэтому просто ставим нужный угол.
public class EnemyAnimator : MonoBehaviour
{
    // насколько быстро сейчас идёт моб (1 - обычно, меньше - замедлен)
    public float speed = 1f;

    Enemy enemy;
    Transform model;
    Transform body;
    Transform head;
    Transform armL;
    Transform armR;
    Transform legL;
    Transform legR;
    Transform wingL;
    Transform wingR;
    Transform tail;

    Renderer[] renderers;
    MaterialPropertyBlock block;
    Color[] baseColors;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    bool tinted;

    float phase;
    float spawnTimer;
    float hitTimer;
    const float HitTime = 0.15f;

    public void Setup(Enemy owner)
    {
        enemy = owner;
        if (model == null)
        {
            FindParts();
        }
        phase = Random.Range(0f, 6.28f);
        spawnTimer = 0f;
        hitTimer = 0f;
        speed = 1f;
        model.localScale = Vector3.zero;
    }

    void FindParts()
    {
        // модель - первый дочерний объект (полоска здоровья создаётся после)
        model = transform.GetChild(0);
        foreach (Transform part in model.GetComponentsInChildren<Transform>())
        {
            if (part.name.EndsWith("_Body")) body = part;
            if (part.name.EndsWith("_Head")) head = part;
            if (part.name.EndsWith("_Arm_L")) armL = part;
            if (part.name.EndsWith("_Arm_R")) armR = part;
            if (part.name.EndsWith("_Leg_L")) legL = part;
            if (part.name.EndsWith("_Leg_R")) legR = part;
            if (part.name.EndsWith("_Wing_L")) wingL = part;
            if (part.name.EndsWith("_Wing_R")) wingR = part;
            if (part.name.EndsWith("_Tail")) tail = part;
        }
        renderers = model.GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
        baseColors = new Color[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].GetPropertyBlock(block);
            baseColors[i] = block.HasColor(BaseColor) ? block.GetColor(BaseColor) : renderers[i].sharedMaterial.GetColor(BaseColor);
        }
    }

    // моба ударили
    public void Hit()
    {
        hitTimer = HitTime;
    }

    void Update()
    {
        if (WaveManager.Paused || enemy == null)
        {
            return;
        }

        float size = enemy.def.size;
        spawnTimer += Time.deltaTime;
        hitTimer -= Time.deltaTime;

        // появление: вырастает с небольшим перелётом
        float grow = Mathf.Clamp01(spawnTimer / 0.3f);
        float scale = 1f + 2.7f * Mathf.Pow(grow - 1f, 3f) + 1.7f * Mathf.Pow(grow - 1f, 2f);

        // от удара сплющивается
        float squash = 0f;
        if (hitTimer > 0f)
        {
            squash = 0.2f * hitTimer / HitTime;
        }
        model.localScale = new Vector3(scale * (1f + squash), scale * (1f - squash), scale * (1f + squash));

        if (enemy.def.flying)
        {
            Fly(size);
        }
        else
        {
            Walk(size);
        }

        UpdateTint();
    }

    void Walk(float size)
    {
        // частота шагов от скорости: большие мобы шагают реже
        phase += Time.deltaTime * enemy.def.speed * speed / size * 2.2f;
        float swing = Mathf.Sin(phase);

        // ноги и руки качаются навстречу друг другу
        if (legL != null) legL.localRotation = Quaternion.Euler(swing * 35f, 0f, 0f);
        if (legR != null) legR.localRotation = Quaternion.Euler(-swing * 35f, 0f, 0f);
        if (armL != null) armL.localRotation = Quaternion.Euler(-swing * 25f, 0f, -4f);
        if (armR != null) armR.localRotation = Quaternion.Euler(swing * 25f, 0f, 4f);

        // тело покачивается, голова кивает
        if (body != null) body.localRotation = Quaternion.Euler(4f, 0f, swing * 4f);
        if (head != null) head.localRotation = Quaternion.Euler(Mathf.Cos(phase * 2f) * 4f, 0f, -swing * 3f);

        // подпрыгивает на каждом шаге
        model.localPosition = Vector3.up * Mathf.Abs(swing) * size * 0.12f;
    }

    void Fly(float size)
    {
        phase += Time.deltaTime * 9f * speed;
        float flap = Mathf.Sin(phase);

        // крылья вверх-вниз вместе
        if (wingL != null) wingL.localRotation = Quaternion.Euler(0f, 0f, -flap * 35f);
        if (wingR != null) wingR.localRotation = Quaternion.Euler(0f, 0f, flap * 35f);

        // когда крылья вверху - тело чуть опускается
        model.localPosition = Vector3.up * -flap * size * 0.1f;

        if (tail != null) tail.localRotation = Quaternion.Euler(Mathf.Sin(phase * 0.5f) * 10f, Mathf.Sin(phase * 0.5f) * 20f, 0f);
        if (head != null) head.localRotation = Quaternion.Euler(Mathf.Sin(phase) * 5f, 0f, 0f);
    }

    // цвет: голубой - заморожен, красноватый - только что ударили
    void UpdateTint()
    {
        Color tint = Color.white;
        if (enemy.IsSlowed())
        {
            tint = new Color(0.6f, 0.85f, 1f);
        }
        if (hitTimer > 0f)
        {
            tint = Color.Lerp(tint, new Color(1f, 0.45f, 0.4f), hitTimer / HitTime);
        }

        if (tint == Color.white && !tinted)
        {
            return;
        }

        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].GetPropertyBlock(block);
            block.SetColor(BaseColor, baseColors[i] * tint);
            renderers[i].SetPropertyBlock(block);
        }
        tinted = tint != Color.white;
    }
}
