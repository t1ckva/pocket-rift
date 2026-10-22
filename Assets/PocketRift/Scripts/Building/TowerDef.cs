using UnityEngine;

// Описание постройки для карты в руке: префаб, цены и радиус по уровням.
[System.Serializable]
public class TowerDef
{
    public string id = "Tower";
    public string label = "Tower";
    public GameObject prefab;

    // цена постройки, улучшения до 2 и до 3 уровня
    public int[] costs = { 50, 75, 125 };

    // радиус атаки в клетках по уровням (0 - круг не рисуем)
    public float[] range = { 4f, 4.75f, 5.5f };

    public Color color = Color.white;
}
