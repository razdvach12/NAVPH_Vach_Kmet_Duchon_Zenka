using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>
/// Visual transition style used when covering and revealing scenes during asynchronous loading.
/// </summary>
public enum LoadingTransition
{
    Fade, // Full-screen fade to opaque color and back out.
    Wipe  // Soft-edged horizontal bar sweeping left-to-right across the screen to cover and reveal scenes.
}

/// <summary>
/// Persistent singleton managing asynchronous scene transitions, Fade/Wipe overlays, an animated loading spinner,
/// optional music continuity, and frame-stability gating before revealing newly loaded scenes.
/// </summary>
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
    private Image overlay;            // Transition overlay (Fade or Wipe).
    private CanvasGroup contentGroup; // CanvasGroup controlling the spinner and loading screen content.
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
        DisableCanvasHidingOnSceneButtons(); // Sanitize buttons in the already-loaded initial scene as well.
    }

    private void OnDestroy()
    {
        if (Instance == this) SceneManager.sceneLoaded -= OnAnySceneLoaded;
    }

    private static void OnAnySceneLoaded(Scene scene, LoadSceneMode mode) => DisableCanvasHidingOnSceneButtons();

    // Button callback method names known to trigger scene transitions.
    private static readonly HashSet<string> SceneChangeMethods = new HashSet<string>
    {
        "SwitchToScene", "SwitchToTargetScene", "OnClickStartButton", "OnClickBackToMenuButton",
        "OnClickPlay", "OnClickShop", "OnClickExitShop", "OnClickReturnToMap", "OnClickMenu",
        "OnClickTreasureScene", "OnClickMeadowScene", "OnClickNormalEncounter",
        "OnClickChallengingEncounter", "OnClickRoomEncounter", "OpenTutorial", "ChangeScene"
    };

    // Some legacy scene buttons include a persistent SetActive(false) call on the root Canvas alongside the scene-load call.
    // Disabling that listener prevents the UI from vanishing abruptly and exposing the blank camera background during the transition wipe/fade.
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
                // Guard against destroyed persistent targets left over from a previous scene.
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

    /// <summary>
    /// True while an asynchronous scene transition is currently in progress (subsequent load requests are ignored).
    /// </summary>
    public static bool IsBusy => Instance != null && Instance.isLoading;

    /// <summary>
    /// Loads a scene by Build Index via the loading transition, falling back to <see cref="SceneManager.LoadScene(int)"/>
    /// when <see cref="LoadingScene"/> is absent (e.g., when testing a scene directly in the Editor).
    /// </summary>
    public static void Load(int buildIndex)
    {
        Load(buildIndex, false);
    }

    /// <summary>
    /// Loads a scene by Build Index; when <paramref name="keepMusic"/> is <c>true</c>, the current soundtrack continues uninterrupted instead of switching to loading music.
    /// </summary>
    public static void Load(int buildIndex, bool keepMusic)
    {
        if (Instance != null) Instance.SwitchToScene(buildIndex, !keepMusic);
        else SceneManager.LoadScene(buildIndex);
    }

    /// <summary>
    /// Loads a scene using a one-shot <see cref="LoadingTransition"/> override and optional extra cover/reveal durations without mutating Inspector defaults.
    /// </summary>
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

    /// <summary>
    /// Loads a scene by name (or Build Settings path) through the loading transition.
    /// </summary>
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

    /// <summary>
    /// Resolves a scene name or path to its Build Settings index, returning <c>-1</c> if not found.
    /// </summary>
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

    // Invoked by scene Button OnClick events — signature (int) must remain unchanged.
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

        // Initial state: screen uncovered and spinner hidden.
        SetContentAlpha(0f);
        SetOverlayIn(0f);
        if (loadingScreen != null) loadingScreen.SetActive(true);

        StartCoroutine(SwitchToSceneAsyc(id, playLoadingMusic));
    }

    // --- ONE-TIME VISUAL HIERARCHY SETUP (TOP-MOST OVERLAY CANVAS & CONTENT GROUP) ---
    private void SetupVisuals()
    {
        if (visualsReady || loadingScreen == null) return;

        Canvas canvas = loadingScreen.GetComponentInChildren<Canvas>(true);
        if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
        if (canvas == null) return;

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;
        canvasRect = canvas.transform as RectTransform;

        // Disable legacy SpriteRenderers (e.g., bg_black) which do not render properly inside a ScreenSpaceOverlay Canvas.
        foreach (SpriteRenderer sr in canvas.GetComponentsInChildren<SpriteRenderer>(true))
        {
            sr.enabled = false;
        }

        // 1) Group all loading visuals (spinner, labels) under a single CanvasGroup so they can fade smoothly together.
        GameObject contentObj = new GameObject("LoadingContent", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        RectTransform contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.SetParent(canvasRect, false);
        Stretch(contentRect);

        var children = new List<Transform>();
        foreach (Transform child in canvasRect)
        {
            if (child != contentRect) children.Add(child);
        }
        // Use worldPositionStays = false because LoadingContent matches the Canvas rect exactly, preserving child anchors while the Canvas is still inactive.
        foreach (Transform child in children)
        {
            child.SetParent(contentRect, false);
        }

        // Full-screen transparent raycast target blocking pointer input throughout the transition.
        Image blocker = contentObj.GetComponent<Image>();
        blocker.color = new Color(0f, 0f, 0f, 0f);
        blocker.raycastTarget = true;

        contentGroup = contentObj.GetComponent<CanvasGroup>();
        contentGroup.interactable = false;
        contentGroup.blocksRaycasts = true;

        // 2) Transition overlay rendered underneath LoadingContent (as first sibling).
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

    // --- TRANSITION OVERLAY PROGRESS ---
    // Cover phase: p = 0 -> screen uncovered, p = 1 -> screen fully covered.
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
            // Sweep the soft-edged bar from completely off-screen left to full screen coverage.
            PrepareWipe(out float soft, out float panel);
            overlay.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-panel, -soft, p), 0f);
        }
    }

    // Reveal phase: q = 0 -> screen still covered, q = 1 -> new scene completely revealed.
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
            // Continue sweeping the bar rightward to uncover the newly loaded scene behind it.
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

    // Configures an oversized panel with feathered edges on both left and right sides; returns the canvas width.
    private float PrepareWipe(out float soft, out float panel)
    {
        float w = canvasRect != null ? canvasRect.rect.width : 0f;
        if (w <= 1f) w = Screen.width; // Fallback before an inactive Canvas computes its layout rect.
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

    // Generates and caches a 1D horizontal gradient sprite with smooth fade-in, solid body, and smooth fade-out.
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

    // Cubic ease-in-out curve for smooth transition acceleration and deceleration.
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
            // Use unscaledDeltaTime so transitions still progress normally while paused (Time.timeScale == 0).
            t += Time.unscaledDeltaTime;
            apply(Ease(t / duration));
            yield return null;
        }
        apply(1f);
    }

    IEnumerator SwitchToSceneAsyc(int id, bool playLoadingMusic)
    {
        // 1) Cover the current scene (Fade / Wipe), then fade in the spinner content.
        yield return Animate(fadeInDuration + extraCoverSeconds, SetOverlayIn);
        yield return Animate(contentFadeDuration, SetContentAlpha);

        if (playLoadingMusic && MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("LoadingBackground");
        }

        // 2) Load the target scene asynchronously in the background.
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

        // Temporarily boost GPU async texture upload time slice while activating the scene.
        int originalUploadTimeSlice = QualitySettings.asyncUploadTimeSlice;
        QualitySettings.asyncUploadTimeSlice = Mathf.Max(originalUploadTimeSlice, 8);

        asyncLoad.allowSceneActivation = true;

        // Wait until the new scene finishes activating.
        while (!asyncLoad.isDone)
        {
            yield return null;
        }

        // 3) Wait until initialization, coroutines, and frame times stabilize in the new scene.
        yield return WaitUntilSceneReady();

        QualitySettings.asyncUploadTimeSlice = originalUploadTimeSlice;

        // 4) Fade out the spinner and reveal the new scene (Fade / Wipe).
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

    // Active scene objects requesting that the loading overlay stay visible until their async setup finishes.
    private static readonly HashSet<Object> holders = new HashSet<Object>();

    /// <summary>
    /// Keeps the loading overlay visible while <paramref name="owner"/> finishes asynchronous scene setup
    /// (up to <see cref="maxWaitAfterLoad"/> seconds), paired with <see cref="ReleaseScreen"/>.
    /// </summary>
    public static void HoldScreen(Object owner)
    {
        if (owner != null) holders.Add(owner);
    }

    /// <summary>
    /// Releases a loading-screen hold previously registered via <see cref="HoldScreen"/>.
    /// </summary>
    public static void ReleaseScreen(Object owner)
    {
        holders.Remove(owner);
    }

    private static bool AnyHolderActive()
    {
        holders.RemoveWhere(h => h == null); // Automatically prune destroyed objects.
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

            // Require a streak of smooth frames so texture/shader uploads and Start() spikes finish behind the curtain.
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
