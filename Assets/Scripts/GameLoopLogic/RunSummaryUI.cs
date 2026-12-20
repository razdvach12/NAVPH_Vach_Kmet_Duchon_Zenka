using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Run summary (FinalScene) - the player gets here after defeating the boss and after dying.
//  - Death:   first FirstInteractionMessage ("YOU HAVE DIED" + PROCEED), after PROCEED the AllStatsSummary page.
//  - Victory: straight to AllStatsSummary.
// AllStatsSummary: run statistics, HP grid, weapons (slots Weapon1..N, filled row by row from left to right),
// relics (filled from right to left) and the animated character the player played as. Unused slots are hidden.
// The script adds itself to FinalScene (no need to put it on an object by hand), but it can also be added manually.
public class RunSummaryUI : MonoBehaviour
{
    // Set by TurnManager before FinalScene loads (true = boss defeated, false = death)
    public static bool LastRunWon;

    // Set by TurnManager when the player clicked Continue in DefeatCanvas after dying - the death message is skipped, stats are shown right away
    public static bool SkipDeathMessage;

    [Tooltip("Intro page after death (FirstInteractionMessage). Empty = found by name.")]
    [SerializeField] private GameObject firstPage;

    [Tooltip("Statistics page (AllStatsSummary). Empty = found by name.")]
    [SerializeField] private GameObject statsPage;

    [Tooltip("Relic slots (Image). Empty = objects with 'Relic' in their name under AllStatsSummary are used; if there are none, they are created in the top right.")]
    [SerializeField] private List<Image> relicSlots = new List<Image>();

    [Header("Automatically created relic slots (if the scene has none)")]
    [SerializeField] private int autoRelicSlotCount = 8;
    [SerializeField] private float autoRelicSlotSize = 77f;
    [SerializeField] private float autoRelicSlotSpacing = 24f;
    [SerializeField] private Vector2 autoRelicMargin = new Vector2(28f, 24f);

    [Header("Weapon and relic icon size")]
    [Tooltip("How much of the slot the icon takes up (1 = the whole slot). The icon is scaled to the slot size keeping its aspect ratio - it is not stretched.")]
    [Range(0.2f, 1.5f)] [SerializeField] private float iconFill = 1f;

    // Original slot size from the scene (so the icon always fits the slot, not the previous icon)
    private readonly Dictionary<Image, Vector2> slotSizes = new Dictionary<Image, Vector2>();

    [Tooltip("The HP grid preview was designed for 4x4 - a bigger grid is scaled down to fit.")]
    [SerializeField] private int designedGridSize = 4;

    private bool filled;

    // --- AUTOMATIC SETUP IN FinalScene ---

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!IsFinalScene(scene) && !IsThanksScene(scene)) return;

        // A summary is already active in the scene - no need to add another one (an inactive one, e.g. in ThanksScene, doesn't count)
        foreach (RunSummaryUI existing in FindObjectsByType<RunSummaryUI>(FindObjectsInactive.Include))
        {
            if (existing.enabled && existing.gameObject.activeInHierarchy) return;
        }

        GameObject stats = FindInScene(scene, "AllStatsSummary");
        if (stats == null)
        {
            Debug.LogWarning($"RunSummaryUI: the AllStatsSummary object is missing in scene {scene.name}.");
            return;
        }

        // Put on an object that is always active (Canvas), so Awake/Start are sure to be called
        Transform host = stats.transform.parent != null ? stats.transform.parent : stats.transform;
        host.gameObject.AddComponent<RunSummaryUI>();
    }

    // --- FLOW ---

    private void Awake()
    {
        // Awake is called even on a disabled component - a disabled RunSummaryUI (e.g. in ThanksScene) must not show anything
        if (!enabled) return;

        // The run summary belongs to FinalScene and ThanksScene (thanks + stats)
        Scene scene = gameObject.scene;
        bool thanksScene = IsThanksScene(scene);
        if (!IsFinalScene(scene) && !thanksScene)
        {
            enabled = false;
            return;
        }

        if (statsPage == null) statsPage = FindInScene(scene, "AllStatsSummary");

        if (thanksScene)
        {
            // ThanksScene - the stats show right away together with the thanks; the scene has its own menu button
            if (statsPage == null)
            {
                Debug.LogWarning("RunSummaryUI: the AllStatsSummary object is missing in ThanksScene.");
                enabled = false;
                return;
            }
            SkipDeathMessage = false;
            ShowThanksPage();
            return;
        }
        if (firstPage == null) firstPage = FindInScene(scene, "FirstInteractionMessage");

        if (statsPage == null)
        {
            Debug.LogWarning("RunSummaryUI: no statistics page (AllStatsSummary) is assigned.");
            enabled = false;
            return;
        }

        HookButton(FindChild(firstPage != null ? firstPage.transform : null, "ProceedToStatsButton"), ShowStats);
        HookButton(FindChild(statsPage.transform, "BackToMenuButton"), BackToMenu);

        bool skipDeathMessage = SkipDeathMessage;
        SkipDeathMessage = false;

        if (LastRunWon || firstPage == null || skipDeathMessage)
        {
            // Victory (or a death already announced by DefeatCanvas) - straight to the summary
            ShowStats();
        }
        else
        {
            // Death - first the "YOU HAVE DIED" message, the summary only after PROCEED
            statsPage.SetActive(false);
            firstPage.SetActive(true);
        }
    }

    // ThanksScene: only the character on the pedestal (PlayerSection) stays from AllStatsSummary - stats, weapons
    // and relics are not shown so they don't cover the thanks text. The menu button is in front of everything.
    private void ShowThanksPage()
    {
        statsPage.SetActive(true);

        Transform statsSection = FindChild(statsPage.transform, "StatsSection");
        if (statsSection != null) statsSection.gameObject.SetActive(false);

        // The button copied into AllStatsSummary is hidden - the working one is directly on the Canvas
        foreach (Transform t in statsPage.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "BackToMenuButton") t.gameObject.SetActive(false);
        }

        FillAvatar(PlayerStats.Instance);

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "BackToMenuButton" || t.IsChildOf(statsPage.transform)) continue;
                t.SetAsLastSibling(); // last child of the Canvas = drawn above everything
            }
        }
    }

    public void ShowStats()
    {
        if (firstPage != null) firstPage.SetActive(false);
        statsPage.SetActive(true);
        FillStats();
    }

    // MENU button - first ThanksScene (thanks), from there on to the menu
    public void BackToMenu()
    {
        if (LoadingScene.IsBusy) return;
        LastRunWon = false;
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.ThanksName);
    }

    // The buttons from the design only toggle objects in OnClick (SetActive) - we turn that off and add our own action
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
        if (filled) return; // The grid must not be scaled down twice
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

    // Text in the object with the given name (or in its children)
    private TMP_Text FindText(string objectName)
    {
        foreach (TMP_Text text in statsPage.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == objectName || (text.transform.parent != null && text.transform.parent.name == objectName)) return text;
        }
        return null;
    }

    // --- WEAPONS: slots Weapon1..N, filled row by row from top to bottom, left to right within a row ---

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
            if (Mathf.Abs(pa.y - pb.y) > rowTolerance) return pb.y.CompareTo(pa.y); // higher row first
            return pa.x.CompareTo(pb.x); // left to right within a row
        });

        int next = 0;
        foreach (GridPreset weapon in weapons)
        {
            if (weapon == null || weapon.weaponIcon == null) continue;
            if (next >= slots.Count)
            {
                Debug.LogWarning("RunSummaryUI: the player has more weapons than there are Weapon slots in FinalScene.");
                break;
            }
            SetSlot(slots[next++], weapon.weaponIcon);
        }
        for (int i = next; i < slots.Count; i++) SetSlot(slots[i], null);
    }

    // --- RELICS: filled from right to left (the first relic goes in the rightmost slot) ---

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
            return pb.x.CompareTo(pa.x); // right to left
        });

        int next = 0;
        foreach (ItemData relic in relics)
        {
            if (relic == null || relic.icon == null) continue;
            if (next >= slots.Count)
            {
                Debug.LogWarning("RunSummaryUI: the player has more relics than there are slots in FinalScene.");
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

    // The scene has no relic slots - create a row of squares in the top right (same look as the weapon slots)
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

    // Filled slot = icon (fitted to the slot without distortion); an empty slot is hidden (it stays in place so the layout doesn't move)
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

            // The icon fills the slot but keeps its aspect ratio (the native size of pixel-art icons is too small)
            if (!slotSizes.TryGetValue(slot, out Vector2 size))
            {
                size = slot.rectTransform.sizeDelta;
                slotSizes[slot] = size;
            }
            slot.rectTransform.sizeDelta = size * iconFill;
            slot.preserveAspect = true;
        }
    }

    // --- CHARACTER: image + the same animator as in ChoosingCharacterScene ---

    private void FillAvatar(PlayerStats stats)
    {
        Transform avatar = FindChild(statsPage.transform, "PlayerAvatar");
        Image image = avatar != null ? avatar.GetComponent<Image>() : null;
        if (image == null) return;

        // Native size (on every animation frame too), the feet stay on the pedestal.
        // Always applied - even when FinalScene is started directly in the editor without PlayerStats.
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

    // The HP grid generates itself from PlayerStats (GridManager.Start); a bigger grid is scaled down to fit the frame
    private void FitHealthGrid(PlayerStats stats)
    {
        Transform hpSection = FindChild(statsPage.transform, "HPSection");
        GridManager grid = (hpSection != null ? hpSection : statsPage.transform).GetComponentInChildren<GridManager>(true);
        if (grid == null) return;

        // The summary shows max health, not current HP - once the grid has been generated (GridManager.Start)
        StartCoroutine(ShowMaxHpWhenGenerated(grid));

        if (stats == null || stats.playerHealthPreset == null) return;

        int maxDim = Mathf.Max(stats.playerHealthPreset.width, stats.playerHealthPreset.height);
        if (maxDim > designedGridSize)
        {
            grid.transform.localScale *= (float)designedGridSize / maxDim;
        }
    }

    // The grid is generated in GridManager.Start (after the page is turned on) - wait for that, then show max HP
    private System.Collections.IEnumerator ShowMaxHpWhenGenerated(GridManager grid)
    {
        yield return null;
        if (grid != null) grid.ShowAllAtMaxHp();
    }

    // --- HELPERS ---

    // By scene name (not Build Index - that shifts when the order in Build Settings changes and would hit a different scene).
    // The scene file is called FInalScene, hence the case-insensitive check.
    private static bool IsFinalScene(Scene scene) =>
        string.Equals(scene.name, "FinalScene", System.StringComparison.OrdinalIgnoreCase);

    private static bool IsThanksScene(Scene scene) => scene.name == "ThanksScene";

    private static Transform FindChild(Transform root, string childName)
    {
        if (root == null) return null;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == childName) return t;
        }
        return null;
    }

    // Object by name (inactive ones too) directly in the scene that was just loaded - doesn't depend on which scene is active
    private static GameObject FindInScene(Scene scene, string objectName)
    {
        if (!scene.IsValid() || !scene.isLoaded) return FindSceneObject(objectName);

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == objectName) return t.gameObject;
            }
        }
        return null;
    }

    // Object by name in the active scene (inactive ones too)
    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName && t.gameObject.scene.IsValid()) return t.gameObject;
        }
        return null;
    }
}
