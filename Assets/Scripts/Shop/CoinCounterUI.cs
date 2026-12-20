using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Animated gold counter UI that ticks smoothly toward updated balances with scale punches and color flashes,
/// and bursts the coin icon into orbiting particle shards that reassemble whenever gold is spent.
/// </summary>
public class CoinCounterUI : MonoBehaviour
{
    public TextMeshProUGUI coinText;

    [Header("Odpočítavanie hodnoty")]
    [Tooltip("Najviac koľko krokov má odpočítavanie (pri -120 a 12 krokoch ide po 10)")]
    [SerializeField] private int maxCountSteps = 12;
    [Tooltip("Čas medzi krokmi odpočítavania (sekundy)")]
    [SerializeField] private float stepInterval = 0.045f;
    [Tooltip("O koľko sa text počas odpočítavania zväčší (1.2 = +20 %)")]
    [SerializeField] private float textPunchScale = 1.2f;
    [SerializeField] private Color spendColor = new Color(1f, 0.45f, 0.4f, 1f);
    [SerializeField] private Color gainColor = new Color(0.55f, 1f, 0.5f, 1f);

    [Header("Rozbitie ikonky mince (Particle System)")]
    [Tooltip("Ikonka mince - ak nie je priradená, nájde sa automaticky vedľa textu")]
    [SerializeField] private Image coinIcon;
    [SerializeField] private bool breakIconOnSpend = true;
    [SerializeField] private int pieceCount = 9;
    [Tooltip("Ako ďaleko úlomky odletia (násobok veľkosti ikonky)")]
    [SerializeField] private float pieceSpread = 1.1f;
    [Tooltip("Veľkosť úlomku (násobok veľkosti ikonky)")]
    [SerializeField] private float pieceSize = 0.38f;
    [Tooltip("Celkový čas rozbitia a poskladania (sekundy)")]
    [SerializeField] private float breakDuration = 0.55f;
    [Tooltip("Voliteľný materiál pre úlomky - ak je prázdny, použije sa predvolený UI materiál")]
    [SerializeField] private Material pieceMaterial;
    [Tooltip("Poradie vykreslenia úlomkov (musí byť nad Canvasom)")]
    [SerializeField] private int pieceSortingOrder = 100;

    private bool started;
    private int displayedValue;
    private int targetValue;
    private Coroutine countRoutine;
    private Coroutine breakRoutine;

    private Vector3 textBaseScale = Vector3.one;
    private Color textBaseColor = Color.white;
    private Vector3 iconBaseScale = Vector3.one;

    private ParticleSystem pieces;
    private ParticleSystem.Particle[] pieceBuffer;
    private Vector3[] pieceDirections;
    private float[] pieceDistances;
    private float[] pieceSpins;

    void Start()
    {
        if (coinText != null)
        {
            textBaseScale = coinText.transform.localScale;
            textBaseColor = coinText.color;
        }
        ResolveCoinIcon();

        // Display the current balance immediately on scene load without playing a count animation.
        displayedValue = targetValue = CurrentMoney();
        SetText(displayedValue);
        started = true;

        // Subscribe to PlayerStats currency changes so purchases/rewards animate automatically.
        if (PlayerStats.Instance != null)
        {
            PlayerStats.Instance.OnMoneyChanged += UpdateUI;
        }
    }

    void OnDestroy()
    {
        // Unsubscribe on destroy to prevent dangling callbacks across scene transitions.
        if (PlayerStats.Instance != null)
        {
            PlayerStats.Instance.OnMoneyChanged -= UpdateUI;
        }
    }

    private void OnDisable()
    {
        if (!started) return;

        // Snap text and coin icon cleanly to their final resting state if disabled mid-animation.
        countRoutine = null;
        breakRoutine = null;
        displayedValue = targetValue;
        SetText(displayedValue);
        if (coinText != null)
        {
            coinText.transform.localScale = textBaseScale;
            coinText.color = textBaseColor;
        }
        ShowIcon(true);
        if (coinIcon != null) coinIcon.transform.localScale = iconBaseScale;
        if (pieces != null) pieces.Clear();
    }

    private int CurrentMoney() => PlayerStats.Instance != null ? PlayerStats.Instance.money : 0;

    void UpdateUI()
    {
        if (coinText == null) return;

        int newValue = CurrentMoney();
        if (newValue == targetValue) return;

        bool spent = newValue < targetValue;
        targetValue = newValue;

        // Inactive components cannot start coroutines — update the displayed text directly instead.
        if (!isActiveAndEnabled)
        {
            displayedValue = targetValue;
            SetText(displayedValue);
            return;
        }

        if (countRoutine != null) StopCoroutine(countRoutine);
        countRoutine = StartCoroutine(CountRoutine(spent));

        if (spent && breakIconOnSpend)
        {
            if (breakRoutine != null) StopCoroutine(breakRoutine);
            breakRoutine = StartCoroutine(BreakIconRoutine());
        }
    }

    private void SetText(int value)
    {
        if (coinText != null) coinText.text = value.ToString();
    }

    // --- VALUE COUNTING ANIMATION ---

    private IEnumerator CountRoutine(bool spent)
    {
        int start = displayedValue;
        int diff = Mathf.Abs(targetValue - start);
        int steps = Mathf.Clamp(diff, 1, Mathf.Max(1, maxCountSteps));

        Transform tr = coinText.transform;
        coinText.color = spent ? spendColor : gainColor;

        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            displayedValue = Mathf.RoundToInt(Mathf.Lerp(start, targetValue, t));
            SetText(displayedValue);

            // Small per-step scale tap while keeping the text enlarged throughout the count.
            tr.localScale = textBaseScale * textPunchScale * 1.06f;
            yield return WaitUnscaled(stepInterval * 0.4f);
            tr.localScale = textBaseScale * textPunchScale;
            yield return WaitUnscaled(stepInterval * 0.6f);
        }

        displayedValue = targetValue;
        SetText(displayedValue);

        // Smoothly settle back to the resting scale and text color.
        Color fromColor = coinText.color;
        const float settleTime = 0.15f;
        for (float e = 0f; e < settleTime; e += Time.unscaledDeltaTime)
        {
            float k = e / settleTime;
            tr.localScale = Vector3.Lerp(textBaseScale * textPunchScale, textBaseScale, k);
            coinText.color = Color.Lerp(fromColor, textBaseColor, k);
            yield return null;
        }
        tr.localScale = textBaseScale;
        coinText.color = textBaseColor;
        countRoutine = null;
    }

    private static IEnumerator WaitUnscaled(float seconds)
    {
        for (float e = 0f; e < seconds; e += Time.unscaledDeltaTime) yield return null;
    }

    // --- COIN ICON SHATTER & REASSEMBLY ---

    private void ResolveCoinIcon()
    {
        if (coinIcon == null && coinText != null && coinText.transform.parent != null)
        {
            // Locate the sibling coin icon Image inside the "Coins" container.
            foreach (Image img in coinText.transform.parent.GetComponentsInChildren<Image>(true))
            {
                if (img.transform == coinText.transform || img.sprite == null) continue;
                coinIcon = img;
                break;
            }
        }
        if (coinIcon != null) iconBaseScale = coinIcon.transform.localScale;
    }

    private void ShowIcon(bool visible)
    {
        if (coinIcon != null) coinIcon.canvasRenderer.SetAlpha(visible ? 1f : 0f);
    }

    private bool EnsurePieces()
    {
        if (pieces != null) return true;
        if (coinIcon == null || coinIcon.sprite == null) return false;

        var go = new GameObject("CoinBreakParticles");
        go.transform.SetParent(transform, false);
        pieces = go.AddComponent<ParticleSystem>();
        pieces.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = pieces.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape; // Particle sizes are computed explicitly in world units.
        main.startSpeed = 0f;
        main.gravityModifier = 0f;
        main.useUnscaledTime = true;
        main.maxParticles = Mathf.Max(1, pieceCount);

        var emission = pieces.emission;
        emission.enabled = false; // Shards are emitted manually via Emit().

        var shape = pieces.shape;
        shape.enabled = false;

        // Render every shard particle using the coin icon sprite.
        var sheet = pieces.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Sprites;
        sheet.AddSprite(coinIcon.sprite);

        var psRenderer = go.GetComponent<ParticleSystemRenderer>();
        psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        psRenderer.sharedMaterial = pieceMaterial != null
            ? pieceMaterial
            : new Material(Canvas.GetDefaultCanvasMaterial());
        psRenderer.sortingOrder = pieceSortingOrder;

        pieceBuffer = new ParticleSystem.Particle[main.maxParticles];
        pieceDirections = new Vector3[main.maxParticles];
        pieceDistances = new float[main.maxParticles];
        pieceSpins = new float[main.maxParticles];
        return true;
    }

    private float IconWorldSize()
    {
        var corners = new Vector3[4];
        coinIcon.rectTransform.GetWorldCorners(corners);
        return Mathf.Max(Vector3.Distance(corners[0], corners[3]), Vector3.Distance(corners[0], corners[1]));
    }

    private IEnumerator BreakIconRoutine()
    {
        if (!EnsurePieces()) yield break;

        Transform iconTr = coinIcon.transform;
        iconTr.localScale = iconBaseScale;

        // 1. Brief anticipation swell on the coin icon before shattering.
        for (float e = 0f; e < 0.06f; e += Time.unscaledDeltaTime)
        {
            iconTr.localScale = iconBaseScale * Mathf.Lerp(1f, 1.25f, e / 0.06f);
            yield return null;
        }

        // 2. Hide the main icon and burst miniature coin particles outward.
        ShowIcon(false);
        iconTr.localScale = iconBaseScale;

        Vector3 center = coinIcon.rectTransform.TransformPoint(coinIcon.rectTransform.rect.center);
        float iconSize = IconWorldSize();
        int count = pieceBuffer.Length;

        pieces.Clear();
        pieces.Play(); // Emission module is disabled; Play activates simulation for manually emitted particles.
        var emitParams = new ParticleSystem.EmitParams
        {
            position = center,
            velocity = Vector3.zero,
            startSize = iconSize * pieceSize,
            startLifetime = breakDuration + 0.2f,
            startColor = Color.white,
            applyShapeToPosition = false
        };
        pieces.Emit(emitParams, count);

        // Distribute burst directions evenly around a circle with slight angular jitter.
        float angleOffset = Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            float angle = (angleOffset + i * 360f / count + Random.Range(-15f, 15f)) * Mathf.Deg2Rad;
            pieceDirections[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            pieceDistances[i] = iconSize * pieceSpread * Random.Range(0.7f, 1.15f);
            pieceSpins[i] = Random.Range(-720f, 720f);
        }

        // 3. Fly outward and magnetize back to the center along a 0 -> 1 -> 0 sine arc.
        for (float e = 0f; e < breakDuration; e += Time.unscaledDeltaTime)
        {
            float p = Mathf.Clamp01(e / breakDuration);
            // Fast outward burst followed by a slower float and snappy pull back inward.
            float outward = Mathf.Sin(Mathf.PI * Mathf.Pow(p, 0.7f));

            int alive = pieces.GetParticles(pieceBuffer);
            for (int i = 0; i < alive && i < count; i++)
            {
                pieceBuffer[i].position = center + pieceDirections[i] * pieceDistances[i] * outward;
                pieceBuffer[i].rotation = pieceSpins[i] * p;
                pieceBuffer[i].startSize = iconSize * pieceSize * Mathf.Lerp(1f, 0.75f, outward);
            }
            pieces.SetParticles(pieceBuffer, alive);
            yield return null;
        }

        pieces.Clear();

        // 4. Reveal the reassembled coin icon with a brief scale pop.
        ShowIcon(true);
        const float popTime = 0.18f;
        for (float e = 0f; e < popTime; e += Time.unscaledDeltaTime)
        {
            float k = e / popTime;
            // Scale curve: 0.6 -> 1.3 -> 1.0.
            float s = k < 0.5f ? Mathf.Lerp(0.6f, 1.3f, k * 2f) : Mathf.Lerp(1.3f, 1f, (k - 0.5f) * 2f);
            iconTr.localScale = iconBaseScale * s;
            yield return null;
        }
        iconTr.localScale = iconBaseScale;
        breakRoutine = null;
    }
}
