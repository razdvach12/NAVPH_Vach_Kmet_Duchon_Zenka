using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;
using UnityEngine.UI;

public enum TurnState { PlayerTurn, EnemyTurn, Victory, Defeat, Fled }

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
    [SerializeField] private float attackPreviewTime = 0.7f; // Ako dlho svieti cieľ útoku pred zásahom
    [SerializeField] private float delayBetweenAttacks = 0.4f;
    [SerializeField] private float lavaPreviewTime = 0.4f; // Ako dlho svieti cieľ lávového zásahu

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

    // Zlato za porazených nepriateľov - pridá sa iba ak si ho hráč vyberie v popupe
    private int pendingGoldReward;
    private bool rewardChosen; // Ochrana proti dvojkliku na tlačidlá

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

    // Cena zbrane, nad ktorou je myš alebo ktorú hráč chcel zvoliť (0 = nič sa nezobrazuje)
    private int previewStaminaCost;
    private float staminaPulseStartTime;
    private readonly List<SpriteRenderer[]> activeStaminaSlotRenderers = new List<SpriteRenderer[]>();
    // Náhľadové inštancie SlotStamina na prázdnych políčkach (ukazujú chýbajúce body staminy červeným pulzovaním)
    private readonly List<GameObject> missingStaminaObjects = new List<GameObject>();
    private readonly List<SpriteRenderer[]> missingStaminaRenderers = new List<SpriteRenderer[]>();
    // Pôvodné farby políčok staminy (aby sa po zčervenaní dali vrátiť)
    private readonly Dictionary<SpriteRenderer, Color> staminaOriginalColors = new Dictionary<SpriteRenderer, Color>();

    // True, ak je ťah hráča, ešte mu ostala stamina, ale nestačí na žiadnu jeho zbraň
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

    // Mystický prášok - najbližší útok zbraňou je zadarmo (platí, kým sa nevyužije)
    private bool nextAttackFree;

    private ShopUIController shopUI;

    public TurnState State { get; private set; }
    public bool CanPlayerAct => State == TurnState.PlayerTurn && !InputLocked;

    // --- TUTORIÁL ---
    // Počas vysvetľovania tutoriál zamkne ovládanie (hráč nemôže útočiť ani ukončiť ťah)
    public bool InputLocked { get; set; }
    // Tutoriál si koniec súboja rieši sám - bez popupu odmeny/prehry, bez zlata a bez návratu na mapu
    public bool HandleCombatEndExternally { get; set; }
    // Zavolá sa po každom úspešnom útoku zbraňou
    public event System.Action WeaponUsed;
    // Objekt Stamina v PlayerSection (napr. pre zvýraznenie v tutoriáli)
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
        // Názov útoku nepriateľa sa zobrazí až počas jeho útoku
        HideEnemyAttackLabel();

        // Ak playerGrid nie je priradený alebo je vo vypnutom objekte, nájdeme aktívny hráčov grid v scéne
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

        // Ak hráč prišiel z výberu postavy, použijeme jeho grid životov
        if (playerGrid != null && stats.playerHealthPreset != null)
        {
            playerGrid.SetSinglePreset(stats.playerHealthPreset);
        }

        // Výber z mapy má prednosť pred hodnotou z inšpektora (použije sa iba raz)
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

    // Bossfight má vlastnú hudbu, bežný súboj náhodne jeden z dvoch trackov
    private void PlayEncounterMusic()
    {
        // V tutoriáli hrá vlastná hudba (TutorialManager) - súboj ju nemení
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
        // Tréningový súboj v tutoriáli sa do štatistík runu neráta
        if (!HandleCombatEndExternally && PlayerStats.Instance != null) PlayerStats.Instance.RecordEncounterVisited();

        PlayEncounterMusic();

        // Počkáme jeden frame, aby gridy stihli vygenerovať svoje políčka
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

    // Skutočná cena útoku zbraňou - 0, ak je aktívny mystický prášok
    public int GetStaminaCost(GridPreset preset)
    {
        return nextAttackFree ? 0 : preset.staminaCost;
    }

    public void GrantFreeAttack()
    {
        nextAttackFree = true;
        UpdateStaminaUI();
    }

    // Hot Pepper - najbližší útok zbraňou dá na každom políčku +1 damage
    private bool nextAttackBoosted;
    public int NextAttackDamageBonus => nextAttackBoosted ? 1 : 0;

    public void GrantNextAttackDamageBonus()
    {
        nextAttackBoosted = true;
    }

    // Pre consumables bez tvaru (napr. prášok) - cena je v ConsumableData.staminaCost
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

    // Zavolá WeaponTargetingController po úspešnom útoku hráča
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

        // Zatiaľ sa ťah končí automaticky po minutí celej staminy
        if (currentStamina <= 0) EndPlayerTurn();
    }

    // Zavolá WeaponTargetingController po úspešnom použití consumable s tvarom (Bomba, Health Potion)
    // Na rozdiel od zbrane nevyužije mystický prášok, ale skontroluje koniec súboja (bomba môže zabiť posledného nepriateľa)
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

        // Maximálna stamina patrí hráčovi - ak existuje PlayerStats, berieme ju odtiaľ (vrátane bonusov z relikvií)
        if (PlayerStats.Instance != null)
        {
            maxStamina = PlayerStats.Instance.GetEffectiveMaxStamina();
        }
        currentStamina = maxStamina;
        UpdateStaminaUI();
        ApplyShieldOfCourage();
        onPlayerTurnStart?.Invoke();
    }

    // Shield of Courage: na začiatku ťahu ochráni jedno náhodné živé políčko na celé kolo (ak má hráč aspoň 4 živé)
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
        staminaOriginalColors.Clear(); // políčka sa vytvorili nanovo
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

    // Vygeneruje podľa maxStamina políčka GridSlot v objekte Stamina a podľa currentStamina do nich vloží SlotStamina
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
        // Fixná horná pozícia prvého políčka (zarovnaná s vrchom HP gridu hráča),
        // aby sa pri zvýšení maximálnej staminy nové políčka pridávali iba nadol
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

    // Pulzuje alfu posledných previewStaminaCost políčok SlotStamina (tých, ktoré sa pri útoku minú).
    // Ak hráč na zvolenú/zobrazenú zbraň nemá dosť staminy, zvyšné políčka sčervenajú a chýbajúce miesta
    // zobrazia samotný obrázok staminy s červeným filtrom a rovnakým pulzovaním.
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

        // Zvyšná stamina sa zafarbí na červeno, keď už nestačí na žiadnu zbraň alebo na aktuálne zvolenú zbraň
        bool turnFilledRed = NoWeaponAffordable || insufficient;

        for (int i = 0; i < filledCount; i++)
        {
            float targetAlpha = i >= pulseStartIndex ? pulseAlpha : 1f;
            ApplyStaminaRenderersColor(activeStaminaSlotRenderers[i], turnFilledRed, targetAlpha);
        }

        // Chýbajúce miesta v stamina bare (od filledCount po previewStaminaCost - 1) zobrazia červenú pulzujúcu staminu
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

    // True, keď AttackText práve ukazuje damage hráčovej zbrane (nie názov útoku nepriateľa)
    private bool showingPlayerDamage;

    // Počas ťahu hráča: AttackText ukáže, koľko HP zbraň nepriateľovi uberie (bez ikonky)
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
        // Neskryjeme názov útoku nepriateľa, ak ho práve ukazuje
        if (!showingPlayerDamage) return;
        HideEnemyAttackLabel();
    }

    // Názov a ikonka sú v Canvase - skript iba vpíše text a vymení obrázok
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
        ApplyStaminaPulseAlpha(); // počas ťahu nepriateľov stamina nie je červená

        // Pasívne schopnosti živlov hráča sa aktivujú hneď po jeho ťahu (pred útokmi nepriateľov)
        if (playerGrid != null && playerGrid.HasEndOfTurnElementEffects())
        {
            // Krátka pauza po poslednej akcii hráča (zároveň nechá WeaponTargetingController zrušiť prípadný náhľad)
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

            // Útok môže zasiahnuť viackrát - každý zásah si cieľ vyberá znova podľa aktuálneho stavu gridu
            int hits = Mathf.Max(1, attack.hitCount);
            for (int hit = 0; hit < hits; hit++)
            {
                GridSlot target = playerGrid.FindEnemyAttackTarget(attack.pattern, attack.targeting);
                if (target == null) break;

                // Zvýrazníme práve útočiaceho nepriateľa červeným obrysom Max HP
                enemyGrid.SetAttackingEnemy(i);
                RefreshUpperPartEnemies(i);

                // Názov a tvar útoku sa ukáže v stĺpci vedľa zbraní (pod náhľadom zbrane)
                if (shopUI != null)
                {
                    shopUI.ShowEnemyAttackPreview(attack);
                    shopUI.SetEnemyAttackHits(hits - hit); // Pod útokom: kosoštvorček za každý zostávajúci úder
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
                        shopUI.SetEnemyAttackHits(hits - hit - 1); // Po údere jeden kosoštvorček ubudne
                    });
                }
                else
                {
                    yield return new WaitForSeconds(attackPreviewTime);
                    playerGrid.ApplyEnemyAttack(target, attack.pattern);
                    if (MusicManager.Instance != null) MusicManager.Instance.PlayHitSound();
                    Debug.Log($"{enemy.enemyName} útočí: {attack.pattern.name} ({hit + 1}/{hits})");
                }

                // Po útoku vrátime obrys nepriateľa späť na bielo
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

            // Útok skončil skôr (nebolo čo zasiahnuť) - zvyšné kosoštvorčeky zmiznú
            if (shopUI != null) shopUI.SetEnemyAttackHits(0);
        }

        // Pasívne schopnosti živlov nepriateľov sa aktivujú po ich ťahu
        if (enemyGrid != null && enemyGrid.HasEndOfTurnElementEffects())
        {
            yield return enemyGrid.ApplyElementEffects(playerGrid, lavaPreviewTime);
            if (CheckCombatEnd()) yield break;
            yield return new WaitForSeconds(delayBetweenAttacks);
        }

        ApplyEndOfRoundAbilities();
        StartPlayerTurn();
    }

    // Schopnosti živých nepriateľov na konci kola (napr. boss sa otočí a zmení živly)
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

    // Vráti true, ak súboj skončil
    private bool CheckCombatEnd()
    {
        // Aktualizujeme portréty nepriateľov (ak bol niektorý nepriateľ zabitý, jeho obrázok zmizne)
        RefreshUpperPartEnemies(-1);

        if (!playerGrid.HasAnyAliveBlock())
        {
            State = TurnState.Defeat;
            Debug.Log("Prehra - hráč prišiel o všetky životy.");

            // Smrť ukončí run - uložená hra sa zmaže (len v skutočnom súboji, nie v skúšobnom boji tutoriálu)
            if (!HandleCombatEndExternally
                && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex == SceneIds.Encounter)
            {
                SaveSystem.DeleteSave();
            }
            if (MusicManager.Instance != null)
            {
                if (!HandleCombatEndExternally) MusicManager.Instance.StopMusic(); // Tutoriál: hudba hrá ďalej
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
                // Pokračuje plynulo aj po návrate na mapu (v tutoriáli hrá ďalej hudba tutoriálu)
                if (!HandleCombatEndExternally) MusicManager.Instance.PlayMusic("MapBackground");
            }
            if (!HandleCombatEndExternally) OnVictory();
            onVictory?.Invoke();
            return true;
        }

        return false;
    }

    // Po výhre hráč vždy dostane zlato za nepriateľov a popup mu ukáže, koľko získal
    private void OnVictory()
    {
        // Relikvia Časa: po výhre vylieči 20 % Max HP do náhodných políčok (nie nad maximum)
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

        if (victoryReward == null) victoryReward = FindAnyObjectByType<VictoryRewardUI>(FindObjectsInactive.Include); // Nájde ho aj vo vypnutom Canvase
        if (victoryReward != null)
        {
            int rewardPicks = difficulty == RoomDifficulty.Medium ? mediumRoomRewardPicks : 1;
            victoryReward.Show(pendingGoldReward, rewardPicks);
        }
        else
        {
            // Bez popupu v scéne (napr. testovanie) hráč ostane v scéne
            Debug.LogWarning("V scéne chýba VictoryRewardUI - hráč ostáva v scéne.");
            rewardChosen = true;
        }
    }

    // Tlačidlo "Continue" v popupe - vráti hráča na mapu (zlato už bolo pridané pri výhre)
    public void ContinueAfterVictory()
    {
        if (State != TurnState.Victory || rewardChosen) return;
        rewardChosen = true;

        // Po porazení bossa je hra dohraná - ide sa na záverečnú scénu namiesto mapy
        if (IsBossFight)
        {
            SaveSystem.DeleteSave(); // Hra dohraná
            MapRunState.Clear();
            RunSummaryUI.LastRunWon = true;
            LoadingScene.Load(SceneIds.Final);
            return;
        }

        ReturnToMap();
    }

    // Po prehre sa (po krátkej pauze) zapne DefeatCanvas; jeho Continue presunie hráča rovno na štatistiky vo FinalScene.
    // Ak v scéne DefeatCanvas nie je, hráč sa presunie do FinalScene sám (tam vidí "YOU HAVE DIED" a po PROCEED súhrn runu).
    private void OnDefeat()
    {
        rewardChosen = false;
        StartCoroutine(ShowDefeatAfterDelay());
    }

    private IEnumerator ShowDefeatAfterDelay()
    {
        yield return new WaitForSeconds(defeatToFinalSceneDelay);
        if (State != TurnState.Defeat || rewardChosen) yield break;

        if (defeatPopup == null) defeatPopup = FindAnyObjectByType<DefeatPopupUI>(FindObjectsInactive.Include); // Nájde ho aj vo vypnutom Canvase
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

    // Tlačidlo "Continue" v DefeatCanvas (DefeatPopupUI.OnClickMenu) - presunie hráča rovno na štatistiky runu
    public void ReturnToMenuAfterDefeat()
    {
        GoToFinalSceneAfterDefeatNow(skipDeathMessage: true);
    }

    private void ReturnToMap()
    {
        // Po výhre už hrá hudba mapy - necháme ju hrať aj počas loadingu
        LoadingScene.Load(mapSceneBuildIndex, State == TurnState.Victory);
    }

    // Stratené HP sa prenesie do ďalšieho encountru
    public void SavePlayerHp()
    {
        if (playerGrid != null)
        {
            playerGrid.SavePlayerHpToStats();
        }
    }

    // Finálny boss
    public bool IsBossFight => difficulty == RoomDifficulty.Boss
        || (MapRunState.CurrentNode != null && MapRunState.CurrentNode.type == NodeType.Boss);

    // Z finálneho bossa sa utiecť nedá
    public bool CanFlee => CanPlayerAct && !IsBossFight;

    // Smoke Bomb - hráč utečie zo súboja bez odmeny, stratené HP sa zachová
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
