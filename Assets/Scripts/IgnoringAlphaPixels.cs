using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Restricts UI Image raycasts so clicks on nearly transparent pixels are ignored.
/// </summary>
public class IgnoringAlphaPixels : MonoBehaviour
{
    void Start()
    {
		// Ignore clicks on pixels with alpha below 10%.
		// Requires Read/Write Enabled on the sprite's texture; otherwise Unity throws an exception.
		Image img = GetComponent<Image>();
        if (img != null && img.sprite != null && img.sprite.texture != null && img.sprite.texture.isReadable)
        {
            img.alphaHitTestMinimumThreshold = 0.1f;
        }
    }
}