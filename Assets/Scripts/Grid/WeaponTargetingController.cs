using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Handles mouse targeting, 90-degree clockwise rotation, grid hover previews, and execution for selected weapons
/// and shaped consumables (such as Health Potions, Restorative Flowers, and Bombs) during combat.
/// </summary>
public class WeaponTargetingController : MonoBehaviour
{
    [Header("Currently Selected Weapon")]
    public GridPreset selectedWeapon;

    [Header("Ťahy a stamina (voliteľné)")]
    public TurnManager turnManager;

    private GridSlot lastHoveredSlot;

    // Temporary rotated runtime clone of the selected footprint (keeps the source asset unmodified).
    private GridPreset rotatedWeapon;

    // Non-null while aiming a shaped consumable (healing consumables target the player grid; offensive ones target enemies).
    private ConsumableButtonUI pendingConsumable;

    // Player health grid currently pulsing current-to-Max HP while aiming a healing consumable.
    private GridManager pulsedPlayerGrid;

    // Unrotated original weapon preset used to identify which WeaponButtonUI icon should stay highlighted.
    private GridPreset selectedOriginalWeapon;

    // Weapon preset whose UI button should show an active selection outline (null when no weapon or a consumable is selected).
    public GridPreset HighlightedWeapon =>
        selectedWeapon != null && pendingConsumable == null ? selectedOriginalWeapon : null;

    // Healing consumables target the player's own grid; other shaped consumables (e.g., Bomb) target the enemy board.
    private bool IsHealSelected => pendingConsumable != null && pendingConsumable.consumable != null
        && pendingConsumable.consumable.consumableEffect == ConsumableEffect.HealPlayer;

    /// <summary>
    /// Begins grid targeting for a shaped consumable (e.g., Health Potion, Restorative Flower, or Bomb) using its rolled footprint.
    /// </summary>
    public void SelectConsumable(GridPreset shape, ConsumableButtonUI source)
    {
        SetHealPulse(false);
        ClearLastPreview();
        DiscardRotatedWeapon();
        lastHoveredSlot = null;

        selectedWeapon = shape;
        pendingConsumable = source;

        // Pulse current-to-Max HP across the player's grid while aiming a healing consumable.
        if (IsHealSelected)
        {
            SetHealPulse(true);
        }
    }

    /// <summary>
    /// Selects <paramref name="weaponPreset"/> for combat targeting if it is the player's turn and sufficient stamina is available.
    /// </summary>
    public void SelectWeapon(GridPreset weaponPreset)
    {
        SetHealPulse(false);
        ClearLastPreview();
        DiscardRotatedWeapon();
        pendingConsumable = null;

        if (turnManager != null && !turnManager.HasStaminaFor(weaponPreset))
        {
            Debug.Log("Nedá sa útočiť - nie je tvoj ťah alebo nemáš dosť staminy.");
            selectedWeapon = null;
            return;
        }

        selectedWeapon = weaponPreset;
        selectedOriginalWeapon = weaponPreset;
    }

    // True while a weapon or shaped consumable is selected (ESC cancels selection before opening PauseMenu).
    public bool HasSelection => selectedWeapon != null;

    private void OnDisable()
    {
        SetHealPulse(false);
    }

    /// <summary>
    /// Deselects any active weapon or consumable, stops HP pulsing, and clears grid hover previews.
    /// </summary>
    public void CancelSelection()
    {
        SetHealPulse(false);
        ClearLastPreview();
        DiscardRotatedWeapon();
        selectedWeapon = null;
        pendingConsumable = null;
        lastHoveredSlot = null;
    }

    private void SetHealPulse(bool active)
    {
        if (!active)
        {
            if (pulsedPlayerGrid != null)
            {
                pulsedPlayerGrid.SetMaxHpUpgradePulse(false);
                pulsedPlayerGrid = null;
            }
            return;
        }

        GridManager playerGrid = ResolvePlayerHealthGrid();
        if (pulsedPlayerGrid != null && pulsedPlayerGrid != playerGrid)
        {
            pulsedPlayerGrid.SetMaxHpUpgradePulse(false);
        }

        pulsedPlayerGrid = playerGrid;
        if (pulsedPlayerGrid != null)
        {
            pulsedPlayerGrid.SetMaxHpUpgradePulse(true);
        }
    }

    private GridManager ResolvePlayerHealthGrid()
    {
        if (turnManager != null && turnManager.playerGrid != null)
        {
            return turnManager.playerGrid;
        }

        foreach (GridManager gm in FindObjectsByType<GridManager>(FindObjectsInactive.Exclude))
        {
            if (gm != null && gm.IsPlayerHealthGrid) return gm;
        }
        return null;
    }

    // Displays either a healing preview or an offensive damage preview depending on the active selection.
    private void ShowPreview(GridSlot slot)
    {
        if (IsHealSelected)
        {
            slot.parentGrid.ShowPotionPreview(slot, selectedWeapon);
            return;
        }

        int bonus = CurrentDamageBonus;
        slot.parentGrid.ShowWeaponPreview(slot, selectedWeapon, bonus);

        // Display total projected HP damage in AttackText while hovering over the enemy board.
        if (turnManager != null && !slot.parentGrid.isPlayerGrid)
        {
            turnManager.ShowPlayerDamagePreview(slot.parentGrid.GetWeaponDamagePreview(slot, selectedWeapon, bonus));
        }
    }

    // Hot Pepper bonus applies only to weapon attacks (never to Bombs or other consumables).
    private int CurrentDamageBonus =>
        pendingConsumable == null && turnManager != null ? turnManager.NextAttackDamageBonus : 0;

    // Rotates the active weapon/consumable footprint 90 degrees clockwise and refreshes the hover preview.
    private void RotateSelectedWeapon()
    {
        GridPreset rotated = selectedWeapon.CreateRotatedClockwise();
        DiscardRotatedWeapon();
        rotatedWeapon = rotated;
        selectedWeapon = rotated;

        ClearLastPreview();
        if (lastHoveredSlot != null && lastHoveredSlot.parentGrid != null)
        {
            ShowPreview(lastHoveredSlot);
        }
    }

    private void DiscardRotatedWeapon()
    {
        if (rotatedWeapon != null) Destroy(rotatedWeapon);
        rotatedWeapon = null;
    }

    private void Update()
    {
        // Do nothing when nothing is selected, no mouse is present, or the game is paused.
        if (selectedWeapon == null || Mouse.current == null || PauseMenu.IsPaused) return;

        // Automatically cancel selection once the player's turn ends or input is locked.
        if (turnManager != null && !turnManager.CanPlayerAct)
        {
            CancelSelection();
            return;
        }

        // Right-click rotates the selected footprint 90 degrees clockwise.
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            RotateSelectedWeapon();
        }

        // Raycast against 2D grid slot colliders under the cursor.
        Vector2 screenMousePos = Mouse.current.position.ReadValue();
        Vector2 worldMousePos = Camera.main.ScreenToWorldPoint(screenMousePos);
        RaycastHit2D hit = Physics2D.Raycast(worldMousePos, Vector2.zero);

        GridSlot currentSlot = hit.collider != null ? hit.collider.GetComponentInParent<GridSlot>() : null;
        // Refresh the footprint preview whenever the cursor moves onto a different slot.
        if (currentSlot != lastHoveredSlot)
        {
            ClearLastPreview();
            if (currentSlot != null && currentSlot.parentGrid != null)
            {
                ShowPreview(currentSlot);
            }
            lastHoveredSlot = currentSlot;
        }

        // Left-click with a shaped consumable: heal the player grid or damage the enemy board.
        if (pendingConsumable != null)
        {
            if (Mouse.current.leftButton.wasPressedThisFrame && currentSlot != null && currentSlot.parentGrid != null)
            {
                bool success = IsHealSelected
                    ? currentSlot.parentGrid.ApplyPotionHeal(currentSlot, selectedWeapon)
                    : currentSlot.parentGrid.ApplyWeaponDamage(currentSlot, selectedWeapon);

                if (success)
                {
                    SetHealPulse(false);
                    if (MusicManager.Instance != null) MusicManager.Instance.PlaySound(IsHealSelected ? "Gulp" : "Boom");

                    if (turnManager != null) turnManager.HidePlayerDamagePreview();
                    ConsumableButtonUI used = pendingConsumable;
                    int cost = used.consumable != null ? used.consumable.staminaCost : 0;
                    selectedWeapon = null;
                    pendingConsumable = null;
                    lastHoveredSlot = null;
                    DiscardRotatedWeapon();

                    // Consume the item only after a valid placement succeeds (misclicks preserve the item).
                    used.ConsumeItem();
                    if (turnManager != null) turnManager.OnPlayerUsedConsumable(cost);
                }
            }
            return;
        }

        // Left-click over the enemy board executes the selected weapon attack.
        if (Mouse.current.leftButton.wasPressedThisFrame && currentSlot != null && currentSlot.parentGrid != null)
        {
            bool attackSuccess = currentSlot.parentGrid.ApplyWeaponDamage(currentSlot, selectedWeapon, CurrentDamageBonus);
            if (attackSuccess)
            {
                if (MusicManager.Instance != null) MusicManager.Instance.PlayHitSound();
                if (turnManager != null) turnManager.HidePlayerDamagePreview();

                GridPreset usedWeapon = selectedWeapon;
                selectedWeapon = null;
                lastHoveredSlot = null;
                if (turnManager != null) turnManager.OnPlayerUsedWeapon(usedWeapon);
                DiscardRotatedWeapon();
            }
        }
    }

    private void ClearLastPreview()
    {
        if (lastHoveredSlot != null && lastHoveredSlot.parentGrid != null)
        {
            lastHoveredSlot.parentGrid.ClearPreview();
        }
        if (turnManager != null) turnManager.HidePlayerDamagePreview();
    }
}