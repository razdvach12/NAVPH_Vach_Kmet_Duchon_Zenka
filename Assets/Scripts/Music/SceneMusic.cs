using UnityEngine;

// Scene-level helper that starts a named MusicLibrary background track via MusicManager when the scene loads.
public class SceneMusic : MonoBehaviour
{
    [Tooltip("Track name exactly as in MusicLibrary (MenuScene → MusicManager → Tracks → Track Name).")]
    public string trackName = "MeadowBackground";

    [Tooltip("How long (in seconds) the new music crossfades with the previous one.")]
    public float fadeDuration = 0.5f;

    private void Start()
    {
        if (MusicManager.Instance == null)
        {
            // MusicManager is instantiated in MenuScene and may be absent when launching a scene directly in the Editor.
            Debug.LogWarning($"SceneMusic: MusicManager doesn't exist (scene started without MenuScene?) - '{trackName}' won't play.");
            return;
        }

        MusicManager.Instance.PlayMusic(trackName, fadeDuration);
    }
}
