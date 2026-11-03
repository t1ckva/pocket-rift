using TMPro;
using UnityEngine;

// Один кусочек эффекта: летит, падает, крутится и пропадает.
public class EffectPiece : MonoBehaviour
{
    public Vector3 velocity;
    // падение вниз, клеток в секунду за секунду
    public float gravity = 6f;
    public float spin;
    public float life = 0.5f;
    // до какого размера вырасти (0 - не растёт)
    public float grow;
    // уменьшаться к концу
    public bool shrink = true;
    // надпись (поворачиваем к игроку и делаем прозрачной)
    public TextMeshPro text;

    float age;
    Vector3 startScale;

    void Start()
    {
        startScale = transform.localScale;
    }

    void Update()
    {
        age += Time.deltaTime;
        float t = age / life;
        if (t >= 1f)
        {
            Destroy(gameObject);
            return;
        }

        velocity.y -= gravity * Time.deltaTime;
        transform.localPosition += velocity * Time.deltaTime;
        transform.Rotate(spin * Time.deltaTime, spin * 0.7f * Time.deltaTime, 0f);

        float scale = 1f;
        if (grow > 0f)
        {
            // быстро растёт до нужного размера
            scale = Mathf.Lerp(1f, grow / startScale.x, Mathf.Sqrt(t));
        }
        if (shrink)
        {
            // в последней трети уменьшается до нуля
            scale *= Mathf.Clamp01((1f - t) * 3f);
        }
        transform.localScale = startScale * scale;

        if (text != null)
        {
            if (Camera.main != null)
            {
                UIHelpers.FaceViewer(transform, Camera.main.transform);
            }
            Color color = text.color;
            color.a = 1f - t * t * t;
            text.color = color;
        }
    }

    // у надписи с обводкой свой материал, удаляем вместе с ней
    void OnDestroy()
    {
        if (text != null)
        {
            Destroy(text.fontMaterial);
        }
    }
}
