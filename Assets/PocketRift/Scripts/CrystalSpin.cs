using UnityEngine;

/// <summary>
/// Floating magic crystal: spins and bobs. Put on Crystal_L# (and on Shards_L3 with a negative speed
/// and bobHeight = 0 to make the shards orbit). Uses local space, so it works at any MR scale.
/// </summary>
public class CrystalSpin : MonoBehaviour
{
    public float spinSpeed = 60f;     // degrees per second
    public float bobHeight = 0.06f;   // map units (tiles)
    public float bobSpeed = 2f;

    Vector3 startPos;
    float phase;

    void Start()
    {
        startPos = transform.localPosition;
        phase = Random.value * Mathf.PI * 2f;   // towers don't bob in sync
    }

    void Update()
    {
        transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);
        transform.localPosition = startPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + phase) * bobHeight);
    }
}
