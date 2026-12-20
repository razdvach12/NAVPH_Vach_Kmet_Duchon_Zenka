using UnityEngine;

/// <summary>
/// Element type of a grid block, governing its visual variant and passive combat behavior.
/// </summary>
public enum BlockElement { None, Basic, Lava, Ice, Rock, Nature }

/// <summary>
/// Visual and state controller for an individual HP or weapon block inside a <see cref="GridSlot"/>.
/// Manages 1–3 stacked tower layers, damage/healing/growth, layer-break animations, and Max HP upgrade pulsing.
/// </summary>
public class SlotValue : MonoBehaviour
{
    public BlockElement element;
    public int thickness = 1;    // Current HP or cell thickness (0 up to maxThickness).
    public int maxThickness = 1; // Maximum HP capacity of this cell (1 to 3).

    [HideInInspector]
    public int ownerEnemyIndex = -1;

    public bool IsAlive => thickness > 0;

    [Header("Tower Layers (Sprites for thickness 1, 2, 3)")]
    [SerializeField] private GameObject bottomLayer;
    [SerializeField] private GameObject middleLayer;
    [SerializeField] private GameObject topLayer;

    [Header("Break Animation (Animator s triggermi BreakTop / BreakMiddle / BreakBottom)")]
    [SerializeField] private RuntimeAnimatorController breakAnimatorController;

    // Animator trigger names corresponding to layer 1 (bottom), 2 (middle), and 3 (top).
    private static readonly string[] BreakTriggers = { "BreakBottom", "BreakMiddle", "BreakTop" };

    // Dedicated child objects running layer-break animations so the hit tower layer itself can deactivate immediately.
    private readonly Animator[] breakFx = new Animator[3];

    // Visual instance shown when an unlocked Max HP cell drops to 0 thickness.
    private GameObject destroyedVisualInstance;
    private SpriteRenderer[] bottomRenderers;
    private SpriteRenderer[] middleRenderers;
    private SpriteRenderer[] topRenderers;
    private SpriteRenderer[] destroyedRenderers;

    private bool highlightActive;
    private Color currentHighlightColor = Color.white;
    private bool maxHpPulseActive;
    private float maxHpPulseT;

    private void Awake()
    {
        CacheLayerRenderers();
    }

    private void CacheLayerRenderers()
    {
        bottomRenderers = bottomLayer != null ? bottomLayer.GetComponentsInChildren<SpriteRenderer>(true) : null;
        middleRenderers = middleLayer != null ? middleLayer.GetComponentsInChildren<SpriteRenderer>(true) : null;
        topRenderers = topLayer != null ? topLayer.GetComponentsInChildren<SpriteRenderer>(true) : null;
        destroyedRenderers = destroyedVisualInstance != null ? destroyedVisualInstance.GetComponentsInChildren<SpriteRenderer>(true) : null;
    }

    public void Setup(int startThickness, int ownerIndex = -1, GameObject destroyedPrefab = null)
    {
        maxThickness = Mathf.Clamp(startThickness, 1, 3);
        thickness = maxThickness;
        ownerEnemyIndex = ownerIndex;

        // Instantiate the depleted-cell visual child hidden initially if a prefab was provided.
        if (destroyedPrefab != null && destroyedVisualInstance == null)
        {
            destroyedVisualInstance = Instantiate(destroyedPrefab, transform);
            destroyedVisualInstance.transform.localPosition = Vector3.zero;
            destroyedVisualInstance.name = "DestroyedVisual";
            destroyedVisualInstance.SetActive(false);
        }

        CacheLayerRenderers();
        UpdateVisual();
    }

    // Probability that a living Rock cell grows by +1 HP at the end of the round.
    public const float RockGrowChance = 0.5f;

    /// <summary>
    /// Returns the dodge probability of an Ice cell based on its current thickness (1 = 20%, 2 = 35%, 3 = 50%).
    /// </summary>
    public static float GetIceDodgeChance(int thickness)
    {
        return thickness switch
        {
            1 => 0.20f,
            2 => 0.35f,
            >= 3 => 0.50f,
            _ => 0f
        };
    }

    // True when a player relic (e.g., Heart of Magna) disables this enemy cell's elemental passive while keeping its visual element.
    public bool IsPassiveNeutralized =>
        ownerEnemyIndex >= 0
        && Application.isPlaying
        && PlayerStats.Instance != null
        && PlayerStats.Instance.IsEnemyElementNeutralized(element);

    public void TakeDamage(int damage)
    {
        if (!IsAlive || damage <= 0) return;

        if (element == BlockElement.Ice && !IsPassiveNeutralized && Random.value < GetIceDodgeChance(thickness))
        {
            PlayElementSound("IceDodge");
            return;
        }

        int before = thickness;
        thickness = Mathf.Max(0, thickness - damage);
        UpdateVisual();
        PlayBreakAnimations(before, thickness);
        if (thickness < before) PlayElementSound(GetBreakSoundName(element));

        // Record run damage statistics: enemy cells have ownerEnemyIndex >= 0, player cells have -1.
        int lost = before - thickness;
        if (lost > 0 && PlayerStats.Instance != null)
        {
            if (ownerEnemyIndex >= 0) PlayerStats.Instance.RecordDamageDone(lost);
            else PlayerStats.Instance.RecordDamageTaken(lost);
        }
    }

    /// <summary>
    /// Increases current thickness (up to 3), raising <see cref="maxThickness"/> as well if exceeded (used by Rock and Nature growth).
    /// </summary>
    public void Grow(int amount)
    {
        if (!IsAlive) return;

        thickness = Mathf.Min(3, thickness + amount);
        maxThickness = Mathf.Max(maxThickness, thickness);
        UpdateVisual();
    }

    public bool Heal(int amount)
    {
        if (thickness >= maxThickness) return false;

        thickness = Mathf.Min(maxThickness, thickness + amount);
        UpdateVisual();
        return true;
    }

    // Sets current thickness directly (e.g., when swapping a cell's element while preserving prior damage).
    public void SetCurrentThickness(int value)
    {
        thickness = Mathf.Clamp(value, 0, maxThickness);
        UpdateVisual();
    }

    public void UpgradeMaxThickness(int addMax)
    {
        maxThickness = Mathf.Clamp(maxThickness + addMax, 1, 3);
        thickness = Mathf.Clamp(thickness + addMax, 1, maxThickness);
        UpdateVisual();
    }

    public void SetHighlight(bool active, Color highlightColor)
    {
        highlightActive = active;
        currentHighlightColor = highlightColor;
        ApplyLayerColors();
    }

    /// <summary>
    /// Smoothly pulses missing HP layers between current HP (<c>t = 0</c>) and Max HP (<c>t = 1</c>) during HP upgrades or healing targeting,
    /// letting the player see both current damage and full capacity/element of damaged or depleted cells.
    /// </summary>
    public void SetMaxHpPulse(bool active, float pulseT)
    {
        bool stateChanged = maxHpPulseActive != active;
        maxHpPulseActive = active;
        maxHpPulseT = active ? Mathf.Clamp01(pulseT) : 0f;

        if (stateChanged)
        {
            UpdateVisual();
        }
        else
        {
            ApplyLayerColors();
        }
    }

    private void ApplyLayerColors()
    {
        if (bottomLayer != null && bottomRenderers == null) CacheLayerRenderers();

        Color baseColor = highlightActive ? currentHighlightColor : Color.white;
        bool pulseMissing = maxHpPulseActive && thickness < maxThickness;

        ApplyRenderersColor(bottomRenderers, baseColor, pulseMissing && thickness < 1 && maxThickness >= 1 ? maxHpPulseT : 1f);
        ApplyRenderersColor(middleRenderers, baseColor, pulseMissing && thickness < 2 && maxThickness >= 2 ? maxHpPulseT : 1f);
        ApplyRenderersColor(topRenderers, baseColor, pulseMissing && thickness < 3 && maxThickness >= 3 ? maxHpPulseT : 1f);
        ApplyRenderersColor(destroyedRenderers, baseColor, pulseMissing && thickness == 0 && maxThickness > 0 ? (1f - maxHpPulseT) : 1f);
    }

    private static void ApplyRenderersColor(SpriteRenderer[] renderers, Color baseColor, float alphaMultiplier)
    {
        if (renderers == null) return;

        Color c = baseColor;
        c.a *= alphaMultiplier;
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr != null && sr.color != c)
            {
                sr.color = c;
            }
        }
    }

    // Returns the layer-break sound key for the given element (Lava falls back to BreakBasic).
    public static string GetBreakSoundName(BlockElement element)
    {
        return element switch
        {
            BlockElement.Ice => "BreakIce",
            BlockElement.Nature => "BreakNature",
            BlockElement.Rock => "BreakRock",
            _ => "BreakBasic"
        };
    }

    // Plays a throttled elemental sound effect so simultaneous triggers of the same clip play only once.
    public static void PlayElementSound(string soundName)
    {
        if (Application.isPlaying && MusicManager.Instance != null)
        {
            MusicManager.Instance.PlaySoundThrottled(soundName);
        }
    }

    // Triggers a break animation for every tower layer lost in a hit (e.g., 2 damage breaks two layers simultaneously).
    private void PlayBreakAnimations(int before, int after)
    {
        if (breakAnimatorController == null) return;

        // Layer N is visible whenever thickness >= N, so layers (after + 1) through before were destroyed.
        for (int layer = Mathf.Min(before, 3); layer > after && layer >= 1; layer--)
        {
            Animator fx = GetOrCreateBreakFx(layer);
            fx.gameObject.SetActive(true);
            fx.SetTrigger(BreakTriggers[layer - 1]);
        }
    }

    private Animator GetOrCreateBreakFx(int layer)
    {
        int index = layer - 1;
        if (breakFx[index] != null) return breakFx[index];

        GameObject source = layer switch
        {
            1 => bottomLayer,
            2 => middleLayer,
            _ => topLayer
        };

        var go = new GameObject("BreakFx_" + BreakTriggers[index].Replace("Break", ""));
        go.transform.SetParent(transform, false);
        if (source != null)
        {
            go.transform.localPosition = source.transform.localPosition;
            go.transform.localScale = source.transform.localScale;
        }

        var sr = go.AddComponent<SpriteRenderer>();
        var sourceRenderer = source != null ? source.GetComponent<SpriteRenderer>() : null;
        if (sourceRenderer != null)
        {
            sr.sharedMaterial = sourceRenderer.sharedMaterial;
            sr.sortingLayerID = sourceRenderer.sortingLayerID;
        }
        // Render above tower layers (3–5) and Max HP borders (6), but below shield icons (15) and damage labels (20).
        sr.sortingOrder = 6 + layer;

        var animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = breakAnimatorController;

        breakFx[index] = animator;
        return animator;
    }

    private void UpdateVisual()
    {
        int visibleLayers = (maxHpPulseActive && thickness < maxThickness) ? maxThickness : thickness;

        // 1. Activate tower layers up to current thickness (or up to maxThickness while pulsing missing HP).
        if (bottomLayer != null) bottomLayer.SetActive(visibleLayers >= 1);
        if (middleLayer != null) middleLayer.SetActive(visibleLayers >= 2);
        if (topLayer != null)    topLayer.SetActive(visibleLayers >= 3);

        // 2. Show the depleted Max HP marker only when current thickness is 0.
        if (destroyedVisualInstance != null)
        {
            destroyedVisualInstance.SetActive(thickness == 0);
        }

        ApplyLayerColors();
    }
}