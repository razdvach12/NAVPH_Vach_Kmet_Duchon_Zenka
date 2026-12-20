using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class WeaponButtonUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [Header("Weapon Preset (e.g. 3x3 Sword)")]
    public GridPreset weaponPreset;

    [Header("References")]
    public GridManager weaponTooltipGrid; // Malý GridManager vedľa zbrane na zobrazenie jej tvaru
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
    public Vector3 tooltipOffset = new Vector3(2.2f, 0f, 0f); // O koľko vedľa stĺpca zbraní sa zobrazí jej grid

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
    private static Sprite glowSprite; // Zdieľaný mäkký kruhový gradient pre všetky zbrane
    private Image outlineIcon;
    private Material outlineInstance;
    private float outlineThickness;
    private bool outlineShown;

    private Image glowImage;
    private Vector3 iconBaseScale = Vector3.one;
    private float highlightAmount; // 0 = nevybraná, 1 = úplne zvýraznená (plynulý prechod)

    // Zbraň, nad ktorou je práve myš, zbraň, ktorej grid (+ cena v stamine) je práve zobrazený,
    // a zbraň, na ktorú hráč klikol / stlačil kláves, ale nemá na ňu dosť staminy
    private static WeaponButtonUI hoveredButton;
    private static WeaponButtonUI tooltipOwner;
    private static WeaponButtonUI pinnedUnaffordableButton;

    private float lastClickTime = -10f;

    // --- PRE UI OBJEKTY V CANVASE ---
    public void OnPointerEnter(PointerEventData eventData) => HoverEnter();
    public void OnPointerExit(PointerEventData eventData)  => HoverExit();
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        HandleClick();
    }

    // --- PRE 2D SPRITY V SCÉNE (S COLLIDEROM) ---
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
        // Ak je táto zbraň vybraná (alebo pripnutá pre náhľad chýbajúcej staminy), jej grid ostane zobrazený
        if (!IsSelected && pinnedUnaffordableButton != this) HideWeaponGridTooltip();
    }

    private bool IsSelected => targetingController != null
        && weaponPreset != null
        && targetingController.HighlightedWeapon == weaponPreset;

    // Výber zbrane na upgrade (Victory / Shop) - zbraň svieti rovnako ako pri výbere na použitie
    [HideInInspector] public bool upgradeHighlight;
    // Pri upgrade: true = ďalší upgrade by zvýšil cenu v stamine (žiara a obrys sú červené, inak biele)
    [HideInInspector] public bool upgradeRaisesCost;

    [Header("Farba žiary pri výbere zbrane na upgrade")]
    [Tooltip("Žiara a obrys zbrane, ktorej upgrade nezvýši cenu v stamine")]
    public Color upgradeGlowColor = new Color(1f, 1f, 1f, 0.75f);
    [Tooltip("Žiara a obrys zbrane, ktorej upgrade by zvýšil cenu v stamine")]
    public Color upgradeCostGlowColor = new Color(1f, 0.15f, 0.15f, 0.75f);

    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private Color materialOutlineColor; // Pôvodná farba obrysu z materiálu (pri bežnom výbere zbrane)
    private Color fadeGlowColor;        // Farba žiary použitá aj pri jej zhasínaní

    // Farba žiary podľa toho, prečo zbraň svieti (výber na upgrade má vlastné farby)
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

        // Pri vypnutí hneď vrátime ikonku do normálu (bez animácie)
        highlightAmount = 0f;
        ApplyHighlightVisuals();
    }

    private void OnDestroy()
    {
        if (outlineInstance != null) Destroy(outlineInstance);
        if (glowImage != null) Destroy(glowImage.gameObject);
    }

    // Outline svieti, kým je táto zbraň vybraná (zruší sa útokom, pravým klikom mimo, koncom ťahu alebo výberom inej zbrane)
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
        bool lit = shouldShow || upgradeHighlight; // Outline + žiara + zväčšenie

        if (lit != outlineShown) SetOutline(lit);
        else if (lit) UpdateOutlineColor();

        // Vybraná zbraň (alebo kliknutá zbraň bez dostatku staminy): jej grid a náhľad ceny v stamine ostávajú zobrazené aj bez hoveru.
        // (Pri hoveri nad inou zbraňou sa dočasne ukáže tá, po odchode myši sa vráti pôvodná.)
        if (shouldKeepTooltip && hoveredButton == null && tooltipOwner != this)
        {
            ShowWeaponGridTooltip();
        }
        // Výber skončil (útok, koniec ťahu...) - skryjeme grid, ak nad zbraňou nie je myš
        else if (!shouldKeepTooltip && tooltipOwner == this && hoveredButton != this)
        {
            HideWeaponGridTooltip();
        }

        // Plynulé zväčšenie / zmenšenie ikonky a zobrazenie / skrytie žiary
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

        // Materiál sa vytvorí až pri prvom zvýraznení (v Shope sa ikonky vôbec nemenia)
        if (outlineInstance == null)
        {
            if (!show || outlineMaterial == null) return;

            if (FindIcon() == null) return;

            // Vlastná kópia, aby sa outline nezapínal na všetkých zbraniach naraz
            outlineInstance = new Material(outlineMaterial);
            outlineThickness = outlineMaterial.GetFloat(OutlineThicknessId);
            if (outlineMaterial.HasProperty(OutlineColorId)) materialOutlineColor = outlineMaterial.GetColor(OutlineColorId);
            outlineIcon.material = outlineInstance;
        }

        outlineInstance.SetFloat(OutlineThicknessId, show ? outlineThickness : 0f);
        UpdateOutlineColor();
    }

    // Obrys má pri výbere na upgrade rovnakú farbu ako žiara (biela / červená), inak farbu z materiálu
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

    // Zväčšenie ikonky + žiara pod ňou podľa highlightAmount (0..1)
    private void ApplyHighlightVisuals()
    {
        if (highlightAmount <= 0f && glowImage == null) return; // nič sa ešte nezvýrazňovalo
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

        // Žiara jemne "dýcha"
        float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * glowPulseSpeed);
        // Kým zbraň svieti, farba sa sleduje; pri zhasínaní ostane posledná (bez preblesknutia na inú farbu)
        if (outlineShown) fadeGlowColor = CurrentGlowColor;
        Color c = fadeGlowColor;
        c.a *= k * pulse;
        glowImage.color = c;
        glowImage.rectTransform.localScale = iconBaseScale * Mathf.Lerp(0.8f, 1f, k) * (0.95f + 0.05f * pulse);
        glowImage.gameObject.SetActive(k > 0f);
    }

    // Vytvorí objekt so žiarou hneď za ikonkou (vykreslí sa pod ňou)
    private void CreateGlow(RectTransform iconRect)
    {
        Transform parent = iconRect.parent;
        if (parent == null) return;

        GameObject go = new GameObject("SelectedWeaponGlow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.SetSiblingIndex(iconRect.GetSiblingIndex()); // tesne pred ikonkou = pod ňou

        rect.anchorMin = iconRect.anchorMin;
        rect.anchorMax = iconRect.anchorMax;
        rect.pivot = iconRect.pivot;
        rect.anchoredPosition = iconRect.anchoredPosition;
        Vector2 size = iconRect.rect.size;
        Vector2 stretch = iconRect.anchorMax - iconRect.anchorMin; // pri natiahnutých anchoroch je sizeDelta len rozdiel
        rect.sizeDelta = stretch == Vector2.zero ? size * glowSize : iconRect.sizeDelta + size * (glowSize - 1f);

        glowImage = go.GetComponent<Image>();
        glowImage.sprite = GetGlowSprite();
        glowImage.raycastTarget = false; // nesmie blokovať kliky na zbraň
        glowImage.color = new Color(glowColor.r, glowColor.g, glowColor.b, 0f);
    }

    // Mäkký kruhový gradient (stred plný, okraj priehľadný) - vygeneruje sa raz pre celú hru
    // (používa ho aj TutorialWeaponGlow v scéne s pravidlami)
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
                a *= a; // rýchlejší pokles k okraju = mäkšia žiara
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

        // Cena zbrane sa ukáže pri stamine hráča
        if (targetingController != null && targetingController.turnManager != null && weaponPreset != null)
        {
            targetingController.turnManager.ShowStaminaCost(targetingController.turnManager.GetStaminaCost(weaponPreset));
        }

        if (weaponTooltipGrid == null || weaponPreset == null) return;

        weaponTooltipGrid.gameObject.SetActive(true);
        weaponTooltipGrid.isPlayerGrid = true; // Aby náhľadový grid nereagoval na útoky
        weaponTooltipGrid.SetShowMaxHpOutline(false); // Náhľad zbrane nezobrazuje obvod Max HP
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

        // Fallback, ak v scéne nie je PlayerWeaponBg
        Transform anchor = tooltipAnchor != null ? tooltipAnchor : transform;
        PlaceGridTopAt(weaponTooltipGrid, GetTopEdgeWorld(anchor) + tooltipOffset);
    }

    // Horný stred objektu vo svete (pre UI slot horný okraj RectTransformu, inak jeho pozícia)
    public static Vector3 GetTopEdgeWorld(Transform t)
    {
        if (t is RectTransform rect)
        {
            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners); // 1 = ľavý horný, 2 = pravý horný
            return new Vector3(t.position.x, corners[1].y, t.position.z);
        }
        return t.position;
    }

    // Posunie grid tak, aby jeho horný okraj (stred) bol v danom bode (Z = 0, aby nebol schovaný za UI/pozadím)
    public static void PlaceGridTopAt(GridManager grid, Vector3 topCenter)
    {
        float halfHeight = grid.GetTopCenterWorld().y - grid.transform.position.y;
        grid.transform.position = new Vector3(topCenter.x, topCenter.y - halfHeight, 0f);
    }

    private void HideWeaponGridTooltip()
    {
        // Grid práve patrí inej zbrani (napr. vybranej) - ten neskrývame
        if (tooltipOwner != null && tooltipOwner != this) return;
        tooltipOwner = null;

        if (targetingController != null && targetingController.turnManager != null)
        {
            targetingController.turnManager.HideStaminaCost();
        }

        if (weaponTooltipGrid == null) return;
        weaponTooltipGrid.gameObject.SetActive(false);
    }

    // Volá sa po kliknutí na ikonu alebo stlačení klávesy slotu (1-4)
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
                // Hráč zvolil zbraň, na ktorú nemá dosť staminy: necháme zobrazený jej grid a červené chýbajúce miesta v stamina bare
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
