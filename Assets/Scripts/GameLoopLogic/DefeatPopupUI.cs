using UnityEngine;

/// <summary>
/// Defeat overlay controller that reveals the defeat popup panel and returns the player to the menu.
/// Attached to DefeatCanvas (which may start inactive in the scene).
/// </summary>
public class DefeatPopupUI : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Panel popupu (DefeatPopUp) - na začiatku vypnutý, zapne sa pri prehre")]
    [SerializeField] private GameObject popup;

    [Tooltip("Ak nie je priradený, nájde sa automaticky")]
    [SerializeField] private TurnManager turnManager;

    private void Awake()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        if (popup != null) popup.SetActive(false);
    }

    /// <summary>
    /// Activates the canvas and displays the defeat popup. Invoked by <see cref="TurnManager"/> on defeat.
    /// </summary>
    public void Show()
    {
        // Ensure the host canvas is active as well, since it may be disabled in the scene by default.
        gameObject.SetActive(true);
        if (popup != null) popup.SetActive(true);
    }

    /// <summary>
    /// UI button callback that delegates post-defeat navigation to <see cref="TurnManager"/>.
    /// </summary>
    public void OnClickMenu()
    {
        if (turnManager == null) turnManager = FindAnyObjectByType<TurnManager>();
        if (turnManager != null) turnManager.ReturnToMenuAfterDefeat();
    }
}
