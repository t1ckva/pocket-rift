using UnityEngine;

/// <summary>Added to every building placed on the board.</summary>
public class PlacedTower : MonoBehaviour
{
    public TowerDef def;
    public Vector2Int cell;
    public int spent;

    public TowerUpgrade Upgrade => GetComponent<TowerUpgrade>();
    public int Level => Upgrade != null ? Upgrade.currentLevel : 0;
    public bool IsMaxLevel => Upgrade == null || !Upgrade.CanUpgrade;
    public int NextCost => IsMaxLevel ? 0 : def.costs[Level + 1];
    public float Range => def.range.Length > Level ? def.range[Level] : 0f;
}
