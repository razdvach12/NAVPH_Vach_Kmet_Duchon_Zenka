using UnityEngine;

// High-level category of an ItemData preset.
public enum ItemType 
{ 
    Weapon,
    Consumable,
    Relic,
    Upgrade,
    Info
}

// Element metadata associated with an ItemData upgrade or info preset.
public enum ElementType 
{ 
    None, 
    Lava, 
    Ice, 
    Nature, 
    Rock,
    Stamina // Used exclusively by Info presets describing stamina (not a grid-cell element).
}

// Passive combat or economy effect granted by a relic (RelicEffect.None relies solely on numeric relic modifiers).
public enum RelicEffect
{
    None,
    ShieldOfCourage, // Shields one random living player cell at the start of each turn (requires at least 4 living cells).
    FastFeather,     // Grants bonus maximum stamina in combat (defaults to +2, configurable via relicMaxStaminaBonus).
    LuckyBear,       // Grants a percentage bonus to post-combat gold rewards (defaults to 30%–60%).
    AlchemistAmulet, // Discounts consumables in the shop (defaults to -30%).
    CursedCoin,      // Discounts all shop items (defaults to -50%, stacks additively with other discounts).
    HeartOfMagna,    // Suppresses passive abilities on enemy cells of a target element (defaults to Lava).
    Casa             // Heals random damaged player cells by 20% of total Max HP after each victorious encounter.
}

// Target mechanic modified by an ItemType.Upgrade item.
public enum UpgradeEffect
{
    HealthGrid, // Adds a Max HP cell (ElementType.None) or converts an existing cell's element (Lava/Ice/Nature/Rock).
    WeaponSize, // Expands a chosen weapon by one 1-damage cell (or stacks +1 damage onto an existing cell).
    MaxStamina  // Permanently increases base maximum stamina by effectValue (defaults to +1 when 0).
}

// ScriptableObject defining shop/chest items, weapons, upgrades, relics, and double-click info entries,
// along with modular passive relic modifiers.
[CreateAssetMenu(fileName = "NewItem", menuName = "Shop/ItemData")]
public class ItemData : ScriptableObject 
{
    public string itemName;
    [TextArea] public string description;
    public Sprite icon;
    public int price;

    [Tooltip("0 = disappears from the shop after purchase. More than 0 = stays in the shop and gets more expensive by this amount (only for one shop visit).")]
    [Min(0)] public int priceIncreasePerPurchase = 0;

    [Tooltip("On = the item never appears in a chest (it can only be bought in the shop).")]
    public bool excludeFromChest = false;

    public ItemType itemType;
    public ElementType elementType;

    [Range(0, 3)]
    public int staminaCost = 1;
    public int effectValue;

    [Tooltip("Upgrades only - what the upgrade does.")]
    public UpgradeEffect upgradeEffect = UpgradeEffect.HealthGrid;

    [Tooltip("Relics only - what the relic does in combat.")]
    public RelicEffect relicEffect = RelicEffect.None;

    [Header("Relic Modifiers (modular settings)")]
    [Tooltip("Bonus to maximum stamina in combat (e.g. 2 for Fast Feather).")]
    public int relicMaxStaminaBonus = 0;

    [Tooltip("Discount on the whole shop (0.5 = -50 %, stacks with other discounts).")]
    [Range(0f, 1f)] public float relicShopDiscount = 0f;

    [Tooltip("Extra discount on consumables (0.3 = -30 %, stacks with relicShopDiscount).")]
    [Range(0f, 1f)] public float relicConsumableDiscount = 0f;

    [Tooltip("Minimum percentage bonus to gold per round (0.3 = +30 %).")]
    [Min(0f)] public float relicGoldBonusMin = 0f;

    [Tooltip("Maximum percentage bonus to gold per round (0.6 = +60 %).")]
    [Min(0f)] public float relicGoldBonusMax = 0f;

    [Tooltip("Enemy element whose passive (e.g. the lava hit at the end of the round) is not used - the cells keep their element.")]
    public BlockElement relicNeutralizedEnemyElement = BlockElement.None;

    [Tooltip("What percentage of Max HP is healed after a won encounter (0.2 = 20 %; 0 = default for the effect, Chalice (Casa) 20 %).")]
    [Range(0f, 1f)] public float relicHealAfterEncounter = 0f;

    [Header("Link to PlayerStats")]
    public GridPreset weaponGridPreset; 

    public int GetMaxStaminaBonus()
    {
        if (relicMaxStaminaBonus != 0) return relicMaxStaminaBonus;
        return relicEffect == RelicEffect.FastFeather ? 2 : 0;
    }

    public float GetShopDiscountFor(ItemType targetType)
    {
        float discount = relicShopDiscount > 0f
            ? relicShopDiscount
            : (relicEffect == RelicEffect.CursedCoin ? 0.5f : 0f);

        if (targetType == ItemType.Consumable)
        {
            discount += relicConsumableDiscount > 0f
                ? relicConsumableDiscount
                : (relicEffect == RelicEffect.AlchemistAmulet ? 0.3f : 0f);
        }

        return discount;
    }

    public void GetGoldBonusRange(out float minPercent, out float maxPercent)
    {
        if (relicGoldBonusMin > 0f || relicGoldBonusMax > 0f)
        {
            minPercent = Mathf.Min(relicGoldBonusMin, relicGoldBonusMax);
            maxPercent = Mathf.Max(relicGoldBonusMin, relicGoldBonusMax);
            return;
        }

        if (relicEffect == RelicEffect.LuckyBear)
        {
            minPercent = 0.3f;
            maxPercent = 0.6f;
            return;
        }

        minPercent = 0f;
        maxPercent = 0f;
    }

    // Returns the permanent maximum-stamina increase granted by a MaxStamina upgrade (effectValue, defaulting to 1).
    public int GetMaxStaminaUpgradeAmount()
    {
        return effectValue > 0 ? effectValue : 1;
    }

    public float GetHealAfterEncounter()
    {
        if (relicHealAfterEncounter > 0f) return relicHealAfterEncounter;
        return relicEffect == RelicEffect.Casa ? 0.2f : 0f;
    }

    public BlockElement GetNeutralizedEnemyElement()
    {
        if (relicNeutralizedEnemyElement != BlockElement.None) return relicNeutralizedEnemyElement;
        return relicEffect == RelicEffect.HeartOfMagna ? BlockElement.Lava : BlockElement.None;
    }
}