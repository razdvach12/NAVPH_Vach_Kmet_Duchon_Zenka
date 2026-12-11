using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

// Druh prechodu medzi scénami (ako v PowerPointe)
public enum LoadingTransition
{
    Fade, // obrazovka plynulo stmavne a potom sa rozjasní
    Wipe  // čierny pás s mäkkým okrajom prejde zľava doprava, potom pokračuje ďalej a odkryje novú scénu
}

public class LoadingScene : MonoBehaviour
{
    public static LoadingScene Instance;
    public GameObject loadingScreen;
    public Slider ProgressBar;

    [Header("Nastavenie scény")]
    [Tooltip("Index scény (Build Index), ktorá sa má načítať.")]
    public int targetSceneID;

    public RectTransform loadingSpinner;
    public float baseSpinSpeed = 300f;

    [Header("Nastavenia nepravidelného otáčania")]
    public float wobbleAmount = 200f;
    public float wobbleFrequency = 3f;

    [Header("Prechod medzi scénami")]
    [Tooltip("Fade = plynulé stmavnutie, Wipe = čierny pás s mäkkým okrajom prejde cez obrazovku")]
    public LoadingTransition transitionStyle = LoadingTransition.Wipe;
    [Tooltip("Farba prechodu")]
    public Color transitionColor = Color.black;
    [Tooltip("Ako dlho (v sekundách) trvá zakrytie obrazovky pred načítaním scény.")]
    public float fadeInDuration = 0.5f;
    [Tooltip("Ako dlho (v sekundách) trvá odkrytie novej scény po jej načítaní.")]
    public float fadeOutDuration = 0.6f;
    [Tooltip("Ako dlho (v sekundách) sa spinner plynulo objaví / zmizne")]
    public float contentFadeDuration = 0.25f;
    [Tooltip("Najkratší čas (v sekundách), počas ktorého je loading obrazovka zobrazená")]
    public float minimumLoadTime = 0.8f;
    [Tooltip("Šírka mäkkého okraja pri Wipe (časť šírky obrazovky)")]
    [Range(0.05f, 0.6f)]
    public float wipeSoftness = 0.25f;

    private RectTransform canvasRect;
    private Image overlay;            // prechod (Fade / Wipe)
    private CanvasGroup contentGroup; // spinner a ostatný obsah loadingu
    private static Sprite wipeSprite;
    private static float wipeSpriteSoftness = -1f;
    private bool visualsReady;
    private bool isLoading;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            if (loadingScreen != null) loadingScreen.SetActive(false);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(this.gameObject);

        if (ProgressBar != null)
        {
            ProgressBar.gameObject.SetActive(false);
        }

        SetupVisuals();

        SceneManager.sceneLoaded -= OnAnySceneLoaded;
        SceneManager.sceneLoaded += OnAnySceneLoaded;
        DisableCanvasHidingOnSceneButtons(); // aktuálna scéna je už načítaná
    }

    private void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnAnySceneLoaded;
    }

    private static void OnAnySceneLoaded(Scene scene, LoadSceneMode mode) => DisableCanvasHidingOnSceneButtons();

    // Metódy, ktoré z tlačidla spúšťajú prechod na inú scénu
    private static readonly HashSet<string> SceneChangeMethods = new HashSet<string>
    {
        "SwitchToScene", "SwitchToTargetScene", "OnClickStartButton", "OnClickBackToMenuButton",
        "OnClickPlay", "OnClickShop", "OnClickExitShop", "OnClickReturnToMap", "OnClickMenu",
        "OnClickTreasureScene", "OnClickMeadowScene", "OnClickNormalEncounter",
        "OnClickChallengingEncounter", "OnClickRoomEncounter", "OpenTutorial", "ChangeScene"
    };

    // Niektoré tlačidlá majú v OnClick okrem prechodu na scénu aj SetActive(false) na celom Canvase
    // (pozostatok zo starého okamžitého loadingu). Canvas by zmizol hneď po kliknutí a počas prechodu
    // by bolo vidno prázdne (modré) pozadie kamery - takéto SetActive volania preto vypneme.
    private static void DisableCanvasHidingOnSceneButtons()
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            var onClick = button.onClick;
            int count = onClick.GetPersistentEventCount();

            bool changesScene = false;
            for (int i = 0; i < count; i++)
            {
                if (SceneChangeMethods.Contains(onClick.GetPersistentMethodName(i))) { changesScene = true; break; }
            }
            if (!changesScene) continue;

            for (int i = 0; i < count; i++)
            {
                if (onClick.GetPersistentMethodName(i) != "SetActive") continue;
                // target != null - cieľ mohol byť zničený (napr. objekt z predošlej scény)
                if (onClick.GetPersistentTarget(i) is GameObject target && target != null && target.GetComponent<Canvas>() != null)
                {
                    onClick.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.Off);
                }
            }
        }
    }

    private void Update()
    {
        if (loadingScreen != null && loadingScreen.activeSelf && loadingSpinner != null)
        {
            float currentSpeed = baseSpinSpeed + Mathf.Sin(Time.unscaledTime * wobbleFrequency) * wobbleAmount;

            loadingSpinner.Rotate(0f, 0f, -currentSpeed * Time.unscaledDeltaTime);
        }
    }

    // Či práve prebieha načítanie scény (počas neho sa ďalšie volania ignorujú)
    public static bool IsBusy => Instance != null && Instance.isLoading;

    // Načíta scénu cez loading obrazovku. Ak LoadingScene v hre nie je (scéna spustená priamo
    // v editore), načíta ju priamo bez loadingu - aby hra nespadla na NullReference.
    public static void Load(int buildIndex)
    {
        Load(buildIndex, false);
    }

    // keepMusic = true: počas loadingu nehrá loading hudba, aktuálna hudba pokračuje (napr. hudba mapy po výhre)
    public static void Load(int buildIndex, bool keepMusic)
    {
        if (Instance != null) Instance.SwitchToScene(buildIndex, !keepMusic);
        else SceneManager.LoadScene(buildIndex);
    }

    // Načítanie s iným prechodom iba pre tento jeden prechod (napr. Fade zo StoryTimeScene), nastavenie v Inspectore sa nemení.
    // extraCoverSeconds / extraRevealSeconds = o koľko dlhšie má trvať zakrytie starej / odkrytie novej scény
    public static void Load(int buildIndex, LoadingTransition transition, float extraCoverSeconds = 0f, float extraRevealSeconds = 0f)
    {
        if (Instance == null)
        {
            SceneManager.LoadScene(buildIndex);
            return;
        }
        if (Instance.isLoading) return;

        Instance.transitionOverride = transition;
        Instance.extraCoverSeconds = Mathf.Max(0f, extraCoverSeconds);
        Instance.extraRevealSeconds = Mathf.Max(0f, extraRevealSeconds);
        Instance.SwitchToScene(buildIndex, true);
    }

    private LoadingTransition? transitionOverride;
    private float extraCoverSeconds;
    private float extraRevealSeconds;
    private LoadingTransition ActiveTransition => transitionOverride ?? transitionStyle;

    // Načíta scénu podľa mena (napr. z On Click tlačidla) - tiež cez loading obrazovku
    public static void Load(string sceneName)
    {
        int index = GetBuildIndex(sceneName);
        if (index < 0)
        {
            Debug.LogError($"LoadingScene: scéna '{sceneName}' nie je v Build Settings.");
            return;
        }
        Load(index);
    }

    // Build index podľa mena scény (alebo cesty) z Build Settings, -1 = nenájdená
    public static int GetBuildIndex(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return -1;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (path == sceneName
                || string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), sceneName, System.StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    public void SwitchToTargetScene()
    {
        SwitchToScene(targetSceneID);
    }

    // Volá sa aj z On Click tlačidiel v scénach - signatúra (int) musí ostať
    public void SwitchToScene(int id)
    {
        SwitchToScene(id, true);
    }

    private void SwitchToScene(int id, bool playLoadingMusic)
    {
        if (Instance != null && Instance != this)
        {
            Instance.SwitchToScene(id, playLoadingMusic);
            return;
        }

        if (isLoading)
        {
            return;
        }

        isLoading = true;
        SetupVisuals();

        if (ProgressBar != null)
        {
            ProgressBar.value = 0;
            ProgressBar.gameObject.SetActive(false);
        }

        // Štart: obrazovka ešte nie je zakrytá, spinner neviditeľný
        SetContentAlpha(0f);
        SetOverlayIn(0f);
        if (loadingScreen != null) loadingScreen.SetActive(true);

        StartCoroutine(SwitchToSceneAsyc(id, playLoadingMusic));
    }

    // ---------------------------------------------------------------------
    // Príprava vizuálov (raz): Canvas navrch, prechodový overlay a skupina pre spinner
    // ---------------------------------------------------------------------
    private void SetupVisuals()
    {
        if (visualsReady || loadingScreen == null) return;

        Canvas canvas = loadingScreen.GetComponentInChildren<Canvas>(true);
        if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
        if (canvas == null) return;

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;
        canvasRect = canvas.transform as RectTransform;

        // Starý čierny SpriteRenderer (bg_black) sa v Overlay canvase nekreslí správne - pozadie kreslí overlay
        foreach (SpriteRenderer sr in canvas.GetComponentsInChildren<SpriteRenderer>(true))
        {
            sr.enabled = false;
        }

        // 1) Obsah loadingu (spinner, texty...) presunieme do jednej skupiny, aby sa dal plynulo zobraziť / skryť
        GameObject contentObj = new GameObject("LoadingContent", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        RectTransform contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.SetParent(canvasRect, false);
        Stretch(contentRect);

        var children = new List<Transform>();
        foreach (Transform child in canvasRect)
        {
            if (child != contentRect) children.Add(child);
        }
        // worldPositionStays = false: LoadingContent má presne rozmer canvasu, takže anchory a pozície
        // detí ostanú rovnaké (canvas je teraz ešte vypnutý a jeho svetové súradnice by neboli správne)
        foreach (Transform child in children)
        {
            child.SetParent(contentRect, false);
        }

        // Neviditeľná plocha cez celú obrazovku - blokuje kliky počas celého prechodu
        Image blocker = contentObj.GetComponent<Image>();
        blocker.color = new Color(0f, 0f, 0f, 0f);
        blocker.raycastTarget = true;

        contentGroup = contentObj.GetComponent<CanvasGroup>();
        contentGroup.interactable = false;
        contentGroup.blocksRaycasts = true;

        // 2) Overlay prechodu - vykreslí sa pod obsahom (prvý súrodenec)
        GameObject overlayObj = new GameObject("LoadingTransition", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform overlayRect = overlayObj.GetComponent<RectTransform>();
        overlayRect.SetParent(canvasRect, false);
        overlayRect.SetAsFirstSibling();
        overlay = overlayObj.GetComponent<Image>();
        overlay.raycastTarget = false;

        visualsReady = true;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    private void SetContentAlpha(float alpha)
    {
        if (contentGroup != null) contentGroup.alpha = alpha;
    }

    // ---------------------------------------------------------------------
    // Prechod: p = 0 → obrazovka voľná, p = 1 → obrazovka úplne zakrytá
    // ---------------------------------------------------------------------
    private void SetOverlayIn(float p)
    {
        if (overlay == null) return;

        if (ActiveTransition == LoadingTransition.Fade)
        {
            PrepareFade();
            Color c = transitionColor;
            c.a = transitionColor.a * p;
            overlay.color = c;
        }
        else
        {
            // Pás prichádza zľava: z úplne mimo obrazovky až po úplné zakrytie
            PrepareWipe(out float soft, out float panel);
            overlay.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-panel, -soft, p), 0f);
        }
    }

    // q = 0 → obrazovka ešte zakrytá, q = 1 → nová scéna úplne odkrytá
    private void SetOverlayOut(float q)
    {
        if (overlay == null) return;

        if (ActiveTransition == LoadingTransition.Fade)
        {
            PrepareFade();
            Color c = transitionColor;
            c.a = transitionColor.a * (1f - q);
            overlay.color = c;
        }
        else
        {
            // Pás pokračuje doprava a za sebou odkrýva novú scénu
            float w = PrepareWipe(out float soft, out _);
            overlay.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-soft, w, q), 0f);
        }
    }

    private void PrepareFade()
    {
        RectTransform rt = overlay.rectTransform;
        if (rt.anchorMax != Vector2.one || rt.anchorMin != Vector2.zero) Stretch(rt);
        overlay.sprite = null;
        overlay.type = Image.Type.Simple;
    }

    // Pás širší ako obrazovka s mäkkým okrajom na oboch stranách. Vráti šírku obrazovky.
    private float PrepareWipe(out float soft, out float panel)
    {
        float w = canvasRect != null ? canvasRect.rect.width : 0f;
        if (w <= 1f) w = Screen.width; // canvas ešte nemá spočítaný rozmer (bol vypnutý)
        soft = w * wipeSoftness;
        panel = w + 2f * soft;

        RectTransform rt = overlay.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(panel, 0f);
        rt.localScale = Vector3.one;

        overlay.sprite = GetWipeSprite(soft / panel);
        overlay.type = Image.Type.Simple;
        overlay.color = transitionColor;
        return w;
    }

    // Vodorovný gradient: mäkký nábeh, plná farba, mäkký dobeh (vygeneruje sa raz)
    private static Sprite GetWipeSprite(float softFraction)
    {
        if (wipeSprite != null && Mathf.Approximately(wipeSpriteSoftness, softFraction)) return wipeSprite;

        const int width = 512;
        Texture2D tex = new Texture2D(width, 1, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        for (int x = 0; x < width; x++)
        {
            float u = (x + 0.5f) / width;
            float edge = Mathf.Min(u, 1f - u) / Mathf.Max(0.0001f, softFraction);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge));
            tex.SetPixel(x, 0, new Color(1f, 1f, 1f, a));
        }
        tex.Apply();

        wipeSprite = Sprite.Create(tex, new Rect(0, 0, width, 1), new Vector2(0.5f, 0.5f));
        wipeSprite.name = "LoadingWipe";
        wipeSpriteSoftness = softFraction;
        return wipeSprite;
    }

    // Plynulá krivka - pomalý rozbeh aj dobeh (easeInOutCubic)
    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
    }

    private IEnumerator Animate(float duration, System.Action<float> apply)
    {
        if (duration <= 0f)
        {
            apply(1f);
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            // unscaledDeltaTime - prechod funguje aj keď je hra pauznutá (Time.timeScale = 0)
            t += Time.unscaledDeltaTime;
            apply(Ease(t / duration));
            yield return null;
        }
        apply(1f);
    }

    IEnumerator SwitchToSceneAsyc(int id, bool playLoadingMusic)
    {
        // 1) Zakrytie obrazovky (Fade / Wipe), potom sa jemne objaví spinner
        yield return Animate(fadeInDuration + extraCoverSeconds, SetOverlayIn);
        yield return Animate(contentFadeDuration, SetContentAlpha);

        if (playLoadingMusic && MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("LoadingBackground");
        }

        // 2) Načítanie scény na pozadí
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(id);
        asyncLoad.allowSceneActivation = false;

        float elapsedTime = 0f;

        while (asyncLoad.progress < 0.9f || elapsedTime < minimumLoadTime)
        {
            elapsedTime += Time.unscaledDeltaTime;
            float timeProgress = minimumLoadTime > 0f ? elapsedTime / minimumLoadTime : 1f;
            if (ProgressBar != null)
            {
                ProgressBar.value = Mathf.Min(timeProgress, asyncLoad.progress / 0.9f);
            }

            yield return null;
        }

        if (ProgressBar != null)
        {
            ProgressBar.value = 1f;
        }
        yield return new WaitForSecondsRealtime(0.2f);

        // Počas čakania na aktiváciu necháme Unity nahrávať textúry do GPU rýchlejšie
        int originalUploadTimeSlice = QualitySettings.asyncUploadTimeSlice;
        QualitySettings.asyncUploadTimeSlice = Mathf.Max(originalUploadTimeSlice, 8);

        asyncLoad.allowSceneActivation = true;

        // Počkáme, kým sa nová scéna naozaj aktivuje
        while (!asyncLoad.isDone)
        {
            yield return null;
        }

        // 3) Počkáme, kým sa v novej scéne naozaj všetko načíta a vykreslí
        yield return WaitUntilSceneReady();

        QualitySettings.asyncUploadTimeSlice = originalUploadTimeSlice;

        // 4) Spinner zmizne a nová scéna sa odkryje (Fade / Wipe)
        yield return Animate(contentFadeDuration, a => SetContentAlpha(1f - a));
        yield return Animate(fadeOutDuration + extraRevealSeconds, SetOverlayOut);

        if (loadingScreen != null) loadingScreen.SetActive(false);
        transitionOverride = null;
        extraCoverSeconds = 0f;
        extraRevealSeconds = 0f;
        isLoading = false;
    }

    [Header("Čakanie na pripravenosť novej scény")]
    [Tooltip("Minimálny počet snímok po aktivácii scény (Start, coroutiny s 'yield return null', layouty).")]
    public int minFramesAfterLoad = 5;
    [Tooltip("Koľko snímok za sebou musí bežať plynulo, aby sa scéna považovala za načítanú.")]
    public int stableFramesRequired = 5;
    [Tooltip("Snímka je 'plynulá', ak trvá kratšie ako toto (sekundy). 0.05 = 20 FPS.")]
    public float stableFrameTime = 0.05f;
    [Tooltip("Bezpečnostný limit - po tomto čase (sekundy) loading zmizne vždy, aj keby scéna stále sekala.")]
    public float maxWaitAfterLoad = 4f;

    // Objekty v scéne, ktoré si vyžiadali, aby loading obrazovka ešte počkala (viď HoldScreen)
    private static readonly HashSet<Object> holders = new HashSet<Object>();

    // Ak scéna niečo načítava dlhšie (napr. vlastná coroutina), môže v Awake/Start zavolať
    // LoadingScene.HoldScreen(this) a po dokončení LoadingScene.ReleaseScreen(this).
    // Loading obrazovka dovtedy nezmizne (max. však maxWaitAfterLoad sekúnd).
    public static void HoldScreen(Object owner)
    {
        if (owner != null) holders.Add(owner);
    }

    public static void ReleaseScreen(Object owner)
    {
        holders.Remove(owner);
    }

    private static bool AnyHolderActive()
    {
        holders.RemoveWhere(h => h == null); // zničené objekty už nedržia
        return holders.Count > 0;
    }

    private IEnumerator WaitUntilSceneReady()
    {
        float waited = 0f;
        int frames = 0;
        int stableFrames = 0;

        while (waited < maxWaitAfterLoad)
        {
            yield return null;

            float dt = Time.unscaledDeltaTime;
            waited += dt;
            frames++;

            // Kým sa ešte nahrávajú textúry/shadery alebo sa niečo inicializuje, snímky sekajú.
            // Až keď beží niekoľko snímok za sebou plynulo, je scéna naozaj pripravená.
            stableFrames = dt <= stableFrameTime ? stableFrames + 1 : 0;

            if (frames >= minFramesAfterLoad && stableFrames >= stableFramesRequired && !AnyHolderActive())
            {
                break;
            }
        }

        holders.Clear();
        Canvas.ForceUpdateCanvases();
        yield return new WaitForEndOfFrame();
    }
}
