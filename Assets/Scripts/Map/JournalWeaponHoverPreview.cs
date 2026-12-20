using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Displays a weapon's cell footprint grid fitted inside its circular Journal weapon slot while hovered,
/// temporarily fading out the weapon's 2D icon.
/// </summary>
public class JournalWeaponHoverPreview : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
	[Header("Náhľadový grid (inštancia WeaponGrid v MapScene)")]
	public GridManager weaponTooltipGrid;

	[Header("Nastavenie veľkosti v krúžku")]
	public float maxPreviewScale = 0.45f;
	[Range(0.4f, 0.9f)]
	public float circleFillRatio = 0.62f;
	[Range(0f, 1f)]
	public float hoveredIconAlpha = 0f;

	private static JournalWeaponHoverPreview activeOwner;

	private DoubleClickInfoTrigger infoTrigger;
	private Image iconImage;
	private Color iconOriginalColor = Color.white;
	private bool hasSavedColor;
	private bool isHovered;
	private RectTransform slotRect;
	private readonly Vector3[] worldCorners = new Vector3[4];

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