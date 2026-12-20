using UnityEngine;

// UI button helper providing Inspector-bindable callbacks for scene navigation, test encounter triggers,
// and the Meadow healing pot interaction.
public class LoadingSceneManager : MonoBehaviour
{
    // Test navigation buttons used in MapTemplate.
    public void OnClickPlay()
    {
        LoadingScene.Load(SceneIds.MapTemplate);
    }

    public void OnClickShop()
    {
        LoadingScene.Load(SceneIds.Shop);
    }

    public void OnClickExitShop()
    {
        LoadingScene.Load(SceneIds.Map);
    }

    // Saves current player HP (if in combat) and transitions back to the map scene (used in Chest, Meadow, and Encounter).
    public void OnClickReturnToMap()
    {
        TurnManager turnManager = FindAnyObjectByType<TurnManager>();
        if (turnManager != null)
        {
            turnManager.SavePlayerHp();
        }

        LoadingScene.Load(SceneIds.Map);
    }

    // Clears active map run state and returns to the main menu (e.g., from FinalScene).
    public void OnClickMenu()
    {
        MapRunState.Clear();
        LoadingScene.Load(SceneIds.Menu);
    }

    public void OnClickTreasureScene()
    {
        LoadingScene.Load(SceneIds.Chest);
    }

    public void OnClickMeadowScene()
    {
        LoadingScene.Load(SceneIds.Meadow);
    }

    // Restores all player health-grid cells to full Max HP when clicking the Healing Pot in the Meadow scene.
    public void OnClickHealingPot()
    {
        PlayerStats.EnsureInstance().HealToMax();

        ShopUIController ui = FindAnyObjectByType<ShopUIController>();
        if (ui != null)
        {
            ui.HealPlayerToMax();
            return;
        }

        GridManager[] allGrids = FindObjectsByType<GridManager>();
        foreach (GridManager gm in allGrids)
        {
            if (gm != null && gm.IsPlayerHealthGrid)
            {
                gm.HealAllToMax();
            }
        }
    }

    // Normal encounter roll: 80% Easy, 20% Medium.
    public void OnClickNormalEncounter()
    {
        EncounterSelection.NextDifficulty = Random.value < 0.8f ? RoomDifficulty.Easy : RoomDifficulty.Medium;
        LoadingScene.Load(SceneIds.Encounter);
    }

    // Challenging encounter: guaranteed Medium difficulty.
    public void OnClickChallengingEncounter()
    {
        EncounterSelection.NextDifficulty = RoomDifficulty.Medium;
        LoadingScene.Load(SceneIds.Encounter);
    }

    // Loads a specific encounter room asset assigned via the Button's OnClick parameter (e.g., BossRoom1).
    public void OnClickRoomEncounter(RoomData room)
    {
        EncounterSelection.NextRoom = room;
        LoadingScene.Load(SceneIds.Encounter);
    }
}
