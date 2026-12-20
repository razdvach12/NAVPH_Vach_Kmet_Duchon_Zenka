using System.Collections.Generic;
using UnityEngine;

// Difficulty classification for combat encounter rooms.
public enum RoomDifficulty { Easy, Medium, Hard, Boss }

// Defines an enemy spawn slot within a RoomData layout, resolved either to a fixed enemy or a random enemy of the given tier.
[System.Serializable]
public class RoomSlot
{
    [Range(1, 3)]
    public int tier = 1;

    [Tooltip("If set, this enemy is always placed here (e.g. a boss) - the tier is ignored.")]
    public EnemyData fixedEnemy;

    [Tooltip("Top left corner of the spot on the grid (x = column from the left, y = row from the top).")]
    public Vector2Int position;
}

// Resolved enemy instance and its top-left grid coordinates for an active combat encounter.
public class PlacedEnemy
{
    public EnemyData enemy;
    public Vector2Int position;
}

// ScriptableObject defining an encounter room's difficulty and enemy spawn slots on the combat grid.
[CreateAssetMenu(fileName = "NewRoom", menuName = "Combat/Room Data")]
public class RoomData : ScriptableObject
{
    public RoomDifficulty difficulty = RoomDifficulty.Easy;
    public List<RoomSlot> slots = new List<RoomSlot>();

        private void OnValidate()
    {
        if (slots == null) return;
        foreach (RoomSlot slot in slots)
        {
            if (slot != null) slot.tier = Mathf.Clamp(slot.tier, 1, 3);
        }
    }

    // Returns the bounding box reserved for a slot of tier, or null to use the enemy's exact preset dimensions.
    public static Vector2Int? GetSlotSize(int tier)
    {
        if (tier == 1) return new Vector2Int(5, 5);
        return null;
    }

    // Resolves each room slot to a fixed or randomly chosen enemy of matching tier and centers it within its reserved slot bounds.
    public List<PlacedEnemy> PickEnemies(List<EnemyData> enemyPool)
    {
        var result = new List<PlacedEnemy>();

        foreach (RoomSlot slot in slots)
        {
            if (slot.fixedEnemy != null)
            {
                result.Add(new PlacedEnemy { enemy = slot.fixedEnemy, position = slot.position });
                continue;
            }

            if (enemyPool == null || enemyPool.Count == 0)
            {
                Debug.LogWarning($"Room {name}: the Enemy Pool list on TurnManager is empty - there is nobody to pick from.");
                result.Add(null);
                continue;
            }

            var candidates = enemyPool.FindAll(e => e != null && e.bodyPreset != null && e.tier == slot.tier);
            if (candidates.Count == 0)
            {
                Debug.LogWarning($"Room {name}: the enemy list has nobody of tier {slot.tier}.");
                result.Add(null);
                continue;
            }

            EnemyData enemy = candidates[Random.Range(0, candidates.Count)];
            Vector2Int position = slot.position;

            Vector2Int? slotSize = GetSlotSize(slot.tier);
            if (slotSize.HasValue)
            {
                position.x += (slotSize.Value.x - enemy.bodyPreset.width) / 2;
                position.y += (slotSize.Value.y - enemy.bodyPreset.height) / 2;
            }

            result.Add(new PlacedEnemy { enemy = enemy, position = position });
        }

        return result;
    }
}
