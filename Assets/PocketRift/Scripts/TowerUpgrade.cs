using UnityEngine;

// Уровни башни. Внутри три модели Level1/2/3, видна только текущая.
public class TowerUpgrade : MonoBehaviour
{
    public GameObject[] levels;
    public int currentLevel;

    void Awake()
    {
        ShowLevel();
    }

    public bool CanUpgrade()
    {
        return currentLevel < levels.Length - 1;
    }

    public void Upgrade()
    {
        if (CanUpgrade())
        {
            currentLevel++;
            ShowLevel();
        }
    }

    // включаем модель текущего уровня, остальные выключаем
    void ShowLevel()
    {
        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i] != null)
            {
                levels[i].SetActive(i == currentLevel);
            }
        }
    }
}
