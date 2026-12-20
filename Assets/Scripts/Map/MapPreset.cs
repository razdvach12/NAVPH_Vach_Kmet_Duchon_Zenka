using System.Collections.Generic;
using UnityEngine;

// ScriptableObject defining procedural map dimensions, layout spacing, pre-boss room choices,
// room distribution/cooldown rules, floor-based encounter difficulty, and the final boss room.
[CreateAssetMenu(fileName = "NewMapPreset", menuName = "Map/Map Preset")]
public class MapPreset : ScriptableObject
{
	[Header("Map shape")]
	[Tooltip("Number of columns nodes can be in.")]
	[Min(1)] public int mapWidth = 7;
	[Tooltip("Number of floors WITHOUT the boss (floor 0 = bottom, the boss is above the last floor).")]
	[Min(2)] public int mapHeight = 12;
	[Tooltip("How many paths are generated from bottom to top (paths can merge).")]
	[Min(1)] public int numberOfPaths = 5;

	[Header("Choice before the boss")]
	[Tooltip("If not empty: all paths merge into one node on the second-to-last floor, from which you can go " +
		"to the last floor into one of these rooms (e.g. Rest = Meadow and Shop). Empty = map without the merge.")]
	public List<NodeType> finalFloorChoices = new List<NodeType>() { NodeType.Rest, NodeType.Shop };

	[Header("Spacing on the Canvas (in pixels)")]
	public float xSpacing = 130f;
	public float ySpacing = 140f;
	public float jitter = 25f;

	[Header("1. Fixed floors (e.g. floor 0 = always Encounter)")]
	public List<FixedFloorRule> fixedFloors = new List<FixedFloorRule>()
	{
		new FixedFloorRule { floor = 0, nodeType = NodeType.Encounter }
	};

	[Header("2. Room counts across the whole map (Encounter fills the rest)")]
	public List<RoomCountRule> roomCounts = new List<RoomCountRule>()
	{
		new RoomCountRule { nodeType = NodeType.Shop,     min = 3, max = 4, minFloor = 2, maxFloor = 10 },
		new RoomCountRule { nodeType = NodeType.Treasure, min = 2, max = 3, minFloor = 4, maxFloor = 9 },
		new RoomCountRule { nodeType = NodeType.Rest,     min = 3, max = 5, minFloor = 3, maxFloor = 11 },
		new RoomCountRule { nodeType = NodeType.Mystery,  min = 5, max = 8, minFloor = 1, maxFloor = 10 }
	};

	[Header("3. Guaranteed rooms on EVERY path")]
	public List<PathCountRule> pathCountRules = new List<PathCountRule>()
	{
		new PathCountRule { nodeType = NodeType.Shop, minPerPath = 1, maxPerPath = 2, minFloor = 2, maxFloor = 10 }
	};

	[Header("4. Minimum distance between rooms of the same type")]
	public List<CooldownRule> cooldownRules = new List<CooldownRule>()
	{
		new CooldownRule { nodeType = NodeType.Rest, minDistanceBetween = 2 },
		new CooldownRule { nodeType = NodeType.Shop, minDistanceBetween = 2 }
	};

	[Header("Encounter difficulty by floor")]
	[Tooltip("The first rule the floor falls into decides the difficulty.")]
	public List<EncounterDifficultyRule> encounterDifficulty = new List<EncounterDifficultyRule>()
	{
		new EncounterDifficultyRule { minFloor = 0, maxFloor = 99, difficulty = RoomDifficulty.Easy }
	};
	[Tooltip("Used if the floor doesn't fall into any rule above.")]
	public RoomDifficulty defaultEncounterDifficulty = RoomDifficulty.Easy;

	[Header("Boss (the last room)")]
	[Tooltip("A specific boss room. If empty, a random room with Boss difficulty is picked from TurnManager.")]
	public RoomData bossRoom;

	// Returns the encounter RoomDifficulty configured for the given floor.
	public RoomDifficulty GetEncounterDifficulty(int floor)
	{
		foreach (var rule in encounterDifficulty)
		{
			if (rule != null && floor >= rule.minFloor && floor <= rule.maxFloor)
				return rule.difficulty;
		}
		return defaultEncounterDifficulty;
	}

	private void OnValidate()
	{
		if (roomCounts == null) return;
		foreach (var rule in roomCounts)
		{
			if (rule == null) continue;
			rule.min = Mathf.Max(0, rule.min);
			rule.max = Mathf.Max(rule.min, rule.max);

			if (rule.nodeType == NodeType.Encounter || rule.nodeType == NodeType.Boss)
				Debug.LogWarning($"{name}: the count for {rule.nodeType} in 'Room counts' is ignored - Encounter fills the rest and there is always one Boss.", this);
		}
	}
}
