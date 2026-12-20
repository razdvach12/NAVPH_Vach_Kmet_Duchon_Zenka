using UnityEngine;

/// <summary>
/// Scene-level helper that starts a named <see cref="MusicLibrary"/> background track via <see cref="MusicManager"/> when the scene loads.
/// </summary>
public class SceneMusic : MonoBehaviour
{
    [Tooltip("Názov tracku presne tak, ako je v MusicLibrary (MenuScene → MusicManager → Tracks → Track Name)")]
    public string trackName = "MeadowBackground";

    [Tooltip("Ako dlho (v sekundách) sa nová hudba prelína s predchádzajúcou")]
    public float fadeDuration = 0.5f;

    private void Start()
    {
        if (MusicManager.Instance == null)
        {
            // MusicManager is instantiated in MenuScene and may be absent when launching a scene directly in the Editor.
            Debug.LogWarning($"SceneMusic: MusicManager neexistuje (scéna spustená bez MenuScene?) - '{trackName}' sa nezahrá.");
            return;
        }

        MusicManager.Instance.PlayMusic(trackName, fadeDuration);
    }
}
