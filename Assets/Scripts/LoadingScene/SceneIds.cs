// Scene Build Indexes (File -> Build Settings) in one place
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
	public const int Final = 10; // FinalScene - both boss victory and death (run summary); TutorialScene was deleted, hence 10

	// These scenes are loaded by name (their order in Build Settings doesn't matter)
	public const string TutorialRulesName = "NewTutorialScene";
	public const string StoryName = "StoryTimeScene"; // story shown when the game starts
	public const string FinalName = "FInalScene";   // run summary (the file is called FInalScene)
	public const string ThanksName = "ThanksScene"; // thanks + stats
}
