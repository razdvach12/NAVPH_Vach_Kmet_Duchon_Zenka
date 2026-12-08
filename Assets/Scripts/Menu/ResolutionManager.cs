using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Hra je navrhnutá pre 16:9 (1920x1080). Tento skript zabezpečí, že vyzerá rovnako na hocijakom rozlíšení:
//  • Letterbox: obraz má vždy pomer 16:9, zvyšok obrazovky sú čierne pásy (4:3, 16:10 hore/dole; 21:9 po stranách).
//  • Canvasy "Screen Space - Overlay" sa prepnú na "Screen Space - Camera", aby ostali vo vnútri 16:9 obrazu
//    (Overlay canvas kameru ignoruje a zasahoval by do čiernych pásov). Ostanú navrchu ako predtým.
//  • Každý Canvas Scaler sa nastaví na Scale With Screen Size 1920x1080, Match = 1 (podľa výšky - ako kamera).
// Vytvorí sa sám pri štarte hry (netreba ho dávať do scény) a prežije prechody medzi scénami.
// Loading obrazovka (LoadingScene) ostáva cez celú obrazovku.
[DefaultExecutionOrder(-500)]
public class ResolutionManager : MonoBehaviour
{
    public const float TargetAspect = 16f / 9f;
    public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // Overlay canvasy boli vždy nad ostatným UI - po prepnutí na Camera canvas im pridáme toľkoto k poradiu
    private const int OverlaySortingBoost = 1000;
    private const float RescanInterval = 0.25f;

    public static ResolutionManager Instance { get; private set; }

    // Časť obrazovky (0-1), kde je 16:9 obraz
    public static Rect ViewportRect { get; private set; } = new Rect(0f, 0f, 1f, 1f);

    private Camera backgroundCamera;
    private int lastWidth;
    private int lastHeight;
    private float nextScan;

    // Canvasy, ktoré pôvodne boli Overlay (aby sme vedeli znovu priradiť kameru po zmene scény)
    private readonly HashSet<Canvas> convertedCanvases = new HashSet<Canvas>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        GameObject go = new GameObject("ResolutionManager");
        DontDestroyOnLoad(go);
        go.AddComponent<ResolutionManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        CreateBackgroundCamera();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyNow();

    private void LateUpdate()
    {
        bool resized = Screen.width != lastWidth || Screen.height != lastHeight;
        if (resized || Time.unscaledTime >= nextScan) ApplyNow();
    }

    // Dá sa zavolať aj ručne (napr. hneď po vytvorení nového Canvasu v kóde)
    public void ApplyNow()
    {
        nextScan = Time.unscaledTime + RescanInterval;
        lastWidth = Screen.width;
        lastHeight = Screen.height;

        ViewportRect = CalculateViewport(Screen.width, Screen.height);
        ApplyToCameras();
        ApplyToCanvases();
    }

    private static Rect CalculateViewport(int width, int height)
    {
        if (width <= 0 || height <= 0) return new Rect(0f, 0f, 1f, 1f);

        float screenAspect = (float)width / height;
        if (Mathf.Abs(screenAspect - TargetAspect) < 0.001f) return new Rect(0f, 0f, 1f, 1f);

        if (screenAspect > TargetAspect)
        {
            // Širšia obrazovka (21:9) - pásy vľavo a vpravo
            float w = TargetAspect / screenAspect;
            return new Rect((1f - w) * 0.5f, 0f, w, 1f);
        }

        // Užšia obrazovka (16:10, 4:3) - pásy hore a dole
        float h = screenAspect / TargetAspect;
        return new Rect(0f, (1f - h) * 0.5f, 1f, h);
    }

    // --- KAMERY ---

    // Čierne pásy: kamera bez objektov, ktorá iba vyčistí celú obrazovku na čierno (kreslí sa ako prvá)
    private void CreateBackgroundCamera()
    {
        GameObject go = new GameObject("LetterboxBackgroundCamera");
        go.transform.SetParent(transform, false);
        backgroundCamera = go.AddComponent<Camera>();
        backgroundCamera.depth = -100f;
        backgroundCamera.clearFlags = CameraClearFlags.SolidColor;
        backgroundCamera.backgroundColor = Color.black;
        backgroundCamera.cullingMask = 0;
        backgroundCamera.orthographic = true;
        backgroundCamera.rect = new Rect(0f, 0f, 1f, 1f);
        backgroundCamera.useOcclusionCulling = false;
        backgroundCamera.allowHDR = false;
        backgroundCamera.allowMSAA = false;
    }

    private void ApplyToCameras()
    {
        foreach (Camera cam in Camera.allCameras)
        {
            if (cam == null || cam == backgroundCamera || cam.targetTexture != null) continue;
            if (cam.rect != ViewportRect) cam.rect = ViewportRect;
        }
    }

    private Camera FindGameCamera()
    {
        Camera main = Camera.main;
        if (main != null && main != backgroundCamera) return main;

        foreach (Camera cam in Camera.allCameras)
        {
            if (cam != null && cam != backgroundCamera && cam.targetTexture == null) return cam;
        }
        return null;
    }

    // --- CANVASY ---

    private void ApplyToCanvases()
    {
        Camera gameCamera = FindGameCamera();
        convertedCanvases.RemoveWhere(c => c == null);

        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (canvas == null || !IsRootCanvas(canvas)) continue;
            if (canvas.renderMode == RenderMode.WorldSpace) continue;

            // Loading obrazovka má prekryť celú obrazovku (aj čierne pásy) - nechávame ju tak
            if (canvas.GetComponentInParent<LoadingScene>(true) != null) continue;

            ApplyScaler(canvas);

            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                if (gameCamera == null) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = gameCamera;
                canvas.planeDistance = Mathf.Max(gameCamera.nearClipPlane + 0.1f, 1f); // Pred celou hrou
                canvas.sortingOrder += OverlaySortingBoost;                              // Nad ostatným UI
                convertedCanvases.Add(canvas);
            }
            else if (canvas.worldCamera == null && gameCamera != null)
            {
                // Canvas prežil zmenu scény (napr. PauseMenu) alebo nemá priradenú kameru
                canvas.worldCamera = gameCamera;
                if (convertedCanvases.Contains(canvas))
                {
                    canvas.planeDistance = Mathf.Max(gameCamera.nearClipPlane + 0.1f, 1f);
                }
            }
        }
    }

    private static bool IsRootCanvas(Canvas canvas)
    {
        Transform parent = canvas.transform.parent;
        return parent == null || parent.GetComponentInParent<Canvas>(true) == null;
    }

    private static void ApplyScaler(Canvas canvas)
    {
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) return;

        if (scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        if (scaler.referenceResolution != ReferenceResolution) scaler.referenceResolution = ReferenceResolution;
        if (scaler.screenMatchMode != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight) scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        if (!Mathf.Approximately(scaler.matchWidthOrHeight, 1f)) scaler.matchWidthOrHeight = 1f;
    }
}
