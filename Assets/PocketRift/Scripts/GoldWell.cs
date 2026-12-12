using UnityEngine;

// Золотой колодец: копит золото до предела, игрок собирает курком.
// Пока копит - крутится ворот (Spinner), жидкость в баке (TankLiquid) растёт.
public class GoldWell : MonoBehaviour
{
    public int goldPerTick = 5;
    public float tickSeconds = 4f;
    public int capacity = 40;
    public float spinSpeed = 120f;

    public Transform spinner;
    public Transform tankLiquid;
    public Transform coinPoint;

    public int stored;

    float timer;
    Vector3 spinAxis = Vector3.up;
    Vector3 liquidFullScale;
    int liquidAxis = 1;

    void Start()
    {
        // находим части модели по именам
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith("Spinner_")) spinner = child;
            if (child.name.StartsWith("TankLiquid_")) tankLiquid = child;
            if (child.name.StartsWith("CoinPoint_")) coinPoint = child;
        }

        // ось вращения - самая длинная сторона ворота
        if (spinner != null)
        {
            Vector3 size = spinner.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            spinAxis = Vector3.up;
            if (size.x > size.y && size.x > size.z) spinAxis = Vector3.right;
            if (size.z > size.x && size.z > size.y) spinAxis = Vector3.forward;
        }

        // жидкость растёт по своей самой длинной стороне (высоте)
        if (tankLiquid != null)
        {
            liquidFullScale = tankLiquid.localScale;
            Vector3 size = tankLiquid.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            liquidAxis = 1;
            if (size.x > size.y && size.x > size.z) liquidAxis = 0;
            if (size.z > size.x && size.z > size.y) liquidAxis = 2;
        }

        UpdateLiquid();
    }

    void Update()
    {
        if (WaveManager.Paused || stored >= capacity)
        {
            return;
        }

        timer += Time.deltaTime;
        if (timer >= tickSeconds)
        {
            timer = 0f;
            stored = Mathf.Min(stored + goldPerTick, capacity);
            UpdateLiquid();
        }

        if (spinner != null)
        {
            spinner.Rotate(spinAxis, spinSpeed * Time.deltaTime);
        }
    }

    // забрать золото, возвращает сколько собрали
    public int Collect()
    {
        int amount = stored;
        stored = 0;
        GoldBank.Add(amount);
        UpdateLiquid();
        return amount;
    }

    void UpdateLiquid()
    {
        if (tankLiquid == null)
        {
            return;
        }

        float fill = (float)stored / capacity;
        // совсем пустым бак не делаем, чтобы было видно дно
        fill = Mathf.Max(fill, 0.04f);

        Vector3 scale = liquidFullScale;
        scale[liquidAxis] = liquidFullScale[liquidAxis] * fill;
        tankLiquid.localScale = scale;
    }
}
