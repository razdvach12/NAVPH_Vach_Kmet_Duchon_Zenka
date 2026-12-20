using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// Manages shop inventory generation across Weapons, Consumables, Relics, and Upgrades tabs,
/// handling section switching, single-section rerolls, sold-out indicators, and player weapon selling.
/// </summary>
public class ShopManager : MonoBehaviour 
{
    public static ShopManager Instance;

    public enum ShopSection
    {
        Weapons,
        Consumables,
        Relics,
        Upgrades
    }

    [Header("Databáza všetkých predmetov")]
    public List<ItemData> allWeaponItems;
    public List<ItemData> allConsumableItems;
    public List<ItemData> allRelicItems; 
    public List<ItemData> allUpgradeItems; 

    [Header("UI Sloty v obchode")]
    public List<ShopSlotUI> weaponSlots;
    public List<ShopSlotUI> consumableSlots;
    public List<ShopSlotUI> relicSlots; 
    public List<ShopSlotUI> upgradeSlots; 

    [Header("Objekty sekcií (prázdne = rodič slotov danej sekcie)")]
    public GameObject weaponSectionObject;
    public GameObject consumableSectionObject;
    public GameObject relicSectionObject;
    public GameObject upgradeSectionObject;

    [Header("Texty pri vypredaní (UI)")]
    public GameObject emptyWeaponsText;
    public GameObject emptyConsumablesText;
    public GameObject emptyRelicsText;
    public GameObject emptyUpgradesText;

    // --- SECTION TAB BUTTONS ---
    [Header("Tlačidlá sekcií v menu obchodu (prázdne = nájdu sa podľa mena)")]
    public Button weaponTabButton;
    public Button consumableTabButton;
    public Button relicTabButton;
    public Button upgradeTabButton;

    [Header("Predaj zbraní (krížik pri zbrani hráča)")]
    [Tooltip("Koľko z ceny zbrane dostane hráč späť pri predaji (0.7 = 70 %)")]
    [Range(0f, 1f)] public float weaponSellRefundPercent = 0.7f;

    [Header("Reroll (znovu vygeneruje iba práve otvorenú sekciu)")]
    public Button rerollButton;
    [Tooltip("Cena za reroll v goldoch (0 = zadarmo)")]
    public int rerollCost = 0;
    [Tooltip("Maximálny počet rerollov za jednu návštevu obchodu")]
    [Min(0)] public int maxRerolls = 1;

    private int rerollsUsed = 0;

    private ShopSection currentSection = ShopSection.Weapons;
    private bool wasWeaponsEmpty;
    private bool wasConsumablesEmpty;
    private bool wasRelicsEmpty;
    private bool wasUpgradesEmpty;

    void Awake()
    {
        Instance = this;
        RewardTargetingController.EnsureInstance();
    }


    void Start()
    {
        if (PlayerStats.Instance != null) PlayerStats.Instance.RecordShopVisited();

        ResolveMissingReferences();

        // Automatically bind section tab switching to the shop menu buttons.
        // Runtime listeners fire after persistent Inspector listeners, ensuring code-driven section visibility always wins.
        if (weaponTabButton != null)
            weaponTabButton.onClick.AddListener(() => SelectSection(ShopSection.Weapons));
        if (consumableTabButton != null)
            consumableTabButton.onClick.AddListener(() => SelectSection(ShopSection.Consumables));
        if (relicTabButton != null)
            relicTabButton.onClick.AddListener(() => SelectSection(ShopSection.Relics));
        if (upgradeTabButton != null)
            upgradeTabButton.onClick.AddListener(() => SelectSection(ShopSection.Upgrades));
        if (rerollButton != null)
            rerollButton.onClick.AddListener(RerollCurrentSection);

        if (MusicManager.Instance != null) {
            MusicManager.Instance.PlayMusic("ShopBackground");
        }

        DetectInitialActiveSection();
        GenerateShopStock();
        ApplySectionVisibility();
    }

    void Update()
    {
        // Keep sold-out tab states and empty-section labels continuously synchronized.
        CheckIfSectionsAreEmpty();
    }

    // --- AUTO-DISCOVERY OF UNASSIGNED UI REFERENCES ---
    private void ResolveMissingReferences()
    {
        if (weaponSectionObject == null) weaponSectionObject = GetSectionObjectFromSlots(weaponSlots);
        if (consumableSectionObject == null) consumableSectionObject = GetSectionObjectFromSlots(consumableSlots);
        if (relicSectionObject == null) relicSectionObject = GetSectionObjectFromSlots(relicSlots);
        if (upgradeSectionObject == null) upgradeSectionObject = GetSectionObjectFromSlots(upgradeSlots);

        if (weaponTabButton == null) weaponTabButton = FindButtonByName("WeaponsButton");
        if (consumableTabButton == null) consumableTabButton = FindButtonByName("PotionsButton");
        if (relicTabButton == null) relicTabButton = FindButtonByName("RelicsButton");
        if (upgradeTabButton == null) upgradeTabButton = FindButtonByName("UpgradesButton");
        if (rerollButton == null) rerollButton = FindButtonByName("RerollButton");
    }

    private static GameObject GetSectionObjectFromSlots(List<ShopSlotUI> slots)
    {
        if (slots == null) return null;
        foreach (ShopSlotUI slot in slots)
        {
            if (slot != null && slot.transform.parent != null)
                return slot.transform.parent.gameObject;
        }
        return null;
    }

    // Finds a Button on the named object or any of its children (including inactive objects).
    private static Button FindButtonByName(string objectName)
    {
        Transform[] all = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Transform t in all)
        {
            if (t == null || t.name != objectName) continue;
            Button btn = t.GetComponentInChildren<Button>(true);
            if (btn != null) return btn;
        }
        return null;
    }

    /// <summary>
    /// Switches the visible shop tab to <paramref name="section"/>, cancelling any active upgrade targeting.
    /// </summary>
    public void SelectSection(ShopSection section)
    {
        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting)
        {
            RewardTargetingController.Instance.CancelTargeting();
        }
        currentSection = section;
        ApplySectionVisibility();
        CheckIfSectionsAreEmpty();
    }

    public void OpenWeaponsSection() => SelectSection(ShopSection.Weapons);
    public void OpenConsumablesSection() => SelectSection(ShopSection.Consumables);
    public void OpenRelicsSection() => SelectSection(ShopSection.Relics);
    public void OpenUpgradesSection() => SelectSection(ShopSection.Upgrades);

    // Activates only the currently selected shop section container.
    private void ApplySectionVisibility()
    {
        if (weaponSectionObject != null) weaponSectionObject.SetActive(currentSection == ShopSection.Weapons);
        if (consumableSectionObject != null) consumableSectionObject.SetActive(currentSection == ShopSection.Consumables);
        if (relicSectionObject != null) relicSectionObject.SetActive(currentSection == ShopSection.Relics);
        if (upgradeSectionObject != null) upgradeSectionObject.SetActive(currentSection == ShopSection.Upgrades);
    }

    private void DetectInitialActiveSection()
    {
        if (IsSectionHierarchyActive(weaponSlots))
            currentSection = ShopSection.Weapons;
        else if (IsSectionHierarchyActive(consumableSlots))
            currentSection = ShopSection.Consumables;
        else if (IsSectionHierarchyActive(relicSlots))
            currentSection = ShopSection.Relics;
        else if (IsSectionHierarchyActive(upgradeSlots))
            currentSection = ShopSection.Upgrades;
    }

    private bool IsSectionHierarchyActive(List<ShopSlotUI> slots)
    {
        if (slots == null) return false;
        foreach (ShopSlotUI slot in slots)
        {
            if (slot != null && slot.transform.parent != null && slot.transform.parent.gameObject.activeInHierarchy)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Populates all four shop sections with randomized offerings (filtering out weapons and relics already owned by the player).
    /// </summary>
    public void GenerateShopStock() 
    {
        // Exclude weapons already owned by the player from shop stock.
        FillSlotsRandomly(PlayerStats.WithoutOwnedWeapons(allWeaponItems), weaponSlots);
        FillSlotsRandomly(allConsumableItems, consumableSlots);
        FillSlotsRandomly(PlayerStats.WithoutOwnedRelics(allRelicItems), relicSlots);
        FillSlotsRandomly(allUpgradeItems, upgradeSlots);

        wasWeaponsEmpty = IsSectionEmpty(weaponSlots);
        wasConsumablesEmpty = IsSectionEmpty(consumableSlots);
        wasRelicsEmpty = IsSectionEmpty(relicSlots);
        wasUpgradesEmpty = IsSectionEmpty(upgradeSlots);

        rerollsUsed = 0;
        UpdateRerollButtonState();
        CheckIfSectionsAreEmpty();
    }

    private void UpdateRerollButtonState()
    {
        if (rerollButton != null)
            rerollButton.interactable = rerollsUsed < maxRerolls;
    }

    // --- REROLL: regenerates only the currently open section while leaving other tabs untouched ---

    /// <summary>
    /// Rerolls the items in the currently open shop section if rerolls remain and the player can afford <see cref="rerollCost"/>.
    /// </summary>
    public void RerollCurrentSection()
    {
        if (rerollsUsed >= maxRerolls)
        {
            Debug.Log("Reroll už bol v tomto obchode použitý!");
            UpdateRerollButtonState();
            return;
        }

        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting)
        {
            RewardTargetingController.Instance.CancelTargeting();
        }

        if (rerollCost > 0)
        {
            PlayerStats stats = PlayerStats.EnsureInstance();
            if (!stats.TrySpendMoney(rerollCost))
            {
                Debug.Log("Nemáš dosť goldov na reroll!");
                ApplySectionVisibility();
                CheckIfSectionsAreEmpty();
                return;
            }
        }

        rerollsUsed++;
        UpdateRerollButtonState();

        switch (currentSection)
        {
            case ShopSection.Weapons:
                RerollSlots(PlayerStats.WithoutOwnedWeapons(allWeaponItems), weaponSlots);
                wasWeaponsEmpty = IsSectionEmpty(weaponSlots);
                break;
            case ShopSection.Consumables:
                RerollSlots(allConsumableItems, consumableSlots);
                wasConsumablesEmpty = IsSectionEmpty(consumableSlots);
                break;
            case ShopSection.Relics:
                RerollSlots(PlayerStats.WithoutOwnedRelics(allRelicItems), relicSlots);
                wasRelicsEmpty = IsSectionEmpty(relicSlots);
                break;
            case ShopSection.Upgrades:
                RerollSlots(allUpgradeItems, upgradeSlots);
                wasUpgradesEmpty = IsSectionEmpty(upgradeSlots);
                break;
        }

        // Re-enforce section visibility in case the Reroll button also carries legacy Inspector tab-toggle listeners.
        ApplySectionVisibility();
        CheckIfSectionsAreEmpty();
    }

    // Prioritizes items that were not already displayed in the section before falling back to previous items if the pool is small.
    void RerollSlots(List<ItemData> sourceDatabase, List<ShopSlotUI> targetSlots)
    {
        if (targetSlots == null) return;

        if (sourceDatabase == null || sourceDatabase.Count == 0)
        {
            FillSlotsRandomly(sourceDatabase, targetSlots);
            return;
        }

        var currentItems = new HashSet<ItemData>();
        foreach (ShopSlotUI slot in targetSlots)
        {
            if (slot != null && slot.assignedItem != null) currentItems.Add(slot.assignedItem);
        }

        var freshItems = new List<ItemData>();
        var oldItems = new List<ItemData>();
        foreach (ItemData item in sourceDatabase)
        {
            if (item == null) continue;
            if (currentItems.Contains(item)) oldItems.Add(item);
            else freshItems.Add(item);
        }

        Shuffle(freshItems);
        Shuffle(oldItems);

        // Place fresh items first, appending previously shown items only if needed to fill remaining slots.
        var ordered = new List<ItemData>(freshItems);
        ordered.AddRange(oldItems);

        int index = 0;
        foreach (ShopSlotUI slot in targetSlots)
        {
            if (slot == null) continue;
            slot.SetItem(index < ordered.Count ? ordered[index] : null);
            index++;
        }

        // Shuffle final slot assignments so fresh items do not always cluster on the left.
        ShuffleSlotItems(targetSlots);
    }

    private static void ShuffleSlotItems(List<ShopSlotUI> slots)
    {
        var items = new List<ItemData>();
        var validSlots = new List<ShopSlotUI>();
        foreach (ShopSlotUI slot in slots)
        {
            if (slot == null) continue;
            validSlots.Add(slot);
            items.Add(slot.assignedItem);
        }

        Shuffle(items);
        for (int i = 0; i < validSlots.Count; i++)
        {
            validSlots[i].SetItem(items[i]);
        }
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    void FillSlotsRandomly(List<ItemData> sourceDatabase, List<ShopSlotUI> targetSlots) 
    {
        if (targetSlots == null) return;

        if (sourceDatabase == null || sourceDatabase.Count == 0) 
        {
            foreach(var slot in targetSlots) if (slot != null) slot.SetItem(null);
            return;
        }

        List<ItemData> availableItems = new List<ItemData>(sourceDatabase);
        availableItems.RemoveAll(item => item == null);

        foreach (ShopSlotUI slot in targetSlots) 
        {
            if (slot == null) continue;

            if (availableItems.Count > 0) 
            {
                int randomIndex = Random.Range(0, availableItems.Count);
                ItemData chosenItem = availableItems[randomIndex];
                slot.SetItem(chosenItem);
                availableItems.RemoveAt(randomIndex);
            } 
            else 
            {
                slot.SetItem(null);
            }
        }
    }

    // --- SELLING PLAYER WEAPONS ---

    /// <summary>
    /// Finds the catalog shop <see cref="ItemData"/> corresponding to <paramref name="weapon"/> (matching upgraded runtime copies via icon).
    /// </summary>
    public ItemData FindWeaponItem(GridPreset weapon)
    {
        if (weapon == null || allWeaponItems == null) return null;
        foreach (ItemData item in allWeaponItems)
        {
            if (item == null || item.itemType != ItemType.Weapon) continue;
            if (PlayerStats.IsSameWeapon(item.weaponGridPreset, weapon)) return item;
            if (item.icon != null && item.icon == weapon.weaponIcon) return item;
        }
        return null;
    }

    /// <summary>
    /// Calculates the gold refund when selling <paramref name="weapon"/> (defaults to 70% of base shop price; 0 if not in catalog).
    /// </summary>
    public int GetWeaponSellPrice(GridPreset weapon)
    {
        ItemData item = FindWeaponItem(weapon);
        if (item == null || item.price <= 0) return 0;
        return Mathf.RoundToInt(item.price * weaponSellRefundPercent);
    }

    /// <summary>
    /// Sells the player's weapon at <paramref name="index"/> and refunds gold, keeping at least one weapon equipped.
    /// </summary>
    public void SellPlayerWeapon(int index)
    {
        PlayerStats stats = PlayerStats.Instance;
        if (stats == null || index < 0 || index >= stats.unlockedWeapons.Count) return;
        // Prevent selling the player's last remaining weapon.
        if (stats.unlockedWeapons.Count <= 1)
        {
            Debug.Log("Poslednú zbraň nemôžeš predať.");
            return;
        }

        GridPreset weapon = stats.unlockedWeapons[index];
        int refund = GetWeaponSellPrice(weapon);
        stats.SellWeapon(index, refund);
        Debug.Log($"Predaná zbraň {(weapon != null ? weapon.name : "?")} za {refund} goldov.");
    }

    // --- SOLD-OUT DETECTION & TAB INTERACTABILITY ---
    public void CheckIfSectionsAreEmpty()
    {
        // 1. Weapons section
        bool weaponsEmpty = IsSectionEmpty(weaponSlots);
        if (!wasWeaponsEmpty && weaponsEmpty)
            currentSection = ShopSection.Weapons;
        wasWeaponsEmpty = weaponsEmpty;

        if (weaponTabButton != null) 
            weaponTabButton.interactable = !weaponsEmpty; // Disable tab button when sold out.

        // 2. Consumables section
        bool consumablesEmpty = IsSectionEmpty(consumableSlots);
        if (!wasConsumablesEmpty && consumablesEmpty)
            currentSection = ShopSection.Consumables;
        wasConsumablesEmpty = consumablesEmpty;

        if (consumableTabButton != null) 
            consumableTabButton.interactable = !consumablesEmpty;

        // 3. Relics section
        bool relicsEmpty = IsSectionEmpty(relicSlots);
        if (!wasRelicsEmpty && relicsEmpty)
            currentSection = ShopSection.Relics;
        wasRelicsEmpty = relicsEmpty;

        if (relicTabButton != null) 
            relicTabButton.interactable = !relicsEmpty;

        // 4. Upgrades section
        bool upgradesEmpty = IsSectionEmpty(upgradeSlots);
        if (!wasUpgradesEmpty && upgradesEmpty)
            currentSection = ShopSection.Upgrades;
        wasUpgradesEmpty = upgradesEmpty;

        if (upgradeTabButton != null)
            upgradeTabButton.interactable = !upgradesEmpty;

        // Hide all sold-out banners first.
        if (emptyWeaponsText != null) 
            emptyWeaponsText.SetActive(false);
        if (emptyConsumablesText != null) 
            emptyConsumablesText.SetActive(false);
        if (emptyRelicsText != null) 
            emptyRelicsText.SetActive(false);
        if (emptyUpgradesText != null)
            emptyUpgradesText.SetActive(false);

        // Show the sold-out banner only for the currently open section if it is empty.
        if (currentSection == ShopSection.Weapons && weaponsEmpty && emptyWeaponsText != null)
            emptyWeaponsText.SetActive(true);
        else if (currentSection == ShopSection.Consumables && consumablesEmpty && emptyConsumablesText != null)
            emptyConsumablesText.SetActive(true);
        else if (currentSection == ShopSection.Relics && relicsEmpty && emptyRelicsText != null)
            emptyRelicsText.SetActive(true);
        else if (currentSection == ShopSection.Upgrades && upgradesEmpty && emptyUpgradesText != null)
            emptyUpgradesText.SetActive(true);
    }

    private bool IsSectionEmpty(List<ShopSlotUI> slots)
    {
        if (slots == null || slots.Count == 0) return true;
        
        foreach (ShopSlotUI slot in slots)
        {
            // A section still has stock if at least one slot holds an unpurchased item (purchased non-repeatable slots clear assignedItem to null).
            if (slot != null && slot.assignedItem != null) 
            {
                return false; 
            }
        }
        return true; 
    }
}
