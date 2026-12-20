using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Unified double-click detector for UI slots (relics, non-combat weapons/consumables, chest rewards).
/// Displays the assigned item or weapon description via <see cref="PlayerInfoBubble"/> when double-clicked.
/// </summary>
public class DoubleClickInfoTrigger : MonoBehaviour, IPointerClickHandler
{
    public ItemData itemData;
    public GridPreset weaponPreset;

    [Tooltip("Ak je zapnuté, kliky na vnorené Buttony (napr. COLLECT/REMOVE) sa nepočítajú ako dvojklik")]
    public bool ignoreClicksOnButtons = false;

    private float lastClickTime = -10f;

    /// <summary>
    /// Binds an <see cref="ItemData"/> entry for double-click inspection and clears any weapon preset.
    /// </summary>
    public void SetItem(ItemData item)
    {
        itemData = item;
        weaponPreset = null;
        lastClickTime = -10f;
    }

    /// <summary>
    /// Binds a <see cref="GridPreset"/> weapon for double-click inspection and clears any item entry.
    /// </summary>
    public void SetWeapon(GridPreset preset)
    {
        weaponPreset = preset;
        itemData = null;
        lastClickTime = -10f;
    }

    /// <summary>
    /// Clears all bound inspection data and resets the double-click timer.
    /// </summary>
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
