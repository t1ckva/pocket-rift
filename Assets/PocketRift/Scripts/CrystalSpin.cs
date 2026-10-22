using UnityEngine;

// Вращение и покачивание (кристалл мага, верхушка ледяной башни, осколки).
public class CrystalSpin : MonoBehaviour
{
    public float spinSpeed = 60f;
    public float bobHeight = 0.06f;
    public float bobSpeed = 2f;

    Vector3 startPos;
    float offset;

    void Start()
    {
        startPos = transform.localPosition;
        // случайный сдвиг, чтобы башни качались не синхронно
        offset = Random.Range(0f, 6.28f);
    }

    void Update()
    {
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f);

        float y = Mathf.Sin(Time.time * bobSpeed + offset) * bobHeight;
        transform.localPosition = startPos + new Vector3(0f, y, 0f);
    }
}
