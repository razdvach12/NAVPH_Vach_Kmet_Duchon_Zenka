using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Provides consistent spring-driven hover/press scale feedback and optional 9-sliced outer glow across all UI buttons.
/// Automatically attached to every <see cref="Button"/> in every loaded scene by <see cref="ButtonFeedbackInstaller"/>
/// unless opted out via <see cref="NoButtonFeedback"/>.
/// </summary>
[DisallowMultipleComponent]
public class ButtonFeedback : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("Mierka")]
    public float hoverScale = 1.06f;
    public float pressedScale = 0.93f;
    [Tooltip("Ako rýchlo tlačidlo sleduje cieľovú mierku (vyššie = rýchlejšie)")]
    public float scaleSpeed = 18f;
    [Tooltip("Pruženie po pustení (0 = žiadne, 0.5 = výrazné)")]
    [Range(0f, 0.8f)]
    public float bounciness = 0.35f;

    [Header("Žiara")]
    [Tooltip("Žiara okolo tlačidla. Vypnuté = všetky tlačidlá sa správajú rovnako (len zväčšenie a cvaknutie).")]
    public bool useGlow = false;
    public Color glowColor = new Color(1f, 0.92f, 0.65f, 0.55f);
    [Tooltip("O koľko pixelov žiara presahuje tlačidlo")]
    public float glowSpread = 22f;
    [Tooltip("Sila žiary počas stlačenia (násobok)")]
    public float pressedGlowBoost = 1.5f;
    [Tooltip("Rýchlosť jemného dýchania žiary pri hoveri")]
    public float glowPulseSpeed = 3f;

    private static Sprite glowSprite;

    private Button button;
    private RectTransform rect;
    private Vector3 baseScale;
    private bool hovered;
    private bool pressed;

    // Spring state driving smooth scale transitions (scale factor + velocity).
    private float currentScale = 1f;
    private float scaleVelocity;
    private bool scaleAnimating;

    private Image glow;
    private float glowAmount; // Normalized glow blend (0..1).

    private void Awake()
    {
        button = GetComponent<Button>();
        rect = transform as RectTransform;
        baseScale = transform.localScale;
    }

    private void OnDisable()
    {
        hovered = false;
        pressed = false;
        if (scaleAnimating) transform.localScale = baseScale;
        currentScale = 1f;
        scaleVelocity = 0f;
        scaleAnimating = false;
        glowAmount = 0f;
        if (glow != null) glow.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (glow != null) Destroy(glow.gameObject);
    }

    private bool Interactable => button == null || (button.interactable && button.enabled);

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;

    public void OnPointerExit(PointerEventData eventData)
    {
        hovered = false;
        pressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        pressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!pressed) return;
        pressed = false;
        // Apply an outward spring velocity impulse on release for a tactile click bounce.
        scaleVelocity += 2.5f * bounciness * scaleSpeed * 0.1f;
    }

    private void Update()
    {
        bool active = Interactable;
        float target = !active ? 1f : pressed ? pressedScale : hovered ? hoverScale : 1f;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (!scaleAnimating && target == 1f)
        {
            // Track external scale changes as the new resting baseline while idle.
            baseScale = transform.localScale;
        }
        else
        {
            scaleAnimating = true;

            // Damped harmonic spring producing smooth motion with configurable overshoot.
            float stiffness = scaleSpeed * scaleSpeed;
            float damping = 2f * scaleSpeed * (1f - bounciness * 0.6f);
            scaleVelocity += (target - currentScale) * stiffness * dt;
            scaleVelocity -= scaleVelocity * damping * dt;
            currentScale += scaleVelocity * dt;

            if (Mathf.Abs(currentScale - target) < 0.0005f && Mathf.Abs(scaleVelocity) < 0.001f)
            {
                currentScale = target;
                scaleVelocity = 0f;
                if (target == 1f) scaleAnimating = false; // Back at rest.
            }
            transform.localScale = baseScale * currentScale;
        }

        // Optional hover/press glow.
        float glowTarget = active && (hovered || pressed) ? (pressed ? pressedGlowBoost : 1f) : 0f;
        glowAmount = Mathf.MoveTowards(glowAmount, glowTarget, dt * 6f);
        UpdateGlow();
    }

    private void UpdateGlow()
    {
        if (glowAmount <= 0f)
        {
            if (glow != null && glow.gameObject.activeSelf) glow.gameObject.SetActive(false);
            return;
        }

        if (glow == null && !CreateGlow()) return;
        if (!glow.gameObject.activeSelf) glow.gameObject.SetActive(true);

        // Keep the sibling glow aligned with the button's position, rotation, size, and scale.
        RectTransform g = glow.rectTransform;
        g.anchorMin = rect.anchorMin;
        g.anchorMax = rect.anchorMax;
        g.pivot = rect.pivot;
        g.anchoredPosition = rect.anchoredPosition;
        g.localRotation = rect.localRotation;
        float spread = glowSpread / Mathf.Max(0.0001f, Mathf.Abs(rect.localScale.x));
        g.sizeDelta = rect.sizeDelta + new Vector2(spread, spread) * 2f;
        g.localScale = rect.localScale;

        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * glowPulseSpeed);
        Color c = glowColor;
        c.a = Mathf.Clamp01(glowColor.a * glowAmount * pulse);
        glow.color = c;
    }

    // Suppresses rectangular glow on sprites that already use silhouette outlines (AvatarOutline, BreathingOutline, or outline shaders).
    private bool? glowAllowed;
    private bool GlowAllowed
    {
        get
        {
            if (glowAllowed.HasValue) return glowAllowed.Value;

            bool allowed = useGlow
                && GetComponent<AvatarOutline>() == null
                && GetComponent<BreathingOutline>() == null;

            Graphic graphic = button != null ? button.targetGraphic : GetComponent<Graphic>();
            if (allowed && graphic != null && graphic.material != null && graphic.material.HasProperty("_OutlineThickness"))
            {
                allowed = false;
            }

            glowAllowed = allowed;
            return allowed;
        }
    }

    // Places the glow Image as the preceding sibling so it renders directly behind the button.
    private bool CreateGlow()
    {
        if (!GlowAllowed) return false;
        if (rect == null || rect.parent == null) return false;

        GameObject go = new GameObject(name + "_Glow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        go.layer = gameObject.layer;
        RectTransform g = go.GetComponent<RectTransform>();
        g.SetParent(rect.parent, false);
        g.SetSiblingIndex(rect.GetSiblingIndex());

        go.GetComponent<LayoutElement>().ignoreLayout = true; // Do not disturb parent LayoutGroups.

        glow = go.GetComponent<Image>();
        glow.sprite = GetGlowSprite();
        glow.type = Image.Type.Sliced;
        glow.raycastTarget = false; // Never intercept pointer clicks.
        glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
        return true;
    }

    // Generates a shared 9-sliced rounded-rectangle halo sprite that adapts to any button dimensions.
    private static Sprite GetGlowSprite()
    {
        if (glowSprite != null) return glowSprite;

        const int size = 64;
        const float border = 24f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Distance outside the inner button rect: 0 along the button border, 1 at the outer texture edge.
                float dx = Mathf.Max(0f, Mathf.Max(border - (x + 0.5f), (x + 0.5f) - (size - border)));
                float dy = Mathf.Max(0f, Mathf.Max(border - (y + 0.5f), (y + 0.5f) - (size - border)));
                bool inside = dx <= 0f && dy <= 0f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / border);
                // Hollow halo ring: transparent underneath the button, brightest at the border, and smoothly fading outward.
                float a = inside ? 0f : 1f - Mathf.SmoothStep(0f, 1f, d);
                a *= a;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();

        glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        glowSprite.name = "ButtonGlow";
        return glowSprite;
    }
}

/// <summary>
/// Automatically attaches <see cref="ButtonFeedback"/> to every UI <see cref="Button"/> across all loaded scenes.
/// </summary>
public static class ButtonFeedbackInstaller
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachAll(); // Process buttons in the initially loaded scene as well.
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachAll();

    public static void AttachAll()
    {
        foreach (Button b in Object.FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            Attach(b);
        }
    }

    /// <summary>
    /// Attaches <see cref="ButtonFeedback"/> to a single button (can also be called for buttons instantiated dynamically at runtime).
    /// </summary>
    public static void Attach(Button b)
    {
        if (b == null || !(b.transform is RectTransform)) return;
        if (b.GetComponent<ButtonFeedback>() != null || b.GetComponent<NoButtonFeedback>() != null) return;
        b.gameObject.AddComponent<ButtonFeedback>();
    }
}
