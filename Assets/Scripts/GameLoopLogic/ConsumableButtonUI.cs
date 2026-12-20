using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Interactive slot controller for a consumable item. Supports both UI (Canvas) and 2D world sprites,
/// handling single-click usage and double-click inspection via <see cref="PlayerInfoBubble"/>.
/// </summary>
public class ConsumableButtonUI : MonoBehaviour, IPointerClickHandler
{
	[Header("Consumable in This Slot (null = empty slot)")]
	public ConsumableData consumable;

	[Header("References")]
	public TurnManager turnManager;
	[Tooltip("Auto-discovered at runtime if left unassigned.")]
	public WeaponTargetingController targetingController;

	private SpriteRenderer spriteRenderer;
	private Image uiImage;

	private float lastClickTime = -10f;
	private Coroutine pendingUseCoroutine;

	private void Awake()
	{
		spriteRenderer = GetComponent<SpriteRenderer>();
		uiImage = GetComponent<Image>();
		Refresh();
	}

	private void OnDisable()
	{
		CancelPendingUse();
		lastClickTime = -10f;
	}

	/// <summary>
	/// Updates the slot's visual icon to match the currently assigned consumable.
	/// </summary>
	public void Refresh()
	{
		Sprite icon = consumable != null ? consumable.icon : null;
		if (spriteRenderer != null) spriteRenderer.sprite = icon;
		if (uiImage != null && icon != null)
		{
			uiImage.sprite = icon;
			uiImage.preserveAspect = true; // Prevent stretching non-square icons to fit the slot rect
		}
	}

	// Handles clicks on Canvas UI elements (e.g. PotionSlot in PlayerSection).
	public void OnPointerClick(PointerEventData eventData)
	{
		if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
		HandleClick();
	}

	// Handles clicks on 2D world-space sprites (requires a Collider2D).
	private void OnMouseDown() => HandleClick();

	private void HandleClick()
	{
		if (consumable == null) return;

		float now = Time.unscaledTime;
		if ((now - lastClickTime) <= PlayerInfoBubble.DoubleClickDelay)
		{
			lastClickTime = -10f;
			CancelPendingUse();
			if (targetingController != null) targetingController.CancelSelection();
			PlayerInfoBubble.ShowItem(consumable);
			return;
		}

		lastClickTime = now;

		if (turnManager == null) return;

		// Delay instant-effect consumables briefly so a double-click to inspect doesn't accidentally trigger them.
		bool isInstant = consumable.consumableEffect == ConsumableEffect.FreeNextAttack
			|| consumable.consumableEffect == ConsumableEffect.HotPepper
			|| consumable.consumableEffect == ConsumableEffect.Flee;

		if (isInstant)
		{
			CancelPendingUse();
			pendingUseCoroutine = StartCoroutine(DelayedUseRoutine());
		}
		else
		{
			UseConsumable();
		}
	}

	private IEnumerator DelayedUseRoutine()
	{
		float wait = Mathf.Min(PlayerInfoBubble.InstantConsumableDelay, PlayerInfoBubble.DoubleClickDelay);
		if (wait > 0f) yield return new WaitForSecondsRealtime(wait);
		pendingUseCoroutine = null;
		UseConsumable();
	}

	private void CancelPendingUse()
	{
		if (pendingUseCoroutine != null)
		{
			StopCoroutine(pendingUseCoroutine);
			pendingUseCoroutine = null;
		}
	}

	/// <summary>
	/// Executes the assigned consumable's effect (instant buff/flee or entering grid targeting mode).
	/// </summary>
	public void UseConsumable()
	{
		if (consumable == null || turnManager == null) return;

		switch (consumable.consumableEffect)
		{
			case ConsumableEffect.FreeNextAttack:
				if (!turnManager.HasStamina(consumable.staminaCost)) return;
				turnManager.GrantFreeAttack();
				ConsumeItem();
				turnManager.SpendStamina(consumable.staminaCost);
				break;

			case ConsumableEffect.HotPepper:
				if (!turnManager.HasStamina(consumable.staminaCost)) return;
				turnManager.GrantNextAttackDamageBonus();
				int pepperCost = consumable.staminaCost;
				ConsumeItem();
				turnManager.SpendStamina(pepperCost);
				break;

			// Targeted consumables that require placing a shape on a grid
			case ConsumableEffect.HealPlayer:
			case ConsumableEffect.DamageEnemy:
				if (!turnManager.HasStamina(consumable.staminaCost)) return;
				if (targetingController == null) targetingController = FindAnyObjectByType<WeaponTargetingController>();
				if (targetingController == null) return;

				GridPreset shape = consumable.GetRandomShape();
				if (shape == null)
				{
					Debug.LogWarning($"Consumable '{consumable.name}' has no consumableShapes assigned.");
					return;
				}
				targetingController.SelectConsumable(shape, this);
				break;

			case ConsumableEffect.Flee:
				if (!turnManager.HasStamina(consumable.staminaCost)) return;
				if (!turnManager.CanFlee) return; // Smoke Bomb cannot be used (and is not consumed) against the final boss
				ConsumeItem();
				turnManager.TryFlee();
				break;
		}
	}

	/// <summary>
	/// Clears this slot and removes the consumable from <see cref="PlayerStats"/>.
	/// </summary>
	public void ConsumeItem()
	{
		if (consumable == null) return;

		ConsumableData used = consumable;
		consumable = null;
		Refresh();

		if (PlayerStats.Instance != null) PlayerStats.Instance.RemoveConsumable(used);
	}
}