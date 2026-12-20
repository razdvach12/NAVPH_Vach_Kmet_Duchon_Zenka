using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Interactive weapon slot button supporting hover footprint &amp; stamina-cost previews, single-click selection
/// for <see cref="WeaponTargetingController"/>, double-click info bubbles, and shader outline + breathing glow highlights.
/// </summary>
public class WeaponButtonUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [Header("Weapon Preset (e.g. 3x3 Sword)")]
    public GridPreset weaponPreset;

    [Header("References")]
    public GridManager weaponTooltipGrid; // Small preview GridManager displaying this weapon's cell footprint.
    public WeaponTargetingController targetingController;
    [Tooltip("Štvorec (SpriteRenderer), v ktorom sa vycentruje a ohraničí náhľad zbrane (napr. PlayerWeaponBg)")]
    public SpriteRenderer previewBox;

    [Header("Preview Box Fit Settings")]
    [Tooltip("Maximálna (základná) mierka gridu zbrane v štvorci; pri väčšej zbrani sa automaticky zmenší")]
    public float maxPreviewScale = 0.5f;
    [Tooltip("Akú časť štvorca môže grid zabrať (0.82 = 82 %, zvyšok je rezerva pre rámik štvorca)")]
    [Range(0.5f, 1f)]
    public float boxInnerFillRatio = 0.82f;

    [Header("Tooltip Position Offset (Fallback ak chýba previewBox)")]
    public Vector3 tooltipOffset = new Vector3(2.2f, 0f, 0f); // Fallback world offset next to the weapon column when no previewBox is assigned.

    [Tooltip("Horný slot zbraní - náhľad sa vždy zobrazí vedľa neho (horný okraj gridu = horný okraj slotu). Ak nie je nastavený, použije sa táto zbraň.")]
    public Transform tooltipAnchor;

    [Header("Outline vybranej zbrane")]
    [Tooltip("Materiál s outline shaderom (WeaponOutlineMat). Farba a hrúbka sa berú z materiálu.")]
    public Material outlineMaterial;

    [Header("Zväčšenie a žiara vybranej zbrane")]
    [Tooltip("O koľko sa ikonka zbrane zväčší, keď je vybraná (1 = bez zmeny)")]
    public float selectedIconScale = 1.15f;
    [Tooltip("Farba žiary pod vybranou zbraňou (alfa = sila žiary)")]
    public Color glowColor = new Color(1f, 0.45f, 0.2f, 0.75f);
    [Tooltip("Veľkosť žiary oproti ikonke (1.6 = o 60 % väčšia)")]
    public float glowSize = 1.6f;
    [Tooltip("Rýchlosť jemného pulzovania žiary")]
    public float glowPulseSpeed = 2f;
    [Tooltip("Rýchlosť prechodu (zväčšenie / zobrazenie žiary). 6 = prechod trvá cca 1/6 sekundy")]
    public float highlightAnimSpeed = 6f;

    private static readonly int OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");
    private static Sprite glowSprite; // Shared procedural radial gradient sprite used across all weapon glow instances.
    private Image outlineIcon;
    private Material outlineInstance;
    private float outlineThickness;
    private bool outlineShown;

    private Image glowImage;
    private Vector3 iconBaseScale = Vector3.one;
    private float highlightAmount; // Normalized highlight blend (0 = unselected, 1 = fully highlighted).

    // Tracks the currently hovered button, the button currently owning the shared tooltip grid/stamina preview,
    // and any unaffordable weapon clicked by the player so its missing-stamina warning stays pinned.
    private static WeaponButtonUI hoveredButton;
    private static WeaponButtonUI tooltipOwner;
    private static WeaponButtonUI pinnedUnaffordableButton;

    private float lastClickTime = -10f;

    // --- CANVAS UI POINTER EVENTS ---
    public void OnPointerEnter(PointerEventData eventData) => HoverEnter();
    public void OnPointerExit(PointerEventData eventData)  => HoverExit();
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        HandleClick();
    }

    // --- WORLD-SPACE 2D COLLIDER EVENTS ---
    private void OnMouseEnter() => HoverEnter();
    private void OnMouseExit()  => HoverExit();
    private void OnMouseDown()  => HandleClick();

    private void HandleClick()
    {
        if (RewardTargetingController.Instance != null && RewardTargetingController.Instance.IsTargeting) return;

        float now = Time.unscaledTime;
        if (weaponPreset != null && (now - lastClickTime) <= PlayerInfoBubble.DoubleClickDelay)
        {
            lastClickTime = -10f;
            if (pinnedUnaffordableButton == this) pinnedUnaffordableButton = null;
            if (targetingController != null) targetingController.CancelSelection();
            PlayerInfoBubble.ShowWeapon(weaponPreset);
            return;
        }

        lastClickTime = now;
        SelectThisWeapon();
    }

    private void HoverEnter()
    {
        hoveredButton = this;
        ShowWeaponGridTooltip();
    }

    private void HoverExit()
    {
        if (hoveredButton == this) hoveredButton = null;
        // Keep the tooltip visible if this weapon is actively selected or pinned for an insufficient-stamina preview.
        if (!IsSelected && pinnedUnaffordableButton != this) HideWeaponGridTooltip();
    }

    private bool IsSelected => targetingController != null
        && weaponPreset != null
        && targetingController.HighlightedWeapon == weaponPreset;

    // Set when highlighting candidate weapons for an upgrade (Victory / Shop), reusing the selection glow visuals.
    [HideInInspector] public bool upgradeHighlight;
    // During weapon upgrades: true if the next upgrade would increase staminaCost (switches glow/outline from white to red).
    [HideInInspector] public bool upgradeRaisesCost;

    [Header("Farba žiary pri výbere zbrane na upgrade")]
    [Tooltip("Žiara a obrys zbrane, ktorej upgrade nezvýši cenu v stamine")]
    public Color upgradeGlowColor = new Color(1f, 1f, 1f, 0.75f);
    [Tooltip("Žiara a obrys zbrane, ktorej upgrade by zvýšil cenu v stamine")]
    public Color upgradeCostGlowColor = new Color(1f, 0.15f, 0.15f, 0.75f);

    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private Color materialOutlineColor; // Base outline color read from outlineMaterial for normal combat selection.
    private Color fadeGlowColor;        // Last active glow color preserved smoothly while fading out.

    // Resolves the active glow color depending on whether the highlight comes from combat selection or upgrade targeting.
    private Color CurrentGlowColor => upgradeHighlight && !IsSelected
        ? (upgradeRaisesCost ? upgradeCostGlowColor : upgradeGlowColor)
        : glowColor;

    private void OnDisable()
    {
        lastClickTime = -10f;
        if (hoveredButton == this) hoveredButton = null;
        if (pinnedUnaffordableButton == this) pinnedUnaffordableButton = null;
        HideWeaponGridTooltip();
        SetOutline(false);

        // Reset the icon scale and glow immediately on disable without waiting for fade-out.
        highlightAmount = 0f;
        ApplyHighlightVisuals();
    }

    private void OnDestroy()
    {
        if (outlineInstance != null) Destroy(outlineInstance);
        if (glowImage != null) Destroy(glowImage.gameObject);
    }

    // Updates selection outline, persistent footprint/stamina preview ownership, and smooth scale/glow transitions.
    private void LateUpdate()
    {
        if (pinnedUnaffordableButton == this)
        {
            bool shouldClearPinned = targetingController == null
                || targetingController.HasSelection
                || targetingController.turnManager == null
                || !targetingController.turnManager.CanPlayerAct
                || (weaponPreset != null && targetingController.turnManager.HasStaminaFor(weaponPreset))
                || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);
            if (shouldClearPinned)
            {
                pinnedUnaffordableButton = null;
            }
        }

        bool shouldShow = IsSelected;
        bool shouldKeepTooltip = shouldShow || pinnedUnaffordableButton == this;
        bool lit = shouldShow || upgradeHighlight; // Drives outline, glow, and icon scale-up.

        if (lit != outlineShown) SetOutline(lit);
        else if (lit) UpdateOutlineColor();

        // Keep the selected (or pinned unaffordable) weapon's footprint and stamina preview visible when no other weapon is hovered.
        if (shouldKeepTooltip && hoveredButton == null && tooltipOwner != this)
        {
            ShowWeaponGridTooltip();
        }
        // Once selection ends (attack fired, turn ended, etc.), hide the tooltip if the cursor is elsewhere.
        else if (!shouldKeepTooltip && tooltipOwner == this && hoveredButton != this)
        {
            HideWeaponGridTooltip();
        }

        // Smoothly animate icon scale and background glow alpha.
        float target = lit ? 1f : 0f;
        if (!Mathf.Approximately(highlightAmount, target) || lit)
        {
            highlightAmount = Mathf.MoveTowards(highlightAmount, target, highlightAnimSpeed * Time.unscaledDeltaTime);
            ApplyHighlightVisuals();
        }
    }

    private Image FindIcon()
    {
        if (outlineIcon != null) return outlineIcon;
        Transform itemSlot = transform.Find("ItemSlot");
        outlineIcon = itemSlot != null ? itemSlot.GetComponent<Image>() : GetComponentInChildren<Image>();
        if (outlineIcon != null) iconBaseScale = outlineIcon.rectTransform.localScale;
        return outlineIcon;
    }

    private void SetOutline(bool show)
    {
        outlineShown = show;

        // Lazily instantiate the outline material on first highlight so untouched shop icons remain unmodified.
        if (outlineInstance == null)
        {
            if (!show || outlineMaterial == null) return;

            if (FindIcon() == null) return;

            // Per-instance material copy so toggling the outline does not affect other weapon slots.
            outlineInstance = new Material(outlineMaterial);
            outlineThickness = outlineMaterial.GetFloat(OutlineThicknessId);
            if (outlineMaterial.HasProperty(OutlineColorId)) materialOutlineColor = outlineMaterial.GetColor(OutlineColorId);
            outlineIcon.material = outlineInstance;
        }

        outlineInstance.SetFloat(OutlineThicknessId, show ? outlineThickness : 0f);
        UpdateOutlineColor();
    }

    // Matches the outline color to the upgrade glow (white/red) during upgrade selection, or restores the material's default color.
    private void UpdateOutlineColor()
    {
        if (outlineInstance == null || !outlineInstance.HasProperty(OutlineColorId)) return;

        Color target = materialOutlineColor;
        if (upgradeHighlight && !IsSelected)
        {
            target = CurrentGlowColor;
            target.a = 1f;
        }
        if (outlineInstance.GetColor(OutlineColorId) != target) outlineInstance.SetColor(OutlineColorId, target);
    }

    // Applies smooth icon scale-up and pulsing radial glow behind the icon according to highlightAmount (0..1).
    private void ApplyHighlightVisuals()
    {
        if (highlightAmount <= 0f && glowImage == null) return; // Nothing has been highlighted yet.
        if (FindIcon() == null) return;

        float k = Mathf.SmoothStep(0f, 1f, highlightAmount);

        RectTransform iconRect = outlineIcon.rectTransform;
        iconRect.localScale = iconBaseScale * Mathf.Lerp(1f, selectedIconScale, k);

        if (glowImage == null)
        {
            if (k <= 0f) return;
            CreateGlow(iconRect);
            if (glowImage == null) return;
        }

        // Gentle sinusoidal breathing modulation on the glow.
        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * glowPulseSpeed);
        // Track color changes while lit, then freeze the last active color during fade-out to avoid color pops.
        if (outlineShown) fadeGlowColor = CurrentGlowColor;
        Color c = fadeGlowColor;
        c.a *= k * pulse;
        glowImage.color = c;
        glowImage.rectTransform.localScale = iconBaseScale * Mathf.Lerp(0.8f, 1f, k) * (0.95f + 0.05f * pulse);
        glowImage.gameObject.SetActive(k > 0f);
    }

    // Creates the background glow Image positioned immediately behind the weapon icon in sibling order.
    private void CreateGlow(RectTransform iconRect)
    {
        Transform parent = iconRect.parent;
        if (parent == null) return;

        GameObject go = new GameObject("SelectedWeaponGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.SetSiblingIndex(iconRect.GetSiblingIndex()); // Place right before the icon so it renders underneath.

        rect.anchorMin = iconRect.anchorMin;
        rect.anchorMax = iconRect.anchorMax;
        rect.pivot = iconRect.pivot;
        rect.anchoredPosition = iconRect.anchoredPosition;
        Vector2 size = iconRect.rect.size;
        Vector2 stretch = iconRect.anchorMax - iconRect.anchorMin; // For stretched anchors, sizeDelta represents an offset rather than absolute size.
        rect.sizeDelta = stretch == Vector2.zero ? size * glowSize : iconRect.sizeDelta + size * (glowSize - 1f);

        glowImage = go.GetComponent<Image>();
        glowImage.sprite = GetGlowSprite();
        glowImage.raycastTarget = false; // Never block pointer clicks on the weapon button.
        glowImage.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
    }

    /// <summary>
    /// Returns a shared procedural soft circular gradient sprite (also reused by <see cref="TutorialWeaponGlow"/>).
    /// </summary>
    public static Sprite GetGlowSprite()
    {
        if (glowSprite != null) return glowSprite;

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float a = 1f - Mathf.SmoothStep(0f, 1f, d);
                a *= a; // Quadratic falloff toward the edge produces a softer halo.
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();

        glowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        glowSprite.name = "WeaponGlow";
        return glowSprite;
    }

    private void ShowWeaponGridTooltip()
    {
        tooltipOwner = this;

        // Pulse the weapon's stamina cost on the player's stamina bar.
        if (targetingController != null && targetingController.turnManager != null && weaponPreset != null)
        {
            targetingController.turnManager.ShowStaminaCost(targetingController.turnManager.GetStaminaCost(weaponPreset));
        }

        if (weaponTooltipGrid == null || weaponPreset == null) return;

        weaponTooltipGrid.gameObject.SetActive(true);
        weaponTooltipGrid.isPlayerGrid = true; // Prevent the tooltip preview grid from accepting combat attacks.
        weaponTooltipGrid.SetShowMaxHpOutline(false); // Weapon previews do not display a Max HP perimeter.
        weaponTooltipGrid.GenerateSingleGrid(weaponPreset);

        if (previewBox == null)
        {
            GameObject boxGo = GameObject.Find("PlayerWeaponBg");
            if (boxGo != null) previewBox = boxGo.GetComponent<SpriteRenderer>();
        }

        if (previewBox != null)
        {
            weaponTooltipGrid.FitInsideBounds(previewBox.bounds, maxPreviewScale, boxInnerFillRatio);
            return;
        }

        // Fallback positioning when PlayerWeaponBg is absent from the scene.
        Transform anchor = tooltipAnchor != null ? tooltipAnchor : transform;
        PlaceGridTopAt(weaponTooltipGrid, GetTopEdgeWorld(anchor) + tooltipOffset);
    }

    // Returns the world-space top-center edge of a UI RectTransform (or transform.position for non-UI objects).
    public static Vector3 GetTopEdgeWorld(Transform t)
    {
        if (t is RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners); // 1 = top-left, 2 = top-right.
            return new Vector3(t.position.x, corners[1].y, t.position.z);
        }
        return t.position;
    }

    // Positions a GridManager so its top-center edge aligns with topCenter at Z = 0 (in front of backgrounds).
    public static void PlaceGridTopAt(GridManager grid, Vector3 topCenter)
    {
        float halfHeight = grid.GetTopCenterWorld().y - grid.transform.position.y;
        grid.transform.position = new Vector3(topCenter.x, topCenter.y - halfHeight, 0f);
    }

    private void HideWeaponGridTooltip()
    {
        // Do not hide the shared preview grid if another weapon (e.g., the actively selected one) currently owns it.
        if (tooltipOwner != null && tooltipOwner != this) return;
        tooltipOwner = null;

        if (targetingController != null && targetingController.turnManager != null)
        {
            targetingController.turnManager.HideStaminaCost();
        }

        if (weaponTooltipGrid == null) return;
        weaponTooltipGrid.gameObject.SetActive(false);
    }

    /// <summary>
    /// Selects this weapon for targeting when clicked or triggered via hotkey (1–4).
    /// </summary>
    public void SelectThisWeapon()
    {
        if (targetingController != null && weaponPreset != null)
        {
            targetingController.SelectWeapon(weaponPreset);

            if (IsSelected)
            {
                pinnedUnaffordableButton = null;
                ShowWeaponGridTooltip();
            }
            else if (targetingController.turnManager != null && targetingController.turnManager.CanPlayerAct)
            {
                // Weapon is unaffordable: keep its footprint and red missing-stamina slots visible as feedback.
                pinnedUnaffordableButton = this;
                ShowWeaponGridTooltip();
            }
            else
            {
                if (pinnedUnaffordableButton == this) pinnedUnaffordableButton = null;
                HideWeaponGridTooltip();
            }
        }
    }
}
