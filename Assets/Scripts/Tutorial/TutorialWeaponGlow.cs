using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Styles a static weapon icon in the tutorial rules screen to match an actively selected combat weapon:
/// applies a per-instance outline material, enlarges the icon, and animates a pulsing radial glow behind it.
/// </summary>
[RequireComponent(typeof(Image))]
public class TutorialWeaponGlow : MonoBehaviour
{
    [Tooltip("Materiál s obrysom (WeaponOutlineMat) - rovnaký ako pri vybranej zbrani v boji. Prázdne = bez obrysu.")]
    [SerializeField] private Material outlineMaterial;
    [Tooltip("O koľko je ikonka zväčšená (1 = bez zmeny)")]
    [SerializeField] private float selectedIconScale = 1.15f;
    [Tooltip("Farba žiary (alfa = sila žiary)")]
    [SerializeField] private Color glowColor = new Color(1f, 0.45f, 0.2f, 0.75f);
    [Tooltip("Veľkosť žiary oproti ikonke (1.6 = o 60 % väčšia)")]
    [SerializeField] private float glowSize = 1.6f;
    [Tooltip("Rýchlosť jemného pulzovania žiary")]
    [SerializeField] private float glowPulseSpeed = 2f;

    private Image icon;
    private Image glowImage;
    private Vector3 baseScale;

    private void Awake()
    {
        icon = GetComponent<Image>();
        baseScale = icon.rectTransform.localScale;

        // Instantiate a dedicated material copy so the shared weapon outline asset is never modified.
        if (outlineMaterial != null) icon.material = new Material(outlineMaterial);

        icon.rectTransform.localScale = baseScale * selectedIconScale;
        CreateGlow();
    }

    private void Update()
    {
        if (glowImage == null) return;

        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * glowPulseSpeed);
        Color c = glowColor;
        c.a *= pulse;
        glowImage.color = c;
        glowImage.rectTransform.localScale = baseScale * (0.95f + 0.05f * pulse);
    }

    // Places the glow Image immediately before the icon in sibling order so it renders behind the weapon (above the slot background).
    private void CreateGlow()
    {
        RectTransform iconRect = icon.rectTransform;
        if (iconRect.parent == null) return;

        GameObject go = new GameObject("SelectedWeaponGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(iconRect.parent, false);
        rect.SetSiblingIndex(iconRect.GetSiblingIndex());

        rect.anchorMin = iconRect.anchorMin;
        rect.anchorMax = iconRect.anchorMax;
        rect.pivot = iconRect.pivot;
        rect.anchoredPosition = iconRect.anchoredPosition;
        Vector2 size = iconRect.rect.size;
        Vector2 stretch = iconRect.anchorMax - iconRect.anchorMin;
        rect.sizeDelta = stretch == Vector2.zero ? size * glowSize : iconRect.sizeDelta + size * (glowSize - 1f);

        glowImage = go.GetComponent<Image>();
        glowImage.sprite = WeaponButtonUI.GetGlowSprite();
        glowImage.raycastTarget = false;
        glowImage.color = glowColor;
    }

    private void OnDestroy()
    {
        if (icon != null && outlineMaterial != null && icon.material != null && icon.material != outlineMaterial)
        {
            Destroy(icon.material);
        }
    }
}
