// Build Indexy scén (File -> Build Settings) na jednom mieste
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
	public const int Final = 10; // FinalScene - výhra nad bossom aj smrť (súhrn runu); TutorialScene bola zmazaná, preto 10

	// Tieto scény sa načítavajú podľa mena (nezáleží na ich poradí v Build Settings)
	public const string TutorialRulesName = "NewTutorialScene";
	public const string StoryName = "StoryTimeScene"; // príbeh pri spustení hry
	public const string FinalName = "FInalScene";   // súhrn runu (súbor sa volá FInalScene)
	public const string ThanksName = "ThanksScene"; // poďakovanie + štatistiky
}
