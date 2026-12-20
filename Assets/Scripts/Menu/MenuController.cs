using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Main menu controller handling first-launch redirection to <c>StoryTimeScene</c>, menu background music,
/// save-dependent Continue button visibility, Tutorial launching, and application exit.
/// </summary>
public class MenuController : MonoBehaviour
{
    // Redirects to StoryTimeScene once per application launch the first time the main menu opens.
    private static bool storyShown;

    // Reset static state on entering Play Mode when Editor Domain Reload is disabled.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStoryShown() => storyShown = false;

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

    // Redirects from the initial main menu load into the opening story scene (which returns to the menu when finished).
    private bool OpenStoryOnLaunch()
    {
        if (storyShown || LoadingScene.IsBusy) return false;

        int storyIndex = LoadingScene.GetBuildIndex(SceneIds.StoryName);
        if (storyIndex < 0) return false; // Story scene is not registered in Build Settings.

        storyShown = true;
        LoadingScene.Load(storyIndex);
        return true;
    }

    [Tooltip("Tlačidlo Pokračovať (uložená hra). Ak nie je priradené, hľadá sa objekt s menom ContinueButton.")]
    public Button continueButton;

    [Tooltip("Tlačidlo Ukončiť hru. Ak nie je priradené, hľadá sa objekt s menom ExitButton v tejto scéne.")]
    public Button exitButton;

    // Shows the Continue button only when a valid saved run exists on disk.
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

    /// <summary>
    /// Loads the saved run from disk and resumes directly on the map.
    /// </summary>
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

    /// <summary>
    /// Opens the tutorial rules scene (falling back directly to the guided practice encounter if the rules scene is not in Build Settings).
    /// </summary>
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

    // Replaces legacy persistent SetActive calls on the menu's TutorialButton (preserving click audio) with OpenTutorial.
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

    // Matches buttons named (or parented under) TutorialButton / TutorialButtton.
    private static bool IsTutorialButton(Button button)
    {
        Transform t = button.transform;
        for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
        {
            if (t.name.StartsWith("TutorialButt")) return true;
        }
        return false;
    }

    // Binds the main menu's ExitButton to quit the application, ignoring buttons belonging to PauseMenu.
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

    /// <summary>
    /// Exits the application (or stops Play Mode in the Unity Editor).
    /// </summary>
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
