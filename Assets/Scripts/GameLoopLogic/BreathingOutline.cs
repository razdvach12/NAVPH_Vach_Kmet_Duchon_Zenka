using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Dá sa na UI Image (napr. HealingPot v MeadowScene).
// Kým hráč na objekt neklikol, outline pomaly "dýcha" (plynulo silnie a slabne).
// Pri hoveri myšou dýchanie prestane a outline svieti naplno (hráč vidí, že sa s tým dá interagovať).
// Po kliknutí outline plynulo zmizne a už sa neobjaví.
[RequireComponent(typeof(Image))]
public class BreathingOutline : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");

    [Tooltip("Materiál s outline shaderom (HealingPotOutlineMat). Farba sa berie z neho.")]
    public Material outlineMaterial;

    [Tooltip("Hrúbka outlinu v pixeloch obrázka. Dá sa meniť aj počas Play módu.")]
    [Range(0f, 10f)]
    public float outlineThickness = 4f;

    [Header("Dýchanie")]
    [Tooltip("Dĺžka jedného nádychu + výdychu v sekundách")]
    public float breathDuration = 2.5f;
    [Tooltip("Najslabší outline počas dýchania (0 = úplne zmizne, 1 = stále plný)")]
    [Range(0f, 1f)]
    public float minIntensity = 0.15f;
    [Tooltip("Ako rýchlo (v sekundách) outline zmizne po kliknutí")]
    public float fadeOutDuration = 0.4f;

    [Header("Hover")]
    [Tooltip("Sila outlinu pri hoveri myšou (1 = naplno, bez dýchania)")]
    [Range(0f, 1f)]
    public float hoverIntensity = 1f;
    [Tooltip("Ako rýchlo (v sekundách) sa outline prepne medzi dýchaním a hoverom")]
    public float hoverBlendDuration = 0.15f;

    private Material instance;
    private Color baseColor;
    private bool clicked;
    private bool hovered;
    private float hoverBlend;   // 0 = dýcha, 1 = hover (svieti stabilne)
    private float fadeOut = 1f; // 1 = outline aktívny, 0 = zmiznutý

    private void Awake()
    {
        Image image = GetComponent<Image>();
        Material source = outlineMaterial != null ? outlineMaterial : image.material;
        if (source == null || !source.HasProperty(OutlineThicknessId))
        {
            Debug.LogWarning($"BreathingOutline na '{name}': chýba materiál s outline shaderom (Custom/SpriteOutline).", this);
            enabled = false;
            return;
        }

        instance = new Material(source);
        image.material = instance;
        baseColor = source.GetColor(OutlineColorId);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        clicked = true;
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;
    private void OnDisable() => hovered = false;

    private void Update()
    {
        if (instance == null) return;

        if (clicked)
        {
            fadeOut = fadeOutDuration > 0f ? Mathf.MoveTowards(fadeOut, 0f, Time.unscaledDeltaTime / fadeOutDuration) : 0f;
        }

        // Sínus prevedený na 0..1 a vyhladený - pôsobí ako pokojné dýchanie
        float wave = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f / Mathf.Max(0.1f, breathDuration));
        wave = Mathf.SmoothStep(0f, 1f, wave);
        float breathing = Mathf.Lerp(minIntensity, 1f, wave);

        // Pri hoveri sa dýchanie plynulo "zastaví" na stabilnej sile outlinu
        float blendSpeed = hoverBlendDuration > 0f ? Time.unscaledDeltaTime / hoverBlendDuration : 1f;
        hoverBlend = Mathf.MoveTowards(hoverBlend, hovered ? 1f : 0f, blendSpeed);

        float intensity = Mathf.Lerp(breathing, hoverIntensity, hoverBlend) * fadeOut;

        Color c = baseColor;
        c.a = baseColor.a * intensity;
        instance.SetColor(OutlineColorId, c);
        instance.SetFloat(OutlineThicknessId, fadeOut > 0f ? outlineThickness : 0f);

        if (clicked && fadeOut <= 0f) enabled = false; // hotovo, ďalej netreba nič počítať
    }

    private void OnDestroy()
    {
        if (instance != null) Destroy(instance);
    }
}
