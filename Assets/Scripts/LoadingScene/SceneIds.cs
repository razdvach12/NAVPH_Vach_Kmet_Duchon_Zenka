/// <summary>
/// Centralized scene Build Index constants (matching <c>File -&gt; Build Settings</c>) and name-based scene identifiers.
/// </summary>
public static class SceneIds
{
	public const int Menu = 0;
	public const int CharacterSelection = 1;
	public const int Shop = 2;
	public const int Map = 3;
	public const int MapTemplate = 5;
	public const int Chest = 6;
	public const int Encounter = 7;
	public const int Meadow = 8;
	public const int Thanks = 9;
	public const int Final = 11; // FinalScene — end-of-run summary shown after boss victory or player death.

	// Loaded by scene name so their order in Build Settings does not matter.
	public const string TutorialRulesName = "NewTutorialScene";
	public const string StoryName = "StoryTimeScene"; // Opening story sequence shown on launch.
}
