using UnityEngine;

// Combat action triggered when activating a ConsumableData item.
public enum ConsumableEffect
{
    None,
    DamageEnemy,
    HealPlayer,
    Flee,
    FreeNextAttack,
    HotPepper       // Grants +1 damage per cell (capped at 3) to the next weapon attack.
}


// ScriptableObject extending ItemData for single-use combat consumables,
// optionally carrying one or more targetable GridPreset footprints.
[CreateAssetMenu(fileName = "NewConsumable", menuName = "Shop/ConsumableData")]
public class ConsumableData : ItemData
{
    [Header("Consumable")]
    public ConsumableEffect consumableEffect;
    public GridPreset[] consumableShapes; // Possible footprints for DamageEnemy / HealPlayer consumables (rolled randomly on use or locked in shop).

    // Points back to the original catalog asset when instantiated at runtime with a shop-locked footprint (for unique-potion tracking and saving).
    [HideInInspector]
    public ConsumableData sourceAsset;

    // Randomly picks one footprint from consumableShapes, or returns null if none are configured.
    public GridPreset GetRandomShape()
    {
        if (consumableShapes == null || consumableShapes.Length == 0) return null;
        return consumableShapes[Random.Range(0, consumableShapes.Length)];
    }
}
