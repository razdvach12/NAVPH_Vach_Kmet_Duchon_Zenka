using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Persistent singleton holding the player's run state, inventory (weapons, consumables, relics),
/// runtime health grid preset, passive relic modifiers, and cumulative run statistics.
/// </summary>
public class PlayerStats : MonoBehaviour
{
    public static PlayerStats Instance;

    // --- UI CHANGE EVENTS ---
    public event Action OnMoneyChanged;
    public event Action OnWeaponsChanged;
    public event Action OnConsumablesChanged; 
    public event Action OnRelicsChanged;
    public event Action OnStaminaChanged;

    [Header("Aktuálny stav hráča")]
    public int money = 0;
    public int maxStamina = 5; // Can increase permanently during a run (e.g., shop upgrade or boss reward).
    public int encountersDefeated = 0;
    
    // --- CHARACTER PORTRAIT ---
    public Sprite playerSprite; 

    [Tooltip("Postava (classa), za ktorú sa hrá tento run. Nastaví sa v InitializeCharacter.")]
    public CharacterData selectedCharacter;

    [Header("Inventár")]
    public List<ItemData> relics = new List<ItemData>(); 
    public List<GridPreset> unlockedWeapons = new List<GridPreset>();

    public GridPreset playerHealthPreset;

    [Tooltip("Aktuálne HP políčok HP gridu (index = y * width + x), prenáša sa medzi encountermi. Prázdne = plné HP")]
    public int[] playerCurrentHp;

    [Header("Inventár consumables")]
    public int maxConsumables = 4; // Matches the number of consumable UI slots in combat.
    public List<ConsumableData> consumables = new List<ConsumableData>();

    [Header("Štatistiky runu (na výpis pri výhre/smrti)")]
    public int encountersVisited = 0;
    public int shopsVisited = 0;
    public int meadowsUsed = 0;
    public int damageDone = 0;
    public int damageTaken = 0;

    // Unique items acquired during the run (HashSet ensures each distinct asset is counted once).
    private readonly HashSet<ConsumableData> uniquePotions = new HashSet<ConsumableData>();
    private readonly HashSet<ItemData> uniqueRelics = new HashSet<ItemData>();

    public int UniquePotionsCount => uniquePotions.Count;
    public int UniqueRelicsCount => uniqueRelics.Count;
    public IEnumerable<ConsumableData> UniquePotions => uniquePotions;
    public IEnumerable<ItemData> UniqueRelics => uniqueRelics;

    // --- SAVE SYSTEM RESTORATION ---

    /// <summary>
    /// Assigns a deserialized runtime copy of the player's health grid preset when loading a save.
    /// </summary>
    public void SetRuntimeHealthPreset(GridPreset runtimeCopy)
    {
        playerHealthPreset = runtimeCopy;
        isRuntimeHealthPresetInstance = runtimeCopy != null;
    }

    public void RestoreUniqueItems(IEnumerable<ConsumableData> potions, IEnumerable<ItemData> relicItems)
    {
        uniquePotions.Clear();
        uniqueRelics.Clear();
        foreach (ConsumableData p in potions) if (p != null) uniquePotions.Add(p);
        foreach (ItemData r in relicItems) if (r != null) uniqueRelics.Add(r);
    }

    /// <summary>
    /// Fires all inventory and currency change events to refresh UI listeners after loading a save.
    /// </summary>
    public void NotifyAllChanged()
    {
        OnMoneyChanged?.Invoke();
        OnWeaponsChanged?.Invoke();
        OnConsumablesChanged?.Invoke();
        OnRelicsChanged?.Invoke();
    }

    /// <summary>
    /// Returns the active <see cref="PlayerStats"/> singleton, locating or creating one if needed.
    /// </summary>
    public static PlayerStats EnsureInstance()
    {
        if (Instance == null)
        {
            Instance = FindAnyObjectByType<PlayerStats>();
            if (Instance == null)
            {
                GameObject go = new GameObject("PlayerStats");
                Instance = go.AddComponent<PlayerStats>();
            }
        }
        return Instance;
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private bool isRuntimeHealthPresetInstance;

    /// <summary>
    /// Ensures <see cref="playerHealthPreset"/> points to a mutable runtime clone rather than a project asset.
    /// </summary>
    public GridPreset EnsureRuntimeHealthPreset(GridPreset fallbackPreset = null)
    {
        if (playerHealthPreset == null && fallbackPreset != null)
        {
            playerHealthPreset = fallbackPreset;
            isRuntimeHealthPresetInstance = false;
        }

        if (playerHealthPreset != null && !isRuntimeHealthPresetInstance)
        {
            playerHealthPreset = Instantiate(playerHealthPreset);
            isRuntimeHealthPresetInstance = true;
        }

        return playerHealthPreset;
    }

    /// <summary>
    /// Initializes a new run using the starting attributes, health grid, and weapons of the chosen <see cref="CharacterData"/>.
    /// </summary>
    public void InitializeCharacter(CharacterData character)
    {
        if (character == null) return;

        selectedCharacter = character;

        money = character.startingGold;
        maxStamina = character.startingStamina;
        playerHealthPreset = character.healthGridPreset != null
            ? Instantiate(character.healthGridPreset)
            : null;
        isRuntimeHealthPresetInstance = playerHealthPreset != null;
        playerCurrentHp = null; // A fresh run starts at full HP across all cells.
        
        // --- CHARACTER SPRITE ---
        playerSprite = character.characterSprite; 
        
        unlockedWeapons.Clear();
        if (character.startingWeapons != null)
        {
            unlockedWeapons.AddRange(character.startingWeapons);
        }

        // Start the run with empty consumable and relic inventories.
        consumables.Clear();
        relics.Clear();

        ResetRunStats();

        Debug.Log($"Postava {character.characterName} úspešne uložená! Goldy: {money}, Zbrane: {unlockedWeapons.Count}");

        OnMoneyChanged?.Invoke();
        OnWeaponsChanged?.Invoke();
        OnConsumablesChanged?.Invoke();
        OnRelicsChanged?.Invoke();
    }

    public bool TrySpendMoney(int amount)
    {
        if (money >= amount)
        {
            money -= amount;
            OnMoneyChanged?.Invoke(); 
            return true;
        }
        return false;
    }

    public void AddMoney(int amount)
    {
        money += amount;
        OnMoneyChanged?.Invoke(); 
    }

    /// <summary>
    /// Adds a purchased or rewarded <see cref="ItemData"/> (weapon, consumable, or unique relic) to the player's inventory.
    /// </summary>
    public void AddPurchasedItem(ItemData item)
    {
        if (item == null) return;

        if (item.itemType == ItemType.Weapon)
        {
            if (item.weaponGridPreset != null)
            {
                unlockedWeapons.Add(item.weaponGridPreset);
                OnWeaponsChanged?.Invoke(); 
            }
        }
        else if (item.itemType == ItemType.Consumable)
        {
            // TryAddConsumable already invokes OnConsumablesChanged on success.
            if (item is ConsumableData consumable) TryAddConsumable(consumable);
        }
        else if (item.itemType == ItemType.Relic)
        {
            // Each relic type can only be owned once per run.
            if (HasRelicItem(item)) return;
            relics.Add(item);
            uniqueRelics.Add(item);
            OnRelicsChanged?.Invoke();
        }
    }

    /// <summary>
    /// Replaces the weapon at <paramref name="index"/> (e.g., with an upgraded runtime clone so the source asset stays intact).
    /// </summary>
    public void ReplaceWeapon(int index, GridPreset newWeapon)
    {
        if (newWeapon == null || index < 0 || index >= unlockedWeapons.Count) return;
        unlockedWeapons[index] = newWeapon;
        OnWeaponsChanged?.Invoke();
    }

    /// <summary>
    /// Returns the owned relic providing <paramref name="effect"/>, or <c>null</c> if not owned.
    /// </summary>
    public ItemData GetRelic(RelicEffect effect)
    {
        if (effect == RelicEffect.None) return null;
        return relics.Find(r => r != null && r.relicEffect == effect);
    }

    public bool HasRelic(RelicEffect effect) => GetRelic(effect) != null;

    /// <summary>
    /// Returns <c>true</c> if the player already owns an equivalent relic.
    /// </summary>
    public bool HasRelicItem(ItemData relic)
    {
        if (relic == null) return false;
        return relics.Exists(r => IsSameRelic(r, relic));
    }

    // Matches either the same asset reference or the same icon (chest relics instantiated at runtime are distinct instances).
    public static bool IsSameRelic(ItemData a, ItemData b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        return a.icon != null && a.icon == b.icon;
    }

    /// <summary>
    /// Filters out relics already owned by the player when building shop or chest pools.
    /// </summary>
    public static List<ItemData> WithoutOwnedRelics(List<ItemData> source)
    {
        var result = new List<ItemData>();
        if (source == null) return result;
        foreach (ItemData item in source)
        {
            if (item == null) continue;
            if (item.itemType == ItemType.Relic && Instance != null && Instance.HasRelicItem(item)) continue;
            result.Add(item);
        }
        return result;
    }

    // Matches either the same asset reference or the same icon (expanded/rotated weapons are runtime clones sharing the icon).
    public static bool IsSameWeapon(GridPreset a, GridPreset b)
    {
        if (a == null || b == null) return false;
        if (a == b) return true;
        return a.weaponIcon != null && a.weaponIcon == b.weaponIcon;
    }

    /// <summary>
    /// Returns <c>true</c> if the player already owns the weapon represented by <paramref name="weaponItem"/>.
    /// </summary>
    public bool HasWeaponItem(ItemData weaponItem)
    {
        if (weaponItem == null || weaponItem.itemType != ItemType.Weapon) return false;
        GridPreset preset = weaponItem.weaponGridPreset;
        if (preset == null) return false;
        return unlockedWeapons.Exists(w => IsSameWeapon(w, preset)
            || (weaponItem.icon != null && w != null && w.weaponIcon == weaponItem.icon));
    }

    /// <summary>
    /// Filters out weapons already owned by the player when building shop offerings.
    /// </summary>
    public static List<ItemData> WithoutOwnedWeapons(List<ItemData> source)
    {
        var result = new List<ItemData>();
        if (source == null) return result;
        foreach (ItemData item in source)
        {
            if (item == null) continue;
            if (Instance != null && Instance.HasWeaponItem(item)) continue;
            result.Add(item);
        }
        return result;
    }

    /// <summary>
    /// Sells the weapon at <paramref name="index"/> and refunds gold, keeping at least one weapon in the player's loadout.
    /// </summary>
    public void SellWeapon(int index, int refund)
    {
        // Always keep at least one weapon so the player is never left unarmed.
        if (index < 0 || index >= unlockedWeapons.Count || unlockedWeapons.Count <= 1) return;
        RemoveWeapon(index);
        if (refund > 0) AddMoney(refund);
    }

    // --- MODULAR RELIC MODIFIERS (aggregated across all owned relics) ---

    /// <summary>
    /// Returns maximum stamina including passive bonuses from all owned relics (clamped to at least 1).
    /// </summary>
    public int GetEffectiveMaxStamina()
    {
        int total = maxStamina;
        foreach (ItemData relic in relics)
        {
            if (relic != null) total += relic.GetMaxStaminaBonus();
        }
        return Mathf.Max(1, total);
    }

    /// <summary>
    /// Permanently modifies base maximum stamina (e.g., from a shop upgrade).
    /// </summary>
    public void AddMaxStamina(int amount)
    {
        if (amount == 0) return;
        maxStamina += amount;
        OnStaminaChanged?.Invoke();
    }

    /// <summary>
    /// Returns the total fraction of Max HP healed after winning an encounter, summed across all relics and clamped to [0, 1].
    /// </summary>
    public float GetHealAfterEncounter()
    {
        float total = 0f;
        foreach (ItemData relic in relics)
        {
            if (relic != null) total += relic.GetHealAfterEncounter();
        }
        return Mathf.Clamp01(total);
    }

    /// <summary>
    /// Returns the combined shop discount fraction for <paramref name="itemType"/> across all relics, capped at 90%.
    /// </summary>
    public float GetShopDiscount(ItemType itemType)
    {
        float totalDiscount = 0f;
        foreach (ItemData relic in relics)
        {
            if (relic != null) totalDiscount += relic.GetShopDiscountFor(itemType);
        }
        return Mathf.Clamp(totalDiscount, 0f, 0.9f);
    }

    /// <summary>
    /// Calculates the final shop price after applying relic discounts (minimum 1 gold for positive base prices).
    /// </summary>
    public int GetDiscountedPrice(int basePrice, ItemType itemType)
    {
        if (basePrice <= 0) return 0;
        float discount = GetShopDiscount(itemType);
        if (discount <= 0f) return basePrice;
        return Mathf.Max(1, Mathf.RoundToInt(basePrice * (1f - discount)));
    }

    /// <summary>
    /// Calculates the final post-combat gold reward after rolling percentage bonuses from owned relics.
    /// </summary>
    public int CalculateGoldReward(int baseGold)
    {
        if (baseGold <= 0) return 0;

        float totalBonusPercent = 0f;
        foreach (ItemData relic in relics)
        {
            if (relic == null) continue;
            relic.GetGoldBonusRange(out float minPercent, out float maxPercent);
            if (maxPercent > 0f)
            {
                totalBonusPercent += UnityEngine.Random.Range(minPercent, maxPercent);
            }
        }

        return Mathf.RoundToInt(baseGold * (1f + totalBonusPercent));
    }

    /// <summary>
    /// Returns <c>true</c> if any owned relic neutralizes the given enemy <see cref="BlockElement"/> into <see cref="BlockElement.Basic"/>.
    /// </summary>
    public bool IsEnemyElementNeutralized(BlockElement element)
    {
        if (element == BlockElement.None || element == BlockElement.Basic) return false;
        foreach (ItemData relic in relics)
        {
            if (relic != null && relic.GetNeutralizedEnemyElement() == element) return true;
        }
        return false;
    }

    public void RemoveWeapon(int index)
    {
        if (index >= 0 && index < unlockedWeapons.Count)
        {
            unlockedWeapons.RemoveAt(index); 
            OnWeaponsChanged?.Invoke();
        }
    }

    /// <summary>
    /// Attempts to add a consumable to the player's pouch; returns <c>false</c> if the inventory is full.
    /// </summary>
    public bool TryAddConsumable(ConsumableData consumable)
    {
        if (consumable == null || consumables.Count >= maxConsumables) return false;

        consumables.Add(consumable);
        uniquePotions.Add(consumable.sourceAsset != null ? consumable.sourceAsset : consumable);
        OnConsumablesChanged?.Invoke();
        return true;
    }

    // --- RUN STATISTICS ---
    // Invoked by encounter, shop, meadow, and combat systems as run events occur.

    public void RecordEncounterVisited() => encountersVisited++;
    public void RecordShopVisited() => shopsVisited++;
    public void RecordMeadowUsed() => meadowsUsed++;

    public void RecordDamageDone(int amount)
    {
        if (amount > 0) damageDone += amount;
    }

    public void RecordDamageTaken(int amount)
    {
        if (amount > 0) damageTaken += amount;
    }

    public void ResetRunStats()
    {
        encountersVisited = 0;
        shopsVisited = 0;
        meadowsUsed = 0;
        damageDone = 0;
        damageTaken = 0;
        uniquePotions.Clear();
        uniqueRelics.Clear();
    }

    // Removes a used consumable from the player's pouch and notifies UI listeners.
    public void RemoveConsumable(ConsumableData consumable)
    {
        if (consumables.Remove(consumable)) OnConsumablesChanged?.Invoke();
    }

    /// <summary>
    /// Restores all unlocked player health-grid cells to their preset maximum thickness (clamped to 1..3).
    /// </summary>
    public void HealToMax()
    {
        if (playerHealthPreset != null)
        {
            int width = playerHealthPreset.width;
            int height = playerHealthPreset.height;
            playerCurrentHp = new int[width * height];

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    CellSetup cell = playerHealthPreset.GetCell(x, y);
                    if (cell.element != BlockElement.None)
                    {
                        // Preset thickness defines the cell's Max HP (1 to 3).
                        playerCurrentHp[y * width + x] = Mathf.Clamp(cell.thickness, 1, 3);
                    }
                }
            }
        }
        else
        {
            playerCurrentHp = null;
        }
    }
}