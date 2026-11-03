using UnityEngine;

// Описание вида моба.
[System.Serializable]
public class EnemyDef
{
    public string id = "Goblin";
    // модель моба (пока пусто - рисуется цветная заглушка)
    public GameObject prefab;

    public float health = 60f;
    // броня: какую часть урона гасит (0.5 = половину). Магия броню пробивает
    public float armor = 0f;
    // скорость в клетках в секунду
    public float speed = 1.5f;
    // сколько жизней снимает, если дошёл до башни
    public int lives = 1;
    // золото за убийство
    public int reward = 5;

    // размер в клетках
    public float size = 0.6f;
    public Color color = Color.green;

    public bool flying;
    // высота полёта в клетках
    public float flyHeight = 1.2f;
}
