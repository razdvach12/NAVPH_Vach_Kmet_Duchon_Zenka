using UnityEngine;
using System.Collections;

// Animates the treasure chest UI with continuous subtle breathing and periodic sudden mimic-like twitches.
public class ChestShaking : MonoBehaviour
{
    private RectTransform rectTransform;
    
    // Resting transform values used to snap the chest back into place after each shake.
    private Vector2 originalPosition;
    private Quaternion originalRotation;
    private Vector3 originalScale;

    [Header("Twitch/Shake settings")]
    [Tooltip("How far the chest jumps when it shakes.")]
    public float shakeIntensity = 8f; 
    [Tooltip("How much it tilts (rotation).")]
    public float shakeRotation = 4f;   
    [Tooltip("How long one twitch lasts.")]
    public float shakeDuration = 0.2f; 
    [Tooltip("Minimum rest time between twitches.")]
    public float minTimeBetweenShakes = 1.5f; 
    [Tooltip("Maximum rest time between twitches.")]
    public float maxTimeBetweenShakes = 4f; 

    [Header("Breathing")]
    public bool enableBreathing = true;
    [Tooltip("Breathing speed.")]
    public float breathSpeed = 1.5f;
    [Tooltip("How much the chest swells while breathing.")]
    public float breathAmount = 0.03f;

    private void Start()
    {
        rectTransform = GetComponent<RectTransform>();
        
        // Cache resting transform values so repeated shakes never drift across the screen.
        originalPosition = rectTransform.anchoredPosition;
        originalRotation = rectTransform.localRotation;
        originalScale = rectTransform.localScale;

        // Run the periodic twitch loop continuously while active.
        StartCoroutine(MimicRoutine());
    }

    private void Update()
    {
        // Gentle idle sinusoidal breathing scale while waiting between twitches.
        if (enableBreathing)
        {
            float breath = Mathf.Sin(Time.time * breathSpeed) * breathAmount;
            rectTransform.localScale = originalScale + new Vector3(breath, breath, 0);
        }
    }

    private IEnumerator MimicRoutine()
    {
        while (true)
        {
            // 1. Wait a random idle interval before twitching.
            float waitTime = Random.Range(minTimeBetweenShakes, maxTimeBetweenShakes);
            yield return new WaitForSeconds(waitTime);

            // 2. Sudden rapid position and rotation jitter.
            float elapsed = 0f;
            while (elapsed < shakeDuration)
            {
                elapsed += Time.deltaTime;

                Vector2 randomOffset = Random.insideUnitCircle * shakeIntensity;
                float randomRot = Random.Range(-shakeRotation, shakeRotation);

                rectTransform.anchoredPosition = originalPosition + randomOffset;
                rectTransform.localRotation = originalRotation * Quaternion.Euler(0, 0, randomRot);

                yield return null;
            }

            // 3. Snap immediately back to the resting pose.
            rectTransform.anchoredPosition = originalPosition;
            rectTransform.localRotation = originalRotation;
        }
    }
}