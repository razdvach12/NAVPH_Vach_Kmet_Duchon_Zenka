using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using UnityEngine.SceneManagement;

public class ShopUIController : MonoBehaviour
{
    [Header("UI Odkazy")]
    [SerializeField] private TextMeshProUGUI coinText;       
    [SerializeField] private GridManager playerHealthGrid;   
    
    // --- ODKAZY NA OBRÁZKY V UPPERPART UI ---
    [SerializeField] private Image characterPortrait;
    [SerializeField] private Image[] enemyPortraits;

    [Header("Veľkosť portrétov v UpperPart")]
    [Tooltip("Zapnuté: každý obrázok má svoju prirodzenú veľkosť (malý slime je menší). " +
             "Celá výška textúry = výška pôvodného placeholder boxu, všetci stoja na jeho spodnej hrane.")]
    [SerializeField] private bool nativeSizePortraits = true;
    [Tooltip("Celkové zväčšenie / zmenšenie všetkých portrétov (1 = výška textúry = výška placeholder boxu)")]
    [SerializeField] private float portraitSizeMultiplier = 1f;

    // Pôvodný rozmer a spodný stred každého portrétu (z placeholdera v scéne), zapamätá sa pri prvej zmene
    private struct PortraitBaseline
    {
        public float boxHeight;
        public Vector2 bottomCenter;
    }
    private readonly Dictionary<Image, PortraitBaseline> portraitBaselines = new Dictionary<Image, PortraitBaseline>();
    private readonly Dictionary<Image, Vector2> portraitInitialPositions = new Dictionary<Image, Vector2>();
    private readonly Dictionary<Image, Quaternion> portraitInitialRotations = new Dictionary<Image, Quaternion>();

    [System.Serializable]
    public class EnemyAttackAnimSettings
    {
        [Tooltip("Posun nepriateľa dozadu (náprah) v pixeloch Canvasu")]
        public float windupDistance = 28f;
        [Tooltip("Trvanie náprahu dozadu (sekundy)")]
        public float windupTime = 0.20f;
        [Tooltip("Mierny záklon tela pri náprahu (stupne)")]
        public float windupTilt = 4f;

        [Tooltip("Výpad nepriateľa dopredu od základnej pozície v pixeloch Canvasu")]
        public float strikeDistance = 60f;
        [Tooltip("Mierny poskok/oblúk tela pri údere dopredu v pixeloch Canvasu")]
        public float strikeHopY = 8f;
        [Tooltip("Trvanie úderu dopredu (sekundy)")]
        public float strikeTime = 0.09f;
        [Tooltip("Náklon celého tela dopredu pri údere (stupne)")]
        public float strikeTilt = 8f;

        [Tooltip("Posun postavičky hráča dozadu po zásahu v pixeloch Canvasu")]
        public float playerRecoilDistance = 42f;
        [Tooltip("Mierny záklon hráča pri zásahu (stupne)")]
        public float playerRecoilTilt = 6f;
        [Tooltip("Ako rýchlo hráč odskočí dozadu po údere (sekundy)")]
        public float playerKnockbackTime = 0.08f;
        [Tooltip("Čas návratu oboch postavičiek na pôvodné miesto (sekundy)")]
        public float recoverTime = 0.22f;
    }

    [Header("Animácia portrétov pri útoku nepriateľa (UpperPart)")]
    [SerializeField] private EnemyAttackAnimSettings enemyAttackAnim = new EnemyAttackAnimSettings();

    [System.Serializable]
    public class PlayerWeaponSlashSettings
    {
        [Tooltip("Veľkosť zbrane pri slashi ako násobok výšky postavy hráča")]
        public float sizeRatio = 0.72f;
        [Tooltip("Začiatok švihu pred hráčom (X = dopredu, Y = nahor od stredu postavy)")]
        public Vector2 startOffset = new Vector2(68f, 44f);
        [Tooltip("Stred oblúka švihu (najďalej pred hráčom)")]
        public Vector2 midOffset = new Vector2(126f, 6f);
        [Tooltip("Koniec samotného seku (pred dojazdom a zmiznutím)")]
        public Vector2 endOffset = new Vector2(86f, -42f);
        [Tooltip("Koniec dojazdu počas fade-outu")]
        public Vector2 followThroughOffset = new Vector2(74f, -52f);
        [Tooltip("Počiatočný uhol zbrane pri náprahu (stupne)")]
        public float startAngle = 35f;
        [Tooltip("Koncový uhol zbrane po seku smerom nadol (stupne)")]
        public float endAngle = -65f;
        [Tooltip("Uhol na konci fade-out dojazdu (stupne)")]
        public float followThroughAngle = -78f;
        [Tooltip("Trvanie fade-in zobrazenia zbrane (sekundy)")]
        public float fadeInTime = 0.09f;
        [Tooltip("Trvanie samotného slash švihu (sekundy)")]
        public float slashTime = 0.15f;
        [Tooltip("Trvanie fade-out zmiznutia zbrane (sekundy)")]
        public float fadeOutTime = 0.16f;
    }

    [Header("Slash animácia zbrane pred postavou hráča (UpperPart)")]
    [SerializeField] private PlayerWeaponSlashSettings playerWeaponSlash = new PlayerWeaponSlashSettings();

    private Image playerSlashImage;
    private Coroutine playerSlashCoroutine;

    public float EnemyAttackPreImpactDuration => Mathf.Max(0f, enemyAttackAnim.windupTime) + Mathf.Max(0f, enemyAttackAnim.strikeTime);
    public float EnemyAttackPostImpactDuration => Mathf.Max(0f, enemyAttackAnim.playerKnockbackTime) + Mathf.Max(0f, enemyAttackAnim.recoverTime);

    [Header("Obrázky pre ne-bojové scény (Shop / Chest)")]
    [SerializeField] private Sprite merchantSprite;

    [Header("Zbrane hráča v UI (Ikonky / Sloty)")]
    [SerializeField] private GameObject[] weaponSlots;       
    [SerializeField] private Button[] removeWeaponButtons;

    [Header("Potiony hráča v UI (Ikonky / Sloty)")]
    [SerializeField] private GameObject[] consumableSlots; 

    [Header("Relikvie hráča v UI (Ikonky / Sloty)")]
    [SerializeField] private GameObject[] relicSlots; 

    [Header("Stamina hráča v UI (objekt Stamina v PlayerSection)")]
    [SerializeField] private Transform staminaContainer;
    [SerializeField] private GameObject staminaGridSlotPrefab;
    [SerializeField] private GameObject slotStaminaPrefab;

    [Header("Outline vybranej zbrane v encounteri")]
    [Tooltip("Materiál s outline shaderom pre ikonku zbrane, na ktorú hráč klikol (Assets/Materials/WeaponOutlineMat)")]
    [SerializeField] private Material weaponOutlineMaterial;

    [Header("Combat Odkazy (automaticky sa nájdu v bojovej scéne)")]
    [SerializeField] private WeaponTargetingController targetingController;
    [SerializeField] private GridManager weaponTooltipGrid;
    [SerializeField] private TurnManager turnManager;
    [Tooltip("Štvorec pre náhľad zbrane hráča (PlayerWeaponBg) - ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private SpriteRenderer playerWeaponBox;
    [Tooltip("Štvorec pre náhľad útoku nepriateľa (EnemyWeaponBg) - ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private SpriteRenderer enemyWeaponBox;
    [SerializeField] private float previewGridMaxScale = 0.5f;
    [Range(0.5f, 1f)]
    [SerializeField] private float previewBoxInnerFillRatio = 0.82f;

    private bool IsInCombat => targetingController != null && turnManager != null;

    private void Awake()
    {
        NormalizeWeaponSlotRoots();
        ResolveCombatReferences();
        ResolveUpperPartReferences();

        // Na začiatku súboja skryjeme náhľadový WeaponGrid, aby sa zobrazil v štvorci až pri hoveri nad zbraňou
        if (weaponTooltipGrid != null && IsInCombat)
        {
            weaponTooltipGrid.SetSinglePreset(null);
            weaponTooltipGrid.ClearGrid();
            weaponTooltipGrid.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        if (merchantSprite == null)
        {
            var assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/UI/Characters/Merchant2.png");
            foreach (var asset in assets)
            {
                if (asset is Sprite s)
                {
                    merchantSprite = s;
                    break;
                }
            }
        }
#endif

        if (turnManager != null && playerHealthGrid != null)
        {
            turnManager.playerGrid = playerHealthGrid;
        }

        PlayerStats stats = PlayerStats.EnsureInstance();
        if (playerHealthGrid != null)
        {
            playerHealthGrid.isPlayerGrid = true;
            if (stats.playerHealthPreset != null)
            {
                playerHealthGrid.SetSinglePreset(stats.playerHealthPreset);
            }
        }

        // Nastavíme portréty podľa scény hneď v Awake (ShopScene = Merchant2, ChestScene = nikto, Encounter = nepriatelia)
        UpdateEnemyPortraits();
    }

    private void Start()
    {
        UpdateShopUI();

        // Ak je v scéne objekt HealingPot (napr. v scéne Meadow), naviažeme na kliknutie doplnenie životov na max
        GameObject healingPot = GameObject.Find("HealingPot");
        if (healingPot != null)
        {
            Button potButton = healingPot.GetComponent<Button>();
            if (potButton != null)
            {
                potButton.onClick.RemoveListener(HealPlayerToMax);
                potButton.onClick.AddListener(HealPlayerToMax);
            }
        }

        if (PlayerStats.Instance != null)
        {
            PlayerStats.Instance.OnMoneyChanged += UpdateMoneyText;
            PlayerStats.Instance.OnWeaponsChanged += UpdateWeaponSlots;
            PlayerStats.Instance.OnConsumablesChanged += UpdateConsumableSlots;
            PlayerStats.Instance.OnRelicsChanged += UpdateRelicSlots;
            PlayerStats.Instance.OnStaminaChanged += UpdateStaminaSlots;
        }
    }

    private bool meadowCounted; // Jedno kliknutie volá liečenie dvakrát (HealingPot listener + LoadingSceneManager)

    public void HealPlayerToMax()
    {
        if (!meadowCounted)
        {
            meadowCounted = true;
            PlayerStats.EnsureInstance().RecordMeadowUsed();
        }

        PlayerStats.EnsureInstance().HealToMax();

        if (playerHealthGrid != null)
        {
            playerHealthGrid.HealAllToMax();
        }
    }

    private void Update()
    {
        // V bojovej miestnosti umožníme výber zbrane aj klávesami 1-4
        if (!IsInCombat || Keyboard.current == null || PauseMenu.IsPaused) return;

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectWeaponSlot(0);
        else if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectWeaponSlot(1);
        else if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectWeaponSlot(2);
        else if (Keyboard.current.digit4Key.wasPressedThisFrame) SelectWeaponSlot(3);
    }

    private void SelectWeaponSlot(int index)
    {
        if (weaponSlots == null || index < 0 || index >= weaponSlots.Length || weaponSlots[index] == null) return;
        if (!weaponSlots[index].activeInHierarchy) return;

        WeaponButtonUI weaponBtn = weaponSlots[index].GetComponent<WeaponButtonUI>();
        if (weaponBtn != null && weaponBtn.enabled && weaponBtn.weaponPreset != null)
        {
            weaponBtn.SelectThisWeapon();
        }
    }

    private void ResolveCombatReferences()
    {
        if (turnManager == null)
        {
            turnManager = FindFirstObjectByType<TurnManager>();
        }

        if (targetingController == null)
        {
            targetingController = FindFirstObjectByType<WeaponTargetingController>();
        }

        if (weaponTooltipGrid == null && (turnManager != null || targetingController != null))
        {
            GridManager[] allGrids = FindObjectsByType<GridManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (GridManager gm in allGrids)
            {
                if (gm != null && gm != playerHealthGrid && gm.gameObject.name == "WeaponGrid" && gm.transform.root.gameObject.activeInHierarchy)
                {
                    weaponTooltipGrid = gm;
                    break;
                }
            }
        }

        if (playerWeaponBox == null)
        {
            GameObject playerBoxGo = GameObject.Find("PlayerWeaponBg");
            if (playerBoxGo != null) playerWeaponBox = playerBoxGo.GetComponent<SpriteRenderer>();
        }

        if (enemyWeaponBox == null)
        {
            GameObject enemyBoxGo = GameObject.Find("EnemyWeaponBg");
            if (enemyBoxGo != null) enemyWeaponBox = enemyBoxGo.GetComponent<SpriteRenderer>();
        }
    }

    private void ResolveUpperPartReferences()
    {
        GameObject upperPart = GameObject.Find("UpperPart");
        if (upperPart == null) return;

        if (characterPortrait == null)
        {
            Transform playerSpriteTr = upperPart.transform.Find("PlayerSprite");
            if (playerSpriteTr != null)
            {
                characterPortrait = playerSpriteTr.GetComponent<Image>();
            }
        }

        if (enemyPortraits == null || enemyPortraits.Length == 0)
        {
            var foundNpcImages = new List<Image>();
            for (int i = 0; i < upperPart.transform.childCount; i++)
            {
                Transform child = upperPart.transform.GetChild(i);
                if (child != null && child.name.StartsWith("NPCSprite"))
                {
                    Image img = child.GetComponent<Image>();
                    if (img != null) foundNpcImages.Add(img);
                }
            }

            // Zoradíme zľava doprava podľa X pozície v UpperPart
            foundNpcImages.Sort((b, a) => b.rectTransform.anchoredPosition.x.CompareTo(a.rectTransform.anchoredPosition.x));
            enemyPortraits = foundNpcImages.ToArray();
        }
    }

    private void OnDisable()
    {
        if (playerSlashCoroutine != null)
        {
            StopCoroutine(playerSlashCoroutine);
            playerSlashCoroutine = null;
        }
        if (playerSlashImage != null)
        {
            playerSlashImage.gameObject.SetActive(false);
        }
        ResetAllPortraitTransforms();
    }

    private void OnDestroy()
    {
        if (PlayerStats.Instance != null)
        {
            PlayerStats.Instance.OnMoneyChanged -= UpdateMoneyText;
            PlayerStats.Instance.OnWeaponsChanged -= UpdateWeaponSlots;
            PlayerStats.Instance.OnConsumablesChanged -= UpdateConsumableSlots;
            PlayerStats.Instance.OnRelicsChanged -= UpdateRelicSlots;
            PlayerStats.Instance.OnStaminaChanged -= UpdateStaminaSlots;
        }
    }

    // --- VÝBER ZBRANE PRE UPGRADE (Bonus Weapon size) ---

    public GridManager PlayerHealthGrid => playerHealthGrid;

    // Sloty a portréty (napr. pre zvýraznenie v tutoriáli)
    public GameObject[] WeaponSlotObjects => weaponSlots;
    public GameObject[] ConsumableSlotObjects => consumableSlots;
    // Len obsadené sloty relikvií (prázdne sú síce zapnuté kvôli rozloženiu, ale neviditeľné)
    public GameObject[] RelicSlotObjects
    {
        get
        {
            GameObject[] slots = GetRelicSlots();
            int owned = PlayerStats.Instance != null ? PlayerStats.Instance.relics.Count : 0;
            var filled = new List<GameObject>();
            for (int i = 0; i < slots.Length && i < owned; i++)
            {
                if (slots[i] != null) filled.Add(slots[i]);
            }
            return filled.ToArray();
        }
    }
    public Image[] EnemyPortraitImages => enemyPortraits;
    public Image CharacterPortraitImage => characterPortrait;

    // Index slotu zbrane pod daným bodom obrazovky (-1 = žiadny alebo prázdny slot)
    public int GetWeaponSlotIndexAt(Vector2 screenPos)
    {
        if (weaponSlots == null || PlayerStats.Instance == null) return -1;

        for (int i = 0; i < weaponSlots.Length && i < PlayerStats.Instance.unlockedWeapons.Count; i++)
        {
            if (weaponSlots[i] == null || !weaponSlots[i].activeInHierarchy) continue;

            RectTransform rt = weaponSlots[i].transform as RectTransform;
            if (rt == null) continue;

            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera
                : null;

            if (RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, cam)) return i;
        }
        return -1;
    }

    // WeaponButtonUI, ktoré boli vypnuté (Shop / Chest) a zapli sa iba kvôli rozsvieteniu pri upgrade
    private readonly HashSet<WeaponButtonUI> enabledForUpgradeHighlight = new HashSet<WeaponButtonUI>();

    // Rozsvieti zbrane pri výbere na upgrade - rovnako ako pri výbere zbrane na použitie
    // (selectedIndex = práve vybraná zbraň, -1 = ešte nevybral -> svietia všetky; highlight false = zhasne všetko)
    public void SetWeaponSlotsHighlight(bool highlight, int selectedIndex = -1)
    {
        if (weaponSlots == null) return;
        int weaponCount = PlayerStats.Instance != null ? PlayerStats.Instance.unlockedWeapons.Count : 0;

        for (int i = 0; i < weaponSlots.Length; i++)
        {
            if (weaponSlots[i] == null) continue;

            bool lit = highlight && i < weaponCount && (selectedIndex < 0 || i == selectedIndex);
            WeaponButtonUI weaponBtn = weaponSlots[i].GetComponent<WeaponButtonUI>();

            if (lit)
            {
                if (weaponBtn == null) weaponBtn = weaponSlots[i].AddComponent<WeaponButtonUI>();
                if (!weaponBtn.enabled)
                {
                    // Mimo súboja je WeaponButtonUI vypnutý - zapneme ho iba na rozsvietenie
                    // (bez zbrane a targeting controllera nerobí nič iné; kliky počas upgradu ignoruje)
                    weaponBtn.enabled = true;
                    enabledForUpgradeHighlight.Add(weaponBtn);
                }
                if (weaponBtn.outlineMaterial == null) weaponBtn.outlineMaterial = weaponOutlineMaterial;
                weaponBtn.upgradeHighlight = true;

                // Žiara je biela; červená, ak by upgrade tejto zbrane zvýšil jej cenu v stamine
                GridPreset weapon = PlayerStats.Instance.unlockedWeapons[i];
                weaponBtn.upgradeRaisesCost = weapon != null && weapon.WouldNextUpgradeIncreaseStamina();
            }
            else if (weaponBtn != null)
            {
                weaponBtn.upgradeHighlight = false;
                if (enabledForUpgradeHighlight.Remove(weaponBtn)) weaponBtn.enabled = false;
            }
        }
    }

    public void UpdateShopUI()
    {
        ResolveUpperPartReferences();

        UpdateMoneyText();
        UpdateWeaponSlots();
        UpdateConsumableSlots();
        UpdateRelicSlots();
        UpdateStaminaSlots();

        if (playerHealthGrid != null)
        {
            playerHealthGrid.isPlayerGrid = true;
            if (PlayerStats.Instance != null && PlayerStats.Instance.playerHealthPreset != null)
            {
                playerHealthGrid.GenerateSingleGrid(PlayerStats.Instance.playerHealthPreset);
            }
            else
            {
                playerHealthGrid.GenerateGrid();
            }
        }

        // --- AKTUALIZÁCIA OBRÁZKA POSTAVY ---
        if (PlayerStats.Instance != null && characterPortrait != null && PlayerStats.Instance.playerSprite != null)
        {
            SetPortraitSprite(characterPortrait, PlayerStats.Instance.playerSprite);
        }

        // --- AKTUALIZÁCIA OBRÁZKOV NEPRIATEĽOV / MERCHANT2 V HORNOM PÁSE ---
        UpdateEnemyPortraits();
    }

    // --- NÁHĽADY V STĹPCI VEDĽA ZBRANÍ (hore zbraň, pod ňou útok nepriateľa) ---

    [Header("Náhľad útoku nepriateľa (v štvorci EnemyWeaponBg pod náhľadom zbrane)")]
    [Tooltip("Horný okraj náhľadu útoku je zarovnaný s horným okrajom tohto slotu zbraní (fallback ak chýba EnemyWeaponBg)")]
    [SerializeField] private int enemyAttackPreviewSlotIndex = 2;

    private GridManager enemyAttackPreviewGrid;

    // Najvyšší slot zbraní (podľa Y) - podľa neho sa zarovnáva náhľad zbrane
    private Transform GetTopWeaponSlot()
    {
        Transform top = null;
        if (weaponSlots == null) return null;
        foreach (GameObject slot in weaponSlots)
        {
            if (slot == null) continue;
            if (top == null || slot.transform.position.y > top.position.y) top = slot.transform;
        }
        return top;
    }

    // Slot zbraní na danom poradí zhora (napr. 2 = tretí slot zhora)
    private Transform GetWeaponSlotFromTop(int indexFromTop)
    {
        if (weaponSlots == null) return null;
        var sorted = new List<Transform>();
        foreach (GameObject slot in weaponSlots)
        {
            if (slot != null) sorted.Add(slot.transform);
        }
        if (sorted.Count == 0) return null;
        sorted.Sort((a, b) => b.position.y.CompareTo(a.position.y));
        return sorted[Mathf.Clamp(indexFromTop, 0, sorted.Count - 1)];
    }

    // Zobrazí názov a tvar útoku nepriateľa pod náhľadom zbrane
    public void ShowEnemyAttackPreview(EnemyAttack attack)
    {
        if (attack == null || attack.pattern == null) return;

        ResolveCombatReferences();
        if (weaponTooltipGrid == null) return;

        Transform anchor = GetWeaponSlotFromTop(enemyAttackPreviewSlotIndex);
        if (enemyWeaponBox == null && anchor == null) return;

        if (enemyAttackPreviewGrid == null)
        {
            // Kópia náhľadu zbrane (rovnaké prefaby políčok). Meno "WeaponGrid" je dôležité -
            // GridManager podľa neho vie, že nejde o HP grid hráča (bez obrysu Max HP, bez ukladania HP)
            GameObject go = Instantiate(weaponTooltipGrid.gameObject, weaponTooltipGrid.transform.parent);
            go.name = "WeaponGrid";
            enemyAttackPreviewGrid = go.GetComponent<GridManager>();
            enemyAttackPreviewGrid.isPlayerGrid = true; // Aby náhľad nereagoval na útoky
            enemyAttackPreviewGrid.SetShowMaxHpOutline(false);
        }

        enemyAttackPreviewGrid.gameObject.SetActive(true);
        enemyAttackPreviewGrid.GenerateSingleGrid(attack.pattern);

        if (enemyWeaponBox != null)
        {
            enemyAttackPreviewGrid.FitInsideBounds(enemyWeaponBox.bounds, previewGridMaxScale, previewBoxInnerFillRatio);
        }
        else if (anchor != null)
        {
            Vector3 tooltipOffset = new Vector3(2.2f, 0f, 0f);
            WeaponButtonUI anyWeaponBtn = anchor.GetComponent<WeaponButtonUI>();
            if (anyWeaponBtn != null) tooltipOffset = anyWeaponBtn.tooltipOffset;

            WeaponButtonUI.PlaceGridTopAt(enemyAttackPreviewGrid, WeaponButtonUI.GetTopEdgeWorld(anchor) + tooltipOffset);
        }
    }

    public void HideEnemyAttackPreview()
    {
        if (enemyAttackPreviewGrid != null) enemyAttackPreviewGrid.gameObject.SetActive(false);
    }

    // --- POČET ÚDEROV ÚTOKU NEPRIATEĽA (kosoštvorčeky pod náhľadom útoku) ---

    [Header("Počet úderov útoku nepriateľa (kosoštvorčeky v spodnej časti EnemyWeaponBg)")]
    [Tooltip("Veľkosť kosoštvorčeka ako časť šírky štvorca s útokom")]
    [SerializeField] private float attackHitDiamondSize = 0.14f;
    [Tooltip("Medzera medzi kosoštvorčekmi a od spodného okraja štvorca smerom dovnútra (ako časť veľkosti kosoštvorčeka)")]
    [SerializeField] private float attackHitDiamondGap = 0.3f;
    [SerializeField] private Color attackHitDiamondColor = new Color(1f, 0.15f, 0.15f, 1f);

    private static Sprite cachedDiamondSprite;
    private Transform attackHitsRoot;

    // Pod štvorcom s útokom nepriateľa ukáže toľko kosoštvorčekov, koľko úderov útoku ešte zostáva (0 = skryje)
    public void SetEnemyAttackHits(int count)
    {
        ResolveCombatReferences();

        if (count <= 0 || enemyWeaponBox == null)
        {
            if (attackHitsRoot != null) attackHitsRoot.gameObject.SetActive(false);
            return;
        }

        if (attackHitsRoot == null)
        {
            attackHitsRoot = new GameObject("EnemyAttackHits").transform;
            attackHitsRoot.SetParent(enemyWeaponBox.transform.parent, true);
        }
        attackHitsRoot.gameObject.SetActive(true);

        // Kosoštvorčeky sa vytvoria iba raz, potom sa len zapínajú / vypínajú
        while (attackHitsRoot.childCount < count)
        {
            GameObject go = new GameObject("AttackHitDiamond");
            go.transform.SetParent(attackHitsRoot, false);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetDiamondSprite();
        }

        Bounds box = enemyWeaponBox.bounds;
        float size = box.size.x * attackHitDiamondSize;
        float step = size * (1f + attackHitDiamondGap);
        float startX = box.center.x - (count - 1) * step * 0.5f;
        float y = box.min.y + size * attackHitDiamondGap + size * 0.5f; // vnútri štvorca, pri jeho spodnom okraji

        for (int i = 0; i < attackHitsRoot.childCount; i++)
        {
            Transform child = attackHitsRoot.GetChild(i);
            bool visible = i < count;
            child.gameObject.SetActive(visible);
            if (!visible) continue;

            SpriteRenderer sr = child.GetComponent<SpriteRenderer>();
            sr.color = attackHitDiamondColor;
            sr.sortingLayerID = enemyWeaponBox.sortingLayerID;
            sr.sortingOrder = enemyWeaponBox.sortingOrder + 1;

            // Sprite má 1 jednotku - veľkosť vo svete nastavíme cez mierku (s kompenzáciou mierky rodiča)
            Vector3 parentScale = attackHitsRoot.lossyScale;
            child.localScale = new Vector3(
                size / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                size / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)), 1f);
            child.position = new Vector3(startX + i * step, y, enemyWeaponBox.transform.position.z);
        }
    }

    private static Sprite GetDiamondSprite()
    {
        if (cachedDiamondSprite != null) return cachedDiamondSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;

        float center = (size - 1) * 0.5f;
        float radius = size * 0.48f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Kosoštvorec: |dx| + |dy| <= r (vyhladený okraj)
                float dist = Mathf.Abs(x - center) + Mathf.Abs(y - center);
                float alpha = Mathf.Clamp01((radius - dist) * 0.7071f + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        cachedDiamondSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        return cachedDiamondSprite;
    }

    [Header("Rozbitie portrétu nepriateľa pri smrti (Particle System)")]
    [SerializeField] private PortraitShatter.Settings portraitShatter = new PortraitShatter.Settings();

    public void UpdateEnemyPortraits(int attackingEnemyIndex = -1)
    {
        ResolveCombatReferences();
        ResolveUpperPartReferences();

        if (enemyPortraits == null || enemyPortraits.Length == 0)
            return;

        // Ak nie sme v súboji (turnManager alebo enemyGrid chýba - napr. ShopScene alebo ChestScene)
        if (turnManager == null || turnManager.enemyGrid == null)
        {
            string sceneName = SceneManager.GetActiveScene().name;
            int sceneIndex = SceneManager.GetActiveScene().buildIndex;
            bool isShop = (sceneName == "ShopScene" || sceneIndex == 2);

            for (int i = 0; i < enemyPortraits.Length; i++)
            {
                Image portrait = enemyPortraits[i];
                if (portrait == null) continue;

                // V ShopScene sa zobrazí iba prvý portrét s Merchant2, ostatné sa skryjú
                // V ChestScene (alebo iných scénach) sa skryjú všetky (nevykreslí sa nikto)
                if (isShop && i == 0)
                {
                    portrait.gameObject.SetActive(true);
                    if (merchantSprite != null)
                    {
                        SetPortraitSprite(portrait, merchantSprite);
                    }
                }
                else
                {
                    portrait.gameObject.SetActive(false);
                }
            }
            return;
        }

        // Sme v súboji (Encounter):
        // Zoznam indexov skutočných nepriateľov v encounteri (zachová priradenie k príslušnému NPCSprite slotu)
        var validEnemyIndices = new List<int>();
        for (int idx = 0; idx < turnManager.enemyGrid.Enemies.Count; idx++)
        {
            if (turnManager.enemyGrid.Enemies[idx] != null)
            {
                validEnemyIndices.Add(idx);
            }
        }

        for (int i = 0; i < enemyPortraits.Length; i++)
        {
            Image portrait = enemyPortraits[i];
            if (portrait == null) continue;

            if (i < validEnemyIndices.Count)
            {
                int enemyIndex = validEnemyIndices[i];
                EnemyData enemy = turnManager.enemyGrid.Enemies[enemyIndex];
                bool isAlive = !turnManager.enemyGrid.HasGeneratedSlots || turnManager.enemyGrid.IsEnemyAlive(enemyIndex);

                if (isAlive)
                {
                    portrait.gameObject.SetActive(true);
                    Sprite enemySprite = enemy.GetEnemySprite();
                    if (enemySprite != null)
                    {
                        SetPortraitSprite(portrait, enemySprite);
                    }
                }
                else
                {
                    // Nepriateľ práve zomrel (portrét ešte svieti) - rozbije sa ako sklo a vytratí
                    if (portrait.gameObject.activeSelf)
                    {
                        PortraitShatter.Play(portrait, portraitShatter);
                    }
                    portrait.gameObject.SetActive(false);
                }
            }
            else
            {
                portrait.gameObject.SetActive(false);
            }
        }
    }

    // Nastaví obrázok portrétu a (ak je zapnuté nativeSizePortraits) aj jeho prirodzenú veľkosť
    private void SetPortraitSprite(Image portrait, Sprite sprite)
    {
        if (portrait == null || sprite == null) return;

        RectTransform rt = portrait.rectTransform;
        CacheInitialPortraitTransform(portrait);

        // Pôvodný placeholder box si zapamätáme raz - pred prvou zmenou
        if (!portraitBaselines.TryGetValue(portrait, out PortraitBaseline baseline))
        {
            if (rt.anchorMin != rt.anchorMax)
            {
                // Natiahnuté anchory (stretch) - veľkosť určuje rodič, nemeníme ju
                portrait.sprite = sprite;
                return;
            }

            Vector2 size = rt.sizeDelta;
            Vector3 scale = rt.localScale;
            baseline = new PortraitBaseline
            {
                boxHeight = size.y,
                // Spodný stred boxu v súradniciach rodiča (nezávisle od pôvodného pivotu)
                bottomCenter = rt.anchoredPosition + new Vector2(
                    (0.5f - rt.pivot.x) * size.x * scale.x,
                    (0f - rt.pivot.y) * size.y * scale.y)
            };
            portraitBaselines[portrait] = baseline;
        }

        portrait.sprite = sprite;
        if (!nativeSizePortraits || sprite.texture == null) return;

        // Pixel textúry má na obrazovke vždy rovnakú veľkosť: celá výška textúry = výška boxu.
        // Postava, ktorá v textúre zaberá menej miesta (malý slime), bude preto menšia.
        float unitsPerPixel = baseline.boxHeight / sprite.texture.height * portraitSizeMultiplier;
        Vector2 spritePixels = sprite.rect.size;
        Vector3 s = rt.localScale;

        // Kompenzácia nerovnomernej mierky (localScale x ≠ y), aby obrázok nebol natiahnutý
        float aspectFix = Mathf.Abs(s.x) > 0.0001f ? Mathf.Abs(s.y / s.x) : 1f;

        rt.pivot = new Vector2(0.5f, 0f); // rastie zo spodnej hrany - všetci stoja na rovnakej "zemi"
        rt.sizeDelta = new Vector2(spritePixels.x * unitsPerPixel * aspectFix, spritePixels.y * unitsPerPixel);
        rt.anchoredPosition = baseline.bottomCenter;
        portrait.preserveAspect = false; // rozmer už má správny pomer strán
    }

    private void CacheInitialPortraitTransform(Image portrait)
    {
        if (portrait == null) return;
        RectTransform rt = portrait.rectTransform;
        if (!portraitInitialPositions.ContainsKey(portrait))
        {
            portraitInitialPositions[portrait] = rt.anchoredPosition;
        }
        if (!portraitInitialRotations.ContainsKey(portrait))
        {
            portraitInitialRotations[portrait] = rt.localRotation;
        }
    }

    private Vector2 GetPortraitRestPosition(Image portrait)
    {
        if (portrait == null) return Vector2.zero;
        if (nativeSizePortraits && portraitBaselines.TryGetValue(portrait, out PortraitBaseline baseline))
        {
            return baseline.bottomCenter;
        }
        CacheInitialPortraitTransform(portrait);
        return portraitInitialPositions[portrait];
    }

    private Quaternion GetPortraitRestRotation(Image portrait)
    {
        if (portrait == null) return Quaternion.identity;
        CacheInitialPortraitTransform(portrait);
        return portraitInitialRotations[portrait];
    }

    private void ResetAllPortraitTransforms()
    {
        if (characterPortrait != null && (portraitInitialPositions.ContainsKey(characterPortrait) || portraitBaselines.ContainsKey(characterPortrait)))
        {
            characterPortrait.rectTransform.anchoredPosition = GetPortraitRestPosition(characterPortrait);
            characterPortrait.rectTransform.localRotation = GetPortraitRestRotation(characterPortrait);
        }

        if (enemyPortraits == null) return;
        foreach (Image portrait in enemyPortraits)
        {
            if (portrait == null) continue;
            if (!portraitInitialPositions.ContainsKey(portrait) && !portraitBaselines.ContainsKey(portrait)) continue;
            portrait.rectTransform.anchoredPosition = GetPortraitRestPosition(portrait);
            portrait.rectTransform.localRotation = GetPortraitRestRotation(portrait);
        }
    }

    // Nájde portrét v UpperPart patriaci nepriateľovi s daným indexom v enemyGrid.Enemies
    public Image GetEnemyPortraitForIndex(int targetEnemyIndex)
    {
        ResolveCombatReferences();
        ResolveUpperPartReferences();

        if (targetEnemyIndex < 0 || enemyPortraits == null || turnManager == null || turnManager.enemyGrid == null)
            return null;

        int slot = 0;
        for (int idx = 0; idx < turnManager.enemyGrid.Enemies.Count; idx++)
        {
            if (turnManager.enemyGrid.Enemies[idx] == null) continue;
            if (idx == targetEnemyIndex)
            {
                return slot < enemyPortraits.Length ? enemyPortraits[slot] : null;
            }
            slot++;
        }
        return null;
    }

    // Animácia útoku nepriateľa v UpperPart:
    // 1. Náprah trochu dozadu, 2. Rýchly výpad celým telom dopredu, 3. Zásah (onImpact) + odskok hráča dozadu a návrat na miesto
    public System.Collections.IEnumerator PlayEnemyAttackAnimation(int attackingEnemyIndex, System.Action onImpact)
    {
        Image enemyPortrait = GetEnemyPortraitForIndex(attackingEnemyIndex);
        if (enemyPortrait == null || !enemyPortrait.gameObject.activeInHierarchy)
        {
            onImpact?.Invoke();
            yield break;
        }

        RectTransform enemyRt = enemyPortrait.rectTransform;
        Vector2 enemyRestPos = GetPortraitRestPosition(enemyPortrait);
        Quaternion enemyRestRot = GetPortraitRestRotation(enemyPortrait);

        RectTransform playerRt = (characterPortrait != null && characterPortrait.gameObject.activeInHierarchy)
            ? characterPortrait.rectTransform
            : null;
        Vector2 playerRestPos = playerRt != null ? GetPortraitRestPosition(characterPortrait) : Vector2.zero;
        Quaternion playerRestRot = playerRt != null ? GetPortraitRestRotation(characterPortrait) : Quaternion.identity;

        // Nepriateľ je vpravo a hráč vľavo -> smer úderu dopredu je doľava (-1)
        float forwardSign = (playerRt != null && enemyRt.anchoredPosition.x < playerRt.anchoredPosition.x) ? 1f : -1f;
        // Kladná Z rotácia nakláňa vrch postavy doľava (-X), záporná doprava (+X)
        float leanTowardForward = -forwardSign;

        float windupTime = Mathf.Max(0.01f, enemyAttackAnim.windupTime);
        float strikeTime = Mathf.Max(0.01f, enemyAttackAnim.strikeTime);
        float knockbackTime = Mathf.Max(0.01f, enemyAttackAnim.playerKnockbackTime);
        float recoverTime = Mathf.Max(0.01f, enemyAttackAnim.recoverTime);

        // 1. Náprah nepriateľa dozadu
        for (float elapsed = 0f; elapsed < windupTime; elapsed += Time.deltaTime)
        {
            float t = Mathf.Clamp01(elapsed / windupTime);
            float ease = 1f - (1f - t) * (1f - t);
            float xOffset = -forwardSign * (enemyAttackAnim.windupDistance * ease);
            float tilt = -leanTowardForward * (enemyAttackAnim.windupTilt * ease);

            enemyRt.anchoredPosition = enemyRestPos + new Vector2(xOffset, 0f);
            enemyRt.localRotation = Quaternion.Euler(0f, 0f, tilt) * enemyRestRot;
            yield return null;
        }

        // 2. Výpad celým telom dopredu
        Vector2 windupPosOffset = new Vector2(-forwardSign * enemyAttackAnim.windupDistance, 0f);
        Vector2 strikePosOffset = new Vector2(forwardSign * enemyAttackAnim.strikeDistance, 0f);
        float windupAngle = -leanTowardForward * enemyAttackAnim.windupTilt;
        float strikeAngle = leanTowardForward * enemyAttackAnim.strikeTilt;

        for (float elapsed = 0f; elapsed < strikeTime; elapsed += Time.deltaTime)
        {
            float t = Mathf.Clamp01(elapsed / strikeTime);
            float ease = t * t;
            float xOffset = Mathf.Lerp(windupPosOffset.x, strikePosOffset.x, ease);
            float yHop = Mathf.Sin(t * Mathf.PI) * enemyAttackAnim.strikeHopY;
            float tilt = Mathf.Lerp(windupAngle, strikeAngle, ease);

            enemyRt.anchoredPosition = enemyRestPos + new Vector2(xOffset, yHop);
            enemyRt.localRotation = Quaternion.Euler(0f, 0f, tilt) * enemyRestRot;
            yield return null;
        }

        enemyRt.anchoredPosition = enemyRestPos + strikePosOffset;
        enemyRt.localRotation = Quaternion.Euler(0f, 0f, strikeAngle) * enemyRestRot;

        // Moment úderu: aplikuje sa damage na grid, prehrá zvuk zásahu a začne odskok hráča dozadu
        onImpact?.Invoke();

        // 3. Odskok hráča dozadu po zásahu + plynulý návrat oboch postáv na pôvodné miesto
        float totalPostTime = knockbackTime + recoverTime;
        float enemyHoldTime = Mathf.Min(0.04f, totalPostTime * 0.2f);

        for (float elapsed = 0f; elapsed < totalPostTime; elapsed += Time.deltaTime)
        {
            // Nepriateľ krátko podrží úder a vráti sa späť
            float enemyReturnT = Mathf.Clamp01((elapsed - enemyHoldTime) / Mathf.Max(0.01f, totalPostTime - enemyHoldTime));
            float enemySmooth = Mathf.SmoothStep(0f, 1f, enemyReturnT);
            enemyRt.anchoredPosition = Vector2.Lerp(enemyRestPos + strikePosOffset, enemyRestPos, enemySmooth);
            float curEnemyAngle = Mathf.Lerp(strikeAngle, 0f, enemySmooth);
            enemyRt.localRotation = Quaternion.Euler(0f, 0f, curEnemyAngle) * enemyRestRot;

            // Hráč najprv prudko cukne dozadu a potom sa vráti na miesto
            if (playerRt != null)
            {
                float recoilFactor;
                if (elapsed < knockbackTime)
                {
                    float kt = Mathf.Clamp01(elapsed / knockbackTime);
                    float inv = 1f - kt;
                    recoilFactor = 1f - inv * inv * inv;
                }
                else
                {
                    float rt = Mathf.Clamp01((elapsed - knockbackTime) / recoverTime);
                    recoilFactor = 1f - Mathf.SmoothStep(0f, 1f, rt);
                }

                float playerX = forwardSign * (enemyAttackAnim.playerRecoilDistance * recoilFactor);
                float playerAngle = leanTowardForward * (enemyAttackAnim.playerRecoilTilt * recoilFactor);
                playerRt.anchoredPosition = playerRestPos + new Vector2(playerX, 0f);
                playerRt.localRotation = Quaternion.Euler(0f, 0f, playerAngle) * playerRestRot;
            }

            yield return null;
        }

        enemyRt.anchoredPosition = enemyRestPos;
        enemyRt.localRotation = enemyRestRot;
        if (playerRt != null)
        {
            playerRt.anchoredPosition = playerRestPos;
            playerRt.localRotation = playerRestRot;
        }
    }

    // Zobrazí zbraň pred postavou hráča v UpperPart, spraví oblúkový slash s fade-in a fade-out animáciou
    public void PlayPlayerWeaponSlash(Sprite weaponSprite)
    {
        if (weaponSprite == null || !isActiveAndEnabled) return;

        ResolveUpperPartReferences();
        if (characterPortrait == null || !characterPortrait.gameObject.activeInHierarchy) return;

        if (playerSlashCoroutine != null)
        {
            StopCoroutine(playerSlashCoroutine);
            playerSlashCoroutine = null;
        }

        playerSlashCoroutine = StartCoroutine(PlayerWeaponSlashRoutine(weaponSprite));
    }

    private Image EnsurePlayerSlashImage()
    {
        if (playerSlashImage != null) return playerSlashImage;
        if (characterPortrait == null || characterPortrait.transform.parent == null) return null;

        GameObject go = new GameObject("PlayerWeaponSlash");
        go.layer = characterPortrait.gameObject.layer;
        go.transform.SetParent(characterPortrait.transform.parent, false);

        playerSlashImage = go.AddComponent<Image>();
        playerSlashImage.raycastTarget = false;

        RectTransform rt = playerSlashImage.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.localScale = Vector3.one;

        return playerSlashImage;
    }

    private System.Collections.IEnumerator PlayerWeaponSlashRoutine(Sprite weaponSprite)
    {
        Image slashImg = EnsurePlayerSlashImage();
        if (slashImg == null || characterPortrait == null) yield break;

        RectTransform playerRt = characterPortrait.rectTransform;
        RectTransform slashRt = slashImg.rectTransform;

        // Vykreslíme zbraň tesne nad portrétom hráča (ale pod prípadnou bublinou na konci UpperPart)
        slashRt.SetSiblingIndex(Mathf.Min(
            slashRt.parent.childCount - 1,
            playerRt.GetSiblingIndex() + 1));

        // Vizuálny stred a výška postavy hráča v súradniciach UpperPart
        Vector2 playerBasePos = GetPortraitRestPosition(characterPortrait);
        float playerWidth = playerRt.rect.width * Mathf.Abs(playerRt.localScale.x);
        float playerHeight = playerRt.rect.height * Mathf.Abs(playerRt.localScale.y);
        if (playerHeight < 10f) playerHeight = 180f;

        Vector2 playerCenter = playerBasePos + new Vector2(
            (0.5f - playerRt.pivot.x) * playerWidth,
            (0.5f - playerRt.pivot.y) * playerHeight);

        Vector2 spritePx = weaponSprite.rect.size;
        float maxPx = Mathf.Max(1f, spritePx.x, spritePx.y);
        float targetMaxSize = Mathf.Clamp(playerHeight * playerWeaponSlash.sizeRatio, 90f, 155f);
        slashRt.sizeDelta = new Vector2(
            targetMaxSize * (spritePx.x / maxPx),
            targetMaxSize * (spritePx.y / maxPx));

        float z = playerRt.localPosition.z;
        slashImg.sprite = weaponSprite;
        slashImg.gameObject.SetActive(true);

        Vector2 p0 = playerWeaponSlash.startOffset;
        Vector2 pMid = playerWeaponSlash.midOffset;
        Vector2 p2 = playerWeaponSlash.endOffset;
        // Kvadratická Bézierova krivka, ktorá v t = 0.5 prechádza presne bodom pMid
        Vector2 control = 2f * pMid - 0.5f * (p0 + p2);
        Vector2 windupEntry = p0 + new Vector2(-14f, -10f);
        float entryAngle = playerWeaponSlash.startAngle + 12f;

        float fadeInTime = Mathf.Max(0.01f, playerWeaponSlash.fadeInTime);
        float slashTime = Mathf.Max(0.01f, playerWeaponSlash.slashTime);
        float fadeOutTime = Mathf.Max(0.01f, playerWeaponSlash.fadeOutTime);

        // 1. Fade-in + jemné zdvihnutie zbrane do náprahu pred postavou
        for (float elapsed = 0f; elapsed < fadeInTime; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.Clamp01(elapsed / fadeInTime);
            float ease = Mathf.SmoothStep(0f, 1f, t);

            Vector2 pos = playerCenter + Vector2.Lerp(windupEntry, p0, ease);
            slashRt.anchoredPosition3D = new Vector3(pos.x, pos.y, z);
            slashRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(entryAngle, playerWeaponSlash.startAngle, ease));
            float sc = Mathf.Lerp(0.85f, 1f, ease);
            slashRt.localScale = new Vector3(sc, sc, 1f);
            slashImg.color = new Color(1f, 1f, 1f, ease);
            yield return null;
        }

        // 2. Slash - rýchly oblúkový švih pred postavou smerom k nepriateľom
        for (float elapsed = 0f; elapsed < slashTime; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.Clamp01(elapsed / slashTime);
            float s = t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
            float inv = 1f - s;

            Vector2 bezierOffset = inv * inv * p0 + 2f * inv * s * control + s * s * p2;
            Vector2 pos = playerCenter + bezierOffset;
            slashRt.anchoredPosition3D = new Vector3(pos.x, pos.y, z);
            slashRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(playerWeaponSlash.startAngle, playerWeaponSlash.endAngle, s));
            float sc = 1f + 0.12f * Mathf.Sin(s * Mathf.PI);
            slashRt.localScale = new Vector3(sc, sc, 1f);
            slashImg.color = Color.white;
            yield return null;
        }

        // 3. Fade-out - plynulý dojazd a zmiznutie zbrane
        for (float elapsed = 0f; elapsed < fadeOutTime; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.Clamp01(elapsed / fadeOutTime);
            float easeOut = 1f - (1f - t) * (1f - t);
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, t);

            Vector2 pos = playerCenter + Vector2.Lerp(p2, playerWeaponSlash.followThroughOffset, easeOut);
            slashRt.anchoredPosition3D = new Vector3(pos.x, pos.y, z);
            slashRt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(playerWeaponSlash.endAngle, playerWeaponSlash.followThroughAngle, easeOut));
            float sc = Mathf.Lerp(1f, 0.92f, easeOut);
            slashRt.localScale = new Vector3(sc, sc, 1f);
            slashImg.color = new Color(1f, 1f, 1f, alpha);
            yield return null;
        }

        slashImg.color = new Color(1f, 1f, 1f, 0f);
        slashImg.gameObject.SetActive(false);
        playerSlashCoroutine = null;
    }

    private void UpdateMoneyText()
    {
        if (PlayerStats.Instance == null || coinText == null) return;

        // Ak má text vlastné animované počítadlo (CoinCounterUI), hodnotu postupne odpočíta ono
        CoinCounterUI animatedCounter = coinText.GetComponent<CoinCounterUI>();
        if (animatedCounter != null && animatedCounter.isActiveAndEnabled) return;

        coinText.text = PlayerStats.Instance.money.ToString();
    }

    // V niektorých scénach (napr. ShopScene) sú vo weaponSlots priradené vnútorné "ItemSlot" obrázky namiesto
    // celých WeaponSlot objektov. Potom sa prázdny slot nevedel skryť (ikonka predanej zbrane ostala).
    // Tu ich prepneme na rodiča (WeaponSlotX), aby všetky scény fungovali rovnako.
    private void NormalizeWeaponSlotRoots()
    {
        if (weaponSlots == null) return;
        for (int i = 0; i < weaponSlots.Length; i++)
        {
            GameObject slot = weaponSlots[i];
            if (slot == null || slot.name != "ItemSlot") continue;
            Transform parent = slot.transform.parent;
            if (parent != null) weaponSlots[i] = parent.gameObject;
        }
    }

    private void UpdateWeaponSlots()
    {
        bool isInShopScene = (SceneManager.GetActiveScene().buildIndex == 2 || SceneManager.GetActiveScene().name == "ShopScene");

        if (PlayerStats.Instance == null)
        {
            if (!isInShopScene && removeWeaponButtons != null)
            {
                foreach (Button removeBtn in removeWeaponButtons)
                {
                    if (removeBtn != null) removeBtn.gameObject.SetActive(false);
                }
            }

            // Ak sa bojová scéna spustí priamo v editore bez PlayerStats, prepojíme aspoň existujúce sloty
            if (IsInCombat && weaponSlots != null)
            {
                foreach (GameObject slot in weaponSlots)
                {
                    if (slot == null) continue;
                    slot.SetActive(true);
                    WeaponButtonUI weaponBtn = slot.GetComponent<WeaponButtonUI>();
                    if (weaponBtn != null)
                    {
                        weaponBtn.targetingController = targetingController;
                        weaponBtn.weaponTooltipGrid = weaponTooltipGrid;
                        weaponBtn.outlineMaterial = weaponOutlineMaterial;
                        weaponBtn.tooltipAnchor = GetTopWeaponSlot();
                        weaponBtn.previewBox = playerWeaponBox;
                        weaponBtn.maxPreviewScale = previewGridMaxScale;
                        weaponBtn.boxInnerFillRatio = previewBoxInnerFillRatio;
                    }
                }
            }
            return;
        }

        for (int i = 0; i < weaponSlots.Length; i++)
        {
            if (weaponSlots[i] == null) continue;

            // Všetky sloty zostávajú aktívne na svojich fixných miestach (nerozťahujú sa)
            weaponSlots[i].SetActive(true);

            Transform itemSlotTr = weaponSlots[i].transform.Find("ItemSlot");
            Image slotImage = itemSlotTr != null ? itemSlotTr.GetComponent<Image>() : weaponSlots[i].GetComponentInChildren<Image>();

            if (i < PlayerStats.Instance.unlockedWeapons.Count)
            {
                GridPreset weapon = PlayerStats.Instance.unlockedWeapons[i];

                if (itemSlotTr != null)
                {
                    itemSlotTr.gameObject.SetActive(true);
                }
                if (slotImage != null)
                {
                    slotImage.enabled = true;
                    if (weapon != null && weapon.weaponIcon != null)
                    {
                        slotImage.sprite = weapon.weaponIcon;
                    }
                }

                // V bojovej miestnosti pripojíme WeaponButtonUI pre náhľad gridu a útočenie (dvojklik rieši priamo WeaponButtonUI)
                if (IsInCombat)
                {
                    WeaponButtonUI weaponBtn = weaponSlots[i].GetComponent<WeaponButtonUI>();
                    if (weaponBtn == null) weaponBtn = weaponSlots[i].AddComponent<WeaponButtonUI>();

                    weaponBtn.enabled = true;
                    weaponBtn.weaponPreset = weapon;
                    weaponBtn.outlineMaterial = weaponOutlineMaterial;
                    weaponBtn.targetingController = targetingController;
                    weaponBtn.weaponTooltipGrid = weaponTooltipGrid;
                    weaponBtn.tooltipAnchor = GetTopWeaponSlot();
                    weaponBtn.previewBox = playerWeaponBox;
                    weaponBtn.maxPreviewScale = previewGridMaxScale;
                    weaponBtn.boxInnerFillRatio = previewBoxInnerFillRatio;

                    DoubleClickInfoTrigger infoTrigger = weaponSlots[i].GetComponent<DoubleClickInfoTrigger>();
                    if (infoTrigger != null)
                    {
                        infoTrigger.Clear();
                        infoTrigger.enabled = false;
                    }
                }
                else
                {
                    WeaponButtonUI weaponBtn = weaponSlots[i].GetComponent<WeaponButtonUI>();
                    if (weaponBtn != null)
                    {
                        weaponBtn.targetingController = null;
                        weaponBtn.weaponTooltipGrid = null;
                        weaponBtn.enabled = false;
                    }

                    // Mimo súboja (Shop, Meadow, Chest): dvojklik na zbraň ukáže popis v hráčovej bubline
                    if (slotImage != null) slotImage.raycastTarget = true;
                    DoubleClickInfoTrigger infoTrigger = weaponSlots[i].GetComponent<DoubleClickInfoTrigger>();
                    if (infoTrigger == null) infoTrigger = weaponSlots[i].AddComponent<DoubleClickInfoTrigger>();
                    infoTrigger.enabled = true;
                    infoTrigger.ignoreClicksOnButtons = true;
                    infoTrigger.SetWeapon(weapon);
                }

                if (removeWeaponButtons != null && i < removeWeaponButtons.Length && removeWeaponButtons[i] != null)
                {
                    // Poslednú zbraň predať nejde (hráč musí mať aspoň jednu) - krížik sa vtedy nezobrazí
                    if (isInShopScene && PlayerStats.Instance.unlockedWeapons.Count > 1)
                    {
                        removeWeaponButtons[i].gameObject.SetActive(true); 
                        removeWeaponButtons[i].onClick.RemoveAllListeners();
                        int slotIndex = i; 
                        // Krížik = predaj zbrane (hráč dostane späť 70 % ceny, nastaviteľné v ShopManager)
                        removeWeaponButtons[i].onClick.AddListener(() =>
                        {
                            if (ShopManager.Instance != null) ShopManager.Instance.SellPlayerWeapon(slotIndex);
                            else PlayerStats.Instance.RemoveWeapon(slotIndex);
                        });
                    }
                    else
                    {
                        removeWeaponButtons[i].gameObject.SetActive(false); 
                    }
                }
            }
            else
            {
                // Prázdny slot: ikonka zbrane sa skryje, ale samotný rámik slotu ostáva zobrazený na pevnom mieste
                if (itemSlotTr != null)
                {
                    itemSlotTr.gameObject.SetActive(false);
                }
                else if (slotImage != null && slotImage.gameObject != weaponSlots[i] && slotImage.gameObject.name != "bg")
                {
                    slotImage.gameObject.SetActive(false);
                }

                WeaponButtonUI weaponBtn = weaponSlots[i].GetComponent<WeaponButtonUI>();
                if (weaponBtn != null)
                {
                    weaponBtn.weaponPreset = null;
                    weaponBtn.targetingController = null;
                    weaponBtn.weaponTooltipGrid = null;
                    weaponBtn.enabled = false;
                }

                DoubleClickInfoTrigger infoTrigger = weaponSlots[i].GetComponent<DoubleClickInfoTrigger>();
                if (infoTrigger != null)
                {
                    infoTrigger.Clear();
                    infoTrigger.enabled = false;
                }

                if (removeWeaponButtons != null && i < removeWeaponButtons.Length && removeWeaponButtons[i] != null)
                {
                    removeWeaponButtons[i].gameObject.SetActive(false);
                }
            }
        }
    }

    private void UpdateConsumableSlots()
    {
        if (PlayerStats.Instance == null) return;
        for (int i = 0; i < consumableSlots.Length; i++)
        {
            if (consumableSlots[i] == null) continue;
            
            if (i < PlayerStats.Instance.consumables.Count)
            {
                consumableSlots[i].SetActive(true); 
                ItemData potion = PlayerStats.Instance.consumables[i];
                Image slotImage = consumableSlots[i].GetComponent<Image>();
                
                if (slotImage != null && potion != null && potion.icon != null)
                {
                    slotImage.sprite = potion.icon;
                    slotImage.preserveAspect = true; // Zachová pomer strán ikony (nie roztiahnutá podľa slotu)
                    slotImage.raycastTarget = true;
                }

                if (IsInCombat)
                {
                    ConsumableButtonUI consumableBtn = consumableSlots[i].GetComponent<ConsumableButtonUI>();
                    if (consumableBtn == null) consumableBtn = consumableSlots[i].AddComponent<ConsumableButtonUI>();

                    consumableBtn.enabled = true;
                    consumableBtn.consumable = potion as ConsumableData;
                    consumableBtn.turnManager = turnManager;
                    consumableBtn.targetingController = targetingController;
                    consumableBtn.Refresh();

                    DoubleClickInfoTrigger infoTrigger = consumableSlots[i].GetComponent<DoubleClickInfoTrigger>();
                    if (infoTrigger != null)
                    {
                        infoTrigger.Clear();
                        infoTrigger.enabled = false;
                    }
                }
                else
                {
                    ConsumableButtonUI consumableBtn = consumableSlots[i].GetComponent<ConsumableButtonUI>();
                    if (consumableBtn != null)
                    {
                        consumableBtn.turnManager = null;
                        consumableBtn.enabled = false;
                    }

                    // Mimo súboja (Shop, Meadow, Chest): dvojklik na consumable ukáže popis v hráčovej bubline
                    DoubleClickInfoTrigger infoTrigger = consumableSlots[i].GetComponent<DoubleClickInfoTrigger>();
                    if (infoTrigger == null) infoTrigger = consumableSlots[i].AddComponent<DoubleClickInfoTrigger>();
                    infoTrigger.enabled = true;
                    infoTrigger.ignoreClicksOnButtons = false;
                    infoTrigger.SetItem(potion);
                }
            }
            else 
            {
                DoubleClickInfoTrigger infoTrigger = consumableSlots[i].GetComponent<DoubleClickInfoTrigger>();
                if (infoTrigger != null)
                {
                    infoTrigger.Clear();
                    infoTrigger.enabled = false;
                }
                consumableSlots[i].SetActive(false); 
            }
        }
    }

    // Všetky sloty relikvií v poradí zľava doprava: deti objektu "Relics" (rodič slotov z Inspectora),
    // takže stačí pridať ďalší RelicsSlot do Hierarchy a netreba ho priraďovať ručne
    private GameObject[] GetRelicSlots()
    {
        Transform parent = null;
        if (relicSlots != null)
        {
            foreach (GameObject s in relicSlots)
            {
                if (s != null) { parent = s.transform.parent; break; }
            }
        }
        if (parent == null) return relicSlots ?? new GameObject[0];

        var children = new List<GameObject>();
        foreach (Transform child in parent) children.Add(child.gameObject);
        return children.ToArray();
    }

    // Prázdny slot ostane zapnutý (Layout Group ho nechá na svojom mieste), len je neviditeľný a neklikateľný
    private static void SetRelicSlotVisible(GameObject slot, bool visible)
    {
        if (!slot.activeSelf) slot.SetActive(true);
        CanvasGroup group = slot.GetComponent<CanvasGroup>();
        if (group == null) group = slot.AddComponent<CanvasGroup>();
        group.alpha = visible ? 1f : 0f;
        group.blocksRaycasts = visible;
        group.interactable = visible;
    }

    private void UpdateRelicSlots()
    {
        if (PlayerStats.Instance == null) return;
        GameObject[] slots = GetRelicSlots();
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == null) continue;

            if (i < PlayerStats.Instance.relics.Count)
            {
                SetRelicSlotVisible(slots[i], true);
                Image slotImage = slots[i].GetComponent<Image>();
                ItemData relic = PlayerStats.Instance.relics[i];
                
                if (slotImage != null)
                {
                    slotImage.raycastTarget = true;
                    if (relic != null && relic.icon != null)
                    {
                        slotImage.sprite = relic.icon;
                        slotImage.preserveAspect = true;
                    }
                }

                // Dvojklik na relikviu zobrazí jej popis v hráčovej bubline (v každej scéne)
                DoubleClickInfoTrigger infoTrigger = slots[i].GetComponent<DoubleClickInfoTrigger>();
                if (infoTrigger == null) infoTrigger = slots[i].AddComponent<DoubleClickInfoTrigger>();
                infoTrigger.enabled = true;
                infoTrigger.ignoreClicksOnButtons = false;
                infoTrigger.SetItem(relic);
            }
            else
            {
                DoubleClickInfoTrigger infoTrigger = slots[i].GetComponent<DoubleClickInfoTrigger>();
                if (infoTrigger != null)
                {
                    infoTrigger.Clear();
                    infoTrigger.enabled = false;
                }
                SetRelicSlotVisible(slots[i], false);
            }
        }

        UpdateStaminaSlots();
    }

    private void UpdateStaminaSlots()
    {
        ResolveCombatReferences();

        if (turnManager != null)
        {
            turnManager.UpdateStaminaUI();
            return;
        }

        if (staminaContainer == null)
        {
            staminaContainer = TurnManager.FindStaminaContainer(transform);
        }

        if (staminaGridSlotPrefab == null && playerHealthGrid != null && playerHealthGrid.GridSlotPrefab != null)
        {
            staminaGridSlotPrefab = playerHealthGrid.GridSlotPrefab;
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

        int maxStamina = 5;
        if (PlayerStats.Instance != null)
        {
            maxStamina = PlayerStats.Instance.GetEffectiveMaxStamina();
        }

        TurnManager.PopulateStaminaContainer(staminaContainer, staminaGridSlotPrefab, slotStaminaPrefab, maxStamina, maxStamina);
    }
}
