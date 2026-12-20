using UnityEngine;

/// <summary>
/// Applies the selected character's background sprite (<see cref="CharacterData.backgroundSprite"/>)
/// to the player's board background <see cref="SpriteRenderer"/> while preserving the panel's world area.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class PlayerBackgroundUI : MonoBehaviour
{
    [Tooltip("Nový obrázok sa roztiahne presne na plochu, ktorú zaberal pôvodný sprite (false = zachová pomer strán a zmestí sa dovnútra)")]
    [SerializeField] private bool stretchToFill = true;

    [Tooltip("Farba obrázka pozadia. Biela = pôvodné farby obrázka (pôvodný panel je zafarbený, čo by obrázok stmavilo)")]
    [SerializeField] private Color backgroundTint = Color.white;

    private SpriteRenderer spriteRenderer;

    private void Start()
    {
        ApplyCharacterBackground();
    }

    /// <summary>
    /// Updates the background sprite to match the currently selected character in <see cref="PlayerStats"/>.
    /// </summary>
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
