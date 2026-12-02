using UnityEngine;

public enum ConsumableEffect
{
    None,
    DamageEnemy,
    HealPlayer,
    Flee,
    FreeNextAttack
}


[CreateAssetMenu(fileName = "NewConsumable", menuName = "Shop/ConsumableData")]
public class ConsumableData : ItemData
{
    [Header("Consumable")]
    public ConsumableEffect consumableEffect;
    public GridPreset[] consumableShapes; // Tvary zásahu - len pre DamageEnemy a HealPlayer, pri použití sa vyberie náhodný

    // Pri kúpe potionu s pevne vybraným tvarom v shope odkazuje na originálny asset (pre štatistiky runu)
    [HideInInspector]
    public ConsumableData sourceAsset;

    // Náhodne vyberie jeden z tvarov (null, ak žiadny nie je nastavený)
    public GridPreset GetRandomShape()
    {
        if (consumableShapes == null || consumableShapes.Length == 0) return null;
        return consumableShapes[Random.Range(0, consumableShapes.Length)];
    }
}
