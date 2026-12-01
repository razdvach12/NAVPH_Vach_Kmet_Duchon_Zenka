using UnityEngine;

// Dá sa na hocijaký objekt v scéne (napr. v MeadowScene).
// Pri štarte scény pustí cez MusicManager track z MusicLibrary podľa jeho názvu (Track Name).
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
            // Scéna spustená priamo v editore - MusicManager vzniká až v MenuScene
            Debug.LogWarning($"SceneMusic: MusicManager neexistuje (scéna spustená bez MenuScene?) - '{trackName}' sa nezahrá.");
            return;
        }

        MusicManager.Instance.PlayMusic(trackName, fadeDuration);
    }
}
