using System.Collections.Generic;
using UnityEngine;

public enum EnemyTargeting
{
    Random,     // Náhodné miesto, ktoré zasiahne aspoň jedno živé políčko
    BestHit     // Mierený útok - miesto, kde spôsobí najviac poškodenia
}

[System.Serializable]
public class EnemyAttack
{
    public GridPreset pattern;
    public EnemyTargeting targeting = EnemyTargeting.Random;
    [Tooltip("Koľkokrát za sebou útok zasiahne (každý zásah si cieľ vyberá znova)")]
    [Min(1)]
    public int hitCount = 1;
}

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

    public Sprite GetEnemySprite()
    {
        if (enemySprite != null) return enemySprite;
        if (bodyPreset != null && bodyPreset.weaponIcon != null) return bodyPreset.weaponIcon;
        return null;
    }

    public EnemyAttack GetRandomAttack()
    {
        if (attacks == null || attacks.Count == 0) return null;
        return attacks[Random.Range(0, attacks.Count)];
    }
}
