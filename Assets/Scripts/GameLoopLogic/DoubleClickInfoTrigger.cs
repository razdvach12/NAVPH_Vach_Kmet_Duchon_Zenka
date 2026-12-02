using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Jednotný detektor dvojkliku na UI sloty (relikvie, zbrane mimo súboja, consumables mimo súboja, odmeny v truhle).
// Pri dvojkliku zobrazí popis predmetu v hráčovej bubline (PlayerInfoBubble).
public class DoubleClickInfoTrigger : MonoBehaviour, IPointerClickHandler
{
    public ItemData itemData;
    public GridPreset weaponPreset;

    [Tooltip("Ak je zapnuté, kliky na vnorené Buttony (napr. COLLECT/REMOVE) sa nepočítajú ako dvojklik")]
    public bool ignoreClicksOnButtons = false;

    private float lastClickTime = -10f;

    public void SetItem(ItemData item)
    {
        itemData = item;
        weaponPreset = null;
        lastClickTime = -10f;
    }

    public void SetWeapon(GridPreset preset)
    {
        weaponPreset = preset;
        itemData = null;
        lastClickTime = -10f;
    }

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

        // Počas mierenia upgradom (napr. výber zbrane na Bonus Weapon size) nezasahujeme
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
