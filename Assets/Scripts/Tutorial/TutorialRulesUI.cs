using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Scéna s pravidlami (NewTutorialScene): sekcie (Health / Weapons / Items) sa prepínajú šípkami,
// Training Battle otvorí skúšobný boj (scéna Encounter s TutorialManagerom), MenuButton vráti hráča do menu.
// Dá sa na InfoBubble - sekcie sú jeho deti s menom končiacim na "Section" (v poradí ako v Hierarchy).
// Tlačidlá sa nájdu podľa mena (BackButton, ForwardButton, BattleButton, MenuButton), On Click netreba nastavovať.
public class TutorialRulesUI : MonoBehaviour
{
    [Tooltip("Sekcie v poradí, v akom sa zobrazujú. Ak je zoznam prázdny, použijú sa deti objektu Sections Root s menom končiacim na 'Section'.")]
    [SerializeField] private List<GameObject> sections = new List<GameObject>();
    [Tooltip("Objekt, v ktorom sú sekcie (ak nie je nastavený, použije sa tento objekt)")]
    [SerializeField] private Transform sectionsRoot;

    [Header("Tlačidlá (ak nie sú priradené, hľadajú sa podľa mena)")]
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
        if (sections.Count == 0) Debug.LogWarning("TutorialRulesUI: nenašla sa žiadna sekcia (objekt s menom končiacim na 'Section').", this);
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

        // Na prvej strane sa nedá ísť dozadu, na poslednej dopredu
        if (backButton != null) backButton.interactable = currentIndex > 0;
        if (forwardButton != null) forwardButton.interactable = currentIndex < sections.Count - 1;
    }

    public void OpenTrainingBattle() => TutorialManager.StartTraining();

    public void BackToMenu()
    {
        if (LoadingScene.IsBusy) return;
        LoadingScene.Load(SceneIds.Menu);
    }

    // Pridá akciu k tlačidlu (zvuk kliknutia z prefabu ostáva). Tlačidlo z prefabu BasicButton má
    // komponent Button na dieťati "Button", meno (napr. BackButton) má jeho rodič.
    private Button Bind(Button button, string objectName, UnityEngine.Events.UnityAction action)
    {
        if (button == null) button = FindButton(objectName);
        if (button == null)
        {
            Debug.LogWarning($"TutorialRulesUI: tlačidlo '{objectName}' sa nenašlo.", this);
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
