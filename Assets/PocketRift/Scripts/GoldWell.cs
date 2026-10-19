using System;
using UnityEngine;

/// <summary>Player's gold (shared by all wells and future shops/upgrades).</summary>
public static class GoldBank
{
    public static int Gold { get; private set; }
    public static event Action<int> Changed;

    /// <summary>Sets the gold (start of a match). Also resets after a domain-reload-free Play Mode.</summary>
    public static void Set(int amount)
    {
        Gold = amount;
        Changed?.Invoke(Gold);
    }

    public static void Add(int amount)
    {
        Gold += amount;
        Changed?.Invoke(Gold);
    }

    public static bool TrySpend(int amount)
    {
        if (Gold < amount) return false;
        Gold -= amount;
        Changed?.Invoke(Gold);
        return true;
    }
}

/// <summary>
/// Gold Well: produces gold over time up to a capacity (like the Clash Royale elixir collector).
///  - Spinner_L# (windlass / crystal) turns while the well is producing and stops when full;
///  - TankLiquid_L# grows with the stored gold;
///  - Collect() (trigger on the well in MR) moves stored gold to GoldBank.
/// Put on each level object (MageTower-style prefab: GoldWell > Level1/2/3). Needs a collider for the ray.
/// </summary>
public class GoldWell : MonoBehaviour
{
    public int goldPerTick = 5;
    public float tickSeconds = 4f;
    public int capacity = 40;
    public float spinSpeed = 120f;

    public Transform spinner;
    public Transform tankLiquid;
    public Transform coinPoint;

    public int Stored { get; private set; }
    public float Fill => capacity > 0 ? (float)Stored / capacity : 0f;
    public event Action<GoldWell, int> Collected;

    float timer;
    Vector3 spinAxisLocal = Vector3.up;
    Vector3 liquidFullScale;
    int liquidAxis = 1;

    void Start()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (spinner == null && t.name.StartsWith("Spinner_")) spinner = t;
            if (tankLiquid == null && t.name.StartsWith("TankLiquid_")) tankLiquid = t;
            if (coinPoint == null && t.name.StartsWith("CoinPoint_")) coinPoint = t;
        }
        // the axle / crystal is the longest side of the spinner mesh -> rotation axis
        if (spinner != null && spinner.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
            spinAxisLocal = LongestAxis(mf.sharedMesh.bounds.size);
        // the liquid column is tallest along its "up" axis
        if (tankLiquid != null)
        {
            liquidFullScale = tankLiquid.localScale;
            if (tankLiquid.TryGetComponent<MeshFilter>(out var lf) && lf.sharedMesh != null)
            {
                var s = lf.sharedMesh.bounds.size;
                liquidAxis = s.x >= s.y && s.x >= s.z ? 0 : (s.y >= s.z ? 1 : 2);
            }
        }
        UpdateLiquid();
    }

    void Update()
    {
        if (Stored < capacity)
        {
            timer += Time.deltaTime;
            if (timer >= tickSeconds)
            {
                timer -= tickSeconds;
                Stored = Mathf.Min(capacity, Stored + goldPerTick);
                UpdateLiquid();
            }
            if (spinner != null)
                spinner.Rotate(spinAxisLocal, spinSpeed * Time.deltaTime, Space.Self);
        }
    }

    public int Collect()
    {
        int amount = Stored;
        if (amount <= 0) return 0;
        Stored = 0;
        GoldBank.Add(amount);
        UpdateLiquid();
        Collected?.Invoke(this, amount);
        Debug.Log($"[GoldWell] +{amount} gold (total {GoldBank.Gold})");
        return amount;
    }

    void UpdateLiquid()
    {
        if (tankLiquid == null) return;
        var s = liquidFullScale;
        s[liquidAxis] = liquidFullScale[liquidAxis] * Mathf.Max(0.04f, Fill);
        tankLiquid.localScale = s;
    }

    static Vector3 LongestAxis(Vector3 size)
    {
        if (size.x >= size.y && size.x >= size.z) return Vector3.right;
        return size.y >= size.z ? Vector3.up : Vector3.forward;
    }
}
