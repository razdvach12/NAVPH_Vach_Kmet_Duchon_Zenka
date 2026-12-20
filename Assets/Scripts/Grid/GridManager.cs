using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Generates and manages a 2D grid of <see cref="GridSlot"/> cells for the player's health grid,
/// weapon/attack preview grids, or the multi-enemy combat board. Handles damage, healing, outlines,
/// reward upgrade placement, and end-of-turn elemental or boss abilities.
/// </summary>
public class GridManager : MonoBehaviour
{
    [Header("Grid Owner Settings")]
    public bool isPlayerGrid = false; // True = player health grid or weapon preview grid; False = shared enemy combat board.

    [Header("Base Grid Setup")]
    [SerializeField] private GameObject gridSlotPrefab;
    [SerializeField] private float spacing = 1.1f;

    public GameObject GridSlotPrefab => gridSlotPrefab;
    public float Spacing => spacing;
    public int TotalWidth => totalWidth > 0 ? totalWidth : (singlePreset != null ? singlePreset.width : 0);
    public int TotalHeight => totalHeight > 0 ? totalHeight : (singlePreset != null ? singlePreset.height : 0);

    [Header("Player Mode (Single Preset)")]
    [SerializeField] private GridPreset singlePreset;

    [Header("Enemy Mode (Fixed Board + Room)")]
    [SerializeField] private int boardWidth = 20;
    [SerializeField] private int boardHeight = 8;

    // Room enemies assigned by TurnManager prior to grid generation.
    private List<PlacedEnemy> roomEnemies;
    // Active room enemies indexed by SlotValue.ownerEnemyIndex.
    private readonly List<EnemyData> enemies = new List<EnemyData>();
    // Grid bounding rectangles occupied by each placed enemy (used for in-place rotation).
    private readonly List<RectInt> enemyAreas = new List<RectInt>();

    public IReadOnlyList<EnemyData> Enemies => enemies;
    public Vector2Int BoardSize => new Vector2Int(boardWidth, boardHeight);
    public bool HasGeneratedSlots => slots != null;

    [Header("SlotValue Prefab Variants")]
    [SerializeField] private GameObject basicHpPrefab;
    [SerializeField] private GameObject lavaHpPrefab;
    [SerializeField] private GameObject iceHpPrefab;
    [SerializeField] private GameObject rockHpPrefab;
    [SerializeField] private GameObject natureHpPrefab;
    [SerializeField] private GameObject weaponHpPrefab;

    [Header("Destroyed Max HP Visual Prefab")]
    [Tooltip("Prefab, ktorý sa zobrazí, keď odomknuté Max HP políčko klesne na 0")]
    [SerializeField] private GameObject destroyedHpPrefab;

    // Subtle green tint applied to cells eligible for upgrades (Max HP, weapon cell, or element change).
    // Multiplied onto opaque tower layer sprites (alpha = 1) so 1/2/3 HP layer depth remains clearly visible.
    private static readonly Color UpgradeAvailableColor = new Color(0.75f, 0.95f, 0.78f, 1f);

    [Header("Max HP Outline Settings")]
    [Tooltip("Zobrazí bielu čiaru po obvode všetkých Max HP políčok hráča a nepriateľov")]
    [SerializeField] private bool showMaxHpOutline = true;
    [SerializeField] private Color maxHpOutlineColor = Color.white;
    [SerializeField] private Color attackingEnemyOutlineColor = new Color(1f, 0.15f, 0.15f, 1f);
    [SerializeField] private float maxHpOutlineThickness = 0.05f;

    [Header("Weapon Outline (pri mierení na grid nepriateľov)")]
    [Tooltip("Čiara po obvode tvaru zbrane, aby bolo vidno, kde presne zbraň je")]
    [SerializeField] private Color weaponOutlineColor = new Color(1f, 0.9f, 0.2f, 1f);
    [Tooltip("Hrúbka čiary - zaokrúhli sa na celé pixely obrazovky (najmenej 1 px), aby bola všade rovnako hrubá")]
    [SerializeField] private float weaponOutlineThickness = 0.03f;

    [Header("HP Upgrade Pulse (aktuálne ↔ maximálne HP)")]
    [Tooltip("Rýchlosť pulzovania medzi aktuálnymi a maximálnymi životmi počas vylepšovania HP (vyššie číslo = rýchlejšie)")]
    [Min(0.1f)]
    [SerializeField] private float hpUpgradePulseSpeed = 2f;

    private bool isPulsingMaxHpUpgrade;
    private float maxHpUpgradePulseStartTime;

    private int attackingEnemyIndex = -1;

    private bool ShouldShowMaxHpOutline => showMaxHpOutline && gameObject.name != "WeaponGrid";

    private bool IsCharacterSelectionScene
    {
        get
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            return scene.buildIndex == SceneIds.CharacterSelection
                || scene.name == "ChoosingCharacterScene"
                || scene.name == "CharacterSelectionScene";
        }
    }

    public bool IsPlayerHealthGrid => isPlayerGrid && gameObject.name != "WeaponGrid" && !IsCharacterSelectionScene;

    private GridSlot[,] slots;
    private int totalWidth;
    private int totalHeight;

    private void Start()
    {
        GenerateGrid();
    }

    private void Update()
    {
        if (!isPulsingMaxHpUpgrade || slots == null) return;

        float elapsed = Time.unscaledTime - maxHpUpgradePulseStartTime;
        float speed = Mathf.Max(0.1f, hpUpgradePulseSpeed);
        float pulseT = (1f - Mathf.Cos(elapsed * speed)) * 0.5f;
        ApplyMaxHpUpgradePulse(pulseT, active: true);
    }

    private void OnDisable()
    {
        if (isPulsingMaxHpUpgrade)
        {
            SetMaxHpUpgradePulse(false);
        }
    }

    /// <summary>
    /// Enables or disables the smooth current-to-Max HP pulse across all unlocked Max HP cells on this grid.
    /// </summary>
    public void SetMaxHpUpgradePulse(bool active)
    {
        isPulsingMaxHpUpgrade = active;
        if (active)
        {
            maxHpUpgradePulseStartTime = Time.unscaledTime;
            ApplyMaxHpUpgradePulse(0f, active: true);
        }
        else
        {
            ApplyMaxHpUpgradePulse(0f, active: false);
        }
    }

    private void ApplyMaxHpUpgradePulse(float pulseT, bool active)
    {
        if (slots == null) return;

        foreach (GridSlot s in slots)
        {
            if (s == null || s.currentBlock == null) continue;
            s.currentBlock.SetMaxHpPulse(active && s.IsUnlockedMaxHp, pulseT);
        }
    }

    [ContextMenu("Generate Grid Now")]
    public void GenerateGrid()
    {
        if (IsPlayerHealthGrid && Application.isPlaying)
        {
            PlayerStats stats = PlayerStats.EnsureInstance();
            if (stats.playerHealthPreset != null)
            {
                singlePreset = stats.playerHealthPreset;
            }
            else if (singlePreset != null)
            {
                stats.playerHealthPreset = singlePreset;
            }
        }

        if (isPlayerGrid && singlePreset != null)
        {
            GenerateSingleGrid(singlePreset);
        }
        else if (!isPlayerGrid)
        {
            GenerateRoomGrid(roomEnemies);
        }
    }

    // Assigns the player or preview preset before Start() generates the grid.
    public void SetSinglePreset(GridPreset preset)
    {
        singlePreset = preset;
    }

    public void CopyPrefabsFrom(GridManager other)
    {
        if (other == null) return;
        gridSlotPrefab = other.gridSlotPrefab;
        spacing = other.spacing;
        basicHpPrefab = other.basicHpPrefab;
        lavaHpPrefab = other.lavaHpPrefab;
        iceHpPrefab = other.iceHpPrefab;
        rockHpPrefab = other.rockHpPrefab;
        natureHpPrefab = other.natureHpPrefab;
        weaponHpPrefab = other.weaponHpPrefab;
        destroyedHpPrefab = other.destroyedHpPrefab;
    }

    public void SetShowMaxHpOutline(bool show)
    {
        showMaxHpOutline = show;
    }

    /// <summary>
    /// Highlights the active attacker's Max HP perimeter in red (<c>-1</c> clears the attacker highlight).
    /// </summary>
    public void SetAttackingEnemy(int enemyIndex)
    {
        attackingEnemyIndex = enemyIndex;
        UpdateMaxHpOutline();
    }

    /// <summary>
    /// Assigns the resolved room enemies prior to generating the combat board in <c>Start()</c>.
    /// </summary>
    public void SetRoomEnemies(List<PlacedEnemy> placedEnemies)
    {
        roomEnemies = placedEnemies;
        enemies.Clear();
        if (placedEnemies != null)
        {
            foreach (PlacedEnemy placed in placedEnemies)
            {
                enemies.Add(placed?.enemy);
            }
        }
    }

    // --- SINGLE-PRESET GRID GENERATION (PLAYER HEALTH OR WEAPON PREVIEW) ---
    public void GenerateSingleGrid(GridPreset preset)
    {
        ClearGrid();
        singlePreset = preset;
        totalWidth = preset.width;
        totalHeight = preset.height;
        slots = new GridSlot[totalWidth, totalHeight];

        Vector3 centerOffset = new Vector3((totalWidth - 1) * spacing * 0.5f, (totalHeight - 1) * spacing * 0.5f, 0);

        for (int x = 0; x < totalWidth; x++)
        {
            for (int y = 0; y < totalHeight; y++)
            {
                GridSlot slot = CreateSlotAt(x, y, centerOffset);
                CellSetup cellData = preset.GetCell(x, y);
                if (cellData.element != BlockElement.None)
                {
                    SpawnSlotValueOnSlot(slot, cellData, -1, isMaxHp: isPlayerGrid);
                }
            }
        }

        UpdateMaxHpOutline();

        // Restore persistent HP loss from prior encounters on the player's actual health grid (leave weapon previews untouched).
        if (IsPlayerHealthGrid && Application.isPlaying)
        {
            singlePreset = preset;
            PlayerStats stats = PlayerStats.EnsureInstance();
            if (stats.playerHealthPreset == null)
            {
                stats.playerHealthPreset = preset;
            }
            ApplySavedHp(stats.playerCurrentHp);
        }
    }

    /// <summary>
    /// Rebuilds the outer perimeter outline around all unlocked player Max HP cells or living enemy bodies.
    /// </summary>
    public void UpdateMaxHpOutline()
    {
        if (slots == null) return;

        bool showOutline = ShouldShowMaxHpOutline;

        HashSet<int> aliveEnemies = null;
        if (showOutline && !isPlayerGrid)
        {
            aliveEnemies = new HashSet<int>();
            for (int x = 0; x < totalWidth; x++)
            {
                for (int y = 0; y < totalHeight; y++)
                {
                    GridSlot s = slots[x, y];
                    if (s != null && s.HasAliveBlock && s.currentBlock.ownerEnemyIndex >= 0)
                    {
                        aliveEnemies.Add(s.currentBlock.ownerEnemyIndex);
                    }
                }
            }
        }

        for (int x = 0; x < totalWidth; x++)
        {
            for (int y = 0; y < totalHeight; y++)
            {
                GridSlot slot = slots[x, y];
                if (slot == null) continue;

                if (!showOutline || !slot.IsUnlockedMaxHp)
                {
                    slot.SetMaxHpOutline(false, false, false, false, spacing, maxHpOutlineThickness, maxHpOutlineColor);
                    continue;
                }

                int owner = slot.currentBlock.ownerEnemyIndex;

                // Hide the Max HP perimeter of enemies that have already been defeated.
                if (!isPlayerGrid && (owner < 0 || !aliveEnemies.Contains(owner)))
                {
                    slot.SetMaxHpOutline(false, false, false, false, spacing, maxHpOutlineThickness, maxHpOutlineColor);
                    continue;
                }

                bool top = !IsMaxHpAt(x, y - 1, owner);
                bool bottom = !IsMaxHpAt(x, y + 1, owner);
                bool left = !IsMaxHpAt(x - 1, y, owner);
                bool right = !IsMaxHpAt(x + 1, y, owner);

                Color outlineColor = (!isPlayerGrid && owner >= 0 && owner == attackingEnemyIndex)
                    ? attackingEnemyOutlineColor
                    : maxHpOutlineColor;

                slot.SetMaxHpOutline(top, bottom, left, right, spacing, maxHpOutlineThickness, outlineColor);
            }
        }
    }

    private bool IsMaxHpAt(int x, int y, int ownerEnemyIndex)
    {
        if (x < 0 || y < 0 || x >= totalWidth || y >= totalHeight) return false;
        GridSlot slot = slots[x, y];
        return slot != null && slot.IsUnlockedMaxHp && slot.currentBlock.ownerEnemyIndex == ownerEnemyIndex;
    }

    // --- PERSISTING PLAYER HP ACROSS ENCOUNTERS ---

    /// <summary>
    /// Captures current cell HP values (indexed by <c>y * width + x</c>) for cells defined in <paramref name="preset"/>.
    /// Temporary Nature overgrowth outside the Max HP preset is intentionally excluded.
    /// </summary>
    public int[] GetHpSnapshot(GridPreset preset)
    {
        if (slots == null || preset == null) return null;

        int[] hp = new int[preset.width * preset.height];
        for (int x = 0; x < preset.width && x < totalWidth; x++)
        {
            for (int y = 0; y < preset.height && y < totalHeight; y++)
            {
                CellSetup cell = preset.GetCell(x, y);
                SlotValue block = slots[x, y] != null ? slots[x, y].currentBlock : null;
                if (cell.element == BlockElement.None || block == null) continue;

                hp[y * preset.width + x] = Mathf.Clamp(block.thickness, 0, 3);
            }
        }
        return hp;
    }

    // Restores cell thicknesses from a saved HP array (null leaves preset defaults intact).
    private void ApplySavedHp(int[] hp)
    {
        if (hp == null || slots == null || hp.Length != totalWidth * totalHeight) return;

        for (int x = 0; x < totalWidth; x++)
        {
            for (int y = 0; y < totalHeight; y++)
            {
                SlotValue block = slots[x, y] != null ? slots[x, y].currentBlock : null;
                if (block != null)
                {
                    int targetThickness = Mathf.Clamp(hp[y * totalWidth + x], 0, 3);
                    if (targetThickness > block.maxThickness)
                    {
                        block.maxThickness = targetThickness;
                    }
                    block.SetCurrentThickness(targetThickness);
                }
            }
        }
    }

    /// <summary>
    /// Saves the player's current health-grid HP snapshot into <see cref="PlayerStats"/> for cross-scene persistence.
    /// </summary>
    public void SavePlayerHpToStats()
    {
        if (!IsPlayerHealthGrid || slots == null || !Application.isPlaying) return;

        PlayerStats stats = PlayerStats.EnsureInstance();
        GridPreset preset = stats.playerHealthPreset != null ? stats.playerHealthPreset : singlePreset;
        if (preset == null) return;

        if (stats.playerHealthPreset == null)
        {
            stats.playerHealthPreset = preset;
        }

        stats.playerCurrentHp = GetHpSnapshot(preset);
    }

    // --- MULTI-ENEMY ROOM BOARD GENERATION ---
    public void GenerateRoomGrid(List<PlacedEnemy> placedEnemies)
    {
        ClearGrid();
        enemies.Clear();
        enemyAreas.Clear();
        attackingEnemyIndex = -1;

        totalWidth = boardWidth;
        totalHeight = boardHeight;
        slots = new GridSlot[totalWidth, totalHeight];

        Vector3 centerOffset = new Vector3((totalWidth - 1) * spacing * 0.5f, (totalHeight - 1) * spacing * 0.5f, 0);

        for (int x = 0; x < totalWidth; x++)
        {
            for (int y = 0; y < totalHeight; y++)
            {
                CreateSlotAt(x, y, centerOffset);
            }
        }

        if (placedEnemies == null)
        {
            UpdateMaxHpOutline();
            return;
        }

        for (int enemyIndex = 0; enemyIndex < placedEnemies.Count; enemyIndex++)
        {
            PlacedEnemy placed = placedEnemies[enemyIndex];

            // Insert null placeholders too so list indices remain aligned with ownerEnemyIndex.
            enemies.Add(placed?.enemy);
            if (placed == null || placed.enemy == null || placed.enemy.bodyPreset == null)
            {
                enemyAreas.Add(default);
                continue;
            }

            GridPreset body = placed.enemy.bodyPreset;
            Vector2Int start = placed.position;
            enemyAreas.Add(new RectInt(start.x, start.y, body.width, body.height));

            if (start.x < 0 || start.y < 0 || start.x + body.width > boardWidth || start.y + body.height > boardHeight)
            {
                Debug.LogWarning($"{placed.enemy.enemyName} na pozícii {start} presahuje grid {boardWidth}x{boardHeight}.");
            }

            for (int ex = 0; ex < body.width; ex++)
            {
                for (int ey = 0; ey < body.height; ey++)
                {
                    CellSetup cellData = body.GetCell(ex, ey);
                    if (cellData.element == BlockElement.None) continue;

                    int targetX = start.x + ex;
                    int targetY = start.y + ey;
                    if (targetX < 0 || targetX >= boardWidth || targetY < 0 || targetY >= boardHeight) continue;

                    if (slots[targetX, targetY].currentBlock != null)
                    {
                        Debug.LogWarning($"{placed.enemy.enemyName} sa prekrýva s iným nepriateľom na [{targetX},{targetY}].");
                        continue;
                    }

                    SpawnSlotValueOnSlot(slots[targetX, targetY], cellData, enemyIndex, isMaxHp: true);
                }
            }
        }

        UpdateMaxHpOutline();
    }

    // --- WEAPON TARGETING PREVIEW & DAMAGE ---

    public List<(GridSlot slot, CellSetup weaponCell)> GetOverlappedSlots(GridSlot centerSlot, GridPreset weaponPreset)
    {
        var result = new List<(GridSlot, CellSetup)>();

        int weaponCenterX = weaponPreset.width / 2;
        int weaponCenterY = weaponPreset.height / 2;

        for (int wx = 0; wx < weaponPreset.width; wx++)
        {
            for (int wy = 0; wy < weaponPreset.height; wy++)
            {
                CellSetup weaponCell = weaponPreset.GetCell(wx, wy);
                if (weaponCell.element == BlockElement.None) continue;

                int targetX = centerSlot.x + (wx - weaponCenterX);
                int targetY = centerSlot.y + (wy - weaponCenterY);

                if (targetX >= 0 && targetX < totalWidth && targetY >= 0 && targetY < totalHeight)
                {
                    result.Add((slots[targetX, targetY], weaponCell));
                }
            }
        }
        return result;
    }

    // damageBonus adds flat per-cell damage (e.g., Hot Pepper), capped at MaxWeaponCellDamage.
    public void ShowWeaponPreview(GridSlot centerSlot, GridPreset weaponPreset, int damageBonus = 0)
    {
        ClearPreview();
        if (isPlayerGrid) return;

        var overlapped = GetOverlappedSlots(centerSlot, weaponPreset);
        DrawShapeOutline(overlapped);

        foreach (var (slot, weaponCell) in overlapped)
        {
            // Highlight living enemy cells in bright red and empty/destroyed cells in muted orange.
            Color previewColor = slot.HasAliveBlock
                ? new Color(1f, 0.25f, 0.25f, 0.9f)
                : new Color(1f, 0.6f, 0.2f, 0.45f);

            slot.SetHighlight(true, previewColor);

            // Show per-cell projected damage label when greater than 1.
            slot.SetDamageLabel(GetDamage(weaponCell, slot, damageBonus));
        }
    }

    // Draws perimeter border edges around an arbitrary weapon/consumable footprint wherever an adjacent cell is outside the shape.
    private void DrawShapeOutline(List<(GridSlot slot, CellSetup cell)> overlapped)
    {
        if (overlapped.Count == 0) return;

        var shapeCells = new HashSet<Vector2Int>();
        foreach (var (slot, _) in overlapped) shapeCells.Add(new Vector2Int(slot.x, slot.y));
        float outlineThickness = RoundToWholePixels(weaponOutlineThickness, overlapped[0].slot.transform);

        foreach (var (slot, _) in overlapped)
        {
            slot.SetWeaponOutline(
                !shapeCells.Contains(new Vector2Int(slot.x, slot.y - 1)),
                !shapeCells.Contains(new Vector2Int(slot.x, slot.y + 1)),
                !shapeCells.Contains(new Vector2Int(slot.x - 1, slot.y)),
                !shapeCells.Contains(new Vector2Int(slot.x + 1, slot.y)),
                spacing, outlineThickness, weaponOutlineColor);
        }
    }

    // Quantizes local line thickness to whole screen pixels (at least 1 px) to prevent uneven sub-pixel rendering across slots.
    private static float RoundToWholePixels(float localThickness, Transform slot)
    {
        Camera cam = Camera.main;
        if (cam == null || !cam.orthographic || cam.pixelHeight <= 0) return localThickness;

        float scale = Mathf.Abs(slot.lossyScale.y);
        if (scale <= 0f) return localThickness;

        float worldPerPixel = 2f * cam.orthographicSize / cam.pixelHeight;
        float pixels = Mathf.Max(1f, Mathf.Round(localThickness * scale / worldPerPixel));
        return pixels * worldPerPixel / scale;
    }

    public void ClearPreview()
    {
        if (slots == null) return;
        foreach (var s in slots)
        {
            if (s == null) continue;
            s.SetHighlight(false, Color.white);
            s.SetDamageLabel(0);
            s.ClearWeaponOutline();
        }
    }

    public bool ApplyWeaponDamage(GridSlot centerSlot, GridPreset weaponPreset, int damageBonus = 0)
    {
        if (isPlayerGrid) return false;

        var overlapped = GetOverlappedSlots(centerSlot, weaponPreset);
        if (overlapped.Count == 0) return false;

        DealDamage(overlapped, damageBonus);
        ClearPreview();
        return true;
    }

    private void DealDamage(List<(GridSlot slot, CellSetup attackCell)> overlapped, int damageBonus = 0)
    {
        foreach (var (slot, attackCell) in overlapped)
        {
            // Only damage cells that still have living HP and are not shielded by Shield of Courage.
            if (slot.HasAliveBlock && slot != protectedSlot)
            {
                int finalDamage = GetDamage(attackCell, slot, damageBonus);
                if (finalDamage > 0)
                {
                    slot.currentBlock.TakeDamage(finalDamage);
                }
            }
        }

        if (!isPlayerGrid)
        {
            UpdateMaxHpOutline();
        }
        else
        {
            SavePlayerHpToStats();
        }
    }

    /// <summary>
    /// Calculates the effective HP damage the weapon would deal at <paramref name="centerSlot"/> (clamped to each living unshielded cell's remaining HP).
    /// </summary>
    public int GetWeaponDamagePreview(GridSlot centerSlot, GridPreset weaponPreset, int damageBonus = 0)
    {
        if (isPlayerGrid || centerSlot == null || weaponPreset == null) return 0;

        int total = 0;
        foreach (var (slot, attackCell) in GetOverlappedSlots(centerSlot, weaponPreset))
        {
            if (!slot.HasAliveBlock || slot == protectedSlot) continue;
            total += Mathf.Min(GetDamage(attackCell, slot, damageBonus), slot.currentBlock.thickness);
        }
        return total;
    }

    // Maximum damage a single weapon cell can deal (matches the weapon cell upgrade cap).
    public const int MaxWeaponCellDamage = 3;

    // Attack cells are element-agnostic: base damage equals cell thickness, plus any bonus up to MaxWeaponCellDamage.
    private static int GetDamage(CellSetup attackCell, GridSlot targetSlot, int damageBonus = 0)
    {
        int damage = Mathf.Max(0, attackCell.thickness);
        if (damageBonus > 0 && damage < MaxWeaponCellDamage)
        {
            damage = Mathf.Min(damage + damageBonus, MaxWeaponCellDamage);
        }
        return damage;
    }

    // --- ENEMY ATTACK TARGETING AGAINST PLAYER ---

    /// <summary>
    /// Selects a target center slot for an enemy attack based on <paramref name="targeting"/> (<c>null</c> if no living cell can be hit).
    /// </summary>
    public GridSlot FindEnemyAttackTarget(GridPreset attackPreset, EnemyTargeting targeting)
    {
        if (slots == null || attackPreset == null) return null;

        var candidates = new List<GridSlot>();
        int bestScore = 0;

        foreach (var slot in slots)
        {
            if (slot == null) continue;

            int score = GetAttackScore(slot, attackPreset);
            if (score <= 0) continue;

            if (targeting == EnemyTargeting.BestHit)
            {
                if (score > bestScore)
                {
                    bestScore = score;
                    candidates.Clear();
                }
                if (score == bestScore) candidates.Add(slot);
            }
            else
            {
                candidates.Add(slot);
            }
        }

        return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : null;
    }

    // Computes the total effective HP damage an enemy attack pattern would deal if centered on centerSlot.
    private int GetAttackScore(GridSlot centerSlot, GridPreset attackPreset)
    {
        int score = 0;
        foreach (var (slot, attackCell) in GetOverlappedSlots(centerSlot, attackPreset))
        {
            if (!slot.HasAliveBlock) continue;
            score += Mathf.Min(GetDamage(attackCell, slot), slot.currentBlock.thickness);
        }
        return score;
    }

    public void ShowEnemyAttackPreview(GridSlot centerSlot, GridPreset attackPreset)
    {
        ClearPreview();
        if (!isPlayerGrid) return;

        var overlapped = GetOverlappedSlots(centerSlot, attackPreset);
        DrawShapeOutline(overlapped); // Reuse the same footprint outline style as player weapon previews.

        foreach (var (slot, attackCell) in overlapped)
        {
            Color previewColor = slot.HasAliveBlock
                ? new Color(0.65f, 0.15f, 0.9f, 0.9f)
                : new Color(0.65f, 0.45f, 0.9f, 0.45f);

            slot.SetHighlight(true, previewColor);

            // Show per-cell incoming damage label when greater than 1.
            slot.SetDamageLabel(GetDamage(attackCell, slot));
        }
    }

    public bool ApplyEnemyAttack(GridSlot centerSlot, GridPreset attackPreset)
    {
        if (!isPlayerGrid) return false;

        var overlapped = GetOverlappedSlots(centerSlot, attackPreset);
        if (overlapped.Count == 0) return false;

        DealDamage(overlapped);
        ClearPreview();
        return true;
    }

    // --- VITALITY CHECKS & SHIELD OF COURAGE ---
    // The shielded slot ignores all incoming damage (attacks and lava) until replaced on the next player turn.

    private GridSlot protectedSlot;

    /// <summary>
    /// Shields one random living cell if at least <paramref name="minAlive"/> living cells exist; otherwise clears any active shield.
    /// </summary>
    public void ProtectRandomAliveSlot(Sprite shieldIcon, int minAlive)
    {
        ClearProtectedSlot();
        if (slots == null) return;

        var alive = new List<GridSlot>();
        foreach (var slot in slots)
        {
            if (slot != null && slot.HasAliveBlock) alive.Add(slot);
        }
        if (alive.Count < minAlive) return;

        protectedSlot = alive[Random.Range(0, alive.Count)];
        protectedSlot.SetShieldIcon(shieldIcon);
    }

    public void ClearProtectedSlot()
    {
        if (protectedSlot != null) protectedSlot.SetShieldIcon(null);
        protectedSlot = null;
    }

    public bool HasAnyAliveBlock()
    {
        if (slots == null) return false;
        foreach (var s in slots)
        {
            if (s != null && s.HasAliveBlock) return true;
        }
        return false;
    }

    public bool IsEnemyAlive(int enemyIndex)
    {
        if (slots == null) return false;
        foreach (var s in slots)
        {
            if (s != null && s.HasAliveBlock && s.currentBlock.ownerEnemyIndex == enemyIndex) return true;
        }
        return false;
    }

    // --- POTION HEALING & MAX HP RESTORATION ---

    public void ShowPotionPreview(GridSlot centerSlot, GridPreset potionPreset)
    {
        ClearPreview();
        if (!isPlayerGrid) return;

        var overlapped = GetOverlappedSlots(centerSlot, potionPreset);
        DrawShapeOutline(overlapped); // Reuse the same footprint outline style as weapon previews.

        foreach (var (slot, potionCell) in overlapped)
        {
            // Highlight damaged or depleted Max HP cells in bright green; non-healable cells in muted grey.
            Color previewColor = slot.CanBeHealed
                ? new Color(0.2f, 1f, 0.2f, 0.85f)
                : new Color(0.7f, 0.7f, 0.7f, 0.35f);

            slot.SetHighlight(true, previewColor);

            // Show per-cell healing amount when greater than 1.
            slot.SetDamageLabel(potionCell.thickness);
        }
    }

    public bool ApplyPotionHeal(GridSlot centerSlot, GridPreset potionPreset)
    {
        if (!isPlayerGrid) return false;

        var overlapped = GetOverlappedSlots(centerSlot, potionPreset);
        bool healedAny = false;

        foreach (var (slot, potionCell) in overlapped)
        {
            // Heal only unlocked Max HP cells (including depleted 0-HP elemental cells).
            if (slot.CanBeHealed)
            {
                slot.currentBlock.Heal(potionCell.thickness);
                healedAny = true;
            }
        }

        ClearPreview();
        if (healedAny)
        {
            SavePlayerHpToStats();
        }
        return healedAny;
    }

    /// <summary>
    /// Heals a fraction of total Max HP one point at a time across random damaged cells (e.g., Chalice relic),
    /// never exceeding each cell's maximum thickness. Returns the total HP restored.
    /// </summary>
    public int HealPercentOfMaxHpRandomly(float percent)
    {
        if (!isPlayerGrid || slots == null || percent <= 0f) return 0;

        int totalMaxHp = 0;
        foreach (var slot in slots)
        {
            if (slot != null && slot.IsUnlockedMaxHp) totalMaxHp += slot.currentBlock.maxThickness;
        }

        int toHeal = Mathf.CeilToInt(totalMaxHp * percent);
        int healed = 0;

        var damaged = new List<GridSlot>();
        while (healed < toHeal)
        {
            damaged.Clear();
            foreach (var slot in slots)
            {
                if (slot != null && slot.CanBeHealed) damaged.Add(slot);
            }
            if (damaged.Count == 0) break; // All cells are already at full HP.

            damaged[Random.Range(0, damaged.Count)].currentBlock.Heal(1);
            healed++;
        }

        if (healed > 0) SavePlayerHpToStats();
        return healed;
    }

    /// <summary>
    /// Visual-only override (e.g., <c>FinalScene</c> run summary) displaying every cell at its <c>maxThickness</c> without modifying <see cref="PlayerStats"/>.
    /// </summary>
    public void ShowAllAtMaxHp()
    {
        if (slots == null) return;
        foreach (var slot in slots)
        {
            if (slot != null && slot.currentBlock != null)
            {
                slot.currentBlock.SetCurrentThickness(slot.currentBlock.maxThickness);
            }
        }
    }

    /// <summary>
    /// Restores all unlocked Max HP cells on the player's grid to their individual <c>maxThickness</c> and syncs <see cref="PlayerStats"/>.
    /// </summary>
    public void HealAllToMax()
    {
        if (slots != null)
        {
            foreach (var slot in slots)
            {
                if (slot != null && slot.IsUnlockedMaxHp)
                {
                    slot.currentBlock.SetCurrentThickness(slot.currentBlock.maxThickness);
                }
            }
        }
        else
        {
            foreach (var block in GetComponentsInChildren<SlotValue>())
            {
                if (block != null)
                {
                    block.SetCurrentThickness(block.maxThickness);
                }
            }
        }

        if (IsPlayerHealthGrid && Application.isPlaying)
        {
            PlayerStats.EnsureInstance().HealToMax();
            SavePlayerHpToStats();
        }
    }

    /// <summary>
    /// Unlocks a new Max HP cell on an empty slot or upgrades an existing cell's <c>maxThickness</c> (up to 3).
    /// </summary>
    public bool UnlockOrUpgradePlayerMaxHp(GridSlot targetSlot, BlockElement newElement, int addThickness = 1)
    {
        if (!isPlayerGrid || targetSlot == null) return false;

        if (!targetSlot.IsUnlockedMaxHp)
        {
            return ApplyAddMaxHpCell(targetSlot, newElement, addThickness);
        }
        else if (targetSlot.currentBlock.maxThickness < 3)
        {
            targetSlot.currentBlock.UpgradeMaxThickness(addThickness);
            SavePlayerHpToStats();
            return true;
        }

        return false;
    }

    // --- CHEST / SHOP REWARD TARGETING (ADD MAX HP & CHANGE ELEMENT) ---

    private bool HasUnlockedMaxHpAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= totalWidth || y >= totalHeight) return false;
        GridSlot s = slots[x, y];
        return s != null && s.IsUnlockedMaxHp;
    }

    /// <summary>
    /// Returns <c>true</c> if a Max HP cell upgrade can be placed on <paramref name="slot"/>:
    /// either an empty cell sharing an orthogonal edge with an unlocked Max HP cell, or an existing Max HP cell with <c>maxThickness &lt; 3</c>.
    /// </summary>
    public bool CanAddMaxHpAt(GridSlot slot)
    {
        if (!isPlayerGrid || slot == null || slots == null) return false;
        if (CanStackMaxHpAt(slot)) return true;
        if (slot.currentBlock != null || slot.IsUnlockedMaxHp) return false;

        return HasUnlockedMaxHpAt(slot.x, slot.y - 1)
            || HasUnlockedMaxHpAt(slot.x, slot.y + 1)
            || HasUnlockedMaxHpAt(slot.x - 1, slot.y)
            || HasUnlockedMaxHpAt(slot.x + 1, slot.y);
    }

    // Returns true if slot is an unlocked Max HP cell whose maximum thickness can still be stacked (below 3).
    private bool CanStackMaxHpAt(GridSlot slot)
    {
        return slot.IsUnlockedMaxHp && slot.currentBlock.maxThickness < 3;
    }

    /// <summary>
    /// Returns <c>true</c> if <paramref name="slot"/> is an existing unlocked Max HP cell eligible for an element conversion.
    /// </summary>
    public bool CanChangeElementAt(GridSlot slot)
    {
        if (!isPlayerGrid || slot == null || slots == null) return false;
        return slot.currentBlock != null && slot.IsUnlockedMaxHp;
    }

    // Highlights valid adjacent empty cells and stackable Max HP cells in green, and invalid placements in red.
    public void ShowAddMaxHpPreview(GridSlot hoveredSlot)
    {
        ClearPreview();
        if (!isPlayerGrid || slots == null) return;

        foreach (GridSlot s in slots)
        {
            if (s == null) continue;

            if (s.currentBlock == null)
            {
                bool valid = CanAddMaxHpAt(s);
                bool isHovered = (s == hoveredSlot);
                Color color = valid
                    ? (isHovered ? new Color(0.15f, 1f, 0.15f, 0.95f) : UpgradeAvailableColor)
                    : (isHovered ? new Color(1f, 0.2f, 0.2f, 0.95f) : new Color(1f, 0.25f, 0.25f, 0.55f));

                s.SetHighlight(true, color);
            }
            else if (CanStackMaxHpAt(s))
            {
                // Existing Max HP cell below thickness 3 — eligible to stack +1 Max HP.
                bool isHovered = (s == hoveredSlot);
                s.SetHighlight(true, isHovered ? new Color(0.15f, 1f, 0.15f, 0.95f) : UpgradeAvailableColor);
            }
            else if (s == hoveredSlot)
            {
                s.SetHighlight(true, new Color(1f, 0.2f, 0.2f, 0.85f));
            }
        }
    }

    // --- WEAPON UPGRADE (BONUS WEAPON SIZE / DAMAGE) ---
    // Weapon cells can be added on empty slots orthogonally adjacent to existing cells, or stacked onto cells below damage 3.

    private bool HasBlockAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= totalWidth || y >= totalHeight) return false;
        GridSlot s = slots[x, y];
        return s != null && s.currentBlock != null;
    }

    /// <summary>
    /// Returns <c>true</c> if a weapon upgrade can be applied at <paramref name="slot"/> (either stacking +1 damage up to 3 or expanding to an adjacent empty cell).
    /// </summary>
    public bool CanAddWeaponCellAt(GridSlot slot)
    {
        if (slot == null || slots == null || slot.parentGrid != this) return false;
        if (CanStackWeaponCellAt(slot)) return true;
        if (slot.currentBlock != null) return false;

        return HasBlockAt(slot.x, slot.y - 1)
            || HasBlockAt(slot.x, slot.y + 1)
            || HasBlockAt(slot.x - 1, slot.y)
            || HasBlockAt(slot.x + 1, slot.y);
    }

    // Returns true if slot holds an existing weapon cell whose damage thickness can still be increased (below 3).
    public bool CanStackWeaponCellAt(GridSlot slot)
    {
        return slot != null && slot.parentGrid == this && slot.currentBlock != null && slot.currentBlock.thickness < 3;
    }

    // Highlights eligible weapon expansion/stacking cells in green while leaving non-adjacent empty cells unlit unless hovered.
    public void ShowAddWeaponCellPreview(GridSlot hoveredSlot)
    {
        ClearPreview();
        if (slots == null) return;

        foreach (GridSlot s in slots)
        {
            if (s == null) continue;

            bool isHovered = s == hoveredSlot;
            if (CanAddWeaponCellAt(s))
            {
                s.SetHighlight(true, isHovered ? new Color(0.15f, 1f, 0.15f, 0.95f) : UpgradeAvailableColor);
            }
            else if (isHovered)
            {
                s.SetHighlight(true, new Color(1f, 0.2f, 0.2f, 0.85f));
            }
        }
    }

    // Highlights unlocked Max HP cells in green (valid for element conversion) and empty slots in red (invalid).
    public void ShowChangeElementPreview(GridSlot hoveredSlot)
    {
        ClearPreview();
        if (!isPlayerGrid || slots == null) return;

        foreach (GridSlot s in slots)
        {
            if (s == null) continue;

            bool valid = CanChangeElementAt(s);
            bool isHovered = (s == hoveredSlot);
            Color color = valid
                ? (isHovered ? new Color(0.15f, 1f, 0.15f, 0.95f) : UpgradeAvailableColor)
                : (isHovered ? new Color(1f, 0.2f, 0.2f, 0.95f) : new Color(1f, 0.25f, 0.25f, 0.55f));

            s.SetHighlight(true, color);
        }
    }

    /// <summary>
    /// Places a new Max HP cell on an adjacent empty slot (or stacks +1 Max HP &amp; current HP onto an existing cell below 3),
    /// refreshes the Max HP perimeter outline, and persists the change to the runtime health preset.
    /// </summary>
    public bool ApplyAddMaxHpCell(GridSlot targetSlot, BlockElement newElement = BlockElement.Basic, int startThickness = 1)
    {
        if (!CanAddMaxHpAt(targetSlot)) return false;

        ClearPreview();

        // Stack onto an existing cell: increment both maxThickness and current HP by 1.
        if (CanStackMaxHpAt(targetSlot))
        {
            targetSlot.currentBlock.UpgradeMaxThickness(1);
            SaveMaxThicknessToPreset(targetSlot);
            return true;
        }

        BlockElement elem = newElement == BlockElement.None ? BlockElement.Basic : newElement;
        CellSetup newCell = new CellSetup
        {
            element = elem,
            thickness = Mathf.Clamp(startThickness, 1, 3)
        };

        SpawnSlotValueOnSlot(targetSlot, newCell, -1, isMaxHp: true);
        UpdateMaxHpOutline();

        if (IsPlayerHealthGrid && Application.isPlaying)
        {
            PlayerStats stats = PlayerStats.EnsureInstance();
            GridPreset runtimePreset = stats.EnsureRuntimeHealthPreset(singlePreset);
            if (runtimePreset != null && targetSlot.x >= 0 && targetSlot.x < runtimePreset.width && targetSlot.y >= 0 && targetSlot.y < runtimePreset.height)
            {
                int idx = targetSlot.y * runtimePreset.width + targetSlot.x;
                if (runtimePreset.cells != null && idx >= 0 && idx < runtimePreset.cells.Length)
                {
                    runtimePreset.cells[idx] = newCell;
                }
                singlePreset = runtimePreset;
            }
            SavePlayerHpToStats();
        }

        return true;
    }

    // Syncs a cell's upgraded maxThickness into the player's runtime GridPreset so it persists across scenes.
    private void SaveMaxThicknessToPreset(GridSlot targetSlot)
    {
        if (!IsPlayerHealthGrid || !Application.isPlaying || targetSlot.currentBlock == null) return;

        PlayerStats stats = PlayerStats.EnsureInstance();
        GridPreset runtimePreset = stats.EnsureRuntimeHealthPreset(singlePreset);
        if (runtimePreset != null && targetSlot.x >= 0 && targetSlot.x < runtimePreset.width && targetSlot.y >= 0 && targetSlot.y < runtimePreset.height)
        {
            int idx = targetSlot.y * runtimePreset.width + targetSlot.x;
            if (runtimePreset.cells != null && idx >= 0 && idx < runtimePreset.cells.Length)
            {
                CellSetup cell = runtimePreset.cells[idx];
                cell.thickness = targetSlot.currentBlock.maxThickness;
                runtimePreset.cells[idx] = cell;
            }
            singlePreset = runtimePreset;
        }
        SavePlayerHpToStats();
    }

    /// <summary>
    /// Converts an existing unlocked Max HP cell to <paramref name="newElement"/> while preserving both its current and maximum thickness.
    /// </summary>
    public bool ApplyChangeCellElement(GridSlot targetSlot, BlockElement newElement)
    {
        if (!CanChangeElementAt(targetSlot) || newElement == BlockElement.None) return false;

        ClearPreview();
        ReplaceBlockElement(targetSlot, newElement);
        UpdateMaxHpOutline();

        if (IsPlayerHealthGrid && Application.isPlaying)
        {
            PlayerStats stats = PlayerStats.EnsureInstance();
            GridPreset runtimePreset = stats.EnsureRuntimeHealthPreset(singlePreset);
            if (runtimePreset != null && targetSlot.x >= 0 && targetSlot.x < runtimePreset.width && targetSlot.y >= 0 && targetSlot.y < runtimePreset.height)
            {
                int idx = targetSlot.y * runtimePreset.width + targetSlot.x;
                if (runtimePreset.cells != null && idx >= 0 && idx < runtimePreset.cells.Length)
                {
                    CellSetup cell = runtimePreset.cells[idx];
                    cell.element = newElement;
                    if (cell.thickness <= 0 && targetSlot.currentBlock != null)
                    {
                        cell.thickness = Mathf.Clamp(targetSlot.currentBlock.thickness, 1, 3);
                    }
                    runtimePreset.cells[idx] = cell;
                }
                singlePreset = runtimePreset;
            }
            SavePlayerHpToStats();
        }

        return true;
    }

    // --- END-OF-ROUND ENEMY ABILITIES (E.G. BOSS MECHANICS) ---

    /// <summary>
    /// Rotates all cells belonging to <paramref name="enemyIndex"/> 90 degrees clockwise within its square bounding area.
    /// </summary>
    public void RotateEnemyClockwise(int enemyIndex)
    {
        if (slots == null || enemyIndex < 0 || enemyIndex >= enemyAreas.Count) return;

        RectInt area = enemyAreas[enemyIndex];
        if (area.width != area.height)
        {
            Debug.LogWarning($"Otočenie funguje iba pre štvorcového nepriateľa ({area.width}x{area.height}).");
            return;
        }
        if (area.xMin < 0 || area.yMin < 0 || area.xMax > totalWidth || area.yMax > totalHeight)
        {
            Debug.LogWarning("Nepriateľ presahuje grid, otočenie sa preskočí.");
            return;
        }

        var moved = new List<(SlotValue block, bool isMaxHp, int x, int y)>();
        for (int x = area.xMin; x < area.xMax; x++)
        {
            for (int y = area.yMin; y < area.yMax; y++)
            {
                GridSlot slot = slots[x, y];
                if (slot.currentBlock == null || slot.currentBlock.ownerEnemyIndex != enemyIndex) continue;

                // Map local (lx, ly) -> (size - 1 - ly, lx) with rows ordered top-to-bottom.
                int lx = x - area.xMin;
                int ly = y - area.yMin;
                moved.Add((slot.currentBlock, slot.isMaxHp, area.xMin + area.height - 1 - ly, area.yMin + lx));
                slot.currentBlock = null;
                slot.SetMaxHp(false);
            }
        }

        foreach (var (block, isMaxHp, x, y) in moved)
        {
            GridSlot target = slots[x, y];
            target.currentBlock = block;
            target.SetMaxHp(isMaxHp);
            block.transform.SetParent(target.transform, false);
            block.transform.localPosition = new Vector3(0, 0, -0.1f);
        }

        UpdateMaxHpOutline();
    }

    /// <summary>
    /// Advances the element of all non-Basic elemental cells owned by <paramref name="enemyIndex"/> while preserving cell thickness.
    /// </summary>
    public void CycleEnemyElements(int enemyIndex)
    {
        if (slots == null) return;

        foreach (var slot in slots)
        {
            SlotValue block = slot.currentBlock;
            if (block == null || block.ownerEnemyIndex != enemyIndex) continue;

            BlockElement next = GetNextElement(block.element);
            if (next == block.element) continue;

            ReplaceBlockElement(slot, next);
        }
    }

    // Swaps a slot's block prefab for another element variant while preserving maxThickness, current thickness, and ownership.
    private SlotValue ReplaceBlockElement(GridSlot slot, BlockElement newElement)
    {
        SlotValue block = slot.currentBlock;
        if (block == null || GetVariantPrefab(newElement) == null) return null;

        int maxThickness = Mathf.Clamp(block.maxThickness, 1, 3);
        int currentThickness = Mathf.Clamp(block.thickness, 0, 3);
        int owner = block.ownerEnemyIndex;
        bool wasMaxHp = slot.isMaxHp;

        Destroy(block.gameObject);
        slot.currentBlock = null;

        SpawnSlotValueOnSlot(slot, new CellSetup { element = newElement, thickness = maxThickness }, owner, wasMaxHp);
        if (slot.currentBlock != null) slot.currentBlock.SetCurrentThickness(currentThickness);
        return slot.currentBlock;
    }

    // --- END-OF-TURN ELEMENTAL CELL PASSIVES ---
    // Lava:   Deals 1 damage to a random living opponent cell after briefly highlighting the target.
    // Rock:   Has a chance to grow by +1 thickness (up to 3).
    // Nature: Each owner spreads 25% of their living Nature cells (rounded up) onto 1 random orthogonal neighbor
    //         (empty -> new 1-HP Nature cell; Basic -> converted to Nature with +1 HP; never spreads onto existing Nature).

    /// <summary>
    /// Returns <c>true</c> if this grid has at least one living, unneutralized cell with an end-of-turn passive (Lava, Rock, or Nature).
    /// </summary>
    public bool HasEndOfTurnElementEffects()
    {
        if (slots == null) return false;

        foreach (GridSlot slot in slots)
        {
            if (slot == null || !slot.HasAliveBlock) continue;
            SlotValue block = slot.currentBlock;
            if (block == null || block.IsPassiveNeutralized) continue;

            if (block.element == BlockElement.Lava || block.element == BlockElement.Rock || block.element == BlockElement.Nature)
            {
                return true;
            }
        }

        return false;
    }

    // Resolves end-of-turn elemental passives (Ice dodge is handled reactively inside SlotValue.TakeDamage).
    public IEnumerator ApplyElementEffects(GridManager opponentGrid, float lavaPreviewTime)
    {
        if (slots == null) yield break;

        // Snapshot living slots upfront so cells newly sprouted by Nature do not act again during the same turn.
        var aliveSlots = new List<GridSlot>();
        foreach (var slot in slots)
        {
            if (slot != null && slot.HasAliveBlock) aliveSlots.Add(slot);
        }

        int lavaHits = 0;
        foreach (GridSlot slot in aliveSlots)
        {
            SlotValue block = slot.currentBlock;
            if (block == null || !block.IsAlive) continue;
            if (block.IsPassiveNeutralized) continue; // Relics (e.g., Heart of Magna) suppress matching enemy elemental passives.

            switch (block.element)
            {
                case BlockElement.Lava:
                    lavaHits++;
                    break;
                case BlockElement.Rock:
                    if (Random.value < SlotValue.RockGrowChance)
                    {
                        int beforeGrow = block.thickness;
                        block.Grow(1);
                        if (block.thickness > beforeGrow) SlotValue.PlayElementSound("RockGrow");
                    }
                    break;
            }
        }

        // Nature: each owner (player or individual enemy) selects 25% of their Nature cells (rounded up, minimum 1) to attempt spreading.
        var natureByOwner = new Dictionary<int, List<GridSlot>>();
        foreach (GridSlot slot in aliveSlots)
        {
            SlotValue block = slot.currentBlock;
            if (block == null || !block.IsAlive || block.element != BlockElement.Nature || block.IsPassiveNeutralized) continue;

            if (!natureByOwner.TryGetValue(block.ownerEnemyIndex, out var list))
            {
                list = new List<GridSlot>();
                natureByOwner[block.ownerEnemyIndex] = list;
            }
            list.Add(slot);
        }
        bool natureGrew = false;
        foreach (var natureSlots in natureByOwner.Values)
        {
            int toSpread = Mathf.CeilToInt(natureSlots.Count * NatureSpreadFraction);

            // Shuffle and test up to toSpread distinct cells; if a chosen cell has no valid neighbor, it simply skips without fallback.
            for (int i = natureSlots.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (natureSlots[i], natureSlots[j]) = (natureSlots[j], natureSlots[i]);
            }

            for (int i = 0; i < toSpread && i < natureSlots.Count; i++)
            {
                if (SpreadNature(natureSlots[i])) natureGrew = true;
            }
        }
        if (natureGrew) SlotValue.PlayElementSound("NatureGrow");

        if (isPlayerGrid)
        {
            SavePlayerHpToStats();
        }

        if (lavaHits > 0 && opponentGrid != null)
        {
            yield return opponentGrid.TakeLavaHits(lavaHits, lavaPreviewTime);
        }
    }

    // Applies random lava strikes to living cells on this grid after flashing target cells in orange.
    private IEnumerator TakeLavaHits(int count, float previewTime)
    {
        var alive = new List<GridSlot>();
        foreach (var slot in slots)
        {
            if (slot != null && slot.HasAliveBlock) alive.Add(slot);
        }
        if (alive.Count == 0) yield break;

        var targets = new List<GridSlot>();
        for (int i = 0; i < count; i++)
        {
            GridSlot target = alive[Random.Range(0, alive.Count)];
            targets.Add(target);
            target.SetHighlight(true, new Color(1f, 0.55f, 0f, 0.9f));
        }

        // Trigger the lava attack sound simultaneously with the target highlights.
        SlotValue.PlayElementSound("LavaAttack");

        yield return new WaitForSeconds(previewTime);

        foreach (GridSlot target in targets)
        {
            target.SetHighlight(false, Color.white);
            if (!target.HasAliveBlock || target == protectedSlot) continue; // Shield of Courage also blocks lava hits.

            target.currentBlock.TakeDamage(1);
        }

        if (!isPlayerGrid)
        {
            UpdateMaxHpOutline();
        }
        else
        {
            SavePlayerHpToStats();
        }
    }

    // Fraction of each owner's Nature cells that attempt to spread per round (25%, rounded up).
    private const float NatureSpreadFraction = 0.25f;

    // Spreads Nature onto one random valid orthogonal neighbor: empty -> temporary 1-HP Nature cell; living Basic -> Nature with +1 HP (max 3).
    // Never spreads onto existing Nature cells; enemies may convert Basic cells belonging to any enemy on the board.
    private bool SpreadNature(GridSlot natureSlot)
    {
        SlotValue nature = natureSlot.currentBlock;

        var candidates = new List<GridSlot>();
        Vector2Int[] directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
        foreach (Vector2Int dir in directions)
        {
            int nx = natureSlot.x + dir.x;
            int ny = natureSlot.y + dir.y;
            if (nx < 0 || ny < 0 || nx >= totalWidth || ny >= totalHeight) continue;

            GridSlot neighbour = slots[nx, ny];

            // Eligible targets: empty slots (including destroyed temporary non-Max HP cells) or living Basic cells on the same side.
            bool isEmpty = neighbour.currentBlock == null || (!neighbour.isMaxHp && !neighbour.HasAliveBlock);
            bool isBasic = neighbour.HasAliveBlock
                && neighbour.currentBlock.element == BlockElement.Basic
                && (neighbour.currentBlock.ownerEnemyIndex >= 0) == (nature.ownerEnemyIndex >= 0);

            if (isEmpty || isBasic) candidates.Add(neighbour);
        }

        // No eligible neighbor — skip spreading for this cell.
        if (candidates.Count == 0) return false;

        // Spread onto one randomly chosen eligible neighbor.
        GridSlot target = candidates[Random.Range(0, candidates.Count)];
        if (target.currentBlock == null || (!target.isMaxHp && !target.HasAliveBlock))
        {
            if (target.currentBlock != null)
            {
                Destroy(target.currentBlock.gameObject);
                target.currentBlock = null;
            }
            SpawnSlotValueOnSlot(target, new CellSetup { element = BlockElement.Nature, thickness = 1 }, nature.ownerEnemyIndex, isMaxHp: false);
        }
        else
        {
            // Convert Basic into Nature and grow by +1 HP (up to 3), retaining the cell's original owner.
            SlotValue converted = ReplaceBlockElement(target, BlockElement.Nature);
            if (converted != null) converted.Grow(1);
        }
        return true;
    }

    // Element cycle order: Lava -> Ice -> Nature -> Rock -> Lava.
    public static BlockElement GetNextElement(BlockElement element)
    {
        return element switch
        {
            BlockElement.Lava => BlockElement.Ice,
            BlockElement.Ice => BlockElement.Nature,
            BlockElement.Nature => BlockElement.Rock,
            BlockElement.Rock => BlockElement.Lava,
            _ => element
        };
    }

    // Returns the world-space point centered above the top edge of this grid.
    public Vector3 GetTopCenterWorld(float extraOffset = 0f)
    {
        // Fall back to the preset's row count if slots have not been generated yet (e.g., inside an inactive panel).
        int rows = totalHeight > 0 ? totalHeight : (singlePreset != null ? singlePreset.height : 0);
        float topEdge = rows * spacing * 0.5f;
        return transform.TransformPoint(new Vector3(0f, topEdge + extraOffset, 0f));
    }

    /// <summary>
    /// Centers this grid inside <paramref name="boxBounds"/> (such as <c>PlayerWeaponBg</c> or <c>EnemyWeaponBg</c>)
    /// and uniformly scales it down whenever an expanded footprint would overflow the inner padded frame.
    /// </summary>
    public void FitInsideBounds(Bounds boxBounds, float maxScale = 0.5f, float innerFillRatio = 0.82f)
    {
        int cols = Mathf.Max(1, TotalWidth);
        int rows = Mathf.Max(1, TotalHeight);

        // Unscaled local width and height of the generated grid.
        float unscaledWidth = cols * spacing;
        float unscaledHeight = rows * spacing;

        // Usable inner area of the container box (innerFillRatio leaves margin for the decorative border).
        float availableWidth = boxBounds.size.x * Mathf.Clamp(innerFillRatio, 0.1f, 1f);
        float availableHeight = boxBounds.size.y * Mathf.Clamp(innerFillRatio, 0.1f, 1f);

        float fitScaleX = unscaledWidth > 0.0001f ? availableWidth / unscaledWidth : maxScale;
        float fitScaleY = unscaledHeight > 0.0001f ? availableHeight / unscaledHeight : maxScale;

        // Keep smaller grids at maxScale while uniformly shrinking larger grids so no cell overflows the frame.
        float targetWorldScale = Mathf.Min(maxScale, fitScaleX, fitScaleY);

        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        float sx = Mathf.Abs(parentScale.x) > 0.0001f ? targetWorldScale / Mathf.Abs(parentScale.x) : targetWorldScale;
        float sy = Mathf.Abs(parentScale.y) > 0.0001f ? targetWorldScale / Mathf.Abs(parentScale.y) : targetWorldScale;

        transform.localScale = new Vector3(sx, sy, 1f);
        transform.position = new Vector3(boxBounds.center.x, boxBounds.center.y, 0f);
    }

    // --- HELPER METHODS ---
    private GridSlot CreateSlotAt(int x, int y, Vector3 centerOffset)
    {
        Vector3 localPos = new Vector3(x * spacing, (totalHeight - 1 - y) * spacing, 0) - centerOffset;
        var spawnedTile = Instantiate(gridSlotPrefab, transform);
        spawnedTile.transform.localPosition = localPos;
        spawnedTile.name = $"Tile_{x}_{y}";

        GridSlot slot = spawnedTile.GetComponent<GridSlot>();
        if (slot == null) slot = spawnedTile.AddComponent<GridSlot>();
        slot.Init(x, y, this);

        slots[x, y] = slot;
        return slot;
    }

    private void SpawnSlotValueOnSlot(GridSlot slot, CellSetup cellData, int ownerIndex, bool isMaxHp = false)
    {
        GameObject prefabToSpawn = GetVariantPrefab(cellData.element);
        if (prefabToSpawn == null) return;

        var hpBlock = Instantiate(prefabToSpawn, slot.transform);
        hpBlock.transform.localPosition = new Vector3(0, 0, -0.1f);
        hpBlock.name = $"HP_{cellData.element}_{slot.x}_{slot.y}";

        var slotValueScript = hpBlock.GetComponent<SlotValue>();
        if (slotValueScript != null)
        {
            // Pass destroyedHpPrefab so SlotValue can display the depleted marker at 0 HP; initial maxThickness comes from preset thickness (1..3).
            slotValueScript.Setup(cellData.thickness, ownerIndex, destroyedHpPrefab);
            slot.currentBlock = slotValueScript;
            slot.SetMaxHp(isMaxHp);
        }
    }

    public void ClearGrid()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (Application.isPlaying)
            {
                child.transform.SetParent(null);
                Destroy(child);
            }
            else
            {
                DestroyImmediate(child);
            }
        }
    }

    private bool? forceWeaponVisual;

    public void SetForceWeaponVisual(bool? forceWeapon)
    {
        forceWeaponVisual = forceWeapon;
    }

    private GameObject GetVariantPrefab(BlockElement element)
    {
        bool isWeapon = forceWeaponVisual.HasValue
            ? forceWeaponVisual.Value
            : (gameObject.name == "WeaponGrid"
                || (singlePreset != null && singlePreset.actionType == CellSetup.Gridtype.Weapon));

        if (isWeapon)
        {
#if UNITY_EDITOR
            if (weaponHpPrefab == null)
            {
                weaponHpPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/SlotWeapon.prefab");
            }
#endif
            if (weaponHpPrefab != null) return weaponHpPrefab;
        }

#if UNITY_EDITOR
        if (element == BlockElement.Basic && basicHpPrefab == null)
        {
            basicHpPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/Hp/SlotBasic.prefab");
        }
#endif

        return element switch
        {
            BlockElement.Basic => basicHpPrefab,
            BlockElement.Lava => lavaHpPrefab,
            BlockElement.Ice => iceHpPrefab,
            BlockElement.Rock => rockHpPrefab,
            BlockElement.Nature => natureHpPrefab,
            _ => null
        };
    }
}
