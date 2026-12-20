using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Upgrade placement mode handled by <see cref="RewardTargetingController"/>.
/// </summary>
public enum RewardTargetingMode
{
    None = 0,
    AddMaxHpCell = 1,
    ChangeCellElement = 2,
    AddWeaponCell = 3
}

/// <summary>
/// Handles interactive grid-cell selection when applying Max HP, elemental cell, or weapon size upgrades
/// earned from combat victories, treasure chests, or the shop.
/// </summary>
public class RewardTargetingController : MonoBehaviour
{
    public static RewardTargetingController Instance { get; private set; }

    [Header("Cieľový grid hráča (ak nie je priradený, nájde sa automaticky)")]
    public GridManager playerGrid;

    [Header("Aktuálny stav výberu odmeny")]
    public RewardTargetingMode currentMode = RewardTargetingMode.None;
    public BlockElement targetElement = BlockElement.Basic;

    private GridSlot lastHoveredSlot;
    private Action onRewardAppliedCallback;

    public bool IsTargeting => currentMode != RewardTargetingMode.None;

    public static RewardTargetingController EnsureInstance()
    {
        if (Instance != null) return Instance;

        Instance = FindAnyObjectByType<RewardTargetingController>();
        if (Instance != null) return Instance;

        GameObject go = new GameObject("RewardTargetingController");
        Instance = go.AddComponent<RewardTargetingController>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        ResolvePlayerGrid();
    }

    private GridManager ResolvePlayerGrid()
    {
        if (playerGrid != null) return playerGrid;

        GridManager[] grids = FindObjectsByType<GridManager>();
        foreach (GridManager gm in grids)
        {
            if (gm != null && gm.IsPlayerHealthGrid)
            {
                playerGrid = gm;
                return playerGrid;
            }
        }

        foreach (GridManager gm in grids)
        {
            if (gm != null && gm.isPlayerGrid && gm.gameObject.name != "WeaponGrid")
            {
                playerGrid = gm;
                return playerGrid;
            }
        }

        return null;
    }

    /// <summary>
    /// Enters targeting mode for placing or stacking a new Max HP cell on the player's health grid.
    /// </summary>
    public void StartAddMaxHpTargeting(Action onApplied = null)
    {
        CancelTargeting();
        GridManager grid = ResolvePlayerGrid();

        currentMode = RewardTargetingMode.AddMaxHpCell;
        targetElement = BlockElement.Basic;
        onRewardAppliedCallback = onApplied;
        if (grid != null)
        {
            ShowCurrentPreview(grid, null);
            grid.SetMaxHpUpgradePulse(true);
        }
        Debug.Log("RewardTargeting: Vyber prázdne políčko susediace s tvojím Max HP gridom.");
    }

    /// <summary>
    /// Enters targeting mode for converting an existing Max HP cell to <paramref name="newElement"/>.
    /// </summary>
    public void StartChangeElementTargeting(BlockElement newElement, Action onApplied = null)
    {
        CancelTargeting();
        GridManager grid = ResolvePlayerGrid();

        currentMode = RewardTargetingMode.ChangeCellElement;
        targetElement = newElement;
        onRewardAppliedCallback = onApplied;
        if (grid != null)
        {
            ShowCurrentPreview(grid, null);
            grid.SetMaxHpUpgradePulse(true);
        }
        Debug.Log($"RewardTargeting: Vyber existujúce Max HP políčko pre zmenu živlu na {newElement}.");
    }

    // --- WEAPON CELL UPGRADE ---
    // 1. Player clicks a weapon slot in the loadout UI.
    // 2. A padded editable preview grid of that weapon temporarily replaces the player's HP grid.
    // 3. Clicking a valid green cell adds a 1-damage cell (or stacks +1 damage) onto a runtime clone, leaving the source asset untouched.

    private ShopUIController shopUI;
    private int weaponUpgradeIndex = -1;
    private GridPreset weaponUpgradePreview; // Padded runtime copy displayed by weaponUpgradeGrid.
    private GridManager weaponUpgradeGrid;
    private bool hiddenHealthGrid;

    /// <summary>
    /// Enters weapon-upgrade mode, highlighting the player's weapon slots so they can pick a weapon to expand or strengthen.
    /// </summary>
    public void StartAddWeaponCellTargeting(Action onApplied = null)
    {
        CancelTargeting();

        if (shopUI == null) shopUI = FindAnyObjectByType<ShopUIController>();
        if (shopUI == null || PlayerStats.Instance == null || PlayerStats.Instance.unlockedWeapons.Count == 0)
        {
            Debug.Log("RewardTargeting: Nemáš žiadnu zbraň na vylepšenie.");
            return;
        }

        currentMode = RewardTargetingMode.AddWeaponCell;
        onRewardAppliedCallback = onApplied;
        weaponUpgradeIndex = -1;
        shopUI.SetWeaponSlotsHighlight(true);
        Debug.Log("RewardTargeting: Klikni na zbraň, ktorú chceš zväčšiť.");
    }

    private void SelectWeaponForUpgrade(int index)
    {
        DestroyWeaponUpgradeGrid();

        GridPreset weapon = PlayerStats.Instance.unlockedWeapons[index];
        if (weapon == null) return;

        GridManager hpGrid = ResolvePlayerGrid();
        if (hpGrid == null) return;

        weaponUpgradeIndex = index;
        weaponUpgradePreview = weapon.CreatePaddedCopy(1);

        // Spawn the editable weapon grid in place of the player's HP grid using matching slot scale.
        // Naming it "WeaponGrid" ensures GridManager treats it as a weapon grid rather than the player's health grid.
        var go = new GameObject("WeaponGrid");
        go.transform.SetParent(hpGrid.transform.parent, false);
        go.transform.localPosition = hpGrid.transform.localPosition;
        go.transform.localRotation = hpGrid.transform.localRotation;
        go.transform.localScale = hpGrid.transform.localScale;

        weaponUpgradeGrid = go.AddComponent<GridManager>();
        weaponUpgradeGrid.isPlayerGrid = true;
        weaponUpgradeGrid.CopyPrefabsFrom(hpGrid);
        weaponUpgradeGrid.SetShowMaxHpOutline(false);
        weaponUpgradeGrid.SetSinglePreset(weaponUpgradePreview);
        weaponUpgradeGrid.GenerateSingleGrid(weaponUpgradePreview);

        hpGrid.gameObject.SetActive(false);
        hiddenHealthGrid = true;

        shopUI.SetWeaponSlotsHighlight(true, index);
        lastHoveredSlot = null;
    }

    private void UpdateWeaponCellTargeting()
    {
        Vector2 screenMousePos = Mouse.current.position.ReadValue();

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            // Clicking a weapon slot selects (or switches) the weapon being upgraded.
            int clickedWeapon = shopUI != null ? shopUI.GetWeaponSlotIndexAt(screenMousePos) : -1;
            if (clickedWeapon >= 0)
            {
                SelectWeaponForUpgrade(clickedWeapon);
                return;
            }
        }

        if (weaponUpgradeGrid == null || Camera.main == null) return;

        Vector2 worldMousePos = Camera.main.ScreenToWorldPoint(screenMousePos);
        RaycastHit2D hit = Physics2D.Raycast(worldMousePos, Vector2.zero);
        GridSlot currentSlot = hit.collider != null ? hit.collider.GetComponentInParent<GridSlot>() : null;
        if (currentSlot != null && currentSlot.parentGrid != weaponUpgradeGrid) currentSlot = null;

        // Redraw the preview every frame because GridManager.Start() regenerates fresh unhighlighted slots on the frame after creation.
        weaponUpgradeGrid.ShowAddWeaponCellPreview(currentSlot);
        lastHoveredSlot = currentSlot;

        if (Mouse.current.leftButton.wasPressedThisFrame && currentSlot != null && weaponUpgradeGrid.CanAddWeaponCellAt(currentSlot))
        {
            if (weaponUpgradeGrid.CanStackWeaponCellAt(currentSlot))
            {
                // Stack onto an existing weapon cell: +1 damage (capped at 3).
                CellSetup cell = weaponUpgradePreview.GetCell(currentSlot.x, currentSlot.y);
                cell.thickness = Mathf.Clamp(cell.thickness + 1, 1, 3);
                weaponUpgradePreview.SetCell(currentSlot.x, currentSlot.y, cell);
            }
            else
            {
                weaponUpgradePreview.SetCell(currentSlot.x, currentSlot.y, new CellSetup { element = BlockElement.Basic, thickness = 1 });
            }
            GridPreset upgraded = weaponUpgradePreview.CreateTrimmedCopy();
            int index = weaponUpgradeIndex;

            // Upgrading total weapon damage past tier thresholds raises its stamina cost (2 -> 3 above 8 dmg; 3 -> 4 above 15 dmg).
            int oldCost = upgraded.staminaCost;
            if (upgraded.ApplyDamageStaminaIncrease())
            {
                Debug.Log($"RewardTargeting: Zbraň {upgraded.name} má celkový damage {upgraded.GetTotalDamage()} - stamina cost {oldCost} -> {upgraded.staminaCost}.");
            }

            Action callback = onRewardAppliedCallback;
            CancelTargeting();

            PlayerStats.Instance.ReplaceWeapon(index, upgraded);
            Debug.Log($"RewardTargeting: Zbraň {upgraded.name} má nové políčko ({upgraded.width}x{upgraded.height}).");
            callback?.Invoke();
        }
    }

    private void DestroyWeaponUpgradeGrid()
    {
        if (weaponUpgradeGrid != null) Destroy(weaponUpgradeGrid.gameObject);
        weaponUpgradeGrid = null;

        if (weaponUpgradePreview != null) Destroy(weaponUpgradePreview);
        weaponUpgradePreview = null;
    }

    private void EndWeaponUpgrade()
    {
        DestroyWeaponUpgradeGrid();
        weaponUpgradeIndex = -1;

        if (hiddenHealthGrid && playerGrid != null) playerGrid.gameObject.SetActive(true);
        hiddenHealthGrid = false;

        if (shopUI != null) shopUI.SetWeaponSlotsHighlight(false);
    }

    private void OnDisable()
    {
        if (IsTargeting) CancelTargeting();
    }

    /// <summary>
    /// Cancels any active upgrade targeting mode, restoring the player's HP grid and clearing all previews.
    /// </summary>
    public void CancelTargeting()
    {
        if (currentMode == RewardTargetingMode.AddWeaponCell) EndWeaponUpgrade();

        if (playerGrid != null)
        {
            playerGrid.SetMaxHpUpgradePulse(false);
            playerGrid.ClearPreview();
        }
        else if (lastHoveredSlot != null && lastHoveredSlot.parentGrid != null)
        {
            lastHoveredSlot.parentGrid.SetMaxHpUpgradePulse(false);
            lastHoveredSlot.parentGrid.ClearPreview();
        }

        currentMode = RewardTargetingMode.None;
        targetElement = BlockElement.Basic;
        lastHoveredSlot = null;
        onRewardAppliedCallback = null;
    }

    private void Update()
    {
        if (!IsTargeting || Mouse.current == null || PauseMenu.IsPaused) return;

        // Right-click cancels active targeting so the player can pick a different reward or shop item.
        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            CancelTargeting();
            return;
        }

        if (currentMode == RewardTargetingMode.AddWeaponCell)
        {
            UpdateWeaponCellTargeting();
            return;
        }

        GridManager grid = ResolvePlayerGrid();
        if (grid == null || Camera.main == null) return;

        Vector2 screenMousePos = Mouse.current.position.ReadValue();
        Vector2 worldMousePos = Camera.main.ScreenToWorldPoint(screenMousePos);
        RaycastHit2D hit = Physics2D.Raycast(worldMousePos, Vector2.zero);

        GridSlot currentSlot = hit.collider != null ? hit.collider.GetComponentInParent<GridSlot>() : null;
        if (currentSlot != null && currentSlot.parentGrid != grid)
        {
            currentSlot = null;
        }

        if (currentSlot != lastHoveredSlot)
        {
            ShowCurrentPreview(grid, currentSlot);
            lastHoveredSlot = currentSlot;
        }

        if (Mouse.current.leftButton.wasPressedThisFrame && currentSlot != null)
        {
            bool applied = false;

            if (currentMode == RewardTargetingMode.AddMaxHpCell)
            {
                applied = grid.ApplyAddMaxHpCell(currentSlot, BlockElement.Basic, 1);
            }
            else if (currentMode == RewardTargetingMode.ChangeCellElement)
            {
                applied = grid.ApplyChangeCellElement(currentSlot, targetElement);
            }

            if (applied)
            {
                Action callback = onRewardAppliedCallback;
                CancelTargeting();
                callback?.Invoke();
            }
        }
    }

    private void ShowCurrentPreview(GridManager grid, GridSlot hoveredSlot)
    {
        if (currentMode == RewardTargetingMode.AddMaxHpCell)
        {
            grid.ShowAddMaxHpPreview(hoveredSlot);
        }
        else if (currentMode == RewardTargetingMode.ChangeCellElement)
        {
            grid.ShowChangeElementPreview(hoveredSlot);
        }
    }
}
