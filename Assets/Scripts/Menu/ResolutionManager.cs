using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Enforces a consistent 16:9 (1920x1080) presentation across arbitrary display aspect ratios:
/// applies letterboxing/pillarboxing to all game cameras, converts root <c>ScreenSpaceOverlay</c> canvases
/// (except <see cref="LoadingScene"/>) to <c>ScreenSpaceCamera</c> so UI stays inside the 16:9 frame,
/// and standardizes <see cref="CanvasScaler"/> settings. Self-bootstraps before the first scene loads.
/// </summary>
[DefaultExecutionOrder(-500)]
public class ResolutionManager : MonoBehaviour
{
    public const float TargetAspect = 16f / 9f;
    public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    // Sorting order boost added to converted Overlay canvases so they remain rendered above regular Camera canvases.
    private const int OverlaySortingBoost = 1000;
    private const float RescanInterval = 0.25f;

    public static ResolutionManager Instance { get; private set; }

    // Normalized screen viewport rect (0..1) occupied by the active 16:9 frame.
    public static Rect ViewportRect { get; private set; } = new Rect(0f, 0f, 1f, 1f);

    private Camera backgroundCamera;
    private int lastWidth;
    private int lastHeight;
    private float nextScan;

    // Tracks canvases converted from ScreenSpaceOverlay so their camera reference can be re-bound across scene loads.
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

    /// <summary>
    /// Immediately recalculates the 16:9 viewport and applies it to all active cameras and root canvases.
    /// </summary>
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
            // Ultrawide display (e.g., 21:9) — pillarbox bars on the left and right.
            float w = TargetAspect / screenAspect;
            return new Rect((1f - w) * 0.5f, 0f, w, 1f);
        }

        // Taller display (e.g., 16:10, 4:3) — letterbox bars on the top and bottom.
        float h = screenAspect / TargetAspect;
        return new Rect(0f, (1f - h) * 0.5f, 1f, h);
    }

    // --- CAMERAS ---

    // Low-depth culling-free camera that clears the entire screen to solid black behind the letterboxed game viewport.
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

    // --- CANVASES ---

    private void ApplyToCanvases()
    {
        Camera gameCamera = FindGameCamera();
        convertedCanvases.RemoveWhere(c => c == null);

        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
        {
            if (canvas == null || !IsRootCanvas(canvas)) continue;
            if (canvas.renderMode == RenderMode.WorldSpace) continue;

            // Leave LoadingScene full-screen so its transition overlay covers letterbox bars as well.
            if (canvas.GetComponentInParent<LoadingScene>(true) != null) continue;

            ApplyScaler(canvas);

            if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                if (gameCamera == null) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = gameCamera;
                canvas.planeDistance = Mathf.Max(gameCamera.nearClipPlane + 0.1f, 1f); // Render in front of 2D world objects.
                canvas.sortingOrder += OverlaySortingBoost;                              // Stay above regular UI canvases.
                convertedCanvases.Add(canvas);
            }
            else if (canvas.worldCamera == null && gameCamera != null)
            {
                // Re-bind the active scene camera for persistent canvases (such as PauseMenu) after a scene change.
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
