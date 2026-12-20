using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Speech bubble near the player portrait in <c>UpperPart</c> (shared across Encounter, Meadow, Chest, Shop, and Tutorial).
/// Displays the name and description from an <see cref="ItemData"/> preset when double-clicking a weapon, consumable,
/// relic, chest reward, stamina slot, or elemental HP cell (both player and enemy).
/// </summary>
public class PlayerInfoBubble : MonoBehaviour
{
    public static PlayerInfoBubble Instance { get; private set; }

    [Header("UI Odkazy (v UpperPart)")]
    [Tooltip("Vizuálny objekt bubliny (zapína/vypína sa pri zobrazení). Predvolene je skrytý.")]
    public GameObject bubbleRoot;
    [Tooltip("TMP text vo vnútri bubliny")]
    public TMP_Text descriptionText;

    [Header("Časovanie (nastaviteľné v Inspectore)")]
    [Tooltip("Po koľkých sekundách sa bublina automaticky skryje (0 = neskrýva sa automaticky)")]
    [Min(0f)] public float displayDuration = 5f;

    [Tooltip("Maximálny čas medzi dvoma klikmi (v sekundách), aby sa brali ako dvojklik")]
    [Range(0.1f, 0.8f)] public float doubleClickMaxDelay = 0.3f;

    [Tooltip("Čas čakania pri okamžitých consumables (Smoke Bomb, Mystic Powder), či príde druhý klik")]
    [Range(0.05f, 0.5f)] public float instantConsumableDelay = 0.22f;

    [Tooltip("Zavrieť bublinu po kliknutí mimo")]
    public bool hideOnClickOutside = true;

    [Header("Informačné presety (ItemData) - priradené priamo v UpperPart prefabe pre build")]
    [Tooltip("Informačné ItemData presety pre 5 typov HP políčok (Basic, Lava, Ice, Nature, Rock)")]
    public List<ItemData> elementInfoItems = new List<ItemData>();

    [Tooltip("ItemData presety zbraní (prepojené cez weaponGridPreset)")]
    public List<ItemData> weaponInfoItems = new List<ItemData>();

    public static float DoubleClickDelay => Instance != null ? Instance.doubleClickMaxDelay : 0.3f;
    public static float InstantConsumableDelay => Instance != null ? Instance.instantConsumableDelay : 0.22f;

    private readonly Dictionary<BlockElement, ItemData> elementLookup = new Dictionary<BlockElement, ItemData>();
    private ItemData staminaInfo; // Info preset with ElementType.Stamina (shown on stamina double-click).
    private readonly Dictionary<GridPreset, ItemData> weaponByPreset = new Dictionary<GridPreset, ItemData>();
    private readonly Dictionary<string, ItemData> weaponByName = new Dictionary<string, ItemData>();

    private float hideAtTime = -1f;
    private int shownFrame = -1;

    // Double-click detection state for 2D HP cells (both player and enemy grids).
    private GridSlot lastClickedSlot;
    private float lastGridClickTime = -10f;
    private WeaponTargetingController weaponTargeting;
    private bool searchedWeaponTargeting;
    private readonly List<RaycastResult> uiRaycastResults = new List<RaycastResult>();

    private void Awake()
    {
        Instance = this;
        ResolveVisualReferences();
        BuildLookupTables();

        if (bubbleRoot != null)
        {
            bubbleRoot.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void ResolveVisualReferences()
    {
        if (bubbleRoot == null)
        {
            Transform visual = transform.Find("BubbleVisual");
            bubbleRoot = visual != null ? visual.gameObject : gameObject;
        }

        if (descriptionText == null && bubbleRoot != null)
        {
            descriptionText = bubbleRoot.GetComponentInChildren<TMP_Text>(true);
        }

        // Ensure the speech bubble never blocks clicks or hover events underneath it.
        if (bubbleRoot != null)
        {
            foreach (Graphic g in bubbleRoot.GetComponentsInChildren<Graphic>(true))
            {
                g.raycastTarget = false;
            }
        }
    }

    private void BuildLookupTables()
    {
        elementLookup.Clear();
        weaponByPreset.Clear();
        weaponByName.Clear();
        staminaInfo = null;

        if (elementInfoItems != null)
        {
            foreach (ItemData item in elementInfoItems)
            {
                if (item == null) continue;
                if (item.elementType == ElementType.Stamina) // Stamina is not a grid-cell element.
                {
                    staminaInfo = item;
                    continue;
                }
                BlockElement element = ToBlockElement(item.elementType);
                elementLookup[element] = item;
            }
        }

        if (weaponInfoItems != null)
        {
            foreach (ItemData item in weaponInfoItems)
            {
                RegisterWeaponInfo(item);
            }
        }
    }

    private void RegisterWeaponInfo(ItemData item)
    {
        if (item == null || item.weaponGridPreset == null) return;

        weaponByPreset[item.weaponGridPreset] = item;

        string normalized = NormalizePresetName(item.weaponGridPreset.name);
        if (!string.IsNullOrEmpty(normalized))
        {
            weaponByName[normalized] = item;
        }
    }

    private static BlockElement ToBlockElement(ElementType elementType)
    {
        switch (elementType)
        {
            case ElementType.Lava: return BlockElement.Lava;
            case ElementType.Ice: return BlockElement.Ice;
            case ElementType.Nature: return BlockElement.Nature;
            case ElementType.Rock: return BlockElement.Rock;
            default: return BlockElement.Basic;
        }
    }

    private static string NormalizePresetName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return "";
        return rawName.Replace("(Clone)", "").Trim().ToLowerInvariant();
    }

    private static PlayerInfoBubble EnsureInstance()
    {
        if (Instance != null) return Instance;
        Instance = FindAnyObjectByType<PlayerInfoBubble>(FindObjectsInactive.Include);
        return Instance;
    }

    /// <summary>
    /// Displays the speech bubble with the name and description of the given <see cref="ItemData"/>.
    /// </summary>
    public static bool ShowItem(ItemData item)
    {
        if (item == null) return false;
        PlayerInfoBubble bubble = EnsureInstance();
        if (bubble == null) return false;
        return bubble.ShowInternal(item);
    }

    /// <summary>
    /// Displays the speech bubble for the weapon matching the given <see cref="GridPreset"/>.
    /// </summary>
    public static bool ShowWeapon(GridPreset weaponPreset)
    {
        if (weaponPreset == null) return false;
        PlayerInfoBubble bubble = EnsureInstance();
        if (bubble == null) return false;

        ItemData info = bubble.FindWeaponInfo(weaponPreset);
        if (info == null) return false;
        return bubble.ShowInternal(info);
    }

    /// <summary>
    /// Displays the speech bubble explaining the specified grid-cell <see cref="BlockElement"/>.
    /// </summary>
    public static bool ShowElement(BlockElement element)
    {
        if (element == BlockElement.None) return false;
        PlayerInfoBubble bubble = EnsureInstance();
        if (bubble == null) return false;

        ItemData info = bubble.FindElementInfo(element);
        if (info == null) return false;
        return bubble.ShowInternal(info);
    }

    /// <summary>
    /// Displays the speech bubble explaining the stamina mechanic.
    /// </summary>
    public static bool ShowStamina()
    {
        PlayerInfoBubble bubble = EnsureInstance();
        if (bubble == null) return false;

        ItemData info = bubble.FindStaminaInfo();
        if (info == null) return false;
        return bubble.ShowInternal(info);
    }

    /// <summary>
    /// Hides the speech bubble if an instance is currently active.
    /// </summary>
    public static void Hide()
    {
        if (Instance != null) Instance.HideInternal();
    }

    private bool ShowInternal(ItemData item)
    {
        ResolveVisualReferences();
        if (bubbleRoot == null || descriptionText == null || item == null) return false;

        string formatted = BuildText(item);
        if (string.IsNullOrEmpty(formatted)) return false;

        descriptionText.text = formatted;
        bubbleRoot.SetActive(true);

        BubblePop pop = bubbleRoot.GetComponent<BubblePop>();
        if (pop == null) pop = bubbleRoot.AddComponent<BubblePop>();
        pop.Pop();

        shownFrame = Time.frameCount;
        hideAtTime = displayDuration > 0f ? Time.unscaledTime + displayDuration : float.PositiveInfinity;
        return true;
    }

    private void HideInternal()
    {
        hideAtTime = -1f;
        if (bubbleRoot != null && bubbleRoot.activeSelf)
        {
            bubbleRoot.SetActive(false);
        }
    }

    private static string BuildText(ItemData item)
    {
        string itemName = item.itemName != null ? item.itemName.Trim() : "";
        string description = item.description != null ? item.description.Trim() : "";

        if (description.Length == 0) return itemName;
        if (itemName.Length == 0) return description;
        return $"{itemName}: {description}";
    }

    private ItemData FindWeaponInfo(GridPreset preset)
    {
        if (preset == null) return null;
        if (weaponByPreset.Count == 0 && weaponInfoItems != null && weaponInfoItems.Count > 0)
        {
            BuildLookupTables();
        }

        if (weaponByPreset.TryGetValue(preset, out ItemData exact)) return exact;

        string normalized = NormalizePresetName(preset.name);
        if (!string.IsNullOrEmpty(normalized) && weaponByName.TryGetValue(normalized, out ItemData byName))
        {
            return byName;
        }

#if UNITY_EDITOR
        // Editor fallback in case a newly created weapon preset has not been added to UpperPart yet.
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Presets" });
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            ItemData candidate = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (candidate == null || candidate.weaponGridPreset == null) continue;
            if (candidate.weaponGridPreset == preset || NormalizePresetName(candidate.weaponGridPreset.name) == normalized)
            {
                RegisterWeaponInfo(candidate);
                return candidate;
            }
        }
#endif
        return null;
    }

    private ItemData FindStaminaInfo()
    {
        if (staminaInfo == null && elementInfoItems != null && elementInfoItems.Count > 0)
        {
            BuildLookupTables();
        }
        if (staminaInfo != null) return staminaInfo;

#if UNITY_EDITOR
        // Editor fallback in case the Stamina info asset has not been added to UpperPart yet.
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Presets/Info" });
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            ItemData candidate = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (candidate != null && candidate.itemType == ItemType.Info && candidate.elementType == ElementType.Stamina)
            {
                staminaInfo = candidate;
                return candidate;
            }
        }
#endif
        return null;
    }

    private ItemData FindElementInfo(BlockElement element)
    {
        if (elementLookup.Count == 0 && elementInfoItems != null && elementInfoItems.Count > 0)
        {
            BuildLookupTables();
        }

        if (elementLookup.TryGetValue(element, out ItemData found)) return found;

#if UNITY_EDITOR
        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Presets/Info" });
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            ItemData candidate = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (candidate == null || candidate.itemType != ItemType.Info || candidate.elementType == ElementType.Stamina) continue;
            BlockElement mapped = ToBlockElement(candidate.elementType);
            elementLookup[mapped] = candidate;
            if (mapped == element) return candidate;
        }
#endif
        return null;
    }

    private void Update()
    {
        CheckGridDoubleClick();
    }

    private void LateUpdate()
    {
        if (bubbleRoot == null || !bubbleRoot.activeSelf) return;

        if (displayDuration > 0f && Time.unscaledTime >= hideAtTime)
        {
            HideInternal();
            return;
        }

        if (hideOnClickOutside && Time.frameCount != shownFrame && Mouse.current != null)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)
            {
                HideInternal();
            }
        }
    }

    // Double-clicking any player or enemy HP cell displays the description of its element.
    private void CheckGridDoubleClick()
    {
        if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;

        // Defer clicks exclusively to RewardTargetingController while placing an upgrade in Shop or Chest.
        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting)
        {
            lastClickedSlot = null;
            return;
        }

        // Defer clicks to WeaponTargetingController while aiming a weapon or targeted consumable in combat.
        if (!searchedWeaponTargeting)
        {
            weaponTargeting = FindAnyObjectByType<WeaponTargetingController>();
            searchedWeaponTargeting = true;
        }
        if (weaponTargeting != null && weaponTargeting.selectedWeapon != null)
        {
            lastClickedSlot = null;
            return;
        }

        Camera cam = Camera.main;
        if (cam == null) return;

        Vector2 screenPos = Mouse.current.position.ReadValue();
        if (IsPointerOverBlockingUI(screenPos))
        {
            lastClickedSlot = null;
            return;
        }

        Vector2 worldPos = cam.ScreenToWorldPoint(screenPos);

        // Stamina slots have their colliders disabled, so hit-test against their sprite bounds directly.
        if (IsOverStamina(worldPos))
        {
            lastClickedSlot = null;
            float clickTime = Time.unscaledTime;
            if ((clickTime - lastStaminaClickTime) <= doubleClickMaxDelay)
            {
                lastStaminaClickTime = -10f;
                ShowStamina();
            }
            else
            {
                lastStaminaClickTime = clickTime;
            }
            return;
        }
        lastStaminaClickTime = -10f;

        RaycastHit2D hit = Physics2D.Raycast(worldPos, Vector2.zero);
        GridSlot slot = hit.collider != null ? hit.collider.GetComponentInParent<GridSlot>() : null;

        if (slot == null || slot.parentGrid == null || slot.parentGrid.gameObject.name == "WeaponGrid"
            || slot.currentBlock == null || slot.currentBlock.element == BlockElement.None)
        {
            lastClickedSlot = null;
            return;
        }

        float now = Time.unscaledTime;
        if (slot == lastClickedSlot && (now - lastGridClickTime) <= doubleClickMaxDelay)
        {
            lastClickedSlot = null;
            lastGridClickTime = -10f;
            ShowElement(slot.currentBlock.element);
        }
        else
        {
            lastClickedSlot = slot;
            lastGridClickTime = now;
        }
    }

    private float lastStaminaClickTime = -10f;

    // Checks whether a world-space point overlaps any visible stamina slot sprite.
    private static bool IsOverStamina(Vector2 worldPos)
    {
        Transform container = TurnManager.FindStaminaContainer();
        if (container == null || !container.gameObject.activeInHierarchy) return false;

        foreach (SpriteRenderer sr in container.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!sr.enabled) continue;
            Bounds b = sr.bounds;
            if (worldPos.x >= b.min.x && worldPos.x <= b.max.x && worldPos.y >= b.min.y && worldPos.y <= b.max.y)
            {
                return true;
            }
        }
        return false;
    }

    // Checks whether the cursor is over an interactive UI control or modal popup so button clicks do not bleed through to the grid.
    private bool IsPointerOverBlockingUI(Vector2 screenPos)
    {
        EventSystem es = EventSystem.current;
        if (es == null) return false;

        PointerEventData ped = new PointerEventData(es) { position = screenPos };
        uiRaycastResults.Clear();
        es.RaycastAll(ped, uiRaycastResults);

        for (int i = 0; i < uiRaycastResults.Count; i++)
        {
            GameObject go = uiRaycastResults[i].gameObject;
            if (go == null) continue;

            if (go.GetComponentInParent<Selectable>() != null
                || go.GetComponentInParent<DoubleClickInfoTrigger>() != null
                || go.GetComponentInParent<WeaponButtonUI>() != null
                || go.GetComponentInParent<ConsumableButtonUI>() != null
                || go.GetComponentInParent<ShopSlotUI>() != null
                || go.GetComponentInParent<VictoryRewardUI>() != null
                || go.GetComponentInParent<DefeatPopupUI>() != null)
            {
                return true;
            }
        }
        return false;
    }

#if UNITY_EDITOR
    [ContextMenu("Auto-Fill Weapon & Element Info")]
    public void AutoFillInfoPresets()
    {
        elementInfoItems.Clear();
        weaponInfoItems.Clear();

        string[] guids = UnityEditor.AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Presets" });
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            ItemData item = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null) continue;

            if (item.itemType == ItemType.Info)
            {
                elementInfoItems.Add(item);
            }
            else if (item.itemType == ItemType.Weapon && item.weaponGridPreset != null)
            {
                weaponInfoItems.Add(item);
            }
        }

        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"PlayerInfoBubble: načítaných {elementInfoItems.Count} elementov a {weaponInfoItems.Count} zbraní.");
    }
#endif
}
