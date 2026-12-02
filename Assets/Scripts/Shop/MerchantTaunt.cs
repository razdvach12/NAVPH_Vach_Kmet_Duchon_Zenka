using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Keď si hráč chce kúpiť niečo, na čo nemá peniaze, obchodník sa mu vysmeje:
//  • v jeho rečovej bubline (ItemDesctiptionTextBubble) sa objaví náhodný uštipačný text
//  • bublina pri tom "vyskočí" (BubblePop) a obchodník sa zasmeje (pár poskokov)
// Po chvíli sa bublina vráti k popisu predmetu (ak je nad ním myš), inak zmizne.
// Vytvorí sa sám pri prvom posmešku - netreba ho dávať do scény.
public class MerchantTaunt : MonoBehaviour
{
    // {0} = koľko goldov chýba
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

    public static void Taunt(ShopSlotUI slot, int missingGold)
    {
        // Mimo obchodu (napr. ChestScene bez bubliny) sa nič nedeje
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
        if (Lines.Length > 1 && index == lastLine) index = (index + 1) % Lines.Length; // neopakuj ten istý hneď za sebou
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
        // Vyskočenie bubliny rieši BubblePop (spustí ho ItemDescriptionBubble.ShowCustom)
        merchant = FindMerchantPortrait();
        if (merchant != null) merchantBaseScale = merchant.localScale;

        float t = 0f;
        const float laughTime = 0.7f;  // obchodník sa smeje
        while (t < showDuration)
        {
            t += Time.unscaledDeltaTime;

            // Obchodník: tri rýchle "pohupnutia" od smiechu, postupne slabnú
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

    // V obchode je obchodník prvý portrét v UpperPart (ShopUIController ho tam nastaví)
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
