using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Populates a row of stamina icons (e.g. inside a character description panel)
/// to match the character's <see cref="CharacterData.startingStamina"/>.
/// Uses the first child as a template to clone or trim icons on startup.
/// </summary>
public class CharacterStaminaRow : MonoBehaviour
{
	[Tooltip("Character preset (Assets/Presets/StartingStat) providing the startingStamina count.")]
	public CharacterData character;

	[Tooltip("Local-space offset between icons. Used only when fewer than 2 child icons exist and no Layout Group is attached; otherwise spacing is derived from the first two children.")]
	public Vector3 fallbackSpacing = new Vector3(40f, 0f, 0f);

	[Tooltip("Re-centers the row around its original midpoint. When disabled, icons grow outward from the first icon's position.")]
	public bool keepCentered = true;

	private void Start()
	{
		Refresh();
	}

	/// <summary>
	/// Adjusts the child icon count and positions to match the assigned character's starting stamina.
	/// </summary>
	public void Refresh()
	{
		if (character == null)
		{
			Debug.LogWarning($"CharacterStaminaRow on '{name}': no CharacterData preset assigned.", this);
			return;
		}
		if (transform.childCount == 0)
		{
			Debug.LogWarning($"CharacterStaminaRow on '{name}': requires at least one child stamina icon to use as a template.", this);
			return;
		}

		int count = Mathf.Max(0, character.startingStamina);
		bool hasLayoutGroup = GetComponent<LayoutGroup>() != null;

		Transform template = transform.GetChild(0);
		Vector3 firstPos = template.localPosition;
		Vector3 spacing = transform.childCount >= 2
			? transform.GetChild(1).localPosition - firstPos
			: fallbackSpacing;

		// Preserve the original visual midpoint so the resized row stays centered in the same spot.
		Vector3 center = firstPos + spacing * (transform.childCount - 1) * 0.5f;

		// Spawn missing icons by cloning the first child template.
		while (transform.childCount < count)
		{
			Transform icon = Instantiate(template, transform, false);
			icon.name = $"{template.name} ({transform.childCount - 1})";
		}

		// Remove surplus icons; keep the first child alive as a template and simply hide it when count is 0.
		// Detach before Destroy so transform.childCount updates immediately for the positioning loop below.
		for (int i = transform.childCount - 1; i >= Mathf.Max(count, 1); i--)
		{
			Transform extra = transform.GetChild(i);
			extra.SetParent(null);
			Destroy(extra.gameObject);
		}
		template.gameObject.SetActive(count > 0);

		// Let Unity's LayoutGroup handle icon placement if one is attached.
		if (hasLayoutGroup) return;

		Vector3 start = keepCentered ? center - spacing * (count - 1) * 0.5f : firstPos;
		for (int i = 0; i < transform.childCount; i++)
		{
			transform.GetChild(i).localPosition = start + spacing * i;
		}
	}
}