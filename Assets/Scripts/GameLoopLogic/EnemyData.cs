using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Target selection strategy used when an enemy places an attack pattern on the player's grid.
/// </summary>
public enum EnemyTargeting
{
    Random,     // Picks a random grid position that hits at least one alive cell
    BestHit     // Picks a position that maximizes total effective damage dealt
}

/// <summary>
/// Defines a single enemy attack pattern, its targeting mode, and how many consecutive hits it performs.
/// </summary>
[System.Serializable]
public class EnemyAttack
{
    public GridPreset pattern;
    public EnemyTargeting targeting = EnemyTargeting.Random;
    [Tooltip("Koľkokrát za sebou útok zasiahne (každý zásah si cieľ vyberá znova)")]
    [Min(1)]
    public int hitCount = 1;
}

/// <summary>
/// ScriptableObject defining an enemy's portrait, tier, health grid layout, attack list,
/// end-of-round boss abilities, and gold reward.
/// </summary>
[CreateAssetMenu(fileName = "NewEnemy", menuName = "Combat/Enemy Data")]
public class EnemyData : ScriptableObject
{
    public string enemyName;

    [Header("Vizuál nepriateľa v UI")]
    public Sprite enemySprite;

    [Tooltip("Tier nepriateľa - miestnosti (rooms) sa skladajú z nepriateľov daného tieru")]
    [Range(1, 3)]
    public int tier = 1;

    [Header("Grid životov nepriateľa")]
    public GridPreset bodyPreset;

    [Header("Útoky (každé kolo sa náhodne vyberie jeden)")]
    public List<EnemyAttack> attacks = new List<EnemyAttack>();

    [Header("Schopnosti na konci kola (napr. boss)")]
    [Tooltip("Celý grid nepriateľa sa otočí o 90° v smere hodinových ručičiek (iba štvorcový grid)")]
    public bool rotateGridEachRound;
    [Tooltip("Živlové políčka sa zmenia: Lava -> Ice -> Nature -> Rock -> Lava")]
    public bool cycleElementsEachRound;

    [Header("Odmena")]
    public int goldReward = 10;

    /// <summary>
    /// Returns the enemy's UI portrait sprite, falling back to its body preset icon if unassigned.
    /// </summary>
    public Sprite GetEnemySprite()
    {
        if (enemySprite != null) return enemySprite;
        if (bodyPreset != null && bodyPreset.weaponIcon != null) return bodyPreset.weaponIcon;
        return null;
    }

    /// <summary>
    /// Selects a random attack entry from this enemy's configured attack list.
    /// </summary>
    public EnemyAttack GetRandomAttack()
    {
        if (attacks == null || attacks.Count == 0) return null;
        return attacks[Random.Range(0, attacks.Count)];
    }
}
