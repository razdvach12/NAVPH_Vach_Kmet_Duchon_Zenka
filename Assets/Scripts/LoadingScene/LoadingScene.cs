using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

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

    [Header("Plynulý prechod (fade)")]
    [Tooltip("Ako dlho (v sekundách) obrazovka postupne černie pred načítaním scény.")]
    public float fadeInDuration = 0.5f;
    [Tooltip("Ako dlho (v sekundách) loading obrazovka postupne mizne po načítaní scény.")]
    public float fadeOutDuration = 0.6f;

    private GameObject blackBackgroundObj;
    private CanvasGroup fadeGroup;
    private bool isLoading;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            SetLoadingVisualsActive(false);
            return;
        }
        else
        {
            Instance = this;
            DontDestroyOnLoad(this.gameObject);
        }

        if (ProgressBar != null)
        {
            ProgressBar.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        if (loadingScreen != null && loadingScreen.activeSelf && loadingSpinner != null)
        {
            float currentSpeed = baseSpinSpeed + Mathf.Sin(Time.time * wobbleFrequency) * wobbleAmount;

            loadingSpinner.Rotate(0f, 0f, -currentSpeed * Time.deltaTime);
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
        SetLoadingVisualsActive(true);
        SetFadeAlpha(0f);
        if (ProgressBar != null)
        {
            ProgressBar.value = 0;
            ProgressBar.gameObject.SetActive(false);
        }

        StartCoroutine(SwitchToSceneAsyc(id, playLoadingMusic));
    }

    // CanvasGroup na loading canvase - cez jeho alpha sa plynulo zobrazí / skryje celá loading obrazovka
    private CanvasGroup GetFadeGroup()
    {
        if (fadeGroup == null && loadingScreen != null)
        {
            fadeGroup = loadingScreen.GetComponent<CanvasGroup>();
            if (fadeGroup == null)
            {
                fadeGroup = loadingScreen.AddComponent<CanvasGroup>();
            }
        }
        return fadeGroup;
    }

    private void SetFadeAlpha(float alpha)
    {
        CanvasGroup group = GetFadeGroup();
        if (group != null)
        {
            group.alpha = alpha;
            // Počas celého prechodu blokuje kliky, aby hráč nemohol nič stlačiť
            group.blocksRaycasts = true;
            group.interactable = false;
        }
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        if (duration <= 0f)
        {
            SetFadeAlpha(to);
            yield break;
        }

        float t = 0f;
        while (t < duration)
        {
            // unscaledDeltaTime - fade funguje aj keď je hra pauznutá (Time.timeScale = 0)
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / duration);
            k = k * k * (3f - 2f * k); // smoothstep - jemný nábeh aj dobeh
            SetFadeAlpha(Mathf.Lerp(from, to, k));
            yield return null;
        }
        SetFadeAlpha(to);
    }

    private void SetLoadingVisualsActive(bool isActive)
    {
        if (isActive)
        {
            EnsureBlackBackground();

            if (loadingScreen != null)
            {
                loadingScreen.SetActive(true);
            }

            if (loadingSpinner != null)
            {
                loadingSpinner.gameObject.SetActive(true);
            }

            if (ProgressBar != null)
            {
                ProgressBar.gameObject.SetActive(false);
            }

            if (blackBackgroundObj != null)
            {
                blackBackgroundObj.SetActive(true);
                blackBackgroundObj.transform.SetAsFirstSibling();
            }
        }
        else
        {
            if (loadingScreen != null)
            {
                loadingScreen.SetActive(false);
            }

            if (blackBackgroundObj != null)
            {
                blackBackgroundObj.SetActive(false);
            }
        }
    }

    private void EnsureBlackBackground()
    {
        Canvas canvas = GetComponentInChildren<Canvas>(true);
        if (canvas == null)
        {
            canvas = GetComponentInParent<Canvas>(true);
        }

        if (canvas != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;

            if (blackBackgroundObj == null)
            {
                blackBackgroundObj = new GameObject("LoadingBlackBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                blackBackgroundObj.transform.SetParent(canvas.transform, false);
                blackBackgroundObj.transform.SetAsFirstSibling();

                RectTransform rect = blackBackgroundObj.GetComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.localScale = Vector3.one;

                Image img = blackBackgroundObj.GetComponent<Image>();
                img.color = Color.black;
                img.raycastTarget = true;
            }
        }
    }

    IEnumerator SwitchToSceneAsyc(int id, bool playLoadingMusic)
    {
        // 1) Obrazovka postupne sčernie
        yield return Fade(0f, 1f, fadeInDuration);

        if (playLoadingMusic && MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("LoadingBackground");
        }

        // 2) Načítanie scény na pozadí
        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(id);
        asyncLoad.allowSceneActivation = false;

        float elapsedTime = 0f;
        float minimumLoadTime = 1f;

        while (asyncLoad.progress < 0.9f || elapsedTime < minimumLoadTime)
        {
            elapsedTime += Time.unscaledDeltaTime;
            float timeProgress = elapsedTime / minimumLoadTime;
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
        yield return new WaitForSecondsRealtime(0.3f);
        asyncLoad.allowSceneActivation = true;

        // Počas čakania na aktiváciu necháme Unity nahrávať textúry do GPU rýchlejšie
        int originalUploadTimeSlice = QualitySettings.asyncUploadTimeSlice;
        QualitySettings.asyncUploadTimeSlice = Mathf.Max(originalUploadTimeSlice, 8);

        // Počkáme, kým sa nová scéna naozaj aktivuje
        while (!asyncLoad.isDone)
        {
            yield return null;
        }

        // 3) Počkáme, kým sa v novej scéne naozaj všetko načíta a vykreslí
        yield return WaitUntilSceneReady();

        QualitySettings.asyncUploadTimeSlice = originalUploadTimeSlice;

        // 4) Loading obrazovka postupne zmizne a odkryje novú scénu
        yield return Fade(1f, 0f, fadeOutDuration);

        SetLoadingVisualsActive(false);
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
    private static readonly System.Collections.Generic.HashSet<Object> holders = new System.Collections.Generic.HashSet<Object>();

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
