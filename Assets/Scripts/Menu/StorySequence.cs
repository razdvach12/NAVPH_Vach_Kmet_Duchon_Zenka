using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Drives the sequential fade-in / fade-out story text presentation in <c>StoryTimeScene</c>.
/// Clicking Continue advances through <c>Story1..N</c> (skipping active fades immediately for fast clicking)
/// and transitions to the main menu via a smooth fade after the final passage.
/// </summary>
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
    private Coroutine running; // Currently active fade coroutine (null when the current text is fully shown).
    private bool started;      // True once the loading screen has cleared and the first passage has started fading in.
    private bool leaving;      // True once the final fade transition to the main menu has begun.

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

        // Initialize all story text objects hidden and transparent.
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
        // Wait until any incoming loading screen overlay finishes clearing before fading in the first passage.
        while (LoadingScene.IsBusy) yield return null;

        started = true;
        running = StartCoroutine(Run(FadeIn(0)));
    }

    // Wraps a fade coroutine and clears the running handle upon completion.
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
            // Clicking mid-fade skips waiting: hide the current text immediately and advance to the next passage.
            StopCoroutine(running);
            running = null;
            HideInstantly(currentIndex);
            GoToNext();
        }
        else
        {
            // Current text is fully visible — fade it out smoothly before advancing.
            running = StartCoroutine(FadeOutThenNext());
        }
    }

    // Executed directly rather than via Run() because GoToNext() assigns a new coroutine to running that Run() would overwrite.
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
            // Final passage finished — transition smoothly to the main menu and ignore further clicks.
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

    // Auto-discovers sequential Story1, Story2, Story3, ... objects (including inactive ones).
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

    // Finds a GameObject by name in any valid loaded scene, including inactive objects.
    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t.name == objectName && t.gameObject.scene.IsValid()) return t.gameObject;
        }
        return null;
    }
}
