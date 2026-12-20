using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    [Header("Grid Owner Settings")]
    public bool isPlayerGrid = false; // True = Hráčov grid / Náhľad zbrane, False = Veľký Enemy grid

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

    // Nepriatelia vybraní pre room, ktorých nastaví TurnManager pred generovaním gridu
    private List<PlacedEnemy> roomEnemies;
    // Nepriatelia aktuálnej room - index v zozname = ownerEnemyIndex na políčkach
    private readonly List<EnemyData> enemies = new List<EnemyData>();
    // Oblasť gridu, ktorú zaberá každý nepriateľ (pre otáčanie)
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

    // Jemný zelený nádych na políčkach, kam sa dá umiestniť upgrade (Max HP, políčko zbrane, zmena živlu).
    // Farba sa násobí s obrázkami vežičky - alfa 1 = vežička ostane nepriesvitná, takže je stále vidno vrstvy (1/2/3 HP).
    // Čím bližšie sú R a B k 1, tým jemnejší nádych; čím nižšie, tým zelenšie.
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

    // Zapne alebo vypne pulzovanie medzi aktuálnymi a maximálnymi životmi na všetkých Max HP políčkach hráča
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

    // Umožní nastaviť grid hráča (napr. z PlayerStats) ešte pred generovaním v Start()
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

    // Zvýrazní obrys Max HP práve útočiaceho nepriateľa červenou farbou (-1 = žiadny nepriateľ neútočí)
    public void SetAttackingEnemy(int enemyIndex)
    {
        attackingEnemyIndex = enemyIndex;
        UpdateMaxHpOutline();
    }

    // Nastaví nepriateľov z room ešte pred generovaním v Start()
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

    // --- GENEROVANIE OBYČAJNÉHO GRIDU (PRE HRÁČA ALEBO NÁHĽAD ZBRANE) ---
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

        // HP grid hráča: obnoví stratené HP z predchádzajúcich encounterov (náhľady zbraní sa nemenia)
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

    // Vykreslí čiaru po obvode všetkých Max HP políčok hráča alebo živých nepriateľov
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

                // Ak ide o grid nepriateľov a daný nepriateľ je už mŕtvy, jeho obrys Max HP zmizne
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

    // --- PRENÁŠANIE STRATENÉHO HP MEDZI ENCOUNTERMI ---

    // Aktuálne HP každého políčka podľa presetu (index = y * width + x)
    // Rast z Nature mimo Max HP sa neukladá - ukladajú sa iba políčka z Max HP presetu (hrúbka 0 až 3)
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

    // Nastaví aktuálne HP políčok podľa uloženého stavu (null = východzie HP z presetu)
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

    // Uloží aktuálne HP hráčovho gridu do PlayerStats, aby sa prenášalo medzi miestnosťami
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

    // --- GENEROVANIE FIXNÉHO VEĽKÉHO GRIDU PRE NEPRIATEĽOV Z ROOM ---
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

            // Pridáme aj prázdny záznam, aby index sedel s ownerEnemyIndex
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

    // --- LOGIKA ZÁSAHU ZBRAŇOU (PREVIEW + DAMAGE) ---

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

    // damageBonus = +damage na každé políčko zbrane (Hot Pepper), najviac do MaxWeaponCellDamage
    public void ShowWeaponPreview(GridSlot centerSlot, GridPreset weaponPreset, int damageBonus = 0)
    {
        ClearPreview();
        if (isPlayerGrid) return;

        var overlapped = GetOverlappedSlots(centerSlot, weaponPreset);
        DrawShapeOutline(overlapped);

        foreach (var (slot, weaponCell) in overlapped)
        {
            // Výrazne červená iba ak je na políčku ŽIVÝ blok (thickness > 0)
            Color previewColor = slot.HasAliveBlock
                ? new Color(1f, 0.25f, 0.25f, 0.9f)
                : new Color(1f, 0.6f, 0.2f, 0.45f);

            slot.SetHighlight(true, previewColor);

            // Na políčku sa ukáže, koľko damagu tam zbraň dá (iba ak viac ako 1)
            slot.SetDamageLabel(GetDamage(weaponCell, slot, damageBonus));
        }
    }

    // Obrys tvaru (zbraň, potion...): čiara na tých stranách políčka, kde susedné políčko už nie je súčasťou tvaru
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

    // Čiara tenšia ako pixel (alebo s necelým počtom pixelov) sa vykreslí raz hrubšia, raz tenšia podľa toho,
    // kde na obrazovke leží. Zaokrúhlime ju na celé pixely (najmenej 1 px) - v lokálnych jednotkách políčka.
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
            // Zásah dostanú iba políčka, ktoré ešte nie sú zničené (HasAliveBlock) a nie sú chránené štítom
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

    // Koľko HP by zbraň na tomto mieste reálne ubrala (iba živé políčka, nie viac ako ich HP, bez políčka so štítom)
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

    // Najvyšší damage jedného políčka zbrane (rovnaký limit ako pri upgrade zbrane)
    public const int MaxWeaponCellDamage = 3;

    // Zbrane a útoky nemajú živly - poškodenie je hrúbka políčka útoku
    // Bonus (Hot Pepper) zvýši damage políčka najviac do MaxWeaponCellDamage - políčko, ktoré už má max, sa nezmení
    private static int GetDamage(CellSetup attackCell, GridSlot targetSlot, int damageBonus = 0)
    {
        int damage = Mathf.Max(0, attackCell.thickness);
        if (damageBonus > 0 && damage < MaxWeaponCellDamage)
        {
            damage = Mathf.Min(damage + damageBonus, MaxWeaponCellDamage);
        }
        return damage;
    }

    // --- LOGIKA ÚTOKU NEPRIATEĽA NA HRÁČA ---

    // Vyberie stredové políčko pre útok nepriateľa (null = útok nemá čo zasiahnuť)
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

    // Koľko životov by útok na danom mieste reálne zobral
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
        DrawShapeOutline(overlapped); // Rovnaký obrys (farba aj hrúbka) ako pri zbrani hráča

        foreach (var (slot, attackCell) in overlapped)
        {
            Color previewColor = slot.HasAliveBlock
                ? new Color(0.65f, 0.15f, 0.9f, 0.9f)
                : new Color(0.65f, 0.45f, 0.9f, 0.45f);

            slot.SetHighlight(true, previewColor);

            // Rovnako ako pri zbrani hráča: číslo damagu na políčku, iba ak je viac ako 1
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

    // --- KONTROLA ŽIVOTOV (VÝHRA / PREHRA) ---

    // --- SHIELD OF COURAGE ---
    // Chránené políčko nedostane žiadny damage (útoky ani láva), kým sa nevyberie nové

    private GridSlot protectedSlot;

    // Vyberie náhodné živé políčko a ochráni ho (iba ak je živých aspoň minAlive); inak ochranu zruší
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

    // --- LOGIKA PRE LIEČENIE POTIONOM A MAX HP ---

    public void ShowPotionPreview(GridSlot centerSlot, GridPreset potionPreset)
    {
        ClearPreview();
        if (!isPlayerGrid) return;

        var overlapped = GetOverlappedSlots(centerSlot, potionPreset);
        DrawShapeOutline(overlapped); // Rovnaký obrys ako pri náhľade zbrane

        foreach (var (slot, potionCell) in overlapped)
        {
            // Zelená ak bolo políčko v Max HP a je zničené (0) alebo poškodené
            Color previewColor = slot.CanBeHealed
                ? new Color(0.2f, 1f, 0.2f, 0.85f)
                : new Color(0.7f, 0.7f, 0.7f, 0.35f);

            slot.SetHighlight(true, previewColor);

            // Rovnako ako pri zbraniach: koľko políčko vylieči, iba ak viac ako 1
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
            // Vylieči len políčka, ktoré patria do Max HP (vrátane zničených so živlom)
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

    // Vylieči percento z celkového Max HP po jednom HP do náhodných poškodených políčok (napr. relikvia Časa).
    // Nikdy nepresiahne maximum - pri 85 % HP a liečení 20 % bude hráč na plnom HP. Vráti, koľko HP vyliečil.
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
            if (damaged.Count == 0) break; // Hráč je už na plnom HP

            damaged[Random.Range(0, damaged.Count)].currentBlock.Heal(1);
            healed++;
        }

        if (healed > 0) SavePlayerHpToStats();
        return healed;
    }

    // Iba zobrazenie (napr. súhrn runu vo FinalScene): všetky políčka ukáže na ich maxime (max health),
    // nič sa neukladá do PlayerStats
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

    // Doplní všetky odomknuté Max HP políčka v gride hráča na ich vlastné maximum (maxThickness, nie vždy 3)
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

    // Pridanie nového políčka do Max HP (na predtým prázdny slot) alebo zvýšenie maxThickness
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

    // --- LOGIKA PRE CHEST / SHOP REWARD TARGETING (ADD MAX HP & CHANGE ELEMENT) ---

    private bool HasUnlockedMaxHpAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= totalWidth || y >= totalHeight) return false;
        GridSlot s = slots[x, y];
        return s != null && s.IsUnlockedMaxHp;
    }

    // Pravidlo pre Reward Type A (Add Max HP Cell):
    // Políčko musí byť prázdne a zdieľať aspoň 1 hranu (Hore, Dole, Vľavo, Vpravo) s existujúcim Max HP políčkom
    // Alebo existujúce Max HP políčko s maximom pod 3 - Max HP sa naň "uloží" a zvýši jeho maximum o 1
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

    // Existujúce Max HP políčko, ktorému sa dá zvýšiť maximum (max 3)
    private bool CanStackMaxHpAt(GridSlot slot)
    {
        return slot.IsUnlockedMaxHp && slot.currentBlock.maxThickness < 3;
    }

    // Pravidlo pre Reward Type B (Change Cell Element):
    // Políčko musí byť existujúce Max HP políčko (currentBlock != null)
    public bool CanChangeElementAt(GridSlot slot)
    {
        if (!isPlayerGrid || slot == null || slots == null) return false;
        return slot.currentBlock != null && slot.IsUnlockedMaxHp;
    }

    // Náhľad pre Reward Type A (Add Max HP Cell):
    // Prázdne susediace políčka = zelená (valid), ostatné prázdne políčka = červená (invalid)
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
                // Existujúce políčko s maximom pod 3 - dá sa naň uložiť ďalšie Max HP
                bool isHovered = (s == hoveredSlot);
                s.SetHighlight(true, isHovered ? new Color(0.15f, 1f, 0.15f, 0.95f) : UpgradeAvailableColor);
            }
            else if (s == hoveredSlot)
            {
                s.SetHighlight(true, new Color(1f, 0.2f, 0.2f, 0.85f));
            }
        }
    }

    // --- UPGRADE ZBRANE (Bonus Weapon size) ---
    // Grid zbrane: políčko sa dá pridať na prázdne miesto, ktoré susedí hranou s existujúcim políčkom zbrane

    private bool HasBlockAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= totalWidth || y >= totalHeight) return false;
        GridSlot s = slots[x, y];
        return s != null && s.currentBlock != null;
    }

    // Alebo existujúce políčko zbrane s damage pod 3 - upgrade sa naň "uloží" a zvýši jeho damage o 1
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

    // Existujúce políčko zbrane, ktorému sa dá zvýšiť damage (max 3)
    public bool CanStackWeaponCellAt(GridSlot slot)
    {
        return slot != null && slot.parentGrid == this && slot.currentBlock != null && slot.currentBlock.thickness < 3;
    }

    // Zelená = sem sa dá pridať políčko (alebo zvýšiť damage existujúceho), ostatné miesta ostanú bez zvýraznenia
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

    // Náhľad pre Reward Type B (Change Cell Element):
    // Existujúce Max HP políčka = zelená (valid), prázdne políčka = červená (invalid)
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

    // Aplikovanie Reward Type A (Add Max HP Cell):
    // Pridá nové Basic políčko na prázdny susediaci slot a prepočíta biely obrys Max HP
    public bool ApplyAddMaxHpCell(GridSlot targetSlot, BlockElement newElement = BlockElement.Basic, int startThickness = 1)
    {
        if (!CanAddMaxHpAt(targetSlot)) return false;

        ClearPreview();

        // Uloženie na existujúce políčko: maximum +1 (a aj aktuálne HP +1)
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

    // Uloží maximum políčka do runtime presetu hráča (hrúbka v presete = maximum políčka), aby sa prenášalo medzi scénami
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

    // Aplikovanie Reward Type B (Change Cell Element):
    // Zmení živel existujúceho Max HP políčka, pričom zachová jeho aktuálnu thickness aj maxThickness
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

    // --- SCHOPNOSTI NEPRIATEĽOV NA KONCI KOLA (NAPR. BOSS) ---

    // Otočí všetky políčka nepriateľa o 90° v smere hodinových ručičiek v rámci jeho oblasti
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

                // Lokálne (lx, ly) -> (veľkosť - 1 - ly, lx); riadky idú zhora nadol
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

    // Zmení živel všetkých živlových políčok nepriateľa (Basic ostáva), hrúbka sa zachová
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

    // Vymení políčko za prefab iného živlu, hrúbka a vlastník sa zachovajú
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

    // --- SCHOPNOSTI ŽIVLOVÝCH POLÍČOK (NA KONCI KOLA) ---
    // Lava: 1 poškodenie náhodnému živému políčku súpera, cieľ sa krátko ukáže
    // Rock: so šancou +1 hodnota (max 3)
    // Nature: každé kolo sa pre každého vlastníka rozrastie 25 % jeho Nature políčok na 1 náhodného suseda
    //         (prázdne -> nové Nature s 1 HP, Basic -> zmení sa na Nature s +1 HP; na Nature sa nerozrastá)
    // Zistí, či má tento grid aspoň jedno živé, neneutralizované políčko s pasívkou po ťahu (Lava, Rock, Nature)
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

    // Ice: uhýbanie sa rieši priamo pri zásahu (SlotValue.TakeDamage)
    public IEnumerator ApplyElementEffects(GridManager opponentGrid, float lavaPreviewTime)
    {
        if (slots == null) yield break;

        // Živé políčka si uložíme vopred, aby novo zarastené políčka v tomto kole nekonali znova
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
            if (block.IsPassiveNeutralized) continue; // Relikvia (napr. Heart of Magna) vypne pasívku živlu nepriateľa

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

        // Nature: každý vlastník (hráč / každý nepriateľ) vyberie 25 % svojich Nature políčok (zaokrúhlené nahor, aspoň 1).
        // Ak sa vybrané políčko nemá kam rozrásť, v tomto kole nerastie.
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

            // Náhodne vyberieme toSpread rôznych políčok; ak sa niektoré nemá kam rozrásť, v tomto kole nerastie (iné sa neskúša)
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

    // Lávové zásahy do náhodných živých políčok tohto gridu - ciele sa najprv krátko ukážu oranžovou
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

        // Zvuk lávového útoku zaznie spolu so zvýraznením cieľov
        SlotValue.PlayElementSound("LavaAttack");

        yield return new WaitForSeconds(previewTime);

        foreach (GridSlot target in targets)
        {
            target.SetHighlight(false, Color.white);
            if (!target.HasAliveBlock || target == protectedSlot) continue; // Štít chráni aj pred lávou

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

    // Koľko Nature políčok každého vlastníka sa za kolo rozrastie (0.25 = 25 %, zaokrúhlené nahor)
    private const float NatureSpreadFraction = 0.25f;

    // Rozrastie sa na jedného náhodného suseda: prázdne -> nové Nature s 1 HP, živé Basic -> Nature s +1 HP (max 3).
    // Na iné Nature políčka sa nerozrastá. Nepriatelia môžu rásť aj do Basic políčok iného nepriateľa.
    // Vráti true, ak sa Nature naozaj rozrástlo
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

            // Prázdne políčko (alebo zničené dočasné políčko mimo Max HP) alebo živé Basic políčko
            // (hráčovo vlastné; pri nepriateľoch hociktorého nepriateľa)
            bool isEmpty = neighbour.currentBlock == null || (!neighbour.isMaxHp && !neighbour.HasAliveBlock);
            bool isBasic = neighbour.HasAliveBlock
                && neighbour.currentBlock.element == BlockElement.Basic
                && (neighbour.currentBlock.ownerEnemyIndex >= 0) == (nature.ownerEnemyIndex >= 0);

            if (isEmpty || isBasic) candidates.Add(neighbour);
        }

        // Žiadny vhodný sused - v tomto kole sa nič nestane
        if (candidates.Count == 0) return false;

        // Rozrastie sa na jednu stranu o jedno políčko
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
            // Basic sa zmení na Nature a dostane +1 HP (max 3); políčko ostáva svojmu pôvodnému vlastníkovi
            SlotValue converted = ReplaceBlockElement(target, BlockElement.Nature);
            if (converted != null) converted.Grow(1);
        }
        return true;
    }

    // Poradie živlov: Lava -> Ice -> Nature -> Rock -> Lava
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

    // Svetová pozícia nad stredom horného okraja gridu (napr. pre text staminy)
    public Vector3 GetTopCenterWorld(float extraOffset = 0f)
    {
        // Ak grid ešte nie je vygenerovaný (napr. vo vypnutom paneli), vezmeme výšku z presetu
        int rows = totalHeight > 0 ? totalHeight : (singlePreset != null ? singlePreset.height : 0);
        float topEdge = rows * spacing * 0.5f;
        return transform.TransformPoint(new Vector3(0f, topEdge + extraOffset, 0f));
    }

    // Vycentruje grid do stredu daného štvorca (napr. PlayerWeaponBg / EnemyWeaponBg)
    // a automaticky zmenší mierku (scale), ak by zväčšený grid presahoval vnútornú plochu štvorca.
    public void FitInsideBounds(Bounds boxBounds, float maxScale = 0.5f, float innerFillRatio = 0.82f)
    {
        int cols = Mathf.Max(1, TotalWidth);
        int rows = Mathf.Max(1, TotalHeight);

        // Celková neškálovaná šírka a výška vygenerovaného gridu v lokálnych jednotkách
        float unscaledWidth = cols * spacing;
        float unscaledHeight = rows * spacing;

        // Vnútorná využiteľná plocha štvorca (innerFillRatio necháva okraj pre rámik štvorca)
        float availableWidth = boxBounds.size.x * Mathf.Clamp(innerFillRatio, 0.1f, 1f);
        float availableHeight = boxBounds.size.y * Mathf.Clamp(innerFillRatio, 0.1f, 1f);

        float fitScaleX = unscaledWidth > 0.0001f ? availableWidth / unscaledWidth : maxScale;
        float fitScaleY = unscaledHeight > 0.0001f ? availableHeight / unscaledHeight : maxScale;

        // Menšie gridy si držia základnú mierku maxScale (0.5), väčšie sa rovnomerne zmenšia, aby nevykukovalo žiadne políčko
        float targetWorldScale = Mathf.Min(maxScale, fitScaleX, fitScaleY);

        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        float sx = Mathf.Abs(parentScale.x) > 0.0001f ? targetWorldScale / Mathf.Abs(parentScale.x) : targetWorldScale;
        float sy = Mathf.Abs(parentScale.y) > 0.0001f ? targetWorldScale / Mathf.Abs(parentScale.y) : targetWorldScale;

        transform.localScale = new Vector3(sx, sy, 1f);
        transform.position = new Vector3(boxBounds.center.x, boxBounds.center.y, 0f);
    }

    // --- POMOCNÉ METÓDY ---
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
            // Odovzdáme aj destroyedHpPrefab, aby ho SlotValue vedel zobraziť pri klesnutí na 0
            // Maximum políčka = hrúbka v presete (1 až 3); zvýšiť sa dá uložením Max HP odmeny na políčko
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
