using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewCharacter", menuName = "Combat/Character Data")]
public class CharacterData : ScriptableObject
{
    public string characterName;
    public Sprite characterSprite;

    [Tooltip("Animator postavy (rovnaký ako v ChoosingCharacterScene) - použije sa aj vo FinalScene")]
    public RuntimeAnimatorController characterAnimator;

    [Tooltip("Pozadie ľavého panelu hráča (PlayerSection -> backgroundLeft)")]
    public Sprite backgroundSprite;

    [Header("Mapa")]
    [Tooltip("Ruka držiaca mapu (MapScene -> RightHand), napr. ruky_mapa_lava")]
    public Sprite mapHandSprite;
    [Tooltip("Prst ukazujúci na mapu (MapScene -> Prsticek), napr. prst_lava")]
    public Sprite mapFingerSprite;

    [Header("Počiatočné hodnoty")]
    public int startingGold = 100;
    public int startingStamina = 5;

    [Header("Grid a Zbrane")]
    public GridPreset healthGridPreset;       // Počiatočný Grid postavy
    public List<GridPreset> startingWeapons;  // Počiatočné zbrane (napr. Weapon 1 a Weapon 2)
}