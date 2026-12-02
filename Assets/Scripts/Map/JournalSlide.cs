using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Journal na mape: zatvorený vykúka kúskom z rohu obrazovky, klik naň ho plynulo vysunie,
// klik na prst (Prsticek) na vysunutom journale ho zasunie späť.
// V MapScene sa pridá sám (MapController). Ak ho chceš nastavovať v Inspectore, pridaj komponent
// "Journal Slide" na ľubovoľný objekt v MapScene - potom sa automaticky nepridá ďalší.
// Čo nie je priradené, nájde sa podľa mena objektu (Journal, JournalButton, Prsticek).
public class JournalSlide : MonoBehaviour
{
    [Header("Objekty")]
    public RectTransform journal;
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
    private Button journalButton; // Klik na zatvorený journal ho vysunie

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

        // Journal je stále zapnutý, zatvorený len vykúka z rohu
        journal.gameObject.SetActive(true);
        SetPosition(closedPosition);

        // Klik na zatvorený journal (jeho vykúkajúcu časť) ho vysunie
        journalButton = journal.GetComponent<Button>();
        if (journalButton == null)
        {
            journalButton = journal.gameObject.AddComponent<Button>();
            journalButton.transition = Selectable.Transition.None;
        }
        journalButton.onClick.AddListener(Open);
        // Zatvorený journal sa pri hoveri zväčší (rovnaká odozva ako prst a ostatné tlačidlá).
        // Vysunutý journal je neaktívne tlačidlo, takže sa pod myšou nezväčšuje.
        if (journal.GetComponent<ButtonFeedback>() == null) journal.gameObject.AddComponent<ButtonFeedback>();
        journalButton.interactable = true;

        if (openButton != null)
        {
            openButtonRoot = openButton.transform.parent != null && openButton.transform.parent.name == "JournalButton"
                ? openButton.transform.parent.gameObject
                : openButton.gameObject;

            DisableSetActiveCalls(openButton); // pôvodné SetActive v OnClick (zvuk kliknutia ostáva)
            openButton.onClick.AddListener(Toggle);
        }

        if (closeFinger != null)
        {
            closeFinger.raycastTarget = true;
            Button fingerButton = closeFinger.GetComponent<Button>();
            if (fingerButton == null)
            {
                fingerButton = closeFinger.gameObject.AddComponent<Button>();
                fingerButton.transition = Selectable.Transition.None;
                fingerButton.targetGraphic = closeFinger;
            }
            // Rovnaká odozva (zväčšenie pri hoveri, cvaknutie) ako ostatné tlačidlá v hre
            if (closeFinger.GetComponent<ButtonFeedback>() == null) closeFinger.gameObject.AddComponent<ButtonFeedback>();
            fingerButton.onClick.AddListener(Close);
        }
        else
        {
            Debug.LogWarning("JournalSlide: nenašiel sa prst 'Prsticek' - journal sa nebude dať zasunúť.", this);
        }
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        if (journalButton != null) journalButton.interactable = false; // Vysunutý journal sa pod myšou nezväčšuje
        if (hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(false);
        StartSlide(openPosition, openDuration, opening: true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        StartSlide(closedPosition, closeDuration, opening: false);
    }

    private void OnDisable()
    {
        // Nikdy nenecháme tlačidlo skryté (napr. pri odchode zo scény počas animácie)
        if (openButtonRoot != null) openButtonRoot.SetActive(true);
    }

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

        // Hover zväčšenie sa zapne až keď je journal celý zasunutý (nie počas zasúvania pod myšou)
        if (!opening && journalButton != null) journalButton.interactable = true;

        // Tlačidlo sa ukáže až keď je journal celý zasunutý
        if (!opening && hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(true);
    }

    private void SetPosition(Vector2 position)
    {
        journal.anchoredPosition = position;
    }

    // Rýchly štart, jemné spomalenie s malým prekmitom nad cieľ
    private static float EaseOutBack(float t, float s)
    {
        t -= 1f;
        return t * t * ((s + 1f) * t + s) + 1f;
    }

    private static float EaseInCubic(float t) => t * t * t;

    // ---------- Pomocné ----------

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

    // Tlačidlo môže byť priamo "JournalButton" alebo jeho dieťa (prefab BasicButton má Button vo vnútri)
    private static Button FindButtonByName(string objectName)
    {
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (b.name == objectName || (b.transform.parent != null && b.transform.parent.name == objectName)) return b;
        }
        return null;
    }
}
