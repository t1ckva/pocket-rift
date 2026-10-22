using UnityEngine;

// Вешается на каждую построенную башню.
public class PlacedTower : MonoBehaviour
{
    public TowerDef def;
    public Vector2Int cell;
    // сколько золота вложено (для продажи)
    public int spent;

    public int Level()
    {
        return GetComponent<TowerUpgrade>().currentLevel;
    }

    public bool IsMaxLevel()
    {
        return !GetComponent<TowerUpgrade>().CanUpgrade();
    }

    public int NextCost()
    {
        if (IsMaxLevel())
        {
            return 0;
        }
        return def.costs[Level() + 1];
    }

    public float Range()
    {
        return def.range[Level()];
    }
}
