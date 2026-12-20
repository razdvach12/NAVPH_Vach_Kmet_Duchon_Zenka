using UnityEngine;

// Plays a quick springy pop-in scale animation on a speech bubble when shown.
// Automatically attached at runtime to ItemDescriptionBubble and PlayerInfoBubble.
public class BubblePop : MonoBehaviour
{
    [Tooltip("Effect length in seconds.")]
    public float duration = 0.3f;
    [Tooltip("The size the bubble pops in from (0.6 = 60 %).")]
    [Range(0f, 1f)]
    public float startScale = 0.6f;

    private Vector3 baseScale;
    private bool hasBase;
    private float time = -1f; // Negative while idle (animation inactive).

    private void Awake() => CaptureBase();

    private void CaptureBase()
    {
        if (hasBase) return;
        baseScale = transform.localScale;
        hasBase = true;
    }

    // Restarts the pop-in scale animation from startScale back to the original scale.
    public void Pop()
    {
        CaptureBase();
        time = 0f;
        transform.localScale = baseScale * startScale;
    }

    private void Update()
    {
        if (time < 0f) return;

        time += Time.unscaledDeltaTime;
        float p = duration > 0f ? Mathf.Clamp01(time / duration) : 1f;
        transform.localScale = baseScale * Mathf.LerpUnclamped(startScale, 1f, EaseOutBack(p));

        if (p >= 1f)
        {
            transform.localScale = baseScale;
            time = -1f;
        }
    }

    private void OnDisable()
    {
        if (hasBase) transform.localScale = baseScale;
        time = -1f;
    }

    private static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }
}
