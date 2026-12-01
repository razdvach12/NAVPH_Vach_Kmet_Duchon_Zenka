using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Dá sa na avatara (UI Image s materiálom CharacterOutlineMat).
// Outline sa zobrazí až po kliknutí na avatara - a vždy svieti len na jednom (naposledy kliknutom).
[RequireComponent(typeof(Image))]
public class AvatarOutline : MonoBehaviour, IPointerClickHandler
{
    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static readonly int OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");

    // Práve vybraný avatar (outline svieti iba na ňom)
    private static AvatarOutline selected;

    [Tooltip("Materiál s outline shaderom. Ak je prázdny, použije sa materiál nastavený na Image.")]
    public Material outlineMaterial;

    [Tooltip("Farba outlinu pre tohto avatara.")]
    public Color outlineColor = new Color(1f, 0.85f, 0.3f, 1f);

    [Tooltip("Hrúbka outlinu v pixeloch, keď je avatar vybraný.")]
    [Range(0f, 10f)]
    public float outlineThickness = 2f;

    private Image image;
    private Material materialInstance;

    private void Awake()
    {
        image = GetComponent<Image>();

        Material source = outlineMaterial != null ? outlineMaterial : image.material;
        if (source == null || !source.HasProperty(OutlineThicknessId))
        {
            Debug.LogWarning($"AvatarOutline na '{name}': materiál nemá outline shader (Custom/SpriteOutline).", this);
            return;
        }

        // Vlastná kópia materiálu, aby zmena outlinu neovplyvnila ostatných avatarov
        materialInstance = new Material(source);
        image.material = materialInstance;

        ApplyOutline(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Select();
    }

    // Dá sa volať aj z kódu / z On Click tlačidla
    public void Select()
    {
        if (selected != null && selected != this)
        {
            selected.ApplyOutline(false);
        }

        selected = this;
        ApplyOutline(true);
    }

    // Zmena farby počas hry (napr. zo skriptu)
    public void SetOutlineColor(Color color)
    {
        outlineColor = color;
        ApplyOutline(selected == this);
    }

    private void ApplyOutline(bool visible)
    {
        if (materialInstance == null) return;

        materialInstance.SetColor(OutlineColorId, outlineColor);
        materialInstance.SetFloat(OutlineThicknessId, visible ? outlineThickness : 0f);
    }

#if UNITY_EDITOR
    // Zmena farby / hrúbky v Inspectore počas Play módu sa prejaví hneď
    private void OnValidate()
    {
        if (Application.isPlaying) ApplyOutline(selected == this);
    }
#endif

    private void OnDestroy()
    {
        if (selected == this) selected = null;
        if (materialInstance != null) Destroy(materialInstance);
    }
}
