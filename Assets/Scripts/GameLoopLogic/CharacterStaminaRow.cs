using UnityEngine;
using UnityEngine.UI;

// Dá sa na objekt, ktorý obsahuje rad ikoniek staminy (napr. v IceDescription).
// Pri štarte scény vykreslí presne toľko ikoniek, koľko má postava 'startingStamina' v StartingStat presete.
// Ako vzor sa použije prvá ikonka (prvé dieťa) - stačí v scéne nechať jednu alebo viac ikoniek.
public class CharacterStaminaRow : MonoBehaviour
{
    [Tooltip("Preset postavy (Assets/Presets/StartingStat), z ktorého sa berie startingStamina.")]
    public CharacterData character;

    [Tooltip("Vzdialenosť medzi ikonkami (lokálne súradnice). Použije sa len ak sú v rade menej ako 2 ikonky " +
             "a objekt nemá Layout Group - inak sa medzera zistí z pozícií prvých dvoch ikoniek.")]
    public Vector3 fallbackSpacing = new Vector3(40f, 0f, 0f);

    [Tooltip("Rad sa vycentruje okolo pôvodného stredu ikoniek. Ak je vypnuté, rastie doprava od prvej ikonky.")]
    public bool keepCentered = true;

    private void Start()
    {
        Refresh();
    }

    public void Refresh()
    {
        if (character == null)
        {
            Debug.LogWarning($"CharacterStaminaRow na '{name}': nie je priradený CharacterData preset.", this);
            return;
        }
        if (transform.childCount == 0)
        {
            Debug.LogWarning($"CharacterStaminaRow na '{name}': chýba aspoň jedna ikonka staminy ako dieťa (slúži ako vzor).", this);
            return;
        }

        int count = Mathf.Max(0, character.startingStamina);
        bool hasLayoutGroup = GetComponent<LayoutGroup>() != null;

        Transform template = transform.GetChild(0);
        Vector3 firstPos = template.localPosition;
        Vector3 spacing = transform.childCount >= 2
            ? transform.GetChild(1).localPosition - firstPos
            : fallbackSpacing;

        // Pôvodný stred radu, aby sa nový rad vycentroval na to isté miesto
        Vector3 center = firstPos + spacing * (transform.childCount - 1) * 0.5f;

        // Pridanie chýbajúcich ikoniek
        while (transform.childCount < count)
        {
            Transform icon = Instantiate(template, transform, false);
            icon.name = $"{template.name} ({transform.childCount - 1})";
        }

        // Odstránenie prebytočných ikoniek (vzor - prvé dieťa - sa iba skryje, ak má postava 0 staminy)
        for (int i = transform.childCount - 1; i >= Mathf.Max(count, 1); i--)
        {
            Transform extra = transform.GetChild(i);
            extra.SetParent(null);
            Destroy(extra.gameObject);
        }
        template.gameObject.SetActive(count > 0);

        // Pri Layout Group sa o rozmiestnenie postará Unity samo
        if (hasLayoutGroup) return;

        Vector3 start = keepCentered ? center - spacing * (count - 1) * 0.5f : firstPos;
        for (int i = 0; i < transform.childCount; i++)
        {
            transform.GetChild(i).localPosition = start + spacing * i;
        }
    }
}
