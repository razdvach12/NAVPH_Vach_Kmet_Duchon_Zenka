using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Controls the slide-in / slide-out animation of the map Journal UI.
/// Peaks from the corner while closed, slides open with slight overshoot when clicked, and retracts when clicking the finger (<c>Prsticek</c>).
/// Automatically attached by <see cref="MapController"/> unless manually placed in <c>MapScene</c>.
/// </summary>
public class JournalSlide : MonoBehaviour
{
    [Header("Objekty")]
    public RectTransform journal;
    [Tooltip("Tlačidlo, ktorým sa journal vysunie (objekt Journal, On Click -> JournalSlide.Open)")]
    public Button journalButton;
    [Tooltip("Voliteľné - samostatné tlačidlo, ktoré journal vysunie / zasunie (netreba, journal sa otvára klikom naň)")]
    public Button openButton;
    [Tooltip("Prst na journale - klik naň journal zasunie")]
    public Image closeFinger;

    [Header("Pozície journalu (Pos X, Pos Y z RectTransformu)")]
    [Tooltip("Zatvorený journal - napr. v rohu tak, aby vykúkal iba jeho kúsok")]
    public Vector2 closedPosition = new Vector2(0f, -862f);
    [Tooltip("Vysunutý journal")]
    public Vector2 openPosition = new Vector2(0f, -13f);

    [Header("Animácia")]
    public float openDuration = 0.45f;
    public float closeDuration = 0.35f;
    [Tooltip("Jemný prekmit na konci vysunutia (0 = žiadny)")]
    [Range(0f, 3f)] public float overshoot = 1.2f;
    [Tooltip("Skryť JournalButton, kým je journal vysunutý (zasunúť sa dá potom len prstom)")]
    public bool hideOpenButtonWhileOpen = false;

    public bool IsOpen { get; private set; }

    private Coroutine slideRoutine;
    private GameObject openButtonRoot;

    private void Start()
    {
        if (journal == null) journal = FindByName<RectTransform>("Journal");
        if (openButton == null) openButton = FindButtonByName("JournalButton");
        if (closeFinger == null) closeFinger = FindByName<Image>("Prsticek");

        if (journal == null)
        {
            Debug.LogWarning("JournalSlide: v scéne sa nenašiel objekt 'Journal'.", this);
            enabled = false;
            return;
        }

        // Clicking the closed journal slides it open via its scene Button (Journal, OnClick -> JournalSlide.Open).
        // While open, the button is marked non-interactable so ButtonFeedback does not scale the entire open journal on hover.
        if (journalButton == null) journalButton = journal.GetComponent<Button>();
        if (journalButton != null)
        {
            journalButton.interactable = true;
        }
        else
        {
            Debug.LogWarning("JournalSlide: nie je priradený Journal Button (objekt Journal, On Click -> JournalSlide.Open).", this);
        }

        // If the close finger lives on a separate Canvas for sorting order rather than as a child of the journal,
        // record its local offset relative to the journal button so it slides and hover-scales in sync.
        followTarget = journalButton != null ? journalButton.transform : journal;
        if (closeFinger != null && !closeFinger.transform.IsChildOf(followTarget))
        {
            fingerFollower = closeFinger.rectTransform;
            fingerLocalOffset = followTarget.InverseTransformPoint(fingerFollower.position);
            fingerBaseScale = fingerFollower.localScale;
            journalBaseScale = followTarget.localScale;
        }

        // Keep the journal active at all times; when closed it simply rests partially off-screen in the corner.
        journal.gameObject.SetActive(true);
        SetPosition(closedPosition);

        // Child buttons (such as side bookmark tabs) intercept clicks before the root journal button,
        // so clicking any inner tab while closed should also slide the journal open.
        foreach (Button inner in journal.GetComponentsInChildren<Button>(true))
        {
            if (inner != journalButton) inner.onClick.AddListener(Open);
        }

        if (openButton != null)
        {
            openButtonRoot = openButton.transform.parent != null && openButton.transform.parent.name == "JournalButton"
                ? openButton.transform.parent.gameObject
                : openButton.gameObject;

            DisableSetActiveCalls(openButton); // Suppress legacy persistent SetActive calls while preserving click audio.
            openButton.onClick.AddListener(Toggle);
        }

        // Validate that the finger button (Prsticek, OnClick -> JournalSlide.Close) is present to close the journal.
        if (closeFinger == null)
        {
            Debug.LogWarning("JournalSlide: nenašiel sa prst 'Prsticek' - journal sa nebude dať zasunúť.", this);
        }
        else if (closeFinger.GetComponent<Button>() == null)
        {
            Debug.LogWarning("JournalSlide: na prste 'Prsticek' chýba Button (On Click -> JournalSlide.Close).", closeFinger);
        }
    }

    /// <summary>
    /// Slides the journal into its open position.
    /// </summary>
    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        if (journalButton != null) journalButton.interactable = false; // Prevent hover scaling while open.
        if (hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(false);
        StartSlide(openPosition, openDuration, opening: true);
    }

    /// <summary>
    /// Slides the journal back to its closed corner position.
    /// </summary>
    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        StartSlide(closedPosition, closeDuration, opening: false);
    }

    private void OnDisable()
    {
        // Ensure the open button is never left hidden if the scene unloads mid-animation.
        if (openButtonRoot != null) openButtonRoot.SetActive(true);
    }

    /// <summary>
    /// Toggles the journal between open and closed states.
    /// </summary>
    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    private void StartSlide(Vector2 target, float duration, bool opening)
    {
        if (slideRoutine != null) StopCoroutine(slideRoutine);
        slideRoutine = StartCoroutine(SlideRoutine(target, duration, opening));
    }

    private IEnumerator SlideRoutine(Vector2 target, float duration, bool opening)
    {
        Vector2 start = journal.anchoredPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
            float eased = opening ? EaseOutBack(t, overshoot) : EaseInCubic(t);
            SetPosition(Vector2.LerpUnclamped(start, target, eased));
            yield return null;
        }

        SetPosition(target);
        slideRoutine = null;

        // Re-enable hover scale feedback only after the journal has completely finished closing.
        if (!opening && journalButton != null) journalButton.interactable = true;

        // Re-show the optional external open button once fully closed.
        if (!opening && hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(true);
    }

    private void SetPosition(Vector2 position)
    {
        journal.anchoredPosition = position;
        UpdateFingerFollower();
    }

    // External finger follower state so an unparented finger tracks the journal as if it were a child transform.
    private RectTransform fingerFollower;
    private Transform followTarget; // Journal button transform tracked by the external finger.
    private Vector3 fingerLocalOffset;
    private Vector3 fingerBaseScale = Vector3.one;
    private Vector3 journalBaseScale = Vector3.one;
    private bool fingerScaledByJournal;

    // Run after ButtonFeedback.Update() so the finger also tracks any hover scale applied to the closed journal.
    private void LateUpdate()
    {
        UpdateFingerFollower();
    }

    private void UpdateFingerFollower()
    {
        if (fingerFollower == null || followTarget == null) return;

        fingerFollower.position = followTarget.TransformPoint(fingerLocalOffset);

        // Propagate closed-journal hover scale onto the finger; otherwise leave finger scale to its own ButtonFeedback.
        float ratio = journalBaseScale.x != 0f ? followTarget.localScale.x / journalBaseScale.x : 1f;
        if (Mathf.Abs(ratio - 1f) > 0.0005f)
        {
            fingerFollower.localScale = fingerBaseScale * ratio;
            fingerScaledByJournal = true;
        }
        else if (fingerScaledByJournal)
        {
            fingerFollower.localScale = fingerBaseScale;
            fingerScaledByJournal = false;
        }
    }

    // Fast initial slide decelerating smoothly with a slight overshoot past the target.
    private static float EaseOutBack(float t, float s)
    {
        t -= 1f;
        return t * t * ((s + 1f) * t + s) + 1f;
    }

    private static float EaseInCubic(float t) => t * t * t;

    // --- HELPERS ---

    private static void DisableSetActiveCalls(Button button)
    {
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            if (button.onClick.GetPersistentMethodName(i) == "SetActive")
            {
                button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
            }
        }
    }

    private static T FindByName<T>(string objectName) where T : Component
    {
        foreach (T c in FindObjectsByType<T>(FindObjectsInactive.Include))
        {
            if (c.name == objectName) return c;
        }
        return null;
    }

    // Matches either a direct Button named objectName or a child Button inside a named wrapper (e.g., BasicButton prefab).
    private static Button FindButtonByName(string objectName)
    {
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (b.name == objectName || (b.transform.parent != null && b.transform.parent.name == objectName)) return b;
        }
        return null;
    }
}
