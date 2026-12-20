using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Persistent ESC pause menu active across all gameplay scenes outside the main menu.
// Automatically instantiated from Assets/Resources/PauseMenu.prefab at startup (DontDestroyOnLoad),
// freezing Time.timeScale, ducking music volume, and exposing Resume, Save (on the map), Settings, and Main Menu/Quit controls.
public class PauseMenu : MonoBehaviour
{
    private const string PrefabPath = "PauseMenu"; // Loaded from Assets/Resources/PauseMenu.prefab.
    private const string MusicVolumeKey = "MusicVolume";
    private const string SoundVolumeKey = "SoundVolume";

    public static PauseMenu Instance { get; private set; }

    // True while the pause menu is open, allowing gameplay scripts to ignore input.
    public static bool IsPaused => Instance != null && Instance.isOpen;

    [Header("Panels")]
    [Tooltip("The whole pause menu (dark background + panel). Turned off when closed.")]
    public GameObject menuRoot;
    [Tooltip("Main panel with the buttons (Continue, Settings, Menu, Quit).")]
    public GameObject mainPanel;
    [Tooltip("Panel with the volume settings (optional).")]
    public GameObject settingsPanel;
    [Tooltip("'Really leave to the menu?' confirmation (optional - without it the player leaves right away).")]
    public GameObject confirmPanel;

    [Header("Buttons - main panel")]
    public Button resumeButton;
    public Button settingsButton;
    public Button mainMenuButton;
    public Button quitButton;
    [Tooltip("Save game - only works on the map (elsewhere the button is grayed out).")]
    public Button saveButton;

    [Header("Buttons - settings and confirmation")]
    public Button settingsBackButton;
    public Button confirmYesButton;
    public Button confirmNoButton;

    [Header("Volume (do NOT name them MusicSlider / SoundSlider, so they don't clash with the menu)")]
    public Slider musicSlider;
    public Slider soundSlider;

    [Header("Other")]
    [Tooltip("During pause the music drops to this fraction of its volume (1 = no change).")]
    [Range(0f, 1f)] public float musicDuckDuringPause = 0.4f;
    [Tooltip("Text on the Save button after a successful save.")]
    public string savedText = "SAVED!";
    [Tooltip("If on, the Save button is fully hidden outside the map (otherwise it is just grayed out).")]
    public bool hideSaveButtonOutsideMap = false;

    private bool isOpen;
    private float timeScaleBeforePause = 1f;
    private AudioSource duckedMusic;
    private float duckedMusicVolume;
    private TMP_Text saveButtonLabel;
    private string saveButtonOriginalText;
    private Coroutine saveFeedbackRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (Instance != null) return;

        PauseMenu prefab = Resources.Load<PauseMenu>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning("PauseMenu: the Assets/Resources/PauseMenu prefab (with the PauseMenu component) is missing. The ESC menu won't work.");
            return;
        }

        creatingFromPrefab = true;
        Instantiate(prefab).name = "PauseMenu";
        creatingFromPrefab = false;
    }

    // Only the instance spawned from Resources/PauseMenu is valid; stray scene-placed copies hold scene-local listeners
    // that break after scene transitions and are therefore destroyed in Awake.
    private static bool creatingFromPrefab;

    private void Awake()
    {
        if (!creatingFromPrefab)
        {
            Debug.LogWarning($"PauseMenu: the copy in scene '{gameObject.scene.name}' is ignored - delete it from the scene. " +
                             "The pause menu creates itself from Assets/Resources/PauseMenu.", this);
            Destroy(gameObject);
            return;
        }

        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        SetupCanvas();
        AutoAssignByName();

        Hook(resumeButton, Resume);
        Hook(settingsButton, () => ShowPanel(settingsPanel));
        Hook(settingsBackButton, () => ShowPanel(mainPanel));
        Hook(mainMenuButton, OnMainMenuClicked);
        Hook(confirmYesButton, GoToMainMenu);
        Hook(confirmNoButton, () => ShowPanel(mainPanel));
        Hook(quitButton, QuitGame);
        Hook(saveButton, OnSaveClicked);

        if (saveButton != null)
        {
            saveButtonLabel = saveButton.GetComponentInChildren<TMP_Text>(true);
            if (saveButtonLabel != null) saveButtonOriginalText = saveButtonLabel.text;
        }

        if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
        if (soundSlider != null) soundSlider.onValueChanged.AddListener(OnSoundSliderChanged);

        SetOpen(false, force: true);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (isOpen) Time.timeScale = timeScaleBeforePause;
        Instance = null;
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;

        if (isOpen)
        {
            // Pressing ESC inside a sub-panel (Settings or Confirm) returns to the main pause panel; otherwise resumes gameplay.
            bool inSubPanel = (settingsPanel != null && settingsPanel.activeSelf)
                              || (confirmPanel != null && confirmPanel.activeSelf);
            if (inSubPanel) ShowPanel(mainPanel);
            else Resume();
        }
        else if (TryCancelCurrentAction())
        {
            // ESC cancels active weapon/reward targeting first; a subsequent ESC opens the pause menu.
        }
        else if (CanPauseHere())
        {
            SetOpen(true);
        }
    }

    // Cancels active combat weapon/consumable selection or shop/chest upgrade placement; returns true if an action was cancelled.
    private static bool TryCancelCurrentAction()
    {
        // Defer ESC handling to VictoryRewardUI whenever it owns Escape navigation.
        if (VictoryRewardUI.WantsEscape || VictoryRewardUI.EscapeConsumedThisFrame) return false;

        WeaponTargetingController weaponTargeting = FindAnyObjectByType<WeaponTargetingController>();
        if (weaponTargeting != null && weaponTargeting.HasSelection)
        {
            weaponTargeting.CancelSelection();
            return true;
        }

        RewardTargetingController rewardTargeting = RewardTargetingController.Instance;
        if (rewardTargeting != null && rewardTargeting.IsTargeting)
        {
            rewardTargeting.CancelTargeting();
            return true;
        }

        return false;
    }

    private static bool CanPauseHere()
    {
        if (LoadingScene.IsBusy) return false;
        // ESC inside VictoryRewardUI (element choice or reward placement) acts as Back rather than opening pause.
        if (VictoryRewardUI.WantsEscape || VictoryRewardUI.EscapeConsumedThisFrame) return false;
        return SceneManager.GetActiveScene().buildIndex != SceneIds.Menu;
    }

    // --- BUTTON CALLBACKS ---

    // Closes the pause menu and restores gameplay time scale and audio volume.
    public void Resume() => SetOpen(false);

    private void OnMainMenuClicked()
    {
        if (confirmPanel != null) ShowPanel(confirmPanel);
        else GoToMainMenu();
    }

    private void GoToMainMenu()
    {
        if (LoadingScene.IsBusy) return;
        SetOpen(false);
        LoadingScene.Load(SceneIds.Menu);
    }

    private void OnSaveClicked()
    {
        if (!SaveSystem.Save()) return;

        if (saveButtonLabel != null)
        {
            if (saveFeedbackRoutine != null) StopCoroutine(saveFeedbackRoutine);
            saveFeedbackRoutine = StartCoroutine(SaveFeedbackRoutine());
        }
    }

    // Temporarily flashes "SAVED!" on the Save button using unscaled realtime while paused.
    private IEnumerator SaveFeedbackRoutine()
    {
        saveButtonLabel.text = savedText;
        yield return new WaitForSecondsRealtime(1.5f);
        saveButtonLabel.text = saveButtonOriginalText;
        saveFeedbackRoutine = null;
    }

    private void RefreshSaveButton()
    {
        if (saveButton == null) return;

        bool canSave = SaveSystem.CanSaveNow;
        if (hideSaveButtonOutsideMap) saveButton.gameObject.SetActive(canSave);
        saveButton.interactable = canSave;

        if (saveFeedbackRoutine != null)
        {
            StopCoroutine(saveFeedbackRoutine);
            saveFeedbackRoutine = null;
        }
        if (saveButtonLabel != null) saveButtonLabel.text = saveButtonOriginalText;
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // --- OPEN / CLOSE STATE ---

    private void SetOpen(bool open, bool force = false)
    {
        if (isOpen == open && !force) return;
        isOpen = open;

        if (menuRoot != null) menuRoot.SetActive(open);
        else if (open) Debug.LogWarning("PauseMenu: the 'Menu Root' field is not assigned - the menu has nothing to show.", this);

        if (open)
        {
            timeScaleBeforePause = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            ShowPanel(mainPanel);
            RefreshSliders();
            RefreshSaveButton();
            DuckMusic(true);
        }
        else if (!force)
        {
            Time.timeScale = timeScaleBeforePause;
            DuckMusic(false);
        }
    }

    private void ShowPanel(GameObject panel)
    {
        if (mainPanel != null) mainPanel.SetActive(panel == mainPanel);
        if (settingsPanel != null) settingsPanel.SetActive(panel == settingsPanel);
        if (confirmPanel != null) confirmPanel.SetActive(panel == confirmPanel);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Ensure newly loaded scenes never start in a paused state.
        if (isOpen) SetOpen(false);
    }

    // --- AUDIO VOLUME & DUCKING ---

    private void RefreshSliders()
    {
        if (musicSlider != null) musicSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MusicVolumeKey, 1f));
        if (soundSlider != null) soundSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(SoundVolumeKey, 1f));
    }

    private void OnMusicSliderChanged(float value)
    {
        if (MusicManager.Instance == null) return;
        MusicManager.Instance.SetMusicVolume(value);

        // Re-apply pause ducking on top of the updated base music volume while paused.
        if (duckedMusic != null)
        {
            duckedMusicVolume = duckedMusic.volume;
            duckedMusic.volume = duckedMusicVolume * musicDuckDuringPause;
        }
    }

    private void OnSoundSliderChanged(float value)
    {
        if (MusicManager.Instance != null) MusicManager.Instance.SetSoundVolume(value);
    }

    private void DuckMusic(bool duck)
    {
        if (duck)
        {
            if (MusicManager.Instance == null || musicDuckDuringPause >= 1f) return;
            duckedMusic = MusicManager.Instance.MusicSource;
            if (duckedMusic == null) return;
            duckedMusicVolume = duckedMusic.volume;
            duckedMusic.volume = duckedMusicVolume * musicDuckDuringPause;
        }
        else if (duckedMusic != null)
        {
            duckedMusic.volume = duckedMusicVolume;
            duckedMusic = null;
        }
    }

    // --- AUTOMATIC CANVAS & REFERENCE SETUP ---

    // Ensures the pause menu renders above every scene's UI and zeroes non-zero Z offsets that could clip in overlay/camera canvases.
    private void SetupCanvas()
    {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas == null) return;
        canvas.overrideSorting = true;
        canvas.sortingOrder = Mathf.Max(canvas.sortingOrder, 100);

        // Flatten any inherited large Z offsets (e.g., from Screen Space - Camera prefabs) so UI elements never clip.
        foreach (RectTransform rt in GetComponentsInChildren<RectTransform>(true))
        {
            Vector3 p = rt.localPosition;
            if (p.z != 0f) rt.localPosition = new Vector3(p.x, p.y, 0f);
        }
    }

    // Resolves any unassigned Inspector references by matching standard child object names inside the prefab.
    private void AutoAssignByName()
    {
        if (resumeButton == null) resumeButton = FindButton("ResumeButton");
        if (settingsButton == null) settingsButton = FindButton("SettingsButton", "MusicButton");
        if (mainMenuButton == null) mainMenuButton = FindButton("MainMenuButton", "ExitButton");
        if (quitButton == null) quitButton = FindButton("QuitButton");
        if (saveButton == null) saveButton = FindButton("SaveButton");
        if (settingsBackButton == null) settingsBackButton = FindButton("BackButton");
        if (confirmYesButton == null) confirmYesButton = FindButton("YesButton");
        if (confirmNoButton == null) confirmNoButton = FindButton("NoButton");

        if (musicSlider == null) musicSlider = FindChild<Slider>("PauseMusicSlider", "MusicSlider");
        if (soundSlider == null) soundSlider = FindChild<Slider>("PauseSoundSlider", "SoundSlider");

        // Rename pause sliders so MusicManager does not mistake them for the main menu's MusicSlider / SoundSlider.
        if (musicSlider != null) musicSlider.gameObject.name = "PauseMusicSlider";
        if (soundSlider != null) soundSlider.gameObject.name = "PauseSoundSlider";
    }

    private Button FindButton(params string[] names)
    {
        foreach (string n in names)
        {
            Transform t = FindDeep(transform, n);
            if (t == null) continue;
            Button b = t.GetComponent<Button>();
            if (b == null) b = t.GetComponentInChildren<Button>(true);
            if (b != null) return b;
        }
        return null;
    }

    private T FindChild<T>(params string[] names) where T : Component
    {
        foreach (string n in names)
        {
            Transform t = FindDeep(transform, n);
            if (t != null && t.TryGetComponent(out T c)) return c;
        }
        return null;
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName) return child;
            Transform found = FindDeep(child, childName);
            if (found != null) return found;
        }
        return null;
    }

    private static void Hook(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }
}
