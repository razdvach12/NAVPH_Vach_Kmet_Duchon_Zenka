using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Triggers a mocking merchant speech bubble (<see cref="ItemDescriptionBubble"/>) with a laughing portrait bounce
/// whenever the player attempts to buy a shop item without enough gold. Self-instantiates on first use.
/// </summary>
public class MerchantTaunt : MonoBehaviour
{
    // {0} is replaced with the missing gold amount.
    private static readonly string[] Lines =
    {
        "Ha! With that purse? I've seen beggars with deeper pockets.",
        "Gold first, hero. Charity is two villages over.",
        "Cute. Come back when your coins stop echoing.",
        "My pet rat carries more gold than you.",
        "You're {0} gold short. So... a lot short.",
        "Window shopping, are we? The window is free. That isn't.",
        "I'd offer a discount, but you'd still be broke.",
        "Bold of you to shop with empty pockets.",
        "Go slay something rich and come back.",
        "Touching costs extra. And you can't even afford looking.",
        "{0} more gold and it's yours. So, never then?",
        "Did you just try to pay me with hopes and dreams?",
    };

    [Tooltip("Ako dlho (v sekundách) obchodník hovorí posmešok")]
    public float showDuration = 2.6f;

    private static MerchantTaunt instance;
    private static int lastLine = -1;

    private Coroutine running;
    private RectTransform merchant;
    private Vector3 merchantBaseScale;

    /// <summary>
    /// Displays a non-repeating taunt line in the merchant's speech bubble and plays a brief laughing hop on the merchant portrait.
    /// </summary>
    public static void Taunt(ShopSlotUI slot, int missingGold)
    {
        // Do nothing outside the shop (e.g., ChestScene has no merchant speech bubble).
        if (ItemDescriptionBubble.BubbleObject == null) return;

        if (instance == null)
        {
            instance = new GameObject("MerchantTaunt").AddComponent<MerchantTaunt>();
        }
        instance.Play(missingGold);
    }

    private static string PickLine(int missingGold)
    {
        int index = Random.Range(0, Lines.Length);
        if (Lines.Length > 1 && index == lastLine) index = (index + 1) % Lines.Length; // Avoid repeating the exact same line twice in a row.
        lastLine = index;
        return string.Format(Lines[index], missingGold);
    }

    private void Play(int missingGold)
    {
        if (!ItemDescriptionBubble.ShowCustom(PickLine(missingGold))) return;

        if (running != null)
        {
            StopCoroutine(running);
            RestoreScales();
        }
        running = StartCoroutine(TauntRoutine());
    }

    private IEnumerator TauntRoutine()
    {
        // Bubble pop-in is triggered automatically by ItemDescriptionBubble.ShowCustom.
        merchant = FindMerchantPortrait();
        if (merchant != null) merchantBaseScale = merchant.localScale;

        float t = 0f;
        const float laughTime = 0.7f;  // Duration of the merchant's laughing hops.
        while (t < showDuration)
        {
            t += Time.unscaledDeltaTime;

            // Animate three decaying squash-and-stretch hops on the merchant portrait.
            if (merchant != null)
            {
                if (t < laughTime)
                {
                    float fade = 1f - t / laughTime;
                    float hop = Mathf.Abs(Mathf.Sin(t / laughTime * Mathf.PI * 3f)) * 0.06f * fade;
                    merchant.localScale = new Vector3(
                        merchantBaseScale.x * (1f - hop * 0.5f),
                        merchantBaseScale.y * (1f + hop),
                        merchantBaseScale.z);
                }
                else
                {
                    merchant.localScale = merchantBaseScale;
                }
            }

            yield return null;
        }

        RestoreScales();
        running = null;
        ItemDescriptionBubble.EndCustom();
    }

    private void RestoreScales()
    {
        if (merchant != null) merchant.localScale = merchantBaseScale;
    }

    private void OnDisable()
    {
        RestoreScales();
    }

    // In ShopScene, the merchant occupies the first active portrait slot inside UpperPart (populated by ShopUIController).
    private static RectTransform FindMerchantPortrait()
    {
        ShopUIController ui = FindAnyObjectByType<ShopUIController>();
        if (ui == null || ui.EnemyPortraitImages == null) return null;

        foreach (Image img in ui.EnemyPortraitImages)
        {
            if (img != null && img.gameObject.activeInHierarchy) return img.rectTransform;
        }
        return null;
    }
}
