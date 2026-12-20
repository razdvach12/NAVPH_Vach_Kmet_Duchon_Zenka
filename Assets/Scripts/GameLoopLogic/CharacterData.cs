using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Data container defining a playable character's visuals, map hand sprites,
/// starting resources, health grid, and initial weapon loadout.
/// </summary>
[CreateAssetMenu(fileName = "NewCharacter", menuName = "Combat/Character Data")]
public class CharacterData : ScriptableObject
{
	public string characterName;
	public Sprite characterSprite;

	[Tooltip("Character animator controller (same as in ChoosingCharacterScene) - also reused in FinalScene.")]
	public RuntimeAnimatorController characterAnimator;

	[Tooltip("Background sprite for the left player panel (PlayerSection -> backgroundLeft).")]
	public Sprite backgroundSprite;

	[Header("Map")]
	[Tooltip("Right hand holding the map (MapScene -> RightHand), e.g. ruky_mapa_lava.")]
	public Sprite mapHandSprite;
	[Tooltip("Finger pointing at the map (MapScene -> Prsticek), e.g. prst_lava.")]
	public Sprite mapFingerSprite;
	[Tooltip("Left hand behind the map (MapScene -> LeftHand/Hand), e.g. ruky_mapa_lava_back.")]
	public Sprite mapLeftHandSprite;
	[Tooltip("Left thumb overlapping the map (MapScene -> LeftHand/Finger), e.g. ruky_mapa_lava_palec.")]
	public Sprite mapLeftThumbSprite;

	[Header("Starting Stats")]
	public int startingGold = 100;
	public int startingStamina = 5;

	[Header("Grid and Weapons")]
	[Tooltip("Initial health grid layout for this character.")]
	public GridPreset healthGridPreset;
	[Tooltip("Starting weapon presets unlocked at the beginning of a run.")]
	public List<GridPreset> startingWeapons;
}