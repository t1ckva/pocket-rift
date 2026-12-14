using UnityEngine;

// Королевская башня в конце дороги: крутится корона, качаются флаги,
// трясётся, когда в неё заходит моб, рушится при поражении, празднует победу.
public class KingTower : MonoBehaviour
{
    Transform model;
    Transform crown;
    Transform flagL;
    Transform flagR;
    Transform gate;
    Vector3 crownStart;
    Renderer[] surfaces;
    MaterialPropertyBlock tint;
    bool flashing;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    const float FlashDuration = 0.28f;
    float flashTimer;

    float shakeTimer;
    bool collapsed;
    bool celebrating;
    float endTimer;
    float confettiTimer;

    static Color[] confetti =
    {
        new Color(1f, 0.85f, 0.25f), new Color(0.25f, 0.5f, 1f), new Color(1f, 0.35f, 0.35f), new Color(0.4f, 0.9f, 0.4f)
    };

    void Start()
    {
        model = transform.GetChild(0);
        surfaces = model.GetComponentsInChildren<Renderer>();
        tint = new MaterialPropertyBlock();
        foreach (Transform part in model.GetComponentsInChildren<Transform>())
        {
            if (part.name == "Crown") crown = part;
            if (part.name == "Flag_L") flagL = part;
            if (part.name == "Flag_R") flagR = part;
            if (part.name == "Gate") gate = part;
        }
        crownStart = crown.localPosition;
    }

    // позиция ворот в координатах доски
    Vector3 GatePoint()
    {
        return transform.parent.InverseTransformPoint(gate.position);
    }

    // моб зашёл в башню
    public void Hit()
    {
        shakeTimer = 0.35f;
        flashTimer = FlashDuration;
        UpdateDamageTint(1f);
        Effects.Burst(GatePoint() + Vector3.up * 0.5f, new Color(1f, 0.35f, 0.3f), 8, 0.12f, 2f);
    }

    public void Collapse()
    {
        collapsed = true;
        endTimer = 0f;
        Effects.Burst(GatePoint() + Vector3.up * 1.2f, new Color(0.8f, 0.78f, 0.72f), 25, 0.25f, 4f);
    }

    public void Celebrate()
    {
        celebrating = true;
        endTimer = 0f;
    }

    void Update()
    {
        float time = Time.time;

        // корона крутится и плавает вверх-вниз
        float spinSpeed = 40f;
        float lift = 0f;
        if (celebrating)
        {
            spinSpeed = 360f;
            lift = Mathf.Min(endTimer, 1f) * 0.8f;
        }
        crown.Rotate(0f, spinSpeed * Time.deltaTime, 0f);
        crown.localPosition = crownStart + Vector3.up * (Mathf.Sin(time * 2f) * 0.08f + lift);

        // флаги на ветру
        flagL.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 3f) * 15f, 0f);
        flagR.localRotation = Quaternion.Euler(0f, Mathf.Sin(time * 3f + 1.5f) * 15f, 0f);

        // тряска от удара
        Vector3 offset = Vector3.zero;
        if (shakeTimer > 0f)
        {
            shakeTimer -= Time.deltaTime;
            Vector2 random = Random.insideUnitCircle * 0.08f * (shakeTimer / 0.35f);
            offset = new Vector3(random.x, 0f, random.y);
        }

        if (collapsed || celebrating)
        {
            endTimer += Time.deltaTime;
        }

        // поражение: башня трясётся, оседает и разваливается
        if (collapsed)
        {
            float fall = Mathf.Min(endTimer / 2f, 1f);
            Vector2 random = Random.insideUnitCircle * 0.05f * (1f - fall);
            offset = new Vector3(random.x, -fall * 0.3f, random.y);
            model.localRotation = Quaternion.Euler(fall * 12f, 0f, fall * 8f);
            model.localScale = new Vector3(1f, 1f - fall * 0.7f, 1f);
            if (endTimer < 2f && Random.value < 0.3f)
            {
                Effects.Burst(GatePoint() + Vector3.up * Random.Range(0.3f, 2f), new Color(0.75f, 0.72f, 0.66f), 3, 0.2f, 2.5f);
            }
        }

        // победа: салют из разноцветных кубиков
        if (celebrating && endTimer < 4f)
        {
            confettiTimer -= Time.deltaTime;
            if (confettiTimer <= 0f)
            {
                confettiTimer = 0.25f;
                Color color = confetti[Random.Range(0, confetti.Length)];
                Effects.Burst(GatePoint() + Vector3.up * 3.5f, color, 10, 0.1f, 3.5f);
            }
        }

        model.localPosition = offset;

        if (flashing)
        {
            flashTimer = Mathf.Max(0f, flashTimer - Time.deltaTime);
            UpdateDamageTint(flashTimer / FlashDuration);
        }
    }

    void UpdateDamageTint(float strength)
    {
        flashing = strength > 0f;
        Color red = new Color(1f, 0.25f, 0.19f);
        foreach (Renderer surface in surfaces)
        {
            Color original = surface.sharedMaterial.GetColor(BaseColor);
            surface.GetPropertyBlock(tint);
            tint.SetColor(BaseColor, Color.Lerp(original, red, strength * 0.58f));
            surface.SetPropertyBlock(tint);
        }
    }
}
