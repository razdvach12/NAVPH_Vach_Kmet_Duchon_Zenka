using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Súhrn runu (FinalScene) - sem sa dostane hráč po porazení bossa aj po smrti.
//  - Smrť:  najprv FirstInteractionMessage ("YOU HAVE DIED" + PROCEED), po PROCEED stránka AllStatsSummary.
//  - Výhra: rovno AllStatsSummary.
// AllStatsSummary: štatistiky runu, HP grid, zbrane (sloty Weapon1..N, plnia sa po riadkoch zľava doprava),
// relikvie (plnia sa sprava doľava) a animovaná postava, za ktorú hráč hral. Nevyplnené sloty sa skryjú.
// Skript sa do FinalScene pridá sám (netreba ho ručne dávať na objekt), dá sa ale dať aj ručne.
public class RunSummaryUI : MonoBehaviour
{
    // Nastaví TurnManager pred načítaním FinalScene (true = porazený boss, false = smrť)
    public static bool LastRunWon;

    // Nastaví TurnManager, keď hráč po smrti klikol Continue v DefeatCanvas - správa o smrti sa už neukáže, rovno štatistiky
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

    // Pôvodná veľkosť slotu zo scény (aby sa ikona vždy prispôsobila slotu, nie predošlej ikone)
    private readonly Dictionary<Image, Vector2> slotSizes = new Dictionary<Image, Vector2>();

    [Tooltip("HP grid v náhľade bol navrhnutý pre 4x4 - väčší grid sa zmenší, aby sa zmestil")]
    [SerializeField] private int designedGridSize = 4;

    private bool filled;

    // --- AUTOMATICKÉ PRIDANIE DO FinalScene ---

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneHook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!IsFinalScene(scene) && !IsThanksScene(scene)) return;

        // Už je v scéne zapnutý súhrn - netreba pridávať ďalší (vypnutý, napr. v ThanksScene, sa nepočíta)
        foreach (RunSummaryUI existing in FindObjectsByType<RunSummaryUI>(FindObjectsInactive.Include))
        {
            if (existing.enabled && existing.gameObject.activeInHierarchy) return;
        }

        GameObject stats = FindInScene(scene, "AllStatsSummary");
        if (stats == null)
        {
            Debug.LogWarning($"RunSummaryUI: v scéne {scene.name} chýba objekt AllStatsSummary.");
            return;
        }

        // Na objekt, ktorý je vždy zapnutý (Canvas), aby sa Awake/Start určite zavolali
        Transform host = stats.transform.parent != null ? stats.transform.parent : stats.transform;
        host.gameObject.AddComponent<RunSummaryUI>();
    }

    // --- PRIEBEH ---

    private void Awake()
    {
        // Awake sa volá aj na vypnutom komponente - vypnutý RunSummaryUI (napr. v ThanksScene) nesmie nič zobraziť
        if (!enabled) return;

        // Súhrn runu patrí do FinalScene a do ThanksScene (poďakovanie + štatistiky)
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
            // ThanksScene - štatistiky sa ukážu hneď spolu s poďakovaním; tlačidlo do menu má scéna vlastné
            if (statsPage == null)
            {
                Debug.LogWarning("RunSummaryUI: v ThanksScene chýba objekt AllStatsSummary.");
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
            // Výhra (alebo smrť, ktorú už oznámil DefeatCanvas) - rovno súhrn
            ShowStats();
        }
        else
        {
            // Smrť - najprv správa "YOU HAVE DIED", súhrn až po PROCEED
            statsPage.SetActive(false);
            firstPage.SetActive(true);
        }
    }

    // ThanksScene: z AllStatsSummary ostane iba postava na podstavci (PlayerSection) - štatistiky, zbrane
    // a relikvie sa neukážu, aby neprekrývali poďakovanie. Tlačidlo do menu je úplne vpredu.
    private void ShowThanksPage()
    {
        statsPage.SetActive(true);

        Transform statsSection = FindChild(statsPage.transform, "StatsSection");
        if (statsSection != null) statsSection.gameObject.SetActive(false);

        // Tlačidlo, ktoré bolo skopírované do AllStatsSummary, sa skryje - funkčné je to priamo na Canvase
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
                t.SetAsLastSibling(); // posledné dieťa Canvasu = vykreslí sa nad všetkým
            }
        }
    }

    public void ShowStats()
    {
        if (firstPage != null) firstPage.SetActive(false);
        statsPage.SetActive(true);
        FillStats();
    }

    // Tlačidlo MENU - najprv ThanksScene (poďakovanie), odtiaľ sa ide do menu
    public void BackToMenu()
    {
        if (LoadingScene.IsBusy) return;
        LastRunWon = false;
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.ThanksName);
    }

    // Tlačidlá z návrhu majú v OnClick iba prepínanie objektov (SetActive) - vypneme ho a dáme vlastnú akciu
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
        if (filled) return; // Grid sa nesmie zmenšiť dvakrát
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

    // Text v objekte s daným názvom (alebo v jeho deťoch)
    private TMP_Text FindText(string objectName)
    {
        foreach (TMP_Text text in statsPage.GetComponentsInChildren<TMP_Text>(true))
        {
            if (text.name == objectName || (text.transform.parent != null && text.transform.parent.name == objectName)) return text;
        }
        return null;
    }

    // --- ZBRANE: sloty Weapon1..N, plnia sa po riadkoch zhora nadol, v riadku zľava doprava ---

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
            if (Mathf.Abs(pa.y - pb.y) > rowTolerance) return pb.y.CompareTo(pa.y); // vyšší riadok skôr
            return pa.x.CompareTo(pb.x); // v riadku zľava doprava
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

    // --- RELIKVIE: plnia sa sprava doľava (prvá relikvia v slote úplne vpravo) ---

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
            return pb.x.CompareTo(pa.x); // sprava doľava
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

    // V scéne nie sú sloty relikvií - vytvoríme rad štvorčekov vpravo hore (rovnaký vzhľad ako sloty zbraní)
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

    // Vyplnený slot = ikona (prispôsobená slotu bez deformácie); prázdny slot sa skryje (ostáva na mieste, aby sa rozloženie nepohlo)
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

            // Ikona vyplní slot, ale so zachovaným pomerom strán (natívna veľkosť pixel-art ikon je príliš malá)
            if (!slotSizes.TryGetValue(slot, out Vector2 size))
            {
                size = slot.rectTransform.sizeDelta;
                slotSizes[slot] = size;
            }
            slot.rectTransform.sizeDelta = size * iconFill;
            slot.preserveAspect = true;
        }
    }

    // --- POSTAVA: obrázok + rovnaký animator ako v ChoosingCharacterScene ---

    private void FillAvatar(PlayerStats stats)
    {
        Transform avatar = FindChild(statsPage.transform, "PlayerAvatar");
        Image image = avatar != null ? avatar.GetComponent<Image>() : null;
        if (image == null) return;

        // Natívna veľkosť (aj pri každom snímku animácie), nohy ostávajú na podstavci.
        // Nastaví sa vždy - aj keď sa FinalScene spustí priamo v editore bez PlayerStats.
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

    // HP grid sa vygeneruje sám z PlayerStats (GridManager.Start); väčší grid zmenšíme, aby sa zmestil do rámika
    private void FitHealthGrid(PlayerStats stats)
    {
        Transform hpSection = FindChild(statsPage.transform, "HPSection");
        GridManager grid = (hpSection != null ? hpSection : statsPage.transform).GetComponentInChildren<GridManager>(true);
        if (grid == null) return;

        // Súhrn ukazuje max health, nie aktuálne HP - až keď sa grid vygeneruje (GridManager.Start)
        StartCoroutine(ShowMaxHpWhenGenerated(grid));

        if (stats == null || stats.playerHealthPreset == null) return;

        int maxDim = Mathf.Max(stats.playerHealthPreset.width, stats.playerHealthPreset.height);
        if (maxDim > designedGridSize)
        {
            grid.transform.localScale *= (float)designedGridSize / maxDim;
        }
    }

    // Grid sa generuje v GridManager.Start (po zapnutí stránky) - počkáme, kým to prebehne, a potom ukážeme max HP
    private System.Collections.IEnumerator ShowMaxHpWhenGenerated(GridManager grid)
    {
        yield return null;
        if (grid != null) grid.ShowAllAtMaxHp();
    }

    // --- POMOCNÉ ---

    // Podľa mena scény (nie Build Indexu - ten sa pri zmene poradia v Build Settings posunie a trafil by inú scénu).
    // Súbor scény sa volá FInalScene, preto obe varianty.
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

    // Objekt podľa mena (aj vypnutý) priamo v práve načítanej scéne - nezávisí od toho, ktorá scéna je aktívna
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

    // Objekt v aktívnej scéne podľa mena (aj vypnutý)
    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName && t.gameObject.scene.IsValid()) return t.gameObject;
        }
        return null;
    }
}
