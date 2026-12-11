using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Príbeh v StoryTimeScene - texty sa ukazujú postupne, každé kliknutie na Continue ukáže ďalší.
// Každý text (aj prvý) sa plynulo objaví a pred ďalším plynulo zmizne. Po poslednom texte prejde hra do menu (Fade).
// Klik počas fadu nečaká - aktuálny text hneď zmizne a pokračuje sa ďalším, takže sa dá príbehom rýchlo preklikať.
// Skript daj na Canvas. Ak polia nižšie necháš prázdne, texty (Story1, Story2, Story3, ...) a tlačidlo
// (ContinueButton) sa nájdu samé podľa mena.
public class StorySequence : MonoBehaviour
{
    [Tooltip("Texty príbehu v poradí, v akom sa majú ukázať. Prázdne = nájdu sa objekty Story1, Story2, ...")]
    [SerializeField] private List<GameObject> storyTexts = new List<GameObject>();

    [Tooltip("Tlačidlo Continue. Prázdne = nájde sa objekt ContinueButton")]
    [SerializeField] private Button continueButton;

    [Header("Fade")]
    [Tooltip("Ako dlho (v sekundách) sa objavuje prvý text")]
    [Min(0f)] [SerializeField] private float firstFadeInDuration = 2.8f;
    [Tooltip("Ako dlho (v sekundách) sa objavujú ďalšie texty")]
    [Min(0f)] [SerializeField] private float fadeInDuration = 1.8f;
    [Tooltip("Ako dlho (v sekundách) text mizne")]
    [Min(0f)] [SerializeField] private float fadeOutDuration = 1.5f;
    [Tooltip("O koľko sekúnd dlhšie ako zvyčajne trvá stmavnutie obrazovky pri odchode do menu")]
    [Min(0f)] [SerializeField] private float extraSceneFadeOutSeconds = 1f;
    [Tooltip("O koľko sekúnd dlhšie ako zvyčajne sa menu rozjasňuje (fade in menu)")]
    [Min(0f)] [SerializeField] private float extraMenuFadeInSeconds = 2f;

    private readonly List<CanvasGroup> groups = new List<CanvasGroup>();
    private int currentIndex = -1;
    private Coroutine running; // práve prebiehajúci fade (null = text je celý zobrazený)
    private bool started;      // prvý text už začal (loading obrazovka zmizla)
    private bool leaving;      // prechod do menu už beží

    private void Awake()
    {
        if (storyTexts.Count == 0) FindStoryTexts();
        if (continueButton == null)
        {
            GameObject buttonObject = FindSceneObject("ContinueButton");
            if (buttonObject != null) continueButton = buttonObject.GetComponentInChildren<Button>(true);
        }

        if (continueButton != null) continueButton.onClick.AddListener(OnContinueClicked);
        else Debug.LogWarning("StorySequence: v scéne chýba tlačidlo ContinueButton.");

        // Všetky texty na začiatku skryté (priehľadné)
        foreach (GameObject text in storyTexts)
        {
            CanvasGroup group = null;
            if (text != null)
            {
                group = text.GetComponent<CanvasGroup>();
                if (group == null) group = text.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                text.SetActive(false);
            }
            groups.Add(group);
        }
    }

    private IEnumerator Start()
    {
        // Ak sa do scény prišlo cez loading obrazovku, prvý text sa objaví až keď loading zmizne
        while (LoadingScene.IsBusy) yield return null;

        started = true;
        running = StartCoroutine(Run(FadeIn(0)));
    }

    // Spustí fade a po jeho skončení označí, že už nič nebeží
    private IEnumerator Run(IEnumerator fade)
    {
        yield return fade;
        running = null;
    }

    private void OnContinueClicked()
    {
        if (!started || leaving || LoadingScene.IsBusy) return;

        if (running != null)
        {
            // Klik počas fadu - hráč nemusí čakať: aktuálny text hneď zmizne a pokračuje sa ďalším
            StopCoroutine(running);
            running = null;
            HideInstantly(currentIndex);
            GoToNext();
        }
        else
        {
            // Text je celý zobrazený - plynulo zmizne a potom sa pokračuje
            running = StartCoroutine(FadeOutThenNext());
        }
    }

    // Nie cez Run() - GoToNext tu už nastaví running na nový fade a Run by ho potom prepísal na null
    private IEnumerator FadeOutThenNext()
    {
        yield return FadeOut(currentIndex);
        running = null;
        GoToNext();
    }

    private void GoToNext()
    {
        if (currentIndex + 1 < storyTexts.Count)
        {
            running = StartCoroutine(Run(FadeIn(currentIndex + 1)));
        }
        else
        {
            // Posledný text - plynulý prechod do menu, ďalšie kliky sa ignorujú
            leaving = true;
            LoadingScene.Load(SceneIds.Menu, LoadingTransition.Fade, extraSceneFadeOutSeconds, extraMenuFadeInSeconds);
        }
    }

    private void HideInstantly(int index)
    {
        if (!IsValid(index)) return;
        groups[index].alpha = 0f;
        storyTexts[index].SetActive(false);
    }

    private IEnumerator FadeIn(int index)
    {
        currentIndex = index;
        if (!IsValid(index)) yield break;

        storyTexts[index].SetActive(true);
        yield return Fade(groups[index], 0f, 1f, index == 0 ? firstFadeInDuration : fadeInDuration);
    }

    private IEnumerator FadeOut(int index)
    {
        if (!IsValid(index)) yield break;

        yield return Fade(groups[index], groups[index].alpha, 0f, fadeOutDuration);
        storyTexts[index].SetActive(false);
    }

    private static IEnumerator Fade(CanvasGroup group, float from, float to, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        group.alpha = to;
    }

    private bool IsValid(int index) => index >= 0 && index < storyTexts.Count && storyTexts[index] != null && groups[index] != null;

    // Story1, Story2, Story3, ... (aj vypnuté) - hľadá, kým ďalší v poradí neexistuje
    private void FindStoryTexts()
    {
        for (int number = 1; ; number++)
        {
            GameObject text = FindSceneObject("Story" + number);
            if (text == null) break;
            storyTexts.Add(text);
        }

        if (storyTexts.Count == 0) Debug.LogWarning("StorySequence: v scéne nie sú žiadne texty Story1, Story2, ...");
    }

    // Objekt v scéne podľa mena (aj vypnutý)
    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName && t.gameObject.scene.IsValid()) return t.gameObject;
        }
        return null;
    }
}
