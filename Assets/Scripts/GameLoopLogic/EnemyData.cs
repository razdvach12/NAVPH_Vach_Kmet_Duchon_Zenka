using System.Collections.Generic;
using UnityEngine;

// Target selection strategy used when an enemy places an attack pattern on the player's grid.
public enum EnemyTargeting
{
    Random,     // Picks a random grid position that hits at least one alive cell
    BestHit     // Picks a position that maximizes total effective damage dealt
}

// Defines a single enemy attack pattern, its targeting mode, and how many consecutive hits it performs.
[System.Serializable]
public class EnemyAttack
{
    public GridPreset pattern;
    public EnemyTargeting targeting = EnemyTargeting.Random;
    [Tooltip("How many times in a row the attack hits (each hit picks its target again).")]
    [Min(1)]
    public int hitCount = 1;
}

// ScriptableObject defining an enemy's portrait, tier, health grid layout, attack list,
// end-of-round boss abilities, and gold reward.
[CreateAssetMenu(fileName = "NewEnemy", menuName = "Combat/Enemy Data")]
public class EnemyData : ScriptableObject
{
    public string enemyName;

    [Header("Enemy visuals in the UI")]
    public Sprite enemySprite;

    [Tooltip("Enemy tier - rooms are built from enemies of a given tier.")]
    [Range(1, 3)]
    public int tier = 1;

    [Header("Enemy HP grid")]
    public GridPreset bodyPreset;

    [Header("Attacks (one is picked at random every round)")]
    public List<EnemyAttack> attacks = new List<EnemyAttack>();

    [Header("End-of-round abilities (e.g. boss)")]
    [Tooltip("The whole enemy grid rotates 90° clockwise (square grids only).")]
    public bool rotateGridEachRound;
    [Tooltip("Element cells change: Lava -> Ice -> Nature -> Rock -> Lava.")]
    public bool cycleElementsEachRound;

    [Header("Reward")]
    public int goldReward = 10;

    // Returns the enemy's UI portrait sprite, falling back to its body preset icon if unassigned.
    public Sprite GetEnemySprite()
    {
        if (enemySprite != null) return enemySprite;
        if (bodyPreset != null && bodyPreset.weaponIcon != null) return bodyPreset.weaponIcon;
        return null;
    }

    // Selects a random attack entry from this enemy's configured attack list.
    public EnemyAttack GetRandomAttack()
    {
        if (attacks == null || attacks.Count == 0) return null;
        return attacks[Random.Range(0, attacks.Count)];
    }
}
