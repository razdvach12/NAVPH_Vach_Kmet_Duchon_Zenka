using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Controls the multi-section rules overview screen (NewTutorialScene), binding Back/Forward navigation arrows,
// launching the guided practice battle (TutorialManager.StartTraining), and returning to the main menu.
public class TutorialRulesUI : MonoBehaviour
{
    [Tooltip("Sections in the order they are shown. If the list is empty, children of Sections Root whose name ends with 'Section' are used.")]
    [SerializeField] private List<GameObject> sections = new List<GameObject>();
    [Tooltip("Object that holds the sections (if not set, this object is used).")]
    [SerializeField] private Transform sectionsRoot;

    [Header("Buttons (if not assigned, they are looked up by name)")]
    [SerializeField] private Button backButton;
    [SerializeField] private Button forwardButton;
    [SerializeField] private Button battleButton;
    [SerializeField] private Button menuButton;

    private int currentIndex;

    private void Start()
    {
        if (sections.Count == 0) FindSections();

        backButton = Bind(backButton, "BackButton", ShowPrevious);
        forwardButton = Bind(forwardButton, "ForwardButton", ShowNext);
        battleButton = Bind(battleButton, "BattleButton", OpenTrainingBattle);
        menuButton = Bind(menuButton, "MenuButton", BackToMenu);

        ShowSection(0);
    }

    private void FindSections()
    {
        Transform root = sectionsRoot != null ? sectionsRoot : transform;
        foreach (Transform child in root)
        {
            if (child.name.EndsWith("Section")) sections.Add(child.gameObject);
        }
        if (sections.Count == 0) Debug.LogWarning("TutorialRulesUI: no section was found (an object whose name ends with 'Section').", this);
    }

    public void ShowNext() => ShowSection(currentIndex + 1);
    public void ShowPrevious() => ShowSection(currentIndex - 1);

    private void ShowSection(int index)
    {
        if (sections.Count == 0) return;

        currentIndex = Mathf.Clamp(index, 0, sections.Count - 1);
        for (int i = 0; i < sections.Count; i++)
        {
            if (sections[i] != null) sections[i].SetActive(i == currentIndex);
        }

        // Disable backward navigation on the first page and forward navigation on the last page.
        if (backButton != null) backButton.interactable = currentIndex > 0;
        if (forwardButton != null) forwardButton.interactable = currentIndex < sections.Count - 1;
    }

    // Starts the interactive training encounter controlled by TutorialManager.
    public void OpenTrainingBattle() => TutorialManager.StartTraining();

    // Returns to the main menu scene.
    public void BackToMenu()
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(SceneIds.Menu);
    }

    // Binds an action to a named button while preserving prefab click audio (supports BasicButton prefabs where the Button component sits on a child).
    private Button Bind(Button button, string objectName, UnityEngine.Events.UnityAction action)
    {
        if (button == null) button = FindButton(objectName);
        if (button == null)
        {
            Debug.LogWarning($"TutorialRulesUI: button '{objectName}' was not found.", this);
            return null;
        }

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
        return button;
    }

    private Button FindButton(string objectName)
    {
        foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (button.gameObject.scene != gameObject.scene) continue;
            if (button.name == objectName) return button;
            if (button.transform.parent != null && button.transform.parent.name == objectName) return button;
        }
        return null;
    }
}
