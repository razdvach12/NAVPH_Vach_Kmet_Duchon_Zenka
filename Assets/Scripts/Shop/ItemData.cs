using UnityEngine;

/// <summary>
/// High-level category of an <see cref="ItemData"/> preset.
/// </summary>
public enum ItemType 
{ 
    Weapon,
    Consumable,
    Relic,
    Upgrade,
    Info
}

/// <summary>
/// Element metadata associated with an <see cref="ItemData"/> upgrade or info preset.
/// </summary>
public enum ElementType 
{ 
    None, 
    Lava, 
    Ice, 
    Nature, 
    Rock,
    Stamina // Used exclusively by Info presets describing stamina (not a grid-cell element).
}

/// <summary>
/// Passive combat or economy effect granted by a relic (<see cref="RelicEffect.None"/> relies solely on numeric relic modifiers).
/// </summary>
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

/// <summary>
/// Target mechanic modified by an <see cref="ItemType.Upgrade"/> item.
/// </summary>
public enum UpgradeEffect
{
    HealthGrid, // Adds a Max HP cell (ElementType.None) or converts an existing cell's element (Lava/Ice/Nature/Rock).
    WeaponSize, // Expands a chosen weapon by one 1-damage cell (or stacks +1 damage onto an existing cell).
    MaxStamina  // Permanently increases base maximum stamina by effectValue (defaults to +1 when 0).
}

/// <summary>
/// ScriptableObject defining shop/chest items, weapons, upgrades, relics, and double-click info entries,
/// along with modular passive relic modifiers.
/// </summary>
[CreateAssetMenu(fileName = "NewItem", menuName = "Shop/ItemData")]
public class ItemData : ScriptableObject 
{
    public string itemName;
    [TextArea] public string description;
    public Sprite icon;
    public int price;

    [Tooltip("0 = po kúpe v obchode zmizne. Viac ako 0 = ostane v obchode a zdražie o túto sumu (platí iba počas jednej návštevy obchodu)")]
    [Min(0)] public int priceIncreasePerPurchase = 0;

    [Tooltip("Zapnuté = predmet sa nikdy neobjaví v truhle (dá sa iba kúpiť v obchode)")]
    public bool excludeFromChest = false;

    public ItemType itemType;
    public ElementType elementType;

    [Range(0, 3)]
    public int staminaCost = 1;
    public int effectValue;

    [Tooltip("Iba pre upgrady - čo upgrade robí")]
    public UpgradeEffect upgradeEffect = UpgradeEffect.HealthGrid;

    [Tooltip("Iba pre relikvie - čo relikvia robí v súboji")]
    public RelicEffect relicEffect = RelicEffect.None;

    [Header("Relic Modifiers (modulárne nastavenia)")]
    [Tooltip("Bonus k maximálnej stamine v súboji (napr. 2 pre Fast Feather)")]
    public int relicMaxStaminaBonus = 0;

    [Tooltip("Zľava na celý obchod (0.5 = -50 %, stackuje sa s ostatnými zľavami)")]
    [Range(0f, 1f)] public float relicShopDiscount = 0f;

    [Tooltip("Extra zľava na consumables (0.3 = -30 %, stackuje sa s relicShopDiscount)")]
    [Range(0f, 1f)] public float relicConsumableDiscount = 0f;

    [Tooltip("Minimálny percentuálny bonus ku goldom za kolo (0.3 = +30 %)")]
    [Min(0f)] public float relicGoldBonusMin = 0f;

    [Tooltip("Maximálny percentuálny bonus ku goldom za kolo (0.6 = +60 %)")]
    [Min(0f)] public float relicGoldBonusMax = 0f;

    [Tooltip("Živel nepriateľa, ktorého pasívka (napr. lávový zásah na konci kola) sa nepoužije - políčka si živel ponechajú")]
    public BlockElement relicNeutralizedEnemyElement = BlockElement.None;

    [Tooltip("Koľko percent Max HP vylieči po vyhranom encountri (0.2 = 20 %; 0 = predvolené podľa efektu, Časa 20 %)")]
    [Range(0f, 1f)] public float relicHealAfterEncounter = 0f;

    [Header("Prepojenie na PlayerStats")]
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

    /// <summary>
    /// Returns the permanent maximum-stamina increase granted by a MaxStamina upgrade (<see cref="effectValue"/>, defaulting to 1).
    /// </summary>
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