using UnityEngine;

// Applies the selected character's background sprite (CharacterData.backgroundSprite)
// to the player's board background SpriteRenderer while preserving the panel's world area.
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerBackgroundUI : MonoBehaviour
{
    [Tooltip("The new image is stretched exactly over the area the original sprite covered (false = keeps the aspect ratio and fits inside).")]
    [SerializeField] private bool stretchToFill = true;

    [Tooltip("Tint of the background image. White = the image's original colors (the original panel is tinted, which would darken the image).")]
    [SerializeField] private Color backgroundTint = Color.white;

    private SpriteRenderer spriteRenderer;

    private void Start()
    {
        ApplyCharacterBackground();
    }

    // Updates the background sprite to match the currently selected character in PlayerStats.
    public void ApplyCharacterBackground()
    {
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();

        // Keep the default prefab/scene sprite if no character was selected (e.g. launching the scene directly in the Editor).
        CharacterData character = PlayerStats.Instance != null ? PlayerStats.Instance.selectedCharacter : null;
        if (character == null || character.backgroundSprite == null) return;

        SetBackground(character.backgroundSprite);
    }

    private void SetBackground(Sprite newSprite)
    {
        if (spriteRenderer.sprite == newSprite) return;

        // Measure the local-space area currently covered by the placeholder sprite (bounds size * local scale).
        Vector2 targetSize = Vector2.one;
        if (spriteRenderer.sprite != null)
        {
            Vector2 oldSize = spriteRenderer.sprite.bounds.size;
            targetSize = new Vector2(oldSize.x * transform.localScale.x, oldSize.y * transform.localScale.y);
        }

        spriteRenderer.sprite = newSprite;
        spriteRenderer.color = backgroundTint;

        // Rescale the transform so the new sprite covers the same area regardless of resolution or Pixels Per Unit.
        Vector2 newSize = newSprite.bounds.size;
        if (newSize.x <= 0f || newSize.y <= 0f) return;

        float scaleX = targetSize.x / newSize.x;
        float scaleY = targetSize.y / newSize.y;

        if (!stretchToFill)
        {
            float uniform = Mathf.Min(scaleX, scaleY);
            scaleX = uniform;
            scaleY = uniform;
        }

        transform.localScale = new Vector3(scaleX, scaleY, transform.localScale.z);
    }
}
