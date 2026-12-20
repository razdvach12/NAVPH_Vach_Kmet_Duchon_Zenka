using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Static controller for the merchant's speech bubble (<c>ItemDesctiptionTextBubble</c>) in <c>ShopScene</c>.
/// Displays truncated item descriptions while hovering over a <see cref="ShopSlotUI"/> and yields priority to temporary custom dialogue (such as <see cref="MerchantTaunt"/>).
/// Safely no-ops in scenes where the bubble is absent (e.g., <c>ChestScene</c>).
/// </summary>
public static class ItemDescriptionBubble
{
    public const int MaxLength = 125;

    // Supported scene object names (including legacy prefab typos).
    private static readonly string[] BubbleNames = { "ItemDesctiptionTextBubble", "ItemDescriptionTextBubble" };
    private static readonly string[] TextNames = { "DescrioptionText", "DescriptionText" };

    private static GameObject bubble;
    private static TMP_Text text;
    private static ShopSlotUI shownFor;

    // While true, custom merchant speech (taunts) prevents hover descriptions from overwriting the bubble.
    private static bool customLocked;

    public static GameObject BubbleObject => Resolve() ? bubble : null;

    /// <summary>
    /// Shows the hovered shop slot's item description inside the merchant's speech bubble.
    /// </summary>
    public static void Show(ShopSlotUI slot)
    {
        if (slot == null || slot.assignedItem == null || !Resolve()) return;

        shownFor = slot;
        if (customLocked) return; // Defer hover description until the merchant finishes speaking.

        text.text = Limit(BuildText(slot.assignedItem));
        bubble.SetActive(true);
        Pop();
    }

    private static void Pop()
    {
        BubblePop pop = bubble.GetComponent<BubblePop>();
        if (pop == null) pop = bubble.AddComponent<BubblePop>();
        pop.Pop();
    }

    /// <summary>
    /// Hides the bubble unconditionally when <paramref name="slot"/> is <c>null</c>, or only if <paramref name="slot"/> currently owns it.
    /// </summary>
    public static void Hide(ShopSlotUI slot = null)
    {
        if (slot != null && slot != shownFor) return;
        shownFor = null;
        if (customLocked) return; // Let any active custom taunt finish playing out.
        if (Resolve()) bubble.SetActive(false);
    }

    /// <summary>
    /// Displays an untruncated custom merchant line (such as a taunt), locking out hover descriptions until <see cref="EndCustom"/> is called.
    /// </summary>
    public static bool ShowCustom(string message)
    {
        if (!Resolve()) return false;
        customLocked = true;
        text.text = message;
        bubble.SetActive(true);
        Pop();
        return true;
    }

    /// <summary>
    /// Ends custom merchant speech, restoring the hovered item's description if the cursor is still over a slot or hiding the bubble otherwise.
    /// </summary>
    public static void EndCustom()
    {
        customLocked = false;
        if (!Resolve()) return;

        if (shownFor != null && shownFor.isActiveAndEnabled && shownFor.assignedItem != null) Show(shownFor);
        else
        {
            shownFor = null;
            bubble.SetActive(false);
        }
    }

    // Prefixes weapons, consumables, and relics with their item name ("Name: ..."), while upgrades show description text only.
    private static string BuildText(ItemData item)
    {
        string itemName = item.itemName != null ? item.itemName.Trim() : "";
        string description = item.description != null ? item.description.Trim() : "";

        if (description.Length == 0) return itemName;
        if (item.itemType == ItemType.Upgrade || itemName.Length == 0) return description;
        return $"{itemName}: {description}";
    }

    public static string Limit(string value)
    {
        value = value.Trim();
        if (value.Length <= MaxLength) return value;
        return value.Substring(0, MaxLength - 3).TrimEnd() + "...";
    }

    // Locates and caches the speech bubble in the active scene (including inactive objects), re-resolving automatically after scene loads.
    private static bool Resolve()
    {
        if (bubble != null && text != null) return true;

        bubble = null;
        text = null;
        customLocked = false; // Clear stale custom speech locks left over from a previous scene.
        foreach (RectTransform rect in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include))
        {
            if (System.Array.IndexOf(BubbleNames, rect.name) < 0) continue;
            bubble = rect.gameObject;
            break;
        }
        if (bubble == null) return false;

        TMP_Text[] texts = bubble.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text t in texts)
        {
            if (System.Array.IndexOf(TextNames, t.name) >= 0 || (t.transform.parent != null && System.Array.IndexOf(TextNames, t.transform.parent.name) >= 0))
            {
                text = t;
                break;
            }
        }
        if (text == null && texts.Length > 0) text = texts[0];
        if (text == null)
        {
            bubble = null;
            return false;
        }

        // Disable raycast targets on the bubble so it never steals hover events from shop slots underneath and causes flicker.
        foreach (Graphic g in bubble.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        return true;
    }
}
