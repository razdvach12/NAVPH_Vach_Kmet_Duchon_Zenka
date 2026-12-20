using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Reward categories eligible to appear inside a treasure chest.
/// </summary>
public enum ChestRewardType
{
    AddMaxHpCell,
    ChangeElementLava,
    ChangeElementIce,
    ChangeElementNature,
    ChangeElementRock,
    Relic
}

/// <summary>
/// Populates treasure-scene <see cref="ShopSlotUI"/> slots with free Max HP, elemental cell, and unowned relic rewards,
/// and optionally clears remaining slots once a single reward has been claimed.
/// </summary>
public class ChestRewardManager : MonoBehaviour
{
    public static ChestRewardManager Instance { get; private set; }

    [Header("Tvoje sloty priamo zo scény (pretiahni z Hierarchy)")]
    public List<ShopSlotUI> rewardSlots = new List<ShopSlotUI>();
    public Transform treasureSection;
    public Button leaveButton;

    [Header("Databáza odmien (HP / Element Upgrady a Relikvie)")]
    public List<ItemData> allUpgradeItems = new List<ItemData>();
    public List<ItemData> allRelicItems = new List<ItemData>();
    public List<Sprite> additionalRelicSprites = new List<Sprite>();

    [Header("Nastavenia výberu")]
    [Tooltip("Ak je zapnuté, po vybratí 1 odmeny z truhlice zmiznú zvyšné")]
    public bool singleChoiceOnly = false;

    private readonly List<ItemData> runtimeCreatedItems = new List<ItemData>();

    private void Awake()
    {
        Instance = this;
        RewardTargetingController.EnsureInstance();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        foreach (ItemData item in runtimeCreatedItems)
        {
            if (item != null) Destroy(item);
        }
        runtimeCreatedItems.Clear();
    }

    private void Start()
    {
        // Play ChestScene background music from MusicLibrary ("ChestBackground").
        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("ChestBackground");
        }

        SetupTreasureUI();
        GenerateChestRewards();
    }

    private void SetupTreasureUI()
    {
        if (rewardSlots == null) rewardSlots = new List<ShopSlotUI>();
        rewardSlots.RemoveAll(s => s == null);

        // Auto-discover ShopSlotUI components inside TreasureSection if none were assigned in the Inspector.
        if (rewardSlots.Count == 0 && treasureSection != null)
        {
            ShopSlotUI[] inTreasure = treasureSection.GetComponentsInChildren<ShopSlotUI>(true);
            foreach (ShopSlotUI s in inTreasure)
            {
                if (s != null) rewardSlots.Add(s);
            }
        }

        // Configure free-reward references and flatten Z offsets without altering X/Y position, scale, or sizeDelta.
        foreach (ShopSlotUI slot in rewardSlots)
        {
            if (slot == null) continue;
            slot.isFreeReward = true;
            slot.ResolveChildReferencesIfNeeded();
            FlattenDepth(slot.transform);
        }
    }

    // In a ScreenSpaceCamera Canvas, large negative Z offsets on prefab children push buttons behind the camera near plane,
    // preventing GraphicRaycaster hits. Zeroing local Z restores click detection without changing visual draw order.
    private static void FlattenDepth(Transform root)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            Vector3 p = t.localPosition;
            if (p.z == 0f) continue;
            p.z = 0f;
            t.localPosition = p;
        }
    }

    /// <summary>
    /// Rolls a randomized selection of upgrades and unowned relics and assigns them to the chest's reward slots.
    /// </summary>
    public void GenerateChestRewards()
    {
        if (rewardSlots == null || rewardSlots.Count == 0) return;

        List<ItemData> candidatePool = BuildRewardPool();
        if (candidatePool.Count == 0) return;

        ItemData addMaxHpItem = candidatePool.Find(i => i != null && i.itemType == ItemType.Upgrade && i.elementType == ElementType.None && i.upgradeEffect == UpgradeEffect.HealthGrid);
        List<ItemData> elementUpgrades = candidatePool.FindAll(i => i != null && i.itemType == ItemType.Upgrade && i.elementType != ElementType.None);

        List<ItemData> chosenRewards = new List<ItemData>();

        if (addMaxHpItem != null)
        {
            chosenRewards.Add(addMaxHpItem);
        }

        if (elementUpgrades.Count > 0)
        {
            ItemData randomElem = elementUpgrades[Random.Range(0, elementUpgrades.Count)];
            chosenRewards.Add(randomElem);
        }

        List<ItemData> remainingPool = new List<ItemData>(candidatePool);
        foreach (ItemData alreadyChosen in chosenRewards)
        {
            remainingPool.Remove(alreadyChosen);
        }

        while (chosenRewards.Count < rewardSlots.Count && remainingPool.Count > 0)
        {
            int idx = Random.Range(0, remainingPool.Count);
            chosenRewards.Add(remainingPool[idx]);
            remainingPool.RemoveAt(idx);
        }

        // Shuffle the selected rewards so fixed categories do not always appear in the same slot positions.
        for (int i = chosenRewards.Count - 1; i > 0; i--)
        {
            int swapIdx = Random.Range(0, i + 1);
            ItemData temp = chosenRewards[i];
            chosenRewards[i] = chosenRewards[swapIdx];
            chosenRewards[swapIdx] = temp;
        }

        for (int i = 0; i < rewardSlots.Count; i++)
        {
            if (rewardSlots[i] == null) continue;
            rewardSlots[i].isFreeReward = true;
            rewardSlots[i].SetItem(i < chosenRewards.Count ? chosenRewards[i] : null);
        }
    }

    private List<ItemData> BuildRewardPool()
    {
        List<ItemData> pool = new List<ItemData>();

        if (allUpgradeItems != null)
        {
            foreach (ItemData item in allUpgradeItems)
            {
                if (item != null && !pool.Contains(item)) pool.Add(item);
            }
        }

        if (allRelicItems != null)
        {
            foreach (ItemData item in allRelicItems)
            {
                if (item != null && !pool.Contains(item)) pool.Add(item);
            }
        }

        if (additionalRelicSprites != null)
        {
            foreach (Sprite sp in additionalRelicSprites)
            {
                if (sp == null) continue;
                bool alreadyHasSprite = pool.Exists(i => i != null && i.icon == sp);
                if (!alreadyHasSprite)
                {
                    ItemData runtimeRelic = ScriptableObject.CreateInstance<ItemData>();
                    runtimeRelic.itemName = FormatRelicName(sp.name);
                    runtimeRelic.icon = sp;
                    runtimeRelic.price = 0;
                    runtimeRelic.itemType = ItemType.Relic;
                    runtimeCreatedItems.Add(runtimeRelic);
                    pool.Add(runtimeRelic);
                }
            }
        }

        // Exclude shop-only items from chest offerings.
        pool.RemoveAll(i => i != null && i.excludeFromChest);

        // Exclude relics already owned by the player (each relic can only be owned once per run).
        return PlayerStats.WithoutOwnedRelics(pool);
    }

    private static string FormatRelicName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return "Relic";
        string cleaned = rawName.Replace("_0", "").Replace('_', ' ');
        return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(cleaned.ToLowerInvariant());
    }

    /// <summary>
    /// Clears all other chest reward slots after a claim when <see cref="singleChoiceOnly"/> is enabled.
    /// </summary>
    public void OnRewardClaimed(ShopSlotUI claimedSlot)
    {
        if (!singleChoiceOnly || rewardSlots == null) return;

        foreach (ShopSlotUI slot in rewardSlots)
        {
            if (slot != null && slot != claimedSlot)
            {
                slot.SetItem(null);
            }
        }
    }
}