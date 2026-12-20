/// <summary>
/// Holds the encounter configuration selected on the map across scene transitions.
/// </summary>
public static class EncounterSelection
{
    // Specific room override; takes precedence over NextDifficulty when assigned.
    public static RoomData NextRoom;

    // Target difficulty when no specific room is set (null falls back to TurnManager's Inspector value).
    public static RoomDifficulty? NextDifficulty;
}
