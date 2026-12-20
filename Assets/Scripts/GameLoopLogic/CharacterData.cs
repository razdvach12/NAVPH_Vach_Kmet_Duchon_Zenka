using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewCharacter", menuName = "Combat/Character Data")]
public class CharacterData : ScriptableObject
{
    public string characterName;
    public Sprite characterSprite;

    [Tooltip("Character animator (same as in ChoosingCharacterScene). Also used in FinalScene.")]
    public RuntimeAnimatorController characterAnimator;

    [Tooltip("Background of the player's left panel (PlayerSection -> backgroundLeft).")]
    public Sprite backgroundSprite;

    [Header("Map")]
    [Tooltip("Hand holding the map (MapScene -> RightHand), e.g. ruky_mapa_lava.")]
    public Sprite mapHandSprite;
    [Tooltip("Finger pointing at the map (MapScene -> Prsticek), e.g. prst_lava.")]
    public Sprite mapFingerSprite;
    [Tooltip("Left hand behind the map (MapScene -> LeftHand/Hand), e.g. ruky_mapa_lava_back.")]
    public Sprite mapLeftHandSprite;
    [Tooltip("Left thumb over the map (MapScene -> LeftHand/Finger), e.g. ruky_mapa_lava_palec.")]
    public Sprite mapLeftThumbSprite;

    [Header("Cursor")]
    [Tooltip("Mouse cursor used in game while playing this character (Texture Type = Cursor), e.g. KUROR_LAVA. The menu and story use the Default Cursor from Player Settings (KUROR_BLANK).")]
    public Texture2D cursorTexture;

    [Header("Starting Values")]
    public int startingGold = 100;
    public int startingStamina = 5;

    [Header("Grid and Weapons")]
    public GridPreset healthGridPreset;       // The character's starting HP grid
    public List<GridPreset> startingWeapons;  // Starting weapons (e.g. Weapon 1 and Weapon 2)
}