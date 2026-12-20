using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// High-level phase of a combat encounter.
/// </summary>
public enum TurnState { PlayerTurn, EnemyTurn, Victory, Defeat, Fled }

/// <summary>
/// Orchestrates turn-based combat encounters: room and enemy setup, player stamina bar and cost previews,
/// enemy attack execution and animations, elemental end-of-turn effects, and victory/defeat/flee transitions.
/// </summary>
public class TurnManager : MonoBehaviour
{
    [Header("Gridy v súboji")]
    public GridManager playerGrid;
    public GridManager enemyGrid;

    [Header("Room (vyberie sa náhodná room so zvolenou obtiažnosťou)")]
    public RoomDifficulty difficulty = RoomDifficulty.Easy;
    public List<RoomData> rooms = new List<RoomData>();

    [Tooltip("Všetci nepriatelia, z ktorých sa náhodne vyberá podľa tieru miesta v room")]
    public List<EnemyData> enemyPool = new List<EnemyData>();

    [Header("Stamina hráča")]
    [Tooltip("Použije sa iba ak neexistuje PlayerStats (napr. pri spustení scény priamo v editore)")]
    public int maxStamina = 5;
    public int currentStamina;

    [Header("Časovanie útokov nepriateľov")]
    [SerializeField] private float attackPreviewTime = 0.7f; // Duration an enemy attack target is highlighted before impact.
    [SerializeField] private float delayBetweenAttacks = 0.4f;
    [SerializeField] private float lavaPreviewTime = 0.4f; // Duration a lava burn target is highlighted before damage applies.

    [Header("Názov útoku nepriateľa (text v Canvase)")]
    [Tooltip("Text, do ktorého sa vypíše názov útoku nepriateľa (vzhľad a pozícia sa nastavujú v Unity)")]
    [SerializeField] private TMP_Text enemyAttackLabel;
    [Tooltip("Ikonka pri názve útoku - ukazuje, či je útok mierený alebo náhodný")]
    [SerializeField] private Image enemyAttackTargetingIcon;
    [Tooltip("Ikonka pre mierený útok (BestHit)")]
    [SerializeField] private Sprite targetedAttackIcon;
    [Tooltip("Ikonka pre náhodný útok (Random)")]
    [SerializeField] private Sprite randomAttackIcon;

    [Header("Udalosti (napr. pre UI obrazovky)")]
    public UnityEvent onPlayerTurnStart;
    public UnityEvent onVictory;
    public UnityEvent onDefeat;
    public UnityEvent onFlee;

    [Header("Koniec súboja (výhra / útek cez Smoke Bomb)")]
    [Tooltip("Build Index scény, kam sa hráč vráti po výbere odmeny alebo po úteku (mapa)")]
    [FormerlySerializedAs("fleeSceneBuildIndex")]
    [SerializeField] private int mapSceneBuildIndex = SceneIds.Map;

    [Tooltip("Popup s výberom odmeny po výhre - ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private VictoryRewardUI victoryReward;

    [Tooltip("Koľkokrát si hráč vyberie odmenu po výhre v Medium roomke (pri každom výbere sú na výber všetky odmeny)")]
    [Min(1)]
    [SerializeField] private int mediumRoomRewardPicks = 2;

    [Tooltip("Po smrti sa po tomto čase (sekundy) zapne DefeatCanvas (ak v scéne nie je, hráč sa presunie do FinalScene)")]
    [SerializeField] private float defeatToFinalSceneDelay = 2f;

    [Tooltip("Popup po smrti (DefeatCanvas s DefeatPopupUI) - ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private DefeatPopupUI defeatPopup;

    // Total gold earned from defeated enemies in this encounter.
    private int pendingGoldReward;
    private bool rewardChosen; // Guards against duplicate continue/transition triggers.

    [Header("Zobrazenie staminy v PlayerSection (objekt Stamina)")]
    [Tooltip("Rodičovský objekt Stamina v PlayerSection - ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private Transform staminaContainer;
    [Tooltip("Prefab políčka staminy (GridSlot)")]
    [SerializeField] private GameObject staminaGridSlotPrefab;
    [Tooltip("Prefab výplne staminy (SlotStamina)")]
    [SerializeField] private GameObject slotStaminaPrefab;
    [Tooltip("Rýchlosť pulzovania alfy staminy pri hoveri nad zbraňou")]
    [SerializeField] private float staminaPulseSpeed = 7f;
    [Tooltip("Minimálna hodnota alfy pri pulzovaní staminy")]
    [SerializeField] private float staminaMinPulseAlpha = 0.2f;
    [Tooltip("Farba zvyšnej staminy, keď hráč už nemá dosť staminy na žiadnu alebo zvolenú zbraň")]
    [SerializeField] private Color staminaUnusableColor = new Color(1f, 0.25f, 0.25f, 1f);

    // Stamina cost currently previewed from a hovered or selected weapon (0 = no preview active).
    private int previewStaminaCost;
    private float staminaPulseStartTime;
    private readonly List<SpriteRenderer[]> activeStaminaSlotRenderers = new List<SpriteRenderer[]>();
    // Overlay SlotStamina instances on empty slots used to pulse missing stamina points in red.
    private readonly List<GameObject> missingStaminaObjects = new List<GameObject>();
    private readonly List<SpriteRenderer[]> missingStaminaRenderers = new List<SpriteRenderer[]>();
    // Cached base colors of stamina renderers so red insufficient-stamina tinting can be reverted cleanly.
    private readonly Dictionary<SpriteRenderer, Color> staminaOriginalColors = new Dictionary<SpriteRenderer, Color>();

    /// <summary>
    /// True during the player's turn when remaining stamina is above zero but insufficient to fire any owned weapon.
    /// </summary>
    public bool NoWeaponAffordable
    {
        get
        {
            if (!CanPlayerAct || currentStamina <= 0) return false;
            if (PlayerStats.Instance == null || PlayerStats.Instance.unlockedWeapons == null) return false;

            bool hasAnyWeapon = false;
            foreach (GridPreset weapon in PlayerStats.Instance.unlockedWeapons)
            {
                if (weapon == null) continue;
                hasAnyWeapon = true;
                if (currentStamina >= GetStaminaCost(weapon)) return false;
            }
            return hasAnyWeapon;
        }
    }

    // Mystic Powder flag — makes the next weapon attack cost 0 stamina until consumed.
    private bool nextAttackFree;

    private ShopUIController shopUI;

    public TurnState State { get; private set; }
    public bool CanPlayerAct => State == TurnState.PlayerTurn && !InputLocked;

    // --- TUTORIAL HOOKS ---
    // Locks player combat actions and turn-ending while tutorial dialogue is active.
    public bool InputLocked { get; set; }
    // Allows TutorialManager to handle combat end without reward/defeat popups, gold payouts, or map transitions.
    public bool HandleCombatEndExternally { get; set; }
    // Raised after each successful weapon attack.
    public event System.Action WeaponUsed;
    // Exposes the Stamina container transform in PlayerSection (e.g., for tutorial highlighting).
    public Transform StaminaContainer
    {
        get
        {
            ResolveStaminaReferences();
            return staminaContainer;
        }
    }

    private void Awake()
    {
        // Keep the enemy attack label hidden until an enemy actively executes an attack.
        HideEnemyAttackLabel();

        // Fall back to searching for an active player HP grid if none is assigned or the assigned one is inactive.
        if (playerGrid == null || !playerGrid.gameObject.activeInHierarchy)
        {
            GridManager[] allGrids = FindObjectsByType<GridManager>(FindObjectsSortMode.None);
            foreach (GridManager gm in allGrids)
            {
                if (gm != null && gm.isPlayerGrid && gm.gameObject.name != "WeaponGrid")
                {
                    playerGrid = gm;
                    break;
                }
            }
        }

        PlayerStats stats = PlayerStats.EnsureInstance();

        if (stats != null)
        {
            maxStamina = stats.GetEffectiveMaxStamina();
        }
        currentStamina = maxStamina;
        UpdateStaminaUI();

        // Apply the player's persistent runtime health grid preset when entering from character selection or the map.
        if (playerGrid != null && stats.playerHealthPreset != null)
        {
            playerGrid.SetSinglePreset(stats.playerHealthPreset);
        }

        // Consume any one-shot room/difficulty override passed from the map before falling back to Inspector values.
        RoomData selectedRoom = EncounterSelection.NextRoom;
        EncounterSelection.NextRoom = null;

        if (EncounterSelection.NextDifficulty.HasValue)
        {
            difficulty = EncounterSelection.NextDifficulty.Value;
            EncounterSelection.NextDifficulty = null;
        }

        if (selectedRoom != null) difficulty = selectedRoom.difficulty;

        if (enemyGrid != null)
        {
            RoomData room = selectedRoom != null ? selectedRoom : PickRandomRoom();
            if (room != null) enemyGrid.SetRoomEnemies(room.PickEnemies(enemyPool));
        }
    }

    // Plays dedicated boss music for boss fights or randomly picks one of two standard combat tracks.
    private void PlayEncounterMusic()
    {
        // Keep the tutorial's own background track uninterrupted during practice combat.
        if (MusicManager.Instance == null || HandleCombatEndExternally) return;

        if (difficulty == RoomDifficulty.Boss)
        {
            MusicManager.Instance.PlayMusic("BossBackground");
        }
        else
        {
            MusicManager.Instance.PlayMusic(Random.value < 0.5f ? "EncounterBackground1" : "EncounterBackground2");
        }
    }

    private RoomData PickRandomRoom()
    {
        var candidates = rooms.FindAll(r => r != null && r.difficulty == difficulty);
        if (candidates.Count == 0)
        {
            Debug.LogWarning($"Nie je priradená žiadna room s obtiažnosťou {difficulty}.");
            return null;
        }
        return candidates[Random.Range(0, candidates.Count)];
    }

    private IEnumerator Start()
    {
        // Exclude the tutorial practice battle from run encounter statistics.
        if (!HandleCombatEndExternally && PlayerStats.Instance != null) PlayerStats.Instance.RecordEncounterVisited();

        PlayEncounterMusic();

        // Wait one frame so player and enemy grids finish generating their slots first.
        yield return null;

        RefreshUpperPartEnemies(-1);
        StartPlayerTurn();
    }

    private void RefreshUpperPartEnemies(int attackingEnemyIndex = -1)
    {
        if (shopUI == null) shopUI = FindFirstObjectByType<ShopUIController>();
        if (shopUI != null) shopUI.UpdateEnemyPortraits(attackingEnemyIndex);
    }

    public bool HasStaminaFor(GridPreset preset)
    {
        return CanPlayerAct && preset != null && currentStamina >= GetStaminaCost(preset);
    }

    /// <summary>
    /// Returns the effective stamina cost of <paramref name="preset"/> (0 while Mystic Powder is active).
    /// </summary>
    public int GetStaminaCost(GridPreset preset)
    {
        return nextAttackFree ? 0 : preset.staminaCost;
    }

    public void GrantFreeAttack()
    {
        nextAttackFree = true;
        UpdateStaminaUI();
    }

    // Hot Pepper flag — adds +1 damage to every cell hit by the next weapon attack.
    private bool nextAttackBoosted;
    public int NextAttackDamageBonus => nextAttackBoosted ? 1 : 0;

    public void GrantNextAttackDamageBonus()
    {
        nextAttackBoosted = true;
    }

    // Checks stamina availability for non-targeted consumables using ConsumableData.staminaCost.
    public bool HasStamina(int cost)
    {
        return CanPlayerAct && currentStamina >= cost;
    }

    public void SpendStamina(int cost)
    {
        if (cost <= 0) return;

        currentStamina = Mathf.Max(0, currentStamina - cost);
        UpdateStaminaUI();
        if (currentStamina <= 0) EndPlayerTurn();
    }

    /// <summary>
    /// Called by <see cref="WeaponTargetingController"/> after a weapon attack lands; plays the slash effect,
    /// deducts stamina, consumes single-attack buffs, and checks for victory or turn end.
    /// </summary>
    public void OnPlayerUsedWeapon(GridPreset preset)
    {
        if (shopUI == null) shopUI = FindAnyObjectByType<ShopUIController>();
        if (shopUI != null && preset != null && preset.weaponIcon != null)
        {
            shopUI.PlayPlayerWeaponSlash(preset.weaponIcon);
        }

        currentStamina = Mathf.Max(0, currentStamina - GetStaminaCost(preset));
        nextAttackFree = false;
        nextAttackBoosted = false;
        UpdateStaminaUI();
        WeaponUsed?.Invoke();
        if (CheckCombatEnd()) return;

        // Automatically end the player's turn once all stamina has been spent.
        if (currentStamina <= 0) EndPlayerTurn();
    }

    /// <summary>
    /// Called by <see cref="WeaponTargetingController"/> after using a grid-targeted consumable (e.g., Bomb or Health Potion).
    /// Preserves weapon-only buffs while still checking for combat end in case an offensive consumable defeats the last enemy.
    /// </summary>
    public void OnPlayerUsedConsumable(int cost)
    {
        currentStamina = Mathf.Max(0, currentStamina - Mathf.Max(0, cost));
        UpdateStaminaUI();
        if (CheckCombatEnd()) return;

        if (currentStamina <= 0) EndPlayerTurn();
    }

    public void EndPlayerTurn()
    {
        if (!CanPlayerAct) return;
        StartCoroutine(EnemyTurnRoutine());
    }

    private void StartPlayerTurn()
    {
        State = TurnState.PlayerTurn;

        // Refresh max stamina from PlayerStats at the start of each turn to include any passive relic bonuses.
        if (PlayerStats.Instance != null)
        {
            maxStamina = PlayerStats.Instance.GetEffectiveMaxStamina();
        }
        currentStamina = maxStamina;
        UpdateStaminaUI();
        ApplyShieldOfCourage();
        onPlayerTurnStart?.Invoke();
    }

    // Shield of Courage protects one random living cell for the full round when the player has at least 4 living cells.
    private const int ShieldOfCourageMinAlive = 4;

    private void ApplyShieldOfCourage()
    {
        if (playerGrid == null) return;

        ItemData shield = PlayerStats.Instance != null ? PlayerStats.Instance.GetRelic(RelicEffect.ShieldOfCourage) : null;
        if (shield == null)
        {
            playerGrid.ClearProtectedSlot();
            return;
        }

        playerGrid.ProtectRandomAliveSlot(shield.icon, ShieldOfCourageMinAlive);
    }

    private void ResolveStaminaReferences()
    {
        if (staminaContainer == null)
        {
            staminaContainer = FindStaminaContainer(playerGrid != null ? playerGrid.transform : null);
        }

        if (staminaGridSlotPrefab == null && playerGrid != null && playerGrid.GridSlotPrefab != null)
        {
            staminaGridSlotPrefab = playerGrid.GridSlotPrefab;
        }

#if UNITY_EDITOR
        if (staminaGridSlotPrefab == null)
        {
            staminaGridSlotPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/Hp/GridSlot.prefab");
        }
        if (slotStaminaPrefab == null)
        {
            slotStaminaPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Grid/SlotStamina.prefab");
        }
#endif
    }

    public static Transform FindStaminaContainer(Transform reference = null)
    {
        if (reference != null)
        {
            Transform current = reference;
            while (current != null)
            {
                Transform found = current.Find("Stamina");
                if (found != null) return found;
                current = current.parent;
            }
        }

        GameObject go = GameObject.Find("Stamina");
        return go != null ? go.transform : null;
    }

    public void UpdateStaminaUI()
    {
        ResolveStaminaReferences();
        PopulateStaminaContainer(staminaContainer, staminaGridSlotPrefab, slotStaminaPrefab, maxStamina, currentStamina);
        CacheStaminaSlotRenderers();
        ApplyStaminaPulseAlpha();
    }

    private void CacheStaminaSlotRenderers()
    {
        activeStaminaSlotRenderers.Clear();
        missingStaminaObjects.Clear();
        missingStaminaRenderers.Clear();
        staminaOriginalColors.Clear(); // Slots were recreated, so invalidate cached original colors.
        if (staminaContainer == null) return;

        for (int i = 0; i < staminaContainer.childCount; i++)
        {
            Transform slotTr = staminaContainer.GetChild(i);
            if (slotTr == null) continue;

            Transform staminaTr = slotTr.Find("SlotStamina");
            if (staminaTr != null)
            {
                activeStaminaSlotRenderers.Add(staminaTr.GetComponentsInChildren<SpriteRenderer>(true));
                missingStaminaObjects.Add(null);
                missingStaminaRenderers.Add(null);
            }
            else
            {
                GameObject missingObj = GetOrCreateMissingStaminaSlot(slotTr);
                missingStaminaObjects.Add(missingObj);
                missingStaminaRenderers.Add(missingObj != null ? missingObj.GetComponentsInChildren<SpriteRenderer>(true) : null);
            }
        }
    }

    private GameObject GetOrCreateMissingStaminaSlot(Transform slotTr)
    {
        Transform existing = slotTr.Find("MissingStaminaSlot");
        if (existing != null) return existing.gameObject;

        ResolveStaminaReferences();
        if (slotStaminaPrefab == null) return null;

        GameObject staminaObj = Instantiate(slotStaminaPrefab, slotTr, false);
        staminaObj.name = "MissingStaminaSlot";
        staminaObj.transform.localPosition = new Vector3(0f, 0f, -0.1f);
        staminaObj.transform.localRotation = Quaternion.identity;
        staminaObj.transform.localScale = new Vector3(0.9181709f, 0.9181709f, 0.9181709f);

        Collider2D staminaCol = staminaObj.GetComponent<Collider2D>();
        if (staminaCol != null) staminaCol.enabled = false;

        staminaObj.SetActive(false);
        return staminaObj;
    }

    /// <summary>
    /// Rebuilds the <c>Stamina</c> container with <paramref name="maxStaminaCount"/> <c>GridSlot</c> instances
    /// and fills the first <paramref name="currentStaminaCount"/> slots with <c>SlotStamina</c>.
    /// </summary>
    public static void PopulateStaminaContainer(
        Transform container,
        GameObject gridSlotPrefab,
        GameObject slotStaminaPrefab,
        int maxStaminaCount,
        int currentStaminaCount)
    {
        if (container == null || gridSlotPrefab == null) return;
        if (!container.gameObject.scene.isLoaded) return;

        int totalSlots = Mathf.Max(0, maxStaminaCount);
        int filledSlots = Mathf.Clamp(currentStaminaCount, 0, totalSlots);

        for (int i = container.childCount - 1; i >= 0; i--)
        {
            GameObject child = container.GetChild(i).gameObject;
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

        const float slotScale = 83.1f;
        const float slotSpacingY = 54f;
        const float slotOffsetX = 4f;
        // Anchor the first slot at a fixed top Y aligned with the player's HP grid so extra stamina slots grow downward.
        const float slotTopY = 182f;

        for (int i = 0; i < totalSlots; i++)
        {
            GameObject slotObj = Instantiate(gridSlotPrefab, container, false);
            slotObj.name = i == 0 ? "GridSlot" : $"GridSlot ({i})";

            float y = slotTopY - i * slotSpacingY;
            Vector3 worldPos = slotObj.transform.position;
            slotObj.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            slotObj.transform.localPosition = new Vector3(slotOffsetX, y, slotObj.transform.localPosition.z);
            slotObj.transform.localRotation = Quaternion.identity;
            slotObj.transform.localScale = new Vector3(slotScale, slotScale, slotScale);

            Collider2D slotCol = slotObj.GetComponent<Collider2D>();
            if (slotCol != null) slotCol.enabled = false;

            if (i < filledSlots && slotStaminaPrefab != null)
            {
                GameObject staminaObj = Instantiate(slotStaminaPrefab, slotObj.transform, false);
                staminaObj.name = "SlotStamina";
                staminaObj.transform.localPosition = new Vector3(0f, 0f, -0.1f);
                staminaObj.transform.localRotation = Quaternion.identity;
                staminaObj.transform.localScale = new Vector3(0.9181709f, 0.9181709f, 0.9181709f);

                Collider2D staminaCol = staminaObj.GetComponent<Collider2D>();
                if (staminaCol != null) staminaCol.enabled = false;
            }
        }
    }

    public void ShowStaminaCost(int cost)
    {
        int clampedCost = Mathf.Max(0, cost);
        if (previewStaminaCost != clampedCost)
        {
            previewStaminaCost = clampedCost;
            staminaPulseStartTime = Time.unscaledTime;
        }
        ApplyStaminaPulseAlpha();
    }

    public void HideStaminaCost()
    {
        if (previewStaminaCost == 0) return;
        previewStaminaCost = 0;
        ApplyStaminaPulseAlpha();
    }

    private void Update()
    {
        if (previewStaminaCost > 0)
        {
            ApplyStaminaPulseAlpha();
        }
    }

    // Pulses the alpha of the last previewStaminaCost filled SlotStamina cells that would be spent by the hovered weapon.
    // When stamina is insufficient, tints remaining filled cells red and pulses temporary red stamina icons in the missing slots.
    private void ApplyStaminaPulseAlpha()
    {
        if (missingStaminaObjects.Count == 0 && staminaContainer != null && staminaContainer.childCount > 0)
        {
            CacheStaminaSlotRenderers();
        }

        int filledCount = activeStaminaSlotRenderers.Count;
        int totalSlots = missingStaminaObjects.Count;
        if (filledCount == 0 && totalSlots == 0) return;

        bool canShowPreview = CanPlayerAct && previewStaminaCost > 0;
        bool insufficient = canShowPreview && previewStaminaCost > filledCount;

        int pulseCount = (canShowPreview && !insufficient) ? Mathf.Clamp(previewStaminaCost, 0, filledCount) : 0;
        int pulseStartIndex = filledCount - pulseCount;

        float pulseAlpha = 1f;
        if (canShowPreview)
        {
            float t = (Mathf.Cos((Time.unscaledTime - staminaPulseStartTime) * staminaPulseSpeed) + 1f) * 0.5f;
            pulseAlpha = Mathf.Lerp(staminaMinPulseAlpha, 1f, t);
        }

        // Tint remaining filled stamina red when no weapon is affordable or the currently previewed weapon costs too much.
        bool turnFilledRed = NoWeaponAffordable || insufficient;

        for (int i = 0; i < filledCount; i++)
        {
            float targetAlpha = i >= pulseStartIndex ? pulseAlpha : 1f;
            ApplyStaminaRenderersColor(activeStaminaSlotRenderers[i], turnFilledRed, targetAlpha);
        }

        // Pulse red placeholder stamina icons across missing slots (from filledCount up to previewStaminaCost - 1).
        int missingEndIndex = insufficient ? Mathf.Min(previewStaminaCost, totalSlots) : 0;
        for (int i = 0; i < totalSlots; i++)
        {
            GameObject missingObj = missingStaminaObjects[i];
            if (missingObj == null) continue;

            bool showMissing = insufficient && i >= filledCount && i < missingEndIndex;
            if (missingObj.activeSelf != showMissing)
            {
                missingObj.SetActive(showMissing);
            }
            if (showMissing)
            {
                ApplyStaminaRenderersColor(missingStaminaRenderers[i], redTint: true, alpha: pulseAlpha);
            }
        }
    }

    private void ApplyStaminaRenderersColor(SpriteRenderer[] renderers, bool redTint, float alpha)
    {
        if (renderers == null) return;

        for (int r = 0; r < renderers.Length; r++)
        {
            SpriteRenderer sr = renderers[r];
            if (sr == null) continue;

            if (!staminaOriginalColors.TryGetValue(sr, out Color original))
            {
                original = sr.color;
                original.a = 1f;
                staminaOriginalColors[sr] = original;
            }

            Color c = redTint ? staminaUnusableColor * original : original;
            c.a = alpha;
            if (sr.color != c) sr.color = c;
        }
    }

    // True while AttackText is displaying the player's weapon damage preview rather than an enemy attack name.
    private bool showingPlayerDamage;

    /// <summary>
    /// Displays the projected HP damage of the player's hovered weapon target in the shared attack label (without targeting icon).
    /// </summary>
    public void ShowPlayerDamagePreview(int damage)
    {
        if (enemyAttackLabel == null) return;
        showingPlayerDamage = true;
        enemyAttackLabel.gameObject.SetActive(true);
        enemyAttackLabel.text = $"{damage} dmg";
        if (enemyAttackTargetingIcon != null) enemyAttackTargetingIcon.enabled = false;
    }

    public void HidePlayerDamagePreview()
    {
        // Avoid hiding the label if an enemy attack name is currently being shown.
        if (!showingPlayerDamage) return;
        HideEnemyAttackLabel();
    }

    // Updates the pre-positioned Canvas attack label and targeting mode icon for an incoming enemy attack.
    private void ShowEnemyAttackLabel(EnemyAttack attack)
    {
        showingPlayerDamage = false;
        if (enemyAttackLabel != null)
        {
            enemyAttackLabel.gameObject.SetActive(true);
            enemyAttackLabel.text = attack.pattern.name;
        }
        if (enemyAttackTargetingIcon != null)
        {
            Sprite icon = attack.targeting == EnemyTargeting.BestHit ? targetedAttackIcon : randomAttackIcon;
            enemyAttackTargetingIcon.sprite = icon;
            enemyAttackTargetingIcon.enabled = icon != null;
        }
    }

    private void HideEnemyAttackLabel()
    {
        showingPlayerDamage = false;
        if (enemyAttackLabel != null) enemyAttackLabel.gameObject.SetActive(false);
    }

    private IEnumerator EnemyTurnRoutine()
    {
        State = TurnState.EnemyTurn;
        HideStaminaCost();
        ApplyStaminaPulseAlpha(); // Clear red unspent-stamina tinting during the enemy turn.

        // Trigger passive elemental effects on the player's grid immediately after the player's turn ends.
        if (playerGrid != null && playerGrid.HasEndOfTurnElementEffects())
        {
            // Brief pause after the player's final action (also lets WeaponTargetingController clear any hover preview).
            yield return new WaitForSeconds(delayBetweenAttacks);

            yield return playerGrid.ApplyElementEffects(enemyGrid, lavaPreviewTime);
            if (CheckCombatEnd()) yield break;
            yield return new WaitForSeconds(delayBetweenAttacks);
        }

        for (int i = 0; i < enemyGrid.Enemies.Count; i++)
        {
            EnemyData enemy = enemyGrid.Enemies[i];
            if (enemy == null || !enemyGrid.IsEnemyAlive(i)) continue;

            EnemyAttack attack = enemy.GetRandomAttack();
            if (attack == null || attack.pattern == null) continue;

            // Multi-hit attacks re-evaluate their target before each strike based on the current player grid state.
            int hits = Mathf.Max(1, attack.hitCount);
            for (int hit = 0; hit < hits; hit++)
            {
                GridSlot target = playerGrid.FindEnemyAttackTarget(attack.pattern, attack.targeting);
                if (target == null) break;

                // Highlight the currently attacking enemy's Max HP border in red.
                enemyGrid.SetAttackingEnemy(i);
                RefreshUpperPartEnemies(i);

                // Show the enemy attack pattern preview and remaining hit diamonds in the center preview box.
                if (shopUI != null)
                {
                    shopUI.ShowEnemyAttackPreview(attack);
                    shopUI.SetEnemyAttackHits(hits - hit); // Display one diamond per remaining strike.
                }
                ShowEnemyAttackLabel(attack);

                playerGrid.ShowEnemyAttackPreview(target, attack.pattern);

                if (shopUI != null)
                {
                    float waitBeforeWindup = Mathf.Max(0f, attackPreviewTime - shopUI.EnemyAttackPreImpactDuration);
                    if (waitBeforeWindup > 0f) yield return new WaitForSeconds(waitBeforeWindup);

                    yield return shopUI.PlayEnemyAttackAnimation(i, () =>
                    {
                        playerGrid.ApplyEnemyAttack(target, attack.pattern);
                        if (MusicManager.Instance != null) MusicManager.Instance.PlayHitSound();
                        Debug.Log($"{enemy.enemyName} útočí: {attack.pattern.name} ({hit + 1}/{hits})");
                        shopUI.SetEnemyAttackHits(hits - hit - 1); // Consume one hit diamond on impact.
                    });
                }
                else
                {
                    yield return new WaitForSeconds(attackPreviewTime);
                    playerGrid.ApplyEnemyAttack(target, attack.pattern);
                    if (MusicManager.Instance != null) MusicManager.Instance.PlayHitSound();
                    Debug.Log($"{enemy.enemyName} útočí: {attack.pattern.name} ({hit + 1}/{hits})");
                }

                // Restore the enemy's Max HP border back to default white after the strike.
                enemyGrid.SetAttackingEnemy(-1);
                RefreshUpperPartEnemies(-1);
                if (shopUI != null)
                {
                    shopUI.HideEnemyAttackPreview();
                }
                HideEnemyAttackLabel();

                if (CheckCombatEnd())
                {
                    if (shopUI != null) shopUI.SetEnemyAttackHits(0);
                    yield break;
                }

                float remainingDelay = shopUI != null
                    ? Mathf.Max(0f, delayBetweenAttacks - shopUI.EnemyAttackPostImpactDuration)
                    : delayBetweenAttacks;
                if (remainingDelay > 0f) yield return new WaitForSeconds(remainingDelay);
            }

            // Clear any leftover hit diamonds if the multi-hit sequence ended early (no valid targets left).
            if (shopUI != null) shopUI.SetEnemyAttackHits(0);
        }

        // Trigger passive elemental effects on the enemy grid after all enemies finish attacking.
        if (enemyGrid != null && enemyGrid.HasEndOfTurnElementEffects())
        {
            yield return enemyGrid.ApplyElementEffects(playerGrid, lavaPreviewTime);
            if (CheckCombatEnd()) yield break;
            yield return new WaitForSeconds(delayBetweenAttacks);
        }

        ApplyEndOfRoundAbilities();
        StartPlayerTurn();
    }

    // Executes end-of-round abilities on living enemies (e.g., boss grid rotation and element cycling).
    private void ApplyEndOfRoundAbilities()
    {
        for (int i = 0; i < enemyGrid.Enemies.Count; i++)
        {
            EnemyData enemy = enemyGrid.Enemies[i];
            if (enemy == null || !enemyGrid.IsEnemyAlive(i)) continue;

            if (enemy.rotateGridEachRound) enemyGrid.RotateEnemyClockwise(i);
            if (enemy.cycleElementsEachRound) enemyGrid.CycleEnemyElements(i);
        }
    }

    // Evaluates whether either side has been defeated and triggers end-of-combat handling; returns true if combat ended.
    private bool CheckCombatEnd()
    {
        // Refresh upper portraits so newly defeated enemies shatter/disappear immediately.
        RefreshUpperPartEnemies(-1);

        if (!playerGrid.HasAnyAliveBlock())
        {
            State = TurnState.Defeat;
            Debug.Log("Prehra - hráč prišiel o všetky životy.");

            // Permadeath: delete the active save file on defeat in real encounters (never in the tutorial battle).
            if (!HandleCombatEndExternally
                && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex == SceneIds.Encounter)
            {
                SaveSystem.DeleteSave();
            }
            if (MusicManager.Instance != null)
            {
                if (!HandleCombatEndExternally) MusicManager.Instance.StopMusic(); // Keep tutorial music playing.
                MusicManager.Instance.PlaySound("Loss");
            }
            if (!HandleCombatEndExternally) OnDefeat();
            onDefeat?.Invoke();
            return true;
        }

        if (!enemyGrid.HasAnyAliveBlock())
        {
            State = TurnState.Victory;
            Debug.Log("Výhra - všetci nepriatelia sú porazení.");
            if (MusicManager.Instance != null)
            {
                MusicManager.Instance.PlaySound("Win");
                // Start map music immediately so it continues seamlessly across the return transition (except in tutorial).
                if (!HandleCombatEndExternally) MusicManager.Instance.PlayMusic("MapBackground");
            }
            if (!HandleCombatEndExternally) OnVictory();
            onVictory?.Invoke();
            return true;
        }

        return false;
    }

    // Applies post-combat healing relics, awards enemy gold, and opens the victory reward popup.
    private void OnVictory()
    {
        // Chalice relic: heal a percentage of Max HP distributed across random damaged cells.
        if (PlayerStats.Instance != null && playerGrid != null)
        {
            float healPercent = PlayerStats.Instance.GetHealAfterEncounter();
            if (healPercent > 0f)
            {
                int healed = playerGrid.HealPercentOfMaxHpRandomly(healPercent);
                if (healed > 0) Debug.Log($"Časa: vyliečených {healed} HP po výhre.");
            }
        }

        SavePlayerHp();

        pendingGoldReward = 0;
        foreach (var enemy in enemyGrid.Enemies)
        {
            if (enemy != null) pendingGoldReward += enemy.goldReward;
        }

        if (PlayerStats.Instance != null)
        {
            pendingGoldReward = PlayerStats.Instance.CalculateGoldReward(pendingGoldReward);
            PlayerStats.Instance.encountersDefeated++;
            PlayerStats.Instance.AddMoney(pendingGoldReward);
        }
        rewardChosen = false;

        if (victoryReward == null) victoryReward = FindAnyObjectByType<VictoryRewardUI>(FindObjectsInactive.Include); // Include inactive Canvas objects.
        if (victoryReward != null)
        {
            int rewardPicks = difficulty == RoomDifficulty.Medium ? mediumRoomRewardPicks : 1;
            victoryReward.Show(pendingGoldReward, rewardPicks);
        }
        else
        {
            // Keep the player in the scene when testing an isolated scene without VictoryRewardUI.
            Debug.LogWarning("V scéne chýba VictoryRewardUI - hráč ostáva v scéne.");
            rewardChosen = true;
        }
    }

    /// <summary>
    /// Invoked by the victory popup's Continue button; advances either to <c>FinalScene</c> after a boss fight or back to the map.
    /// </summary>
    public void ContinueAfterVictory()
    {
        if (State != TurnState.Victory || rewardChosen) return;
        rewardChosen = true;

        // Defeating the boss completes the run — transition to FinalScene instead of returning to the map.
        if (IsBossFight)
        {
            SaveSystem.DeleteSave(); // Run completed.
            MapRunState.Clear();
            RunSummaryUI.LastRunWon = true;
            LoadingScene.Load(SceneIds.Final);
            return;
        }

        ReturnToMap();
    }

    // Schedules DefeatCanvas after a short delay, or transitions straight to FinalScene if no DefeatPopupUI exists in the scene.
    private void OnDefeat()
    {
        rewardChosen = false;
        StartCoroutine(ShowDefeatAfterDelay());
    }

    private IEnumerator ShowDefeatAfterDelay()
    {
        yield return new WaitForSeconds(defeatToFinalSceneDelay);
        if (State != TurnState.Defeat || rewardChosen) yield break;

        if (defeatPopup == null) defeatPopup = FindAnyObjectByType<DefeatPopupUI>(FindObjectsInactive.Include); // Include inactive Canvas objects.
        if (defeatPopup != null)
        {
            defeatPopup.Show();
        }
        else
        {
            GoToFinalSceneAfterDefeatNow(skipDeathMessage: false);
        }
    }

    private void GoToFinalSceneAfterDefeatNow(bool skipDeathMessage)
    {
        if (State != TurnState.Defeat || rewardChosen) return;
        rewardChosen = true;

        SavePlayerHp();
        MapRunState.Clear();
        RunSummaryUI.LastRunWon = false;
        RunSummaryUI.SkipDeathMessage = skipDeathMessage;
        LoadingScene.Load(SceneIds.Final);
    }

    /// <summary>
    /// Invoked by <see cref="DefeatPopupUI"/>'s Continue button to open the run statistics page in <c>FinalScene</c>.
    /// </summary>
    public void ReturnToMenuAfterDefeat()
    {
        GoToFinalSceneAfterDefeatNow(skipDeathMessage: true);
    }

    private void ReturnToMap()
    {
        // Preserve map music across the loading screen when returning after a victory.
        LoadingScene.Load(mapSceneBuildIndex, State == TurnState.Victory);
    }

    /// <summary>
    /// Persists the player's current cell HP values to <see cref="PlayerStats"/> so damage carries over to subsequent encounters.
    /// </summary>
    public void SavePlayerHp()
    {
        if (playerGrid != null)
        {
            playerGrid.SavePlayerHpToStats();
        }
    }

    // True when the current encounter is the final boss fight.
    public bool IsBossFight => difficulty == RoomDifficulty.Boss
        || (MapRunState.CurrentNode != null && MapRunState.CurrentNode.type == NodeType.Boss);

    // Fleeing is disabled during the final boss fight.
    public bool CanFlee => CanPlayerAct && !IsBossFight;

    /// <summary>
    /// Attempts to flee the encounter (e.g., via Smoke Bomb) without rewards while preserving lost HP.
    /// </summary>
    public bool TryFlee()
    {
        if (!CanFlee) return false;

        State = TurnState.Fled;
        SavePlayerHp();
        Debug.Log("Útek - hráč utiekol zo súboja.");
        onFlee?.Invoke();

        ReturnToMap();
        return true;
    }
}
