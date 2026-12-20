using UnityEngine;

// Defeat overlay controller that reveals the defeat popup panel and returns the player to the menu.
// Attached to DefeatCanvas (which may start inactive in the scene).
public class DefeatPopupUI : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Popup panel (DefeatPopUp) - inactive at start, turned on on defeat.")]
    [SerializeField] private GameObject popup;

    [Tooltip("Found automatically if not assigned.")]
    [SerializeField] private TurnManager turnManager;

    private void Awake()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        if (popup != null) popup.SetActive(false);
    }

    // Activates the canvas and displays the defeat popup. Invoked by TurnManager on defeat.
    public void Show()
    {
        // Ensure the host canvas is active as well, since it may be disabled in the scene by default.
        gameObject.SetActive(true);
        if (popup != null) popup.SetActive(true);
    }

    // UI button callback that delegates post-defeat navigation to TurnManager.
    public void OnClickMenu()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        if (turnManager != null) turnManager.ReturnToMenuAfterDefeat();
    }
}
