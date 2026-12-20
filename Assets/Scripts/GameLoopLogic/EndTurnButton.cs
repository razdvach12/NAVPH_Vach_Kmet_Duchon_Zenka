using UnityEngine;

/// <summary>
/// World-space clickable button that ends the player's combat turn when clicked.
/// </summary>
public class EndTurnButton : MonoBehaviour
{
    [SerializeField] private TurnManager turnManager;

    private void Awake()
    {
        // Ensure a 2D collider exists so OnMouseDown receives click events.
        if (GetComponent<Collider2D>() == null)
        {
            gameObject.AddComponent<BoxCollider2D>();
        }
    }

    private void OnMouseDown()
    {
        if (turnManager != null) turnManager.EndPlayerTurn();
    }
}
