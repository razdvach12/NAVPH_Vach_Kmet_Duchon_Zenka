using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Journal na mape: JournalButton ho plynulo vysúva / zasúva (funguje stále dookola),
// klik na prst (Prsticek) na vysunutom journale ho tiež zasunie.
// V MapScene sa pridá sám (MapController). Ak ho chceš nastavovať v Inspectore, pridaj komponent
// "Journal Slide" na ľubovoľný objekt v MapScene - potom sa automaticky nepridá ďalší.
// Čo nie je priradené, nájde sa podľa mena objektu (Journal, JournalButton, Prsticek).
public class JournalSlide : MonoBehaviour
{
    [Header("Objekty")]
    public RectTransform journal;
    [Tooltip("Tlačidlo, ktoré journal vysunie / zasunie")]
    public Button openButton;
    [Tooltip("Prst na journale - klik naň journal zasunie")]
    public Image closeFinger;

    [Header("Pozície (Pos Y journalu)")]
    public float closedY = -862f;
    public float openY = -13f;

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

        // Journal je stále zapnutý, len schovaný dole pod obrazovkou
        journal.gameObject.SetActive(true);
        SetY(closedY);

        if (openButton != null)
        {
            openButtonRoot = openButton.transform.parent != null && openButton.transform.parent.name == "JournalButton"
                ? openButton.transform.parent.gameObject
                : openButton.gameObject;

            DisableSetActiveCalls(openButton); // pôvodné SetActive v OnClick (zvuk kliknutia ostáva)
            openButton.onClick.AddListener(Toggle);
        }
        else
        {
            Debug.LogWarning("JournalSlide: nenašlo sa tlačidlo 'JournalButton'.", this);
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
        if (hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(false);
        StartSlide(openY, openDuration, opening: true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        StartSlide(closedY, closeDuration, opening: false);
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

    private void StartSlide(float targetY, float duration, bool opening)
    {
        if (slideRoutine != null) StopCoroutine(slideRoutine);
        slideRoutine = StartCoroutine(SlideRoutine(targetY, duration, opening));
    }

    private IEnumerator SlideRoutine(float targetY, float duration, bool opening)
    {
        float startY = journal.anchoredPosition.y;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
            float eased = opening ? EaseOutBack(t, overshoot) : EaseInCubic(t);
            SetY(Mathf.LerpUnclamped(startY, targetY, eased));
            yield return null;
        }

        SetY(targetY);
        slideRoutine = null;

        // Tlačidlo sa ukáže až keď je journal celý dole
        if (!opening && hideOpenButtonWhileOpen && openButtonRoot != null) openButtonRoot.SetActive(true);
    }

    private void SetY(float y)
    {
        Vector2 p = journal.anchoredPosition;
        journal.anchoredPosition = new Vector2(p.x, y);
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
