using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Bublina s popisom predmetu v obchode (objekt ItemDesctiptionTextBubble v ShopScene).
// Je skrytá a ukáže sa iba počas hoveru nad predmetom (volá ShopSlotUI). Ak bublina v scéne nie je
// (napr. ChestScene), nerobí nič.
public static class ItemDescriptionBubble
{
    public const int MaxLength = 125;

    // Názvy objektov v scéne (vrátane pôvodných preklepov)
    private static readonly string[] BubbleNames = { "ItemDesctiptionTextBubble", "ItemDescriptionTextBubble" };
    private static readonly string[] TextNames = { "DescrioptionText", "DescriptionText" };

    private static GameObject bubble;
    private static TMP_Text text;
    private static ShopSlotUI shownFor;

    // Kým obchodník hovorí vlastný text (posmešok), hover ho neprepíše
    private static bool customLocked;

    public static GameObject BubbleObject => Resolve() ? bubble : null;

    public static void Show(ShopSlotUI slot)
    {
        if (slot == null || slot.assignedItem == null || !Resolve()) return;

        shownFor = slot;
        if (customLocked) return; // popis sa ukáže, až obchodník dohovorí

        text.text = Limit(BuildText(slot.assignedItem));
        bubble.SetActive(true);
        Pop();
    }

    private static void Pop()
    {
        BubblePop pop = bubble.GetComponent<BubblePop>();
        if (pop == null) pop = bubble.AddComponent<BubblePop>();
        pop.Pop();
    }

    // Skryje bublinu (slot = null skryje vždy, inak iba ak patrí tomuto slotu)
    public static void Hide(ShopSlotUI slot = null)
    {
        if (slot != null && slot != shownFor) return;
        shownFor = null;
        if (customLocked) return; // posmešok dobehne do konca
        if (Resolve()) bubble.SetActive(false);
    }

    // Obchodník povie vlastný text (bez skracovania na MaxLength). Vráti false, ak bublina v scéne nie je.
    public static bool ShowCustom(string message)
    {
        if (!Resolve()) return false;
        customLocked = true;
        text.text = message;
        bubble.SetActive(true);
        Pop();
        return true;
    }

    // Koniec vlastného textu - ak je myš stále nad predmetom, vráti sa jeho popis, inak sa bublina skryje
    public static void EndCustom()
    {
        customLocked = false;
        if (!Resolve()) return;

        if (shownFor != null && shownFor.isActiveAndEnabled && shownFor.assignedItem != null) Show(shownFor);
        else
        {
            shownFor = null;
            bubble.SetActive(false);
        }
    }

    // Zbrane, consumables a relikvie majú na začiatku meno ("Lucky Bear: +30% ..."), upgrady iba popis
    private static string BuildText(ItemData item)
    {
        string itemName = item.itemName != null ? item.itemName.Trim() : "";
        string description = item.description != null ? item.description.Trim() : "";

        if (description.Length == 0) return itemName;
        if (item.itemType == ItemType.Upgrade || itemName.Length == 0) return description;
        return $"{itemName}: {description}";
    }

    public static string Limit(string value)
    {
        value = value.Trim();
        if (value.Length <= MaxLength) return value;
        return value.Substring(0, MaxLength - 3).TrimEnd() + "...";
    }

    // Nájde bublinu v aktuálnej scéne (aj vypnutú); po zmene scény sa hľadá znova
    private static bool Resolve()
    {
        if (bubble != null && text != null) return true;

        bubble = null;
        text = null;
        customLocked = false; // nová scéna - prípadný rozbehnutý posmešok zo starej scény už neplatí
        foreach (RectTransform rect in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include))
        {
            if (System.Array.IndexOf(BubbleNames, rect.name) < 0) continue;
            bubble = rect.gameObject;
            break;
        }
        if (bubble == null) return false;

        TMP_Text[] texts = bubble.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text t in texts)
        {
            if (System.Array.IndexOf(TextNames, t.name) >= 0 || (t.transform.parent != null && System.Array.IndexOf(TextNames, t.transform.parent.name) >= 0))
            {
                text = t;
                break;
            }
        }
        if (text == null && texts.Length > 0) text = texts[0];
        if (text == null)
        {
            bubble = null;
            return false;
        }

        // Bublina nesmie zachytávať myš, inak by "ukradla" hover predmetu pod ňou a blikala
        foreach (Graphic g in bubble.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        return true;
    }
}
