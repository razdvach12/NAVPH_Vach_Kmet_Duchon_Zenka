using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Displays a weapon's cell footprint grid fitted inside its circular Journal weapon slot while hovered,
// temporarily fading out the weapon's 2D icon.
public class JournalWeaponHoverPreview : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
	[Header("Preview grid (WeaponGrid instance in MapScene)")]
	public GridManager weaponTooltipGrid;

	[Header("Size settings inside the circle")]
	public float maxPreviewScale = 0.45f;
	[Range(0.4f, 0.9f)]
	public float circleFillRatio = 0.62f;
	[Range(0f, 1f)]
	public float hoveredIconAlpha = 0f;

	[Header("Stamina cost (column to the right of the circle)")]
	[Tooltip("Stamina icon (STAMINA_0 from Assets/UI/Grid/STAMINA.png).")]
	public Sprite staminaSprite;
	[Tooltip("Slot under the icon (grid_1 - same as in character selection). Empty = icon only.")]
	public Sprite staminaSlotSprite;
	[Tooltip("Maximum number of icons shown (the maximum cost in the game is 4).")]
	public int maxStaminaIcons = 4;
	[Tooltip("Size of one icon relative to the circle height.")]
	[Range(0.1f, 0.4f)]
	public float staminaIconSizeRatio = 0.24f;
	[Tooltip("Gap between the circle and the column (relative to the circle height).")]
	[Range(0f, 0.3f)]
	public float staminaColumnGapRatio = 0.05f;
	[Tooltip("The stamina icon is this much smaller than the slot under it.")]
	[Range(0.5f, 1f)]
	public float staminaIconInset = 0.92f;

	private static JournalWeaponHoverPreview activeOwner;

	private DoubleClickInfoTrigger infoTrigger;
	private Image iconImage;
	private Color iconOriginalColor = Color.white;
	private bool hasSavedColor;
	private bool isHovered;
	private RectTransform slotRect;
	private readonly Vector3[] worldCorners = new Vector3[4];

	private RectTransform staminaColumn;
	private int shownStaminaCost = -1;
	private Vector2 shownSlotSize;

	private void Awake()
	{
		slotRect = GetComponent<RectTransform>();
	}

	public void OnPointerEnter(PointerEventData eventData)
	{
		GridPreset preset = GetCurrentWeaponPreset();
		if (preset == null || weaponTooltipGrid == null) return;

		isHovered = true;
		activeOwner = this;

		SetIconVisible(false);

		weaponTooltipGrid.gameObject.SetActive(true);
		weaponTooltipGrid.isPlayerGrid = true;
		weaponTooltipGrid.SetShowMaxHpOutline(false);
		weaponTooltipGrid.GenerateSingleGrid(preset);

		FitGridIntoCircle();
	}

	public void OnPointerExit(PointerEventData eventData)
	{
		HidePreview();
	}

	private void LateUpdate()
	{
		UpdateStaminaColumn();

		if (isHovered && activeOwner == this && weaponTooltipGrid != null && weaponTooltipGrid.gameObject.activeSelf)
		{
			FitGridIntoCircle();
		}
	}

	private void OnDisable()
	{
		HidePreview();
	}

	private void HidePreview()
	{
		if (!isHovered && activeOwner != this) return;

		isHovered = false;
		SetIconVisible(true);

		if (activeOwner == this)
		{
			activeOwner = null;
			if (weaponTooltipGrid != null)
			{
				weaponTooltipGrid.gameObject.SetActive(false);
			}
		}
	}

	// --- STAMINA COST ---

	// Column of icons to the right of the circle = CURRENT weapon cost (it can go up after upgrades), at most maxStaminaIcons.
	// The icons are rebuilt only when the cost or the slot size changes.
	private void UpdateStaminaColumn()
	{
		GridPreset preset = GetCurrentWeaponPreset();
		int cost = preset != null && staminaSprite != null ? Mathf.Clamp(preset.staminaCost, 0, Mathf.Max(0, maxStaminaIcons)) : 0;
		Vector2 slotSize = slotRect != null ? slotRect.rect.size : Vector2.zero;

		if (cost == shownStaminaCost && slotSize == shownSlotSize) return;
		shownStaminaCost = cost;
		shownSlotSize = slotSize;

		if (cost == 0 || slotRect == null)
		{
			if (staminaColumn != null) staminaColumn.gameObject.SetActive(false);
			return;
		}

		if (staminaColumn == null) staminaColumn = CreateStaminaColumn();
		staminaColumn.gameObject.SetActive(true);

		Rect rect = slotRect.rect;
		float circle = rect.height;
		float size = Mathf.Min(circle * staminaIconSizeRatio, circle * 0.98f / cost);
		float spacing = size * 1.06f;

		// The column is vertically centered on the circle, right next to it
		staminaColumn.localPosition = new Vector3(rect.xMax + circle * staminaColumnGapRatio + size * 0.5f, rect.center.y, 0f);
		staminaColumn.sizeDelta = new Vector2(size, spacing * cost);

		float topY = (cost - 1) * 0.5f * spacing;
		for (int i = 0; i < Mathf.Max(cost, staminaColumn.childCount); i++)
		{
			RectTransform icon = i < staminaColumn.childCount ? (RectTransform)staminaColumn.GetChild(i) : CreateStaminaIcon(i);
			bool visible = i < cost;
			icon.gameObject.SetActive(visible);
			if (!visible) continue;

			icon.sizeDelta = new Vector2(size, size);
			icon.anchoredPosition = new Vector2(0f, topY - i * spacing);
		}
	}

	private RectTransform CreateStaminaColumn()
	{
		GameObject go = new GameObject("StaminaCost", typeof(RectTransform));
		RectTransform rt = (RectTransform)go.transform;
		rt.SetParent(transform, false);
		rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);

		// If the slot has a layout, the column must not move it
		go.AddComponent<LayoutElement>().ignoreLayout = true;
		return rt;
	}

	private RectTransform CreateStaminaIcon(int index)
	{
		GameObject go = new GameObject($"Stamina_{index + 1}", typeof(RectTransform));
		RectTransform rt = (RectTransform)go.transform;
		rt.SetParent(staminaColumn, false);
		rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);

		Image back = null;
		if (staminaSlotSprite != null)
		{
			back = go.AddComponent<Image>();
			back.sprite = staminaSlotSprite;
			back.preserveAspect = true;
			back.raycastTarget = false; // must not block hovering / double-clicking the weapon
		}

		GameObject front = new GameObject("Icon", typeof(RectTransform));
		RectTransform frt = (RectTransform)front.transform;
		frt.SetParent(rt, false);
		frt.anchorMin = Vector2.zero;
		frt.anchorMax = Vector2.one;
		float inset = (1f - (back != null ? staminaIconInset : 1f)) * 0.5f;
		frt.anchorMin = new Vector2(inset, inset);
		frt.anchorMax = new Vector2(1f - inset, 1f - inset);
		frt.offsetMin = frt.offsetMax = Vector2.zero;

		Image img = front.AddComponent<Image>();
		img.sprite = staminaSprite;
		img.preserveAspect = true;
		img.raycastTarget = false;
		return rt;
	}

#if UNITY_EDITOR
	// When the script is added (or Reset in the Inspector), the icons are filled in automatically
	private void Reset() => FillDefaultStaminaSprites();

	private void FillDefaultStaminaSprites()
	{
		if (staminaSprite == null) staminaSprite = LoadSprite("Assets/UI/Grid/STAMINA.png");
		if (staminaSlotSprite == null) staminaSlotSprite = LoadSprite("Assets/UI/Grid/grid_1.png");
	}

	private static Sprite LoadSprite(string path)
	{
		foreach (Object asset in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
		{
			if (asset is Sprite sprite) return sprite;
		}
		return null;
	}
#endif

	private GridPreset GetCurrentWeaponPreset()
	{
		if (infoTrigger == null) infoTrigger = GetComponent<DoubleClickInfoTrigger>();
		return infoTrigger != null ? infoTrigger.weaponPreset : null;
	}

	private void SetIconVisible(bool visible)
	{
		if (iconImage == null)
		{
			Transform itemSlotTr = transform.Find("ItemSlot");
			if (itemSlotTr != null) iconImage = itemSlotTr.GetComponent<Image>();
		}
		if (iconImage == null) return;

		if (!hasSavedColor)
		{
			iconOriginalColor = iconImage.color;
			hasSavedColor = true;
		}

		Color c = iconOriginalColor;
		c.a = visible ? iconOriginalColor.a : hoveredIconAlpha;
		iconImage.color = c;
	}

	private void FitGridIntoCircle()
	{
		if (slotRect == null || weaponTooltipGrid == null) return;

		slotRect.GetWorldCorners(worldCorners);
		Vector3 center = (worldCorners[0] + worldCorners[2]) * 0.5f;
		Vector3 size = new Vector3(
			Mathf.Abs(worldCorners[2].x - worldCorners[0].x),
			Mathf.Abs(worldCorners[2].y - worldCorners[0].y),
			1f
		);

		Bounds circleBounds = new Bounds(new Vector3(center.x, center.y, 0f), size);
		weaponTooltipGrid.FitInsideBounds(circleBounds, maxPreviewScale, circleFillRatio);

		Vector3 pos = weaponTooltipGrid.transform.position;
		weaponTooltipGrid.transform.position = new Vector3(pos.x, pos.y, 0f);
	}
}