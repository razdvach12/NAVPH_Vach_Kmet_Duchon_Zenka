using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Populates and controls the end-of-run summary screen (<c>FinalScene</c>) shown after defeating the boss or dying.
/// On death, optionally displays <c>FirstInteractionMessage</c> before transitioning to <c>AllStatsSummary</c>;
/// on victory (or after confirming <see cref="DefeatPopupUI"/>), opens <c>AllStatsSummary</c> directly.
/// Automatically attaches itself when <c>FinalScene</c> loads if not already placed in the scene.
/// </summary>
public class RunSummaryUI : MonoBehaviour
{
    // Set by TurnManager before loading FinalScene (true = boss defeated, false = player died).
    public static bool LastRunWon;

    // Set by TurnManager when the player already acknowledged death in DefeatCanvas, skipping FirstInteractionMessage.
    public static bool SkipDeathMessage;

    [Tooltip("Úvodná stránka po smrti (FirstInteractionMessage). Prázdne = nájde sa podľa mena")]
    [SerializeField] private GameObject firstPage;

    [Tooltip("Stránka so štatistikami (AllStatsSummary). Prázdne = nájde sa podľa mena")]
    [SerializeField] private GameObject statsPage;

    [Tooltip("Sloty relikvií (Image). Prázdne = nájdu sa objekty s 'Relic' v mene pod AllStatsSummary; ak žiadne nie sú, vytvoria sa vpravo hore")]
    [SerializeField] private List<Image> relicSlots = new List<Image>();

    [Header("Automaticky vytvorené sloty relikvií (ak v scéne žiadne nie sú)")]
    [SerializeField] private int autoRelicSlotCount = 8;
    [SerializeField] private float autoRelicSlotSize = 77f;
    [SerializeField] private float autoRelicSlotSpacing = 24f;
    [SerializeField] private Vector2 autoRelicMargin = new Vector2(28f, 24f);

    [Header("Veľkosť ikon zbraní a relikvií")]
    [Tooltip("Koľko zo slotu ikona zaberie (1 = celý slot). Ikona sa zväčší na veľkosť slotu so zachovaným pomerom strán - nie je roztiahnutá")]
    [Range(0.2f, 1.5f)] [SerializeField] private float iconFill = 1f;

    // Original scene sizes of icon slots so fitted icons always scale relative to the slot rather than a prior icon.
    private readonly Dictionary<Image, Vector2> slotSizes = new Dictionary<Image, Vector2>();

    [Tooltip("HP grid v náhľade bol navrhnutý pre 4x4 - väčší grid sa zmenší, aby sa zmestil")]
    [SerializeField] private int designedGridSize = 4;

    private bool filled;

    // --- AUTOMATIC ATTACHMENT IN FinalScene ---

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.buildIndex != SceneIds.Final && scene.name != "FinalScene") return;
        if (FindAnyObjectByType<RunSummaryUI>(FindObjectsInactive.Include) != null) return;

        GameObject stats = FindSceneObject("AllStatsSummary");
        if (stats == null)
        {
            Debug.LogWarning("RunSummaryUI: vo FinalScene chýba objekt AllStatsSummary.");
            return;
        }

        // Attach to an always-active parent (such as the Canvas) so Awake/Start are guaranteed to run.
        Transform host = stats.transform.parent != null ? stats.transform.parent : stats.transform;
        host.gameObject.AddComponent<RunSummaryUI>();
    }

    // --- LIFECYCLE & NAVIGATION ---

    private void Awake()
    {
        // Awake runs even on disabled components; ensure a disabled RunSummaryUI (e.g., in ThanksScene) stays inert.
        if (!enabled) return;

        // Restrict execution strictly to FinalScene.
        Scene scene = gameObject.scene;
        if (scene.buildIndex != SceneIds.Final && scene.name != "FinalScene")
        {
            enabled = false;
            return;
        }

        if (statsPage == null) statsPage = FindSceneObject("AllStatsSummary");
        if (firstPage == null) firstPage = FindSceneObject("FirstInteractionMessage");

        if (statsPage == null)
        {
            Debug.LogWarning("RunSummaryUI: nie je priradená stránka so štatistikami (AllStatsSummary).");
            enabled = false;
            return;
        }

        HookButton(FindChild(firstPage != null ? firstPage.transform : null, "ProceedToStatsButton"), ShowStats);
        HookButton(FindChild(statsPage.transform, "BackToMenuButton"), BackToMenu);

        bool skipDeathMessage = SkipDeathMessage;
        SkipDeathMessage = false;

        if (LastRunWon || firstPage == null || skipDeathMessage)
        {
            // Victory or death already announced via DefeatCanvas — open the stats summary immediately.
            ShowStats();
        }
        else
        {
            // Death without prior popup — show "YOU HAVE DIED" first and wait for PROCEED.
            statsPage.SetActive(false);
            firstPage.SetActive(true);
        }
    }

    /// <summary>
    /// Switches to the <c>AllStatsSummary</c> page and populates all run statistics and loadout visuals.
    /// </summary>
    public void ShowStats()
    {
        if (firstPage != null) firstPage.SetActive(false);
        statsPage.SetActive(true);
        FillStats();
    }

    /// <summary>
    /// Clears active map state and transitions to <c>ThanksScene</c> (which then returns to the main menu).
    /// </summary>
    public void BackToMenu()
    {
        if (LoadingScene.IsBusy) return;
        LastRunWon = false;
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.Thanks);
    }

    // Disables placeholder persistent SetActive listeners from the scene prefab and binds our runtime callback instead.
    private static void HookButton(Transform buttonRoot, UnityAction action)
    {
        if (buttonRoot == null) return;
        Button button = buttonRoot.GetComponentInChildren<Button>(true);
        if (button == null) return;

        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            if (button.onClick.GetPersistentMethodName(i) == "SetActive")
            {
                button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
            }
        }
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private void FillStats()
    {
        if (filled) return; // Guard against rescaling the health grid more than once.
        filled = true;

        PlayerStats stats = PlayerStats.Instance;

        TMP_Text statsText = FindText("Stats");
        if (statsText != null)
        {
            statsText.text =
                $"Encounters visited:\t{(stats != null ? stats.encountersVisited : 0)}\n" +
                $"Shops visited:\t{(stats != null ? stats.shopsVisited : 0)}\n" +
                $"Meadows used:\t{(stats != null ? stats.meadowsUsed : 0)}\n" +
                $"Unique potions:\t{(stats != null ? stats.UniquePotionsCount : 0)}\n" +
                $"Unique relics:\t{(stats != null ? stats.UniqueRelicsCount : 0)}\n" +
                $"Damage done:\t{(stats != null ? stats.damageDone : 0)}\n" +
                $"Damage taken:\t{(stats != null ? stats.damageTaken : 0)}";
        }

        FillWeapons(stats);
        FillRelics(stats);
        FillAvatar(stats);
        FitHealthGrid(stats);
    }

    // Finds a TMP_Text matching objectName either directly or via its immediate parent object.
    private TMP_Text FindText(string objectName)
    {
        foreach (TMP_Text text in statsPage.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == objectName || (text.transform.parent != null && text.transform.parent.name == objectName)) return text;
        }
        return null;
    }

    // --- WEAPONS: slots Weapon1..N filled row-by-row top-to-bottom, left-to-right ---

    private void FillWeapons(PlayerStats stats)
    {
        List<GridPreset> weapons = stats != null ? stats.unlockedWeapons : new List<GridPreset>();

        var slots = new List<Image>();
        foreach (Transform t in statsPage.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("Weapon") || !int.TryParse(t.name.Substring("Weapon".Length), out _)) continue;
            Image image = t.GetComponent<Image>();
            if (image != null) slots.Add(image);
        }

        slots.Sort((a, b) =>
        {
            Vector3 pa = a.rectTransform.position;
            Vector3 pb = b.rectTransform.position;
            float rowTolerance = Mathf.Max(a.rectTransform.rect.height, 1f) * Mathf.Abs(a.rectTransform.lossyScale.y) * 0.5f;
            if (Mathf.Abs(pa.y - pb.y) > rowTolerance) return pb.y.CompareTo(pa.y); // Higher row first.
            return pa.x.CompareTo(pb.x); // Left-to-right within the same row.
        });

        int next = 0;
        foreach (GridPreset weapon in weapons)
        {
            if (weapon == null || weapon.weaponIcon == null) continue;
            if (next >= slots.Count)
            {
                Debug.LogWarning("RunSummaryUI: hráč má viac zbraní, ako je slotov Weapon vo FinalScene.");
                break;
            }
            SetSlot(slots[next++], weapon.weaponIcon);
        }
        for (int i = next; i < slots.Count; i++) SetSlot(slots[i], null);
    }

    // --- RELICS: filled right-to-left (first relic placed in the rightmost slot) ---

    private void FillRelics(PlayerStats stats)
    {
        List<ItemData> relics = stats != null ? stats.relics : new List<ItemData>();

        List<Image> slots = GetRelicSlots();
        slots.Sort((a, b) =>
        {
            Vector3 pa = a.rectTransform.position;
            Vector3 pb = b.rectTransform.position;
            float rowTolerance = Mathf.Max(a.rectTransform.rect.height, 1f) * Mathf.Abs(a.rectTransform.lossyScale.y) * 0.5f;
            if (Mathf.Abs(pa.y - pb.y) > rowTolerance) return pb.y.CompareTo(pa.y);
            return pb.x.CompareTo(pa.x); // Right-to-left.
        });

        int next = 0;
        foreach (ItemData relic in relics)
        {
            if (relic == null || relic.icon == null) continue;
            if (next >= slots.Count)
            {
                Debug.LogWarning("RunSummaryUI: hráč má viac relikvií, ako je slotov vo FinalScene.");
                break;
            }
            SetSlot(slots[next++], relic.icon);
        }
        for (int i = next; i < slots.Count; i++) SetSlot(slots[i], null);
    }

    private List<Image> GetRelicSlots()
    {
        var result = new List<Image>();
        foreach (Image img in relicSlots)
        {
            if (img != null) result.Add(img);
        }
        if (result.Count > 0) return result;

        foreach (Image img in statsPage.GetComponentsInChildren<Image>(true))
        {
            if (img.name.IndexOf("Relic", System.StringComparison.OrdinalIgnoreCase) >= 0
                && img.GetComponent<TMP_Text>() == null)
            {
                result.Add(img);
            }
        }
        if (result.Count > 0) return result;

        return CreateRelicSlots();
    }

    // Dynamically builds a top-right row of relic slots matching the weapon slot visual style if none exist in the scene.
    private List<Image> CreateRelicSlots()
    {
        var result = new List<Image>();

        Image template = null;
        foreach (Transform t in statsPage.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.StartsWith("Weapon") && int.TryParse(t.name.Substring("Weapon".Length), out _))
            {
                template = t.GetComponent<Image>();
                if (template != null) break;
            }
        }

        GameObject container = new GameObject("RelicsSection", typeof(RectTransform));
        RectTransform crt = (RectTransform)container.transform;
        crt.SetParent(statsPage.transform, false);
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-autoRelicMargin.x, -autoRelicMargin.y);
        crt.sizeDelta = Vector2.zero;

        for (int i = 0; i < autoRelicSlotCount; i++)
        {
            Image img;
            if (template != null)
            {
                img = Instantiate(template, crt);
                img.gameObject.SetActive(true);
            }
            else
            {
                img = new GameObject("Image", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                img.transform.SetParent(crt, false);
            }
            img.name = "RelicSlot" + (i + 1);

            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.localScale = Vector3.one;
            rt.sizeDelta = new Vector2(autoRelicSlotSize, autoRelicSlotSize);
            rt.anchoredPosition = new Vector2(-i * (autoRelicSlotSize + autoRelicSlotSpacing), 0f);
            result.Add(img);
        }
        return result;
    }

    // Displays an aspect-preserved icon in a populated slot, or hides an unused slot via CanvasGroup without shifting layout.
    private void SetSlot(Image slot, Sprite icon)
    {
        if (!slot.gameObject.activeSelf) slot.gameObject.SetActive(true);

        CanvasGroup group = slot.GetComponent<CanvasGroup>();
        if (group == null) group = slot.gameObject.AddComponent<CanvasGroup>();

        bool visible = icon != null;
        group.alpha = visible ? 1f : 0f;
        group.blocksRaycasts = visible;
        group.interactable = visible;

        if (visible)
        {
            slot.sprite = icon;
            slot.color = Color.white;
            slot.enabled = true;

            // Scale pixel-art icons to fill the slot while preserving aspect ratio.
            if (!slotSizes.TryGetValue(slot, out Vector2 size))
            {
                size = slot.rectTransform.sizeDelta;
                slotSizes[slot] = size;
            }
            slot.rectTransform.sizeDelta = size * iconFill;
            slot.preserveAspect = true;
        }
    }

    // --- CHARACTER AVATAR: sprite + Animator matching ChoosingCharacterScene ---

    private void FillAvatar(PlayerStats stats)
    {
        Transform avatar = FindChild(statsPage.transform, "PlayerAvatar");
        Image image = avatar != null ? avatar.GetComponent<Image>() : null;
        if (image == null) return;

        // Maintain native sprite pixel size across animation frames while keeping the feet anchored to the pedestal.
        // Attached unconditionally so direct editor play of FinalScene without PlayerStats also renders properly.
        NativeSizeImage nativeSize = avatar.GetComponent<NativeSizeImage>();
        if (nativeSize == null) nativeSize = avatar.gameObject.AddComponent<NativeSizeImage>();

        if (stats == null)
        {
            nativeSize.Apply();
            return;
        }

        CharacterData character = stats.selectedCharacter;
        Sprite sprite = character != null && character.characterSprite != null ? character.characterSprite : stats.playerSprite;
        if (sprite != null) image.sprite = sprite;
        nativeSize.Apply();

        RuntimeAnimatorController controller = character != null ? character.characterAnimator : null;
        Animator animator = avatar.GetComponent<Animator>();
        if (controller != null)
        {
            if (animator == null) animator = avatar.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.enabled = true;
        }
        else if (animator != null && animator.runtimeAnimatorController == null)
        {
            animator.enabled = false;
        }
    }

    // Scales down expanded health grids to fit within the summary frame and displays all cells at Max HP.
    private void FitHealthGrid(PlayerStats stats)
    {
        Transform hpSection = FindChild(statsPage.transform, "HPSection");
        GridManager grid = (hpSection != null ? hpSection : statsPage.transform).GetComponentInChildren<GridManager>(true);
        if (grid == null) return;

        // Display full Max HP rather than remaining HP once GridManager.Start has generated the slots.
        StartCoroutine(ShowMaxHpWhenGenerated(grid));

        if (stats == null || stats.playerHealthPreset == null) return;

        int maxDim = Mathf.Max(stats.playerHealthPreset.width, stats.playerHealthPreset.height);
        if (maxDim > designedGridSize)
        {
            grid.transform.localScale *= (float)designedGridSize / maxDim;
        }
    }

    // Waits one frame for GridManager.Start to build the grid after activating the page, then displays Max HP.
    private System.Collections.IEnumerator ShowMaxHpWhenGenerated(GridManager grid)
    {
        yield return null;
        if (grid != null) grid.ShowAllAtMaxHp();
    }

    // --- HELPERS ---

    private static Transform FindChild(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == childName) return t;
        }
        return null;
    }

    // Finds a GameObject by name in any loaded scene, including inactive objects.
    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName && t.gameObject.scene.IsValid()) return t.gameObject;
        }
        return null;
    }
}
