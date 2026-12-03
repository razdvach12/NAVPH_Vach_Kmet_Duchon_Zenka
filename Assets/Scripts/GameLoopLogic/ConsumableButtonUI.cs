using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class ConsumableButtonUI : MonoBehaviour, IPointerClickHandler
{
    [Header("Consumable v tomto slote (null = prázdny slot)")]
    public ConsumableData consumable;

    [Header("References")]
    public TurnManager turnManager;
    public WeaponTargetingController targetingController; // Ak nie je nastavený, nájde sa automaticky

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

    // Nastaví ikonu podľa priradeného predmetu
    public void Refresh()
    {
        Sprite icon = consumable != null ? consumable.icon : null;
        if (spriteRenderer != null) spriteRenderer.sprite = icon;
        if (uiImage != null && icon != null)
        {
            uiImage.sprite = icon;
            uiImage.preserveAspect = true; // Ikona sa neroztiahne podľa tvaru slotu
        }
    }

    // Pre UI objekty v Canvase (napr. PotionSlot v PlayerSection)
    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
        HandleClick();
    }

    // Pre 2D sprity v scéne (potrebný collider)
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

        // Okamžité consumables (Smoke Bomb, Mystic Powder) počkajú krátku chvíľu, aby dvojklik nespustil ich efekt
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

            // Consumables s tvarom
            case ConsumableEffect.HealPlayer:
            case ConsumableEffect.DamageEnemy:
                if (!turnManager.HasStamina(consumable.staminaCost)) return;
                if (targetingController == null) targetingController = FindAnyObjectByType<WeaponTargetingController>();
                if (targetingController == null) return;

                GridPreset shape = consumable.GetRandomShape();
                if (shape == null)
                {
                    Debug.LogWarning($"Consumable '{consumable.name}' nemá nastavené žiadne consumableShapes.");
                    return;
                }
                targetingController.SelectConsumable(shape, this);
                break;

            case ConsumableEffect.Flee:
                if (!turnManager.HasStamina(consumable.staminaCost)) return;
                if (!turnManager.CanFlee) return; // Pri finálnom bossovi Smoke Bomb nič neurobí (ani sa nespotrebuje)
                ConsumeItem();
                turnManager.TryFlee();
                break;
        }
    }

    // Spotrebuje predmet
    public void ConsumeItem()
    {
        if (consumable == null) return;

        ConsumableData used = consumable;
        consumable = null;
        Refresh();

        if (PlayerStats.Instance != null) PlayerStats.Instance.RemoveConsumable(used);
    }
}
