using UnityEngine;
using UnityEngine.SceneManagement;

// Kurzor myši podľa classy postavy.
//  - V menu a v príbehu je kurzor z Player Settings -> Default Cursor (KUROR_BLANK).
//  - Vo výbere postavy sa kurzor prepne po kliknutí na postavu (CharacterSelectionManager.SelectCharacter).
//  - V hre (mapa, súboj, obchod, ...) je kurzor z CharacterData.cursorTexture zvolenej postavy.
// Skript netreba dávať na žiadny objekt - spustí sa sám pri štarte hry a prepne kurzor po každom načítaní scény.
public static class ClassCursor
{
    // Scény pred hrou - v nich je vždy blank kurzor
    private static readonly string[] BlankScenes = { "MenuScene", SceneIds.StoryName };

    // Bod kurzora, ktorý "kliká" (v pixeloch od ľavého horného rohu) - rovnaký ako Cursor Hotspot v Player Settings
    private static readonly Vector2 Hotspot = new Vector2(12f, 14f);


    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) Refresh(scene.name);
    }

    // Dá sa zavolať aj ručne (napr. hneď po výbere postavy)
    public static void Refresh() => Refresh(SceneManager.GetActiveScene().name);

    private static void Refresh(string sceneName)
    {
        Texture2D wanted = null; // null = kurzor z Player Settings (blank)

        if (!IsBlankScene(sceneName))
        {
            PlayerStats stats = PlayerStats.Instance;
            CharacterData character = stats != null ? stats.selectedCharacter : null;
            if (character != null) wanted = character.cursorTexture;
        }

        // Nastaví sa vždy (aj keď je rovnaký) - editor/systém mohol kurzor medzitým vrátiť na predvolený
        if (wanted == null) Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        else Cursor.SetCursor(wanted, Hotspot, CursorMode.Auto);

        if (LogChanges)
        {
            Debug.Log($"ClassCursor: scéna {sceneName}, postava {(PlayerStats.Instance != null && PlayerStats.Instance.selectedCharacter != null ? PlayerStats.Instance.selectedCharacter.name : "žiadna")}, kurzor {(wanted != null ? wanted.name : "blank (Player Settings)")}");
        }
    }

    // Výpis do Console pri každej zmene kurzora (na odladenie, potom môžeš dať false)
    private static readonly bool LogChanges = true;

    private static bool IsBlankScene(string sceneName)
    {
        foreach (string name in BlankScenes)
        {
            if (sceneName == name) return true;
        }
        return false;
    }
}
