using UnityEngine;

public enum BlockElement { None, Basic, Lava, Ice, Rock, Nature }

public class SlotValue : MonoBehaviour
{
    public BlockElement element;
    public int thickness = 1;    // Aktuálna hodnota HP (0 až maxThickness)
    public int maxThickness = 1; // Maximálna hodnota HP tohto políčka (1 až 3)

    [HideInInspector]
    public int ownerEnemyIndex = -1;

    public bool IsAlive => thickness > 0;

    [Header("Tower Layers (Sprites for thickness 1, 2, 3)")]
    [SerializeField] private GameObject bottomLayer;
    [SerializeField] private GameObject middleLayer;
    [SerializeField] private GameObject topLayer;

    [Header("Break Animation (Animator s triggermi BreakTop / BreakMiddle / BreakBottom)")]
    [SerializeField] private RuntimeAnimatorController breakAnimatorController;

    // Názvy triggerov v Animatore pre vrstvu 1 (bottom), 2 (middle), 3 (top)
    private static readonly string[] BreakTriggers = { "BreakBottom", "BreakMiddle", "BreakTop" };

    // Samostatné objekty pre animáciu rozbitia - vrstva sa po zásahu hneď vypne,
    // preto animácia musí bežať na vlastnom objekte (jeden pre každú vrstvu)
    private readonly Animator[] breakFx = new Animator[3];

    // Inštancia vizuálu zničeného políčka (keď thickness == 0)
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

        // Ak sme dostali prefab pre zničené políčko, vytvoríme ho ako dieťa (na štarte je schovaný)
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

    // Šanca, že Rock políčko na konci kola vykoná svoju schopnosť
    public const float RockGrowChance = 0.5f;

    // Ice políčko má šancu uhnúť sa zásahu podľa svojej hrúbky (1 = 20 %, 2 = 35 %, 3 = 50 %)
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

    // Pasívka živlu nepriateľa je vypnutá relikviou (napr. Heart of Magna vypne lávu) - políčko si živel ponechá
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

        // Štatistiky runu: políčka nepriateľov majú ownerEnemyIndex >= 0, hráčove -1
        int lost = before - thickness;
        if (lost > 0 && PlayerStats.Instance != null)
        {
            if (ownerEnemyIndex >= 0) PlayerStats.Instance.RecordDamageDone(lost);
            else PlayerStats.Instance.RecordDamageTaken(lost);
        }
    }

    // Zvýši hodnotu políčka (max 3) - ak prekročí maximum, zvýši sa aj maximum (Rock, Nature)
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

    // Nastaví aktuálnu hrúbku (napr. pri výmene živlu, aby políčko neprišlo o poškodenie)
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

    // Počas vylepšovania HP plynulo pulzuje medzi aktuálnymi (t = 0) a maximálnymi (t = 1) životmi,
    // aby hráč videl typ živlu aj počet vrstiev poškodených / zničených políčok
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

    // Zvuk rozbitia vrstvy podľa živlu (Lava nemá vlastný, použije sa klasický)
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

    // Zvuky živlov (MusicLibrary v MenuScene) - rovnaký zvuk naraz zaznie iba raz
    public static void PlayElementSound(string soundName)
    {
        if (Application.isPlaying && MusicManager.Instance != null)
        {
            MusicManager.Instance.PlaySoundThrottled(soundName);
        }
    }

    // Spustí animáciu rozbitia pre každú vrstvu, ktorá zásahom zmizla (pri damage 2 sa rozbijú dve naraz)
    private void PlayBreakAnimations(int before, int after)
    {
        if (breakAnimatorController == null) return;

        // Vrstva s číslom N je viditeľná pri thickness >= N, takže zmizli vrstvy after+1 .. before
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
        // Nad vrstvami vežičky (3-5) aj nad okrajom Max HP (6), pod ikonkou štítu (15) a číslom damagu (20)
        sr.sortingOrder = 6 + layer;

        var animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = breakAnimatorController;

        breakFx[index] = animator;
        return animator;
    }

    private void UpdateVisual()
    {
        int visibleLayers = (maxHpPulseActive && thickness < maxThickness) ? maxThickness : thickness;

        // 1. Vrstvy vežičky (normálne podľa thickness, pri pulzovaní upgradu aj chýbajúce vrstvy do maxThickness)
        if (bottomLayer != null) bottomLayer.SetActive(visibleLayers >= 1);
        if (middleLayer != null) middleLayer.SetActive(visibleLayers >= 2);
        if (topLayer != null)    topLayer.SetActive(visibleLayers >= 3);

        // 2. Vizuál zničeného Max HP políčka (svieti iba keď thickness klesne na 0!)
        if (destroyedVisualInstance != null)
        {
            destroyedVisualInstance.SetActive(thickness == 0);
        }

        ApplyLayerColors();
    }
}