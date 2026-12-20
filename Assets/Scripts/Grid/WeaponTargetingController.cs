using UnityEngine;
using UnityEngine.InputSystem; // Použitie nového Unity Input Systemu

public class WeaponTargetingController : MonoBehaviour
{
    [Header("Currently Selected Weapon")]
    public GridPreset selectedWeapon;

    [Header("Ťahy a stamina (voliteľné)")]
    public TurnManager turnManager;

    private GridSlot lastHoveredSlot;

    // Dočasná otočená kópia zbrane (originálny asset sa pri otáčaní nemení)
    private GridPreset rotatedWeapon;

    // Ak je nastavený, vybraný tvar patrí consumable s tvarom (Health Potion -> grid hráča, Bomba -> grid nepriateľa)
    private ConsumableButtonUI pendingConsumable;

    // Grid hráča, na ktorom práve beží pulzovanie aktuálneho ↔ maximálneho HP počas mierenia liečivým consumable
    private GridManager pulsedPlayerGrid;

    // Pôvodný (neotočený) preset zbrane, na ktorú hráč klikol - podľa neho sa zvýrazní ikonka zbrane
    private GridPreset selectedOriginalWeapon;

    // Zbraň, ktorej ikonka má mať outline (null = žiadna zbraň nie je vybraná)
    public GridPreset HighlightedWeapon =>
        selectedWeapon != null && pendingConsumable == null ? selectedOriginalWeapon : null;

    // Health Potion lieči vlastný grid, ostatné tvarové consumables (Bomba) útočia na nepriateľa
    private bool IsHealSelected => pendingConsumable != null && pendingConsumable.consumable != null
        && pendingConsumable.consumable.consumableEffect == ConsumableEffect.HealPlayer;

    // Zavolá sa po kliknutí na consumable s tvarom (Health Potion, Bomba) - tvar je už náhodne vybraný
    public void SelectConsumable(GridPreset shape, ConsumableButtonUI source)
    {
        SetHealPulse(false);
        ClearLastPreview();
        DiscardRotatedWeapon();
        lastHoveredSlot = null;

        selectedWeapon = shape;
        pendingConsumable = source;

        // Pri liečivých consumables (Health Potion, Restorative Flower) pulzuje aktuálne ↔ maximálne HP hráča
        if (IsHealSelected)
        {
            SetHealPulse(true);
        }
    }

    // Zavolá sa po kliknutí na ikonu zbrane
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

    // Je vybraná zbraň alebo consumable s tvarom (ESC ich najprv zruší, až potom otvorí pauza menu)
    public bool HasSelection => selectedWeapon != null;

    private void OnDisable()
    {
        SetHealPulse(false);
    }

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

    // Náhľad podľa toho, či je vybraná zbraň alebo potion
    private void ShowPreview(GridSlot slot)
    {
        if (IsHealSelected)
        {
            slot.parentGrid.ShowPotionPreview(slot, selectedWeapon);
            return;
        }

        int bonus = CurrentDamageBonus;
        slot.parentGrid.ShowWeaponPreview(slot, selectedWeapon, bonus);

        // Nad gridom nepriateľa ukáže AttackText, koľko HP útok uberie
        if (turnManager != null && !slot.parentGrid.isPlayerGrid)
        {
            turnManager.ShowPlayerDamagePreview(slot.parentGrid.GetWeaponDamagePreview(slot, selectedWeapon, bonus));
        }
    }

    // Hot Pepper platí iba pre útok zbraňou (nie pre Bombu ani iné consumables)
    private int CurrentDamageBonus =>
        pendingConsumable == null && turnManager != null ? turnManager.NextAttackDamageBonus : 0;

    // Otočí vybranú zbraň o 90° v smere hodinových ručičiek a prekreslí náhľad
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
        // Ak nie je vybraná žiadna zbraň alebo myš nie je pripojená, nič nerobíme
        if (selectedWeapon == null || Mouse.current == null || PauseMenu.IsPaused) return;

        // Počas ťahu nepriateľov (alebo po konci súboja) sa zbraň zruší
        if (turnManager != null && !turnManager.CanPlayerAct)
        {
            CancelSelection();
            return;
        }

        // Pravý klik myšou otočí zbraň o 90°
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            RotateSelectedWeapon();
        }

        // Zistíme pozíciu myši cez nový Input System
        Vector2 screenMousePos = Mouse.current.position.ReadValue();
        Vector2 worldMousePos = Camera.main.ScreenToWorldPoint(screenMousePos);
        RaycastHit2D hit = Physics2D.Raycast(worldMousePos, Vector2.zero);

        GridSlot currentSlot = hit.collider != null ? hit.collider.GetComponentInParent<GridSlot>() : null;
        // Ak sa myš presunula na iné políčko, prekreslíme náhľad zásahu
        if (currentSlot != lastHoveredSlot)
        {
            ClearLastPreview();
            if (currentSlot != null && currentSlot.parentGrid != null)
            {
                ShowPreview(currentSlot);
            }
            lastHoveredSlot = currentSlot;
        }

        // Ľavý klik s vybraným consumable: Health Potion = LIEČENIE vlastného gridu, Bomba = ZÁSAH nepriateľa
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

                    // Predmet sa spotrebuje až po úspešnom použití (minutie = predmet ostáva)
                    used.ConsumeItem();
                    if (turnManager != null) turnManager.OnPlayerUsedConsumable(cost);
                }
            }
            return;
        }

        // Ľavý klik myšou nad políčkom nepriateľa = ÚTOK (Damage)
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