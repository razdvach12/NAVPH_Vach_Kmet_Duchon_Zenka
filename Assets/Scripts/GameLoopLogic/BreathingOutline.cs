using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Animates a pulsing ("breathing") shader outline on a UI Image (e.g. HealingPot in MeadowScene).
/// Hovering switches the outline to a steady intensity; clicking smoothly fades it out permanently.
/// </summary>
[RequireComponent(typeof(Image))]
public class BreathingOutline : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
	private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
	private static readonly int OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");

	[Tooltip("Material using the outline shader (e.g. HealingPotOutlineMat). Base color is read from it.")]
	public Material outlineMaterial;

	[Tooltip("Outline thickness in texture pixels. Can be tweaked at runtime in Play Mode.")]
	[Range(0f, 10f)]
	public float outlineThickness = 4f;

	[Header("Breathing")]
	[Tooltip("Duration of one full inhale + exhale cycle in seconds.")]
	public float breathDuration = 2.5f;
	[Tooltip("Lowest outline intensity during the breathing cycle (0 = fully invisible, 1 = always full).")]
	[Range(0f, 1f)]
	public float minIntensity = 0.15f;
	[Tooltip("Time in seconds for the outline to fade out after clicking.")]
	public float fadeOutDuration = 0.4f;

	[Header("Hover")]
	[Tooltip("Outline intensity while hovered (1 = full steady glow without pulsing).")]
	[Range(0f, 1f)]
	public float hoverIntensity = 1f;
	[Tooltip("Transition time in seconds between breathing and hover intensity.")]
	public float hoverBlendDuration = 0.15f;

	private Material instance;
	private Color baseColor;
	private bool clicked;
	private bool hovered;
	private float hoverBlend;   // 0 = breathing, 1 = steady hover highlight
	private float fadeOut = 1f; // 1 = outline active, 0 = fully faded out

	private void Awake()
	{
		Image image = GetComponent<Image>();
		Material source = outlineMaterial != null ? outlineMaterial : image.material;
		if (source == null || !source.HasProperty(OutlineThicknessId))
		{
			Debug.LogWarning($"BreathingOutline on '{name}': missing material with outline shader (Custom/SpriteOutline).", this);
			enabled = false;
			return;
		}

		// Instantiate a per-object material copy so animated alpha changes do not affect shared materials.
		instance = new Material(source);
		image.material = instance;
		baseColor = source.GetColor(OutlineColorId);
	}

	public void OnPointerClick(PointerEventData eventData)
	{
		clicked = true;
	}

	public void OnPointerEnter(PointerEventData eventData) => hovered = true;
	public void OnPointerExit(PointerEventData eventData) => hovered = false;
	private void OnDisable() => hovered = false;

	private void Update()
	{
		if (instance == null) return;

		if (clicked)
		{
			fadeOut = fadeOutDuration > 0f ? Mathf.MoveTowards(fadeOut, 0f, Time.unscaledDeltaTime / fadeOutDuration) : 0f;
		}

		// Remap cosine wave to 0..1 and smoothstep it for a gentle breathing rhythm.
		float wave = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f / Mathf.Max(0.1f, breathDuration));
		wave = Mathf.SmoothStep(0f, 1f, wave);
		float breathing = Mathf.Lerp(minIntensity, 1f, wave);

		// Smoothly pause breathing and lock onto the hover intensity while pointed at.
		float blendSpeed = hoverBlendDuration > 0f ? Time.unscaledDeltaTime / hoverBlendDuration : 1f;
		hoverBlend = Mathf.MoveTowards(hoverBlend, hovered ? 1f : 0f, blendSpeed);

		float intensity = Mathf.Lerp(breathing, hoverIntensity, hoverBlend) * fadeOut;

		Color c = baseColor;
		c.a = baseColor.a * intensity;
		instance.SetColor(OutlineColorId, c);
		instance.SetFloat(OutlineThicknessId, fadeOut > 0f ? outlineThickness : 0f);

		// Stop running Update once the post-click fade-out completes.
		if (clicked && fadeOut <= 0f) enabled = false;
	}

	private void OnDestroy()
	{
		if (instance != null) Destroy(instance);
	}
}