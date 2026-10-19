using System;
using UnityEngine;

/// <summary>One buildable type (card in the hand): prefab, prices and range per level.</summary>
[Serializable]
public class TowerDef
{
    public string id = "Tower";
    public string label = "Tower";
    public GameObject prefab;
    [Tooltip("Build price, upgrade to level 2, upgrade to level 3")]
    public int[] costs = { 50, 75, 125 };
    [Tooltip("Attack range in tiles per level (0 = no range ring)")]
    public float[] range = { 4f, 4.75f, 5.5f };
    public Color color = Color.white;
}
