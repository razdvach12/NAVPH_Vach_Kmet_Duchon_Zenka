using UnityEngine;
using UnityEngine.SceneManagement;

// Mouse cursor based on the character's class.
//  - In the menu and the story, the cursor comes from Player Settings -> Default Cursor (KUROR_BLANK).
//  - In character selection, the cursor switches when a character is clicked (CharacterSelectionManager.SelectCharacter).
//  - In game (map, combat, shop, ...), the cursor is CharacterData.cursorTexture of the selected character.
// No need to put this script on any object - it starts by itself when the game launches and updates the cursor after every scene load.
public static class ClassCursor
{
    // Scenes before the game - they always use the blank cursor
    private static readonly string[] BlankScenes = { "MenuScene", SceneIds.StoryName };

    // The point of the cursor that "clicks" (in pixels from the top left corner) - same as Cursor Hotspot in Player Settings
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

    // Can also be called manually (e.g. right after selecting a character)
    public static void Refresh() => Refresh(SceneManager.GetActiveScene().name);

    private static void Refresh(string sceneName)
    {
        Texture2D wanted = null; // null = cursor from Player Settings (blank)

        if (!IsBlankScene(sceneName))
        {
            PlayerStats stats = PlayerStats.Instance;
            CharacterData character = stats != null ? stats.selectedCharacter : null;
            if (character != null) wanted = character.cursorTexture;
        }

        // Always applied (even if it's the same) - the editor/OS may have reset the cursor to the default in the meantime
        if (wanted == null) Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        else Cursor.SetCursor(wanted, Hotspot, CursorMode.Auto);

        if (LogChanges)
        {
            Debug.Log($"ClassCursor: scene {sceneName}, character {(PlayerStats.Instance != null && PlayerStats.Instance.selectedCharacter != null ? PlayerStats.Instance.selectedCharacter.name : "none")}, cursor {(wanted != null ? wanted.name : "blank (Player Settings)")}");
        }
    }

    // Logs to the Console on every cursor change (for debugging, set to false afterwards)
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
