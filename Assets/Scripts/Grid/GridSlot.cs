using UnityEngine;

/// <summary>
/// Represents a single coordinate cell within a <see cref="GridManager"/>, holding an optional <see cref="SlotValue"/>
/// block and rendering cell highlights, Max HP / weapon footprint borders, shield icons, and projected damage labels.
/// </summary>
public class GridSlot : MonoBehaviour
{
    public int x { get; private set; }
    public int y { get; private set; }
    public GridManager parentGrid { get; private set; }

    public SlotValue currentBlock;

    // True when this cell belongs to permanent Max HP (from the base preset or an upgrade, excluding temporary Nature growth).
    public bool isMaxHp { get; private set; }

    // True when this cell is an unlocked Max HP cell (even if currently depleted to 0 HP).
    public bool IsUnlockedMaxHp => isMaxHp && currentBlock != null;

    // True when this cell currently holds a block with HP > 0.
    public bool HasAliveBlock => currentBlock != null && currentBlock.IsAlive;

    // True when this cell belongs to Max HP and is below its maximum thickness.
    public bool CanBeHealed => IsUnlockedMaxHp && currentBlock.thickness < currentBlock.maxThickness;

    [SerializeField] private SpriteRenderer slotRenderer;
    private Color defaultColor;

    private SpriteRenderer topBorder;
    private SpriteRenderer bottomBorder;
    private SpriteRenderer leftBorder;
    private SpriteRenderer rightBorder;

    private static Sprite s_whitePixelSprite;

    public void Init(int x, int y, GridManager grid)
    {
        this.x = x;
        this.y = y;
        this.parentGrid = grid;
        this.isMaxHp = false;

        if (slotRenderer == null) slotRenderer = GetComponent<SpriteRenderer>();
        if (slotRenderer != null) defaultColor = slotRenderer.color;
    }

    public void SetMaxHp(bool value)
    {
        isMaxHp = value;
    }

    /// <summary>
    /// Updates the Max HP perimeter edge lines on sides where this cell does not border another Max HP cell of the same owner.
    /// </summary>
    public void SetMaxHpOutline(bool top, bool bottom, bool left, bool right, float spacing, float thickness, Color color)
    {
        float halfSpacing = spacing * 0.5f;
        float length = spacing + thickness;
        const float zOffset = -0.15f;

        UpdateBorderEdge(ref topBorder, "MaxHpBorder_Top", top,
            new Vector3(0f, halfSpacing, zOffset),
            new Vector3(length, thickness, 1f), color);

        UpdateBorderEdge(ref bottomBorder, "MaxHpBorder_Bottom", bottom,
            new Vector3(0f, -halfSpacing, zOffset),
            new Vector3(length, thickness, 1f), color);

        UpdateBorderEdge(ref leftBorder, "MaxHpBorder_Left", left,
            new Vector3(-halfSpacing, 0f, zOffset),
            new Vector3(thickness, length, 1f), color);

        UpdateBorderEdge(ref rightBorder, "MaxHpBorder_Right", right,
            new Vector3(halfSpacing, 0f, zOffset),
            new Vector3(thickness, length, 1f), color);
    }

    // Perimeter border renderers for weapon/attack footprint previews (rendered above the Max HP outline).
    private SpriteRenderer weaponTopBorder;
    private SpriteRenderer weaponBottomBorder;
    private SpriteRenderer weaponLeftBorder;
    private SpriteRenderer weaponRightBorder;
    private const int WeaponOutlineSortingOrder = 10;

    public void SetWeaponOutline(bool top, bool bottom, bool left, bool right, float spacing, float thickness, Color color)
    {
        float halfSpacing = spacing * 0.5f;
        float length = spacing + thickness;
        const float zOffset = -0.16f;

        UpdateBorderEdge(ref weaponTopBorder, "WeaponBorder_Top", top,
            new Vector3(0f, halfSpacing, zOffset),
            new Vector3(length, thickness, 1f), color, WeaponOutlineSortingOrder);

        UpdateBorderEdge(ref weaponBottomBorder, "WeaponBorder_Bottom", bottom,
            new Vector3(0f, -halfSpacing, zOffset),
            new Vector3(length, thickness, 1f), color, WeaponOutlineSortingOrder);

        UpdateBorderEdge(ref weaponLeftBorder, "WeaponBorder_Left", left,
            new Vector3(-halfSpacing, 0f, zOffset),
            new Vector3(thickness, length, 1f), color, WeaponOutlineSortingOrder);

        UpdateBorderEdge(ref weaponRightBorder, "WeaponBorder_Right", right,
            new Vector3(halfSpacing, 0f, zOffset),
            new Vector3(thickness, length, 1f), color, WeaponOutlineSortingOrder);
    }

    public void ClearWeaponOutline()
    {
        if (weaponTopBorder != null) weaponTopBorder.gameObject.SetActive(false);
        if (weaponBottomBorder != null) weaponBottomBorder.gameObject.SetActive(false);
        if (weaponLeftBorder != null) weaponLeftBorder.gameObject.SetActive(false);
        if (weaponRightBorder != null) weaponRightBorder.gameObject.SetActive(false);
    }

    // sortingOrder 6 renders above GridSlot (2) and all three HP tower layers (3, 4, 5).
    private void UpdateBorderEdge(ref SpriteRenderer borderRenderer, string edgeName, bool active, Vector3 localPos, Vector3 localScale, Color color, int sortingOrder = 6)
    {
        if (!active)
        {
            if (borderRenderer != null) borderRenderer.gameObject.SetActive(false);
            return;
        }

        if (borderRenderer == null)
        {
            Transform existing = transform.Find(edgeName);
            if (existing != null)
            {
                borderRenderer = existing.GetComponent<SpriteRenderer>();
            }

            if (borderRenderer == null)
            {
                GameObject edgeObj = new GameObject(edgeName);
                edgeObj.transform.SetParent(transform, false);
                borderRenderer = edgeObj.AddComponent<SpriteRenderer>();
            }
        }

        borderRenderer.gameObject.SetActive(true);
        borderRenderer.sprite = GetWhitePixelSprite();
        borderRenderer.color = color;

        if (slotRenderer != null)
        {
            borderRenderer.sharedMaterial = slotRenderer.sharedMaterial;
            borderRenderer.sortingLayerID = slotRenderer.sortingLayerID;
        }
        borderRenderer.sortingOrder = sortingOrder;

        Transform t = borderRenderer.transform;
        t.localPosition = localPos;
        t.localRotation = Quaternion.identity;
        t.localScale = localScale;
    }

    private static Sprite GetWhitePixelSprite()
    {
        if (s_whitePixelSprite == null)
        {
            Texture2D tex = Texture2D.whiteTexture;
            s_whitePixelSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                tex.width
            );
            s_whitePixelSprite.name = "MaxHpWhitePixel";
        }
        return s_whitePixelSprite;
    }

    // Shield of Courage icon overlay indicating that this cell is immune to damage for the current round.
    private SpriteRenderer shieldIcon;

    public void SetShieldIcon(Sprite icon)
    {
        if (icon == null)
        {
            if (shieldIcon != null) shieldIcon.gameObject.SetActive(false);
            return;
        }

        if (shieldIcon == null)
        {
            var go = new GameObject("ShieldIcon");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.05f);
            shieldIcon = go.AddComponent<SpriteRenderer>();
            shieldIcon.sortingOrder = 15; // Above tower blocks, below the damage label.
        }

        shieldIcon.sprite = icon;

        // Fit the shield icon uniformly to ~70% of the slot regardless of source sprite dimensions.
        Vector2 size = icon.bounds.size;
        float maxSide = Mathf.Max(size.x, size.y);
        float scale = maxSide > 0f ? 0.7f / maxSide : 1f;
        shieldIcon.transform.localScale = new Vector3(scale, scale, 1f);

        shieldIcon.gameObject.SetActive(true);
    }

    // World-space numeric label showing projected damage/healing during previews (shown only for values > 1; <= 1 hides it).
    private TMPro.TextMeshPro damageLabel;

    // Shared pixel font loaded from TextMesh Pro/Resources/Fonts & Materials.
    private const string DamageLabelFontPath = "Fonts & Materials/PressStart2P-Regular SDF";
    private static TMPro.TMP_FontAsset s_damageLabelFont;

    public void SetDamageLabel(int damage)
    {
        if (damage <= 1)
        {
            if (damageLabel != null) damageLabel.gameObject.SetActive(false);
            return;
        }

        if (damageLabel == null)
        {
            var go = new GameObject("DamageLabel");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            damageLabel = go.AddComponent<TMPro.TextMeshPro>();
            if (s_damageLabelFont == null) s_damageLabelFont = Resources.Load<TMPro.TMP_FontAsset>(DamageLabelFontPath);
            if (s_damageLabelFont != null) damageLabel.font = s_damageLabelFont;
            damageLabel.alignment = TMPro.TextAlignmentOptions.Center;
            damageLabel.fontSize = 3;
            damageLabel.fontStyle = TMPro.FontStyles.Bold;
            damageLabel.color = Color.white;
            damageLabel.outlineWidth = 0.25f;
            damageLabel.outlineColor = Color.black;
            damageLabel.sortingOrder = 20; // Above blocks, borders, and shield icons.
            damageLabel.rectTransform.sizeDelta = new Vector2(1f, 1f);
        }

        damageLabel.text = damage.ToString();
        damageLabel.gameObject.SetActive(true);
    }

    public void SetHighlight(bool active, Color highlightColor)
    {
        if (slotRenderer != null)
        {
            slotRenderer.color = active ? highlightColor : defaultColor;
        }

        if (currentBlock != null)
        {
            currentBlock.SetHighlight(active, highlightColor);
        }
    }
}