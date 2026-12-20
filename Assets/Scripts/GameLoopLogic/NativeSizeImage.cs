using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Keeps a UI <see cref="Image"/> sized to its sprite's native dimensions, even when animated by an Animator.
/// Optionally anchors the bottom edge so characters stay grounded on pedestals across frame size changes.
/// </summary>
[RequireComponent(typeof(Image))]
public class NativeSizeImage : MonoBehaviour
{
    public bool keepBottom = true;

    private Image image;
    private Sprite lastSprite;

    private void Awake()
    {
        image = GetComponent<Image>();
        image.preserveAspect = false;

        if (keepBottom)
        {
            // Shift the pivot to bottom-center while compensating position so resizing grows upward from the base.
            RectTransform rt = image.rectTransform;
            Vector2 newPivot = new Vector2(0.5f, 0f);
            Vector2 delta = newPivot - rt.pivot;
            Vector3 scale = rt.localScale;
            rt.pivot = newPivot;
            rt.anchoredPosition += new Vector2(delta.x * rt.rect.width * scale.x, delta.y * rt.rect.height * scale.y);
        }

        Apply();
    }

    private void LateUpdate()
    {
        if (image.sprite != lastSprite) Apply();
    }

    /// <summary>
    /// Applies the current sprite's native pixel dimensions to the <see cref="Image"/>.
    /// </summary>
    public void Apply()
    {
        if (image == null) image = GetComponent<Image>();
        lastSprite = image.sprite;
        if (lastSprite != null) image.SetNativeSize();
    }
}
