using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dynamically pools and positions decorative background frames behind every visible relic and consumable icon
/// in the map Journal UI, adapting automatically as inventory counts change.
/// </summary>
public class JournalItemFrameDecorator : MonoBehaviour
{
	[Header("Kontajnery v PlayerSection (Relics, Consumables)")]
	public Transform[] slotContainers;

	[Header("Vizuál rámika")]
	public Sprite frameSprite;
	public Color frameColor = Color.white;
	public Image.Type imageType = Image.Type.Simple; // Switch to Sliced when using a 9-sliced frame sprite.
	[Tooltip("O koľko pixelov bude rámik väčší než samotná ikonka")]
	public Vector2 framePadding = new Vector2(18f, 18f);
	[Tooltip("Vynúti štvorcový rámik podľa dlhšej strany ikonky")]
	public bool makeSquare = true;

	private RectTransform framesParent;
	private readonly List<Image> framePool = new List<Image>();
	private readonly Vector3[] corners = new Vector3[4];

	private void Awake()
	{
		framesParent = GetComponent<RectTransform>();
	}

	private void LateUpdate()
	{
		if (framesParent == null || frameSprite == null || slotContainers == null)
		{
			HideUnused(0);
			return;
		}

		int usedCount = 0;

		for (int c = 0; c < slotContainers.Length; c++)
		{
			Transform container = slotContainers[c];
			if (container == null || !container.gameObject.activeInHierarchy) continue;

			for (int i = 0; i < container.childCount; i++)
			{
				Transform slot = container.GetChild(i);
				if (!slot.gameObject.activeInHierarchy) continue;

				Image icon = FindVisibleIcon(slot);
				if (icon == null) continue;

				Image frame = GetOrCreateFrame(usedCount++);
				PositionFrameBehind(frame, icon.rectTransform);
			}
		}

		HideUnused(usedCount);
	}

	private static Image FindVisibleIcon(Transform slot)
	{
		Transform itemSlot = slot.Find("ItemSlot");
		Image img = itemSlot != null ? itemSlot.GetComponent<Image>() : slot.GetComponent<Image>();
		if (img == null) img = slot.GetComponentInChildren<Image>(false);

		if (img == null || !img.enabled || img.sprite == null || img.color.a <= 0.05f)
			return null;

		return img;
	}

	private Image GetOrCreateFrame(int index)
	{
		while (framePool.Count <= index)
		{
			GameObject go = new GameObject($"ItemFrame_{framePool.Count}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
			RectTransform rt = go.GetComponent<RectTransform>();
			rt.SetParent(framesParent, false);
			rt.anchorMin = new Vector2(0.5f, 0.5f);
			rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);

			Image img = go.GetComponent<Image>();
			img.raycastTarget = false; // Must not block double-click info triggers on the item slots.
			framePool.Add(img);
		}

		Image frame = framePool[index];
		frame.sprite = frameSprite;
		frame.color = frameColor;
		frame.type = imageType;
		if (!frame.gameObject.activeSelf) frame.gameObject.SetActive(true);
		return frame;
	}

	private void PositionFrameBehind(Image frame, RectTransform targetRect)
	{
		targetRect.GetWorldCorners(corners);
		Vector3 minLocal = framesParent.InverseTransformPoint(corners[0]);
		Vector3 maxLocal = framesParent.InverseTransformPoint(corners[2]);

		Vector2 center = (minLocal + maxLocal) * 0.5f;
		Vector2 size = new Vector2(
			Mathf.Abs(maxLocal.x - minLocal.x),
			Mathf.Abs(maxLocal.y - minLocal.y)
		);

		if (makeSquare)
		{
			float side = Mathf.Max(size.x, size.y);
			size = new Vector2(side, side);
		}

		size += framePadding;

		RectTransform rt = frame.rectTransform;
		rt.localScale = Vector3.one;
		rt.localPosition = new Vector3(center.x, center.y, 0f);
		rt.sizeDelta = size;
	}

	private void HideUnused(int usedCount)
	{
		for (int i = usedCount; i < framePool.Count; i++)
		{
			if (framePool[i] != null && framePool[i].gameObject.activeSelf)
				framePool[i].gameObject.SetActive(false);
		}
	}
}