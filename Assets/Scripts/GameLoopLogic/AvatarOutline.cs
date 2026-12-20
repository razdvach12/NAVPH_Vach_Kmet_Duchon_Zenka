using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Highlights a UI Image avatar with a shader-based outline when selected.
/// Only one avatar can display an active outline at a time.
/// </summary>
[RequireComponent(typeof(Image))]
public class AvatarOutline : MonoBehaviour, IPointerClickHandler
{
	private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
	private static readonly int OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");

	// Tracks the currently highlighted avatar so only one outline is visible at a time.
	private static AvatarOutline selected;

	[Tooltip("Material using the outline shader. If left empty, the Image's current material is used.")]
	public Material outlineMaterial;

	[Tooltip("Outline color for this avatar.")]
	public Color outlineColor = new Color(1f, 0.85f, 0.3f, 1f);

	[Tooltip("Outline thickness in pixels when this avatar is selected.")]
	[Range(0f, 10f)]
	public float outlineThickness = 2f;

	private Image image;
	private Material materialInstance;

	private void Awake()
	{
		image = GetComponent<Image>();

		Material source = outlineMaterial != null ? outlineMaterial : image.material;
		if (source == null || !source.HasProperty(OutlineThicknessId))
		{
			Debug.LogWarning($"AvatarOutline on '{name}': material does not have the outline shader (Custom/SpriteOutline).", this);
			return;
		}

		// Instantiate a per-object material copy so toggling the outline does not affect other avatars.
		materialInstance = new Material(source);
		image.material = materialInstance;

		ApplyOutline(false);
	}

	public void OnPointerClick(PointerEventData eventData)
	{
		Select();
	}

	/// <summary>
	/// Selects this avatar, enabling its outline and hiding the previously selected avatar's outline.
	/// Can also be invoked from code or a UI Button's OnClick event.
	/// </summary>
	public void Select()
	{
		if (selected != null && selected != this)
		{
			selected.ApplyOutline(false);
		}

		selected = this;
		ApplyOutline(true);
	}

	/// <summary>
	/// Updates the outline color at runtime and refreshes it immediately if currently selected.
	/// </summary>
	public void SetOutlineColor(Color color)
	{
		outlineColor = color;
		ApplyOutline(selected == this);
	}

	private void ApplyOutline(bool visible)
	{
		if (materialInstance == null) return;

		materialInstance.SetColor(OutlineColorId, outlineColor);
		materialInstance.SetFloat(OutlineThicknessId, visible ? outlineThickness : 0f);
	}

#if UNITY_EDITOR
    // Reflect Inspector color/thickness tweaks immediately while testing in Play Mode.
    private void OnValidate()
    {
        if (Application.isPlaying) ApplyOutline(selected == this);
    }
#endif

	private void OnDestroy()
	{
		if (selected == this) selected = null;
		if (materialInstance != null) Destroy(materialInstance);
	}
}