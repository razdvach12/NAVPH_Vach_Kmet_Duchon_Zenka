using UnityEngine;

/// <summary>
/// Combat action triggered when activating a <see cref="ConsumableData"/> item.
/// </summary>
public enum ConsumableEffect
{
    None,
    DamageEnemy,
    HealPlayer,
    Flee,
    FreeNextAttack,
    HotPepper       // Grants +1 damage per cell (capped at 3) to the next weapon attack.
}


/// <summary>
/// ScriptableObject extending <see cref="ItemData"/> for single-use combat consumables,
/// optionally carrying one or more targetable <see cref="GridPreset"/> footprints.
/// </summary>
[CreateAssetMenu(fileName = "NewConsumable", menuName = "Shop/ConsumableData")]
public class ConsumableData : ItemData
{
    [Header("Consumable")]
    public ConsumableEffect consumableEffect;
    public GridPreset[] consumableShapes; // Possible footprints for DamageEnemy / HealPlayer consumables (rolled randomly on use or locked in shop).

    // Points back to the original catalog asset when instantiated at runtime with a shop-locked footprint (for unique-potion tracking and saving).
    [HideInInspector]
    public ConsumableData sourceAsset;

    /// <summary>
    /// Randomly picks one footprint from <see cref="consumableShapes"/>, or returns <c>null</c> if none are configured.
    /// </summary>
    public GridPreset GetRandomShape()
    {
        if (consumableShapes == null || consumableShapes.Length == 0) return null;
        return consumableShapes[Random.Range(0, consumableShapes.Length)];
    }
}
