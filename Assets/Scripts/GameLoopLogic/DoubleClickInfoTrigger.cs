using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Unified double-click detector for UI slots (relics, non-combat weapons/consumables, chest rewards).
// Displays the assigned item or weapon description via PlayerInfoBubble when double-clicked.
public class DoubleClickInfoTrigger : MonoBehaviour, IPointerClickHandler
{
    public ItemData itemData;
    public GridPreset weaponPreset;

    [Tooltip("If on, clicks on nested Buttons (e.g. COLLECT/REMOVE) don't count as a double click.")]
    public bool ignoreClicksOnButtons = false;

    private float lastClickTime = -10f;

    // Binds an ItemData entry for double-click inspection and clears any weapon preset.
    public void SetItem(ItemData item)
    {
        itemData = item;
        weaponPreset = null;
        lastClickTime = -10f;
    }

    // Binds a GridPreset weapon for double-click inspection and clears any item entry.
    public void SetWeapon(GridPreset preset)
    {
        weaponPreset = preset;
        itemData = null;
        lastClickTime = -10f;
    }

    // Clears all bound inspection data and resets the double-click timer.
    public void Clear()
    {
        itemData = null;
        weaponPreset = null;
        lastClickTime = -10f;
    }

    private void OnDisable()
    {
        lastClickTime = -10f;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
        if (itemData == null && weaponPreset == null) return;

        // Suppress inspection clicks while an upgrade targeting mode (e.g. Bonus Weapon Size) is active.
        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting) return;

        if (ignoreClicksOnButtons && ClickedInsideButton(eventData))
        {
            lastClickTime = -10f;
            return;
        }

        float now = Time.unscaledTime;
        if ((now - lastClickTime) <= PlayerInfoBubble.DoubleClickDelay)
        {
            lastClickTime = -10f;
            if (itemData != null) PlayerInfoBubble.ShowItem(itemData);
            else if (weaponPreset != null) PlayerInfoBubble.ShowWeapon(weaponPreset);
        }
        else
        {
            lastClickTime = now;
        }
    }

    private bool ClickedInsideButton(PointerEventData eventData)
    {
        GameObject hit = eventData.pointerCurrentRaycast.gameObject;
        if (hit == null) return false;

        Button btn = hit.GetComponentInParent<Button>();
        return btn != null && btn.gameObject != gameObject;
    }
}
