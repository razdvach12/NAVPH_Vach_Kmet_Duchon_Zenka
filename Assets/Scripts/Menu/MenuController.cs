using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MenuController : MonoBehaviour
{
    // The story (StoryTimeScene) is shown on every game launch - only the first time the menu opens
    private static bool storyShown;

    // The project has Domain Reload turned off, so static variables would otherwise survive between Play runs in the editor
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStoryShown() => storyShown = false;

    // The story belongs only at the very start of the game - if the game (e.g. in the editor) starts in a scene other than the menu,
    // the story is not shown (otherwise it would start on the first return to the menu, e.g. after defeating the boss)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void SkipStoryIfNotLaunchedInMenu()
    {
        Scene first = SceneManager.GetActiveScene();
        if (first.buildIndex != SceneIds.Menu) storyShown = true;
    }

    // This method runs automatically right after the scene loads
    private void Start()
    {
        if (OpenStoryOnLaunch()) return;

        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.PlayMusic("MenuBackground");
        }
        Debug.Log("Game started: playing the 'Menu' music from the Start method.");

        HookTutorialButton();
        HookExitButton();
        SetupContinueButton();
    }

    // After the game starts, redirects from the menu to the story (at its end the game returns to the menu)
    private bool OpenStoryOnLaunch()
    {
        if (storyShown || LoadingScene.IsBusy) return false;
        if (gameObject.scene.buildIndex != SceneIds.Menu) return false; // the story only starts from the main menu

        int storyIndex = LoadingScene.GetBuildIndex(SceneIds.StoryName);
        if (storyIndex < 0) return false; // the story is not in Build Settings

        storyShown = true;
        LoadingScene.Load(storyIndex);
        return true;
    }

    [Tooltip("Continue button (saved game). If not assigned, an object named ContinueButton is looked up.")]
    public Button continueButton;

    [Tooltip("Quit game button. If not assigned, an object named ExitButton is looked up in this scene.")]
    public Button exitButton;

    // The Continue button is only visible when a saved game exists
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

    // CONTINUE button - loads the saved game and lets the player onto the map
    public void ContinueGame()
    {
        if (LoadingScene.IsBusy) return;

        if (!SaveSystem.LoadAndContinue())
        {
            Debug.LogWarning("The saved game could not be loaded.");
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

    // TUTORIAL button - loads the rules scene (from there it goes to the practice battle in the Encounter scene).
    // If the rules scene is not in Build Settings yet, the practice battle opens directly.
    public void OpenTutorial()
    {
        if (LoadingScene.IsBusy) return;

        if (LoadingScene.GetBuildIndex(SceneIds.TutorialRulesName) >= 0)
        {
            LoadingScene.Load(SceneIds.TutorialRulesName);
        }
        else
        {
            Debug.LogWarning($"Scene '{SceneIds.TutorialRulesName}' is not in Build Settings - opening the practice battle directly.");
            TutorialManager.StartTraining();
        }
    }

    // The Tutorial button in the menu (TutorialButtton) originally only turned on the TutorialMenu panel.
    // We turn off its SetActive calls (the click sound stays) and open the tutorial instead.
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

    // The button itself or its parent is called TutorialButton / TutorialButtton
    private static bool IsTutorialButton(Button button)
    {
        Transform t = button.transform;
        for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
        {
            if (t.name.StartsWith("TutorialButt")) return true;
        }
        return false;
    }

    // The Exit button in the main menu quits the game (in the editor it stops Play Mode, in a build it closes the application).
    // Only searches the current scene (outside PauseMenu), so it doesn't affect the "END RUN" button in the pause menu.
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
        Debug.Log("Quitting the game.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
