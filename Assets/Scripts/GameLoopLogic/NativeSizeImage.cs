using UnityEngine;
using UnityEngine.UI;

// Drží Image v natívnej veľkosti spritu (Set Native Size) aj keď sprite mení Animator.
// keepBottom = spodná hrana ostáva na mieste (postava stojí na podstavci aj keď sa zmení veľkosť).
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
            // Pivot na spodný stred bez posunu objektu - zmena veľkosti potom rastie smerom hore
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

    public void Apply()
    {
        if (image == null) image = GetComponent<Image>();
        lastSprite = image.sprite;
        if (lastSprite != null) image.SetNativeSize();
    }
}
