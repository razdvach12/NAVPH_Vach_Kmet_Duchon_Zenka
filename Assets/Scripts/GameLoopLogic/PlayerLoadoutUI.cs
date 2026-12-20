using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Manages world-space weapon and consumable slots in the player's combat section,
// including number-key (1-4) weapon hotkeys.
public class PlayerLoadoutUI : MonoBehaviour
{
    [Header("Weapon slots (top to bottom)")]
    [SerializeField] private List<WeaponButtonUI> weaponSlots = new List<WeaponButtonUI>();

    [Header("Consumable slots (left to right)")]
    [SerializeField] private List<SpriteRenderer> consumableSlots = new List<SpriteRenderer>();

    private void Start()
    {
        // Populate weapon slots from PlayerStats when coming from character selection;
        // otherwise keep whatever test presets are assigned in the scene.
        if (PlayerStats.Instance != null)
        {
            FillWeaponSlots(PlayerStats.Instance.unlockedWeapons);
        }
        RefreshWeaponIcons();

        // Clear placeholder consumable sprites on startup.
        foreach (SpriteRenderer slot in consumableSlots)
        {
            if (slot != null) slot.sprite = null;
        }
    }

    // Number keys 1-4 select the corresponding weapon slot.
    private void Update()
    {
        if (Keyboard.current == null || PauseMenu.IsPaused) return;

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectWeaponSlot(0);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectWeaponSlot(1);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectWeaponSlot(2);
        else if (Keyboard.current.digit4Key.wasPressedThisFrame) SelectWeaponSlot(3);
    }

    private void SelectWeaponSlot(int index)
    {
        if (index < 0 || index >= weaponSlots.Count || weaponSlots[index] == null) return;
        weaponSlots[index].SelectThisWeapon();
    }

    // Assigns the provided list of weapon presets into the available weapon slots.
    public void FillWeaponSlots(List<GridPreset> weapons)
    {
        for (int i = 0; i < weaponSlots.Count; i++)
        {
            if (weaponSlots[i] == null) continue;
            weaponSlots[i].weaponPreset = (weapons != null && i < weapons.Count) ? weapons[i] : null;
        }
    }

    // Syncs each slot's SpriteRenderer with its assigned weapon preset icon.
    private void RefreshWeaponIcons()
    {
        foreach (WeaponButtonUI slot in weaponSlots)
        {
            if (slot == null) continue;

            SpriteRenderer icon = slot.GetComponent<SpriteRenderer>();
            if (icon != null) icon.sprite = slot.weaponPreset != null ? slot.weaponPreset.weaponIcon : null;
        }
    }
}
