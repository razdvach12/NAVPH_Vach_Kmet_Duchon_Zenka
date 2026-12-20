using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MenuController : MonoBehaviour
{
    // Príbeh (StoryTimeScene) sa ukáže pri každom spustení hry - iba prvýkrát, keď sa otvorí menu
    private static bool storyShown;

    // Projekt má vypnutý Domain Reload, statické premenné by inak prežili aj medzi spusteniami Play v editore
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStoryShown() => storyShown = false;

    // Príbeh patrí iba na úplný začiatok hry - ak sa hra (napr. v editore) spustí v inej scéne ako v menu,
    // príbeh sa už neukáže (inak by sa spustil až pri prvom návrate do menu, napr. po porazení bossa)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void SkipStoryIfNotLaunchedInMenu()
    {
        Scene first = SceneManager.GetActiveScene();
        if (first.buildIndex != SceneIds.Menu) storyShown = true;
    }

    // Táto metóda sa spustí automaticky hneď po načítaní scény
    private void Start()
    {
        if (OpenStoryOnLaunch()) return;

        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("MenuBackground");
        }
        Debug.Log("Hra sa zapla: Spúšťam 'Menu' hudbu cez Start metódu.");

        HookTutorialButton();
        HookExitButton();
        SetupContinueButton();
    }

    // Po spustení hry presmeruje z menu na príbeh (na jeho konci sa hra vráti do menu)
    private bool OpenStoryOnLaunch()
    {
        if (storyShown || LoadingScene.IsBusy) return false;
        if (gameObject.scene.buildIndex != SceneIds.Menu) return false; // príbeh sa spúšťa iba z hlavného menu

        int storyIndex = LoadingScene.GetBuildIndex(SceneIds.StoryName);
        if (storyIndex < 0) return false; // príbeh nie je v Build Settings

        storyShown = true;
        LoadingScene.Load(storyIndex);
        return true;
    }

    [Tooltip("Tlačidlo Pokračovať (uložená hra). Ak nie je priradené, hľadá sa objekt s menom ContinueButton.")]
    public Button continueButton;

    [Tooltip("Tlačidlo Ukončiť hru. Ak nie je priradené, hľadá sa objekt s menom ExitButton v tejto scéne.")]
    public Button exitButton;

    // Tlačidlo Pokračovať je vidieť len keď existuje uložená hra
    private void SetupContinueButton()
    {
        if (continueButton == null)
        {
            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
            {
                if (button.name == "ContinueButton" || (button.transform.parent != null && button.transform.parent.name == "ContinueButton"))
                {
                    continueButton = button;
                    break;
                }
            }
        }
        if (continueButton == null) return;

        GameObject root = continueButton.transform.parent != null && continueButton.transform.parent.name == "ContinueButton"
            ? continueButton.transform.parent.gameObject
            : continueButton.gameObject;
        root.SetActive(SaveSystem.HasSave);

        continueButton.onClick.RemoveListener(ContinueGame);
        continueButton.onClick.AddListener(ContinueGame);
    }

    // Tlačidlo POKRAČOVAŤ - načíta uloženú hru a pustí hráča na mapu
    public void ContinueGame()
    {
        if (LoadingScene.IsBusy) return;

        if (!SaveSystem.LoadAndContinue())
        {
            Debug.LogWarning("Uloženú hru sa nepodarilo načítať.");
            if (continueButton != null) continueButton.interactable = false;
        }
    }

    public void Play()
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(SceneIds.Menu);
        if (MusicManager.Instance != null) MusicManager.Instance.PlayMusic("Menu");
        Debug.Log("Play button clicked. Loading MenuScene and playing 'Menu' music.");
    }

    public void ChangeScene(string sceneName)
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(sceneName);
    }

    // Tlačidlo TUTORIAL - načíta scénu s pravidlami (z nej sa ide do skúšobného boja v scéne Encounter).
    // Ak scéna s pravidlami ešte nie je v Build Settings, otvorí sa rovno skúšobný boj.
    public void OpenTutorial()
    {
        if (LoadingScene.IsBusy) return;

        if (LoadingScene.GetBuildIndex(SceneIds.TutorialRulesName) >= 0)
        {
            LoadingScene.Load(SceneIds.TutorialRulesName);
        }
        else
        {
            Debug.LogWarning($"Scéna '{SceneIds.TutorialRulesName}' nie je v Build Settings - otváram rovno skúšobný boj.");
            TutorialManager.StartTraining();
        }
    }

    // Tlačidlo Tutorial v menu (TutorialButtton) pôvodne iba zapínalo panel TutorialMenu.
    // Vypneme jeho SetActive volania (zvuk kliknutia ostáva) a namiesto toho otvoríme tutoriál.
    private void HookTutorialButton()
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (!IsTutorialButton(button)) continue;

            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (button.onClick.GetPersistentMethodName(i) == "SetActive")
                {
                    button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
                }
            }

            button.onClick.RemoveListener(OpenTutorial);
            button.onClick.AddListener(OpenTutorial);
        }
    }

    // Tlačidlo samotné alebo jeho rodič sa volá TutorialButton / TutorialButtton
    private static bool IsTutorialButton(Button button)
    {
        Transform t = button.transform;
        for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
        {
            if (t.name.StartsWith("TutorialButt")) return true;
        }
        return false;
    }

    // Tlačidlo Exit v hlavnom menu vypne hru (v editore ukončí Play Mode, v builde zavrie aplikáciu).
    // Hľadá iba v aktuálnej scéne (mimo PauseMenu), aby neovplyvnilo tlačidlo "END RUN" v pauze.
    private void HookExitButton()
    {
        if (exitButton != null)
        {
            BindQuitButton(exitButton);
            return;
        }

        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (button.gameObject.scene != gameObject.scene) continue;
            if (button.GetComponentInParent<PauseMenu>(true) != null) continue;
            if (!IsExitButton(button)) continue;

            exitButton = button;
            BindQuitButton(button);
        }
    }

    private void BindQuitButton(Button button)
    {
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
        {
            string method = button.onClick.GetPersistentMethodName(i);
            if (method == "SetActive" || method == "SwitchToScene")
            {
                button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);
            }
        }

        button.onClick.RemoveListener(Quit);
        button.onClick.AddListener(Quit);
    }

    private static bool IsExitButton(Button button)
    {
        Transform t = button.transform;
        for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
        {
            if (t.name == "ExitButton") return true;
        }
        return false;
    }

    public void Quit()
    {
        Debug.Log("Ukončujem hru.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
