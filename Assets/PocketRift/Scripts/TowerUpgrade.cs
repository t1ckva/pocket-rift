using UnityEngine;

/// <summary>
/// Tower with upgrade levels. Make an empty "MageTower" object, put the three imported
/// MageTower_L1 / L2 / L3 models inside it at (0,0,0) and drag them into `levels`.
/// Only the current level is visible. FirePoint_L# of the active level is the projectile origin.
/// </summary>
public class TowerUpgrade : MonoBehaviour
{
    public GameObject[] levels;
    public int[] upgradeCost = { 0, 100, 250 };
    [Range(0, 2)] public int currentLevel;

    public bool CanUpgrade => currentLevel < levels.Length - 1;
    public int NextCost => CanUpgrade ? upgradeCost[currentLevel + 1] : 0;

    void Awake() => Apply();

    public bool Upgrade()
    {
        if (!CanUpgrade) return false;
        currentLevel++;
        Apply();
        return true;
    }

    /// <summary>Where projectiles start: the crystal of the active level.</summary>
    public Transform FirePoint
    {
        get
        {
            var lvl = levels[currentLevel].transform;
            foreach (var t in lvl.GetComponentsInChildren<Transform>())
                if (t.name.StartsWith("FirePoint")) return t;
            return lvl;
        }
    }

    void Apply()
    {
        for (int i = 0; i < levels.Length; i++)
            if (levels[i] != null) levels[i].SetActive(i == currentLevel);
    }

    void OnValidate()
    {
        if (levels != null && levels.Length > 0) Apply();
    }
}
