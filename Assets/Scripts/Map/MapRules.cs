using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Constrains the minimum and maximum occurrences of a room type along every generated path within a floor range.
/// </summary>
[System.Serializable]
public class PathCountRule
{
	public NodeType nodeType = NodeType.Shop;
	[Tooltip("Minimal number of this type of rooms on ALL paths")]
	public int minPerPath = 1;
	[Tooltip("Maximal number of this type of rooms on ONE path")]
	public int maxPerPath = 2;
	[Tooltip("From what floor number this type of room can spawn")]
	public int minFloor = 2;
	[Tooltip("To what floor number this type of room can spawn")]
	public int maxFloor = 10;
}

/// <summary>
/// Enforces a minimum number of intervening nodes along connected paths before the same room type may repeat.
/// </summary>
[System.Serializable]
public class CooldownRule
{
	public NodeType nodeType = NodeType.Rest;
	[Tooltip("How many rooms needs to be between two rooms of the same type (1 = they cant be one after other, 2 = there need to be at least 2 rooms of different type between them)")]
	public int minDistanceBetween = 2;
}

/// <summary>
/// Constrains the total global count (rolled between <see cref="min"/> and <see cref="max"/>) and floor range for a room type across the whole map.
/// </summary>
[System.Serializable]
public class RoomCountRule
{
	public NodeType nodeType = NodeType.Shop;
	[Tooltip("Minimálny počet na celej mape")]
	public int min = 2;
	[Tooltip("Maximálny počet na celej mape (min = max -> presný počet)")]
	public int max = 3;
	[Tooltip("Od ktorého poschodia sa môže objaviť (0 = spodné)")]
	public int minFloor = 1;
	[Tooltip("Po ktoré poschodie sa môže objaviť")]
	public int maxFloor = 11;
}

/// <summary>
/// Forces every node on a specific floor index to be assigned a fixed <see cref="NodeType"/> (e.g., floor 0 = Encounter).
/// </summary>
[System.Serializable]
public class FixedFloorRule
{
	[Tooltip("Číslo poschodia (0 = spodné)")]
	public int floor = 0;
	public NodeType nodeType = NodeType.Encounter;
}

/// <summary>
/// Maps an inclusive floor range to a combat <see cref="RoomDifficulty"/> for standard Encounter nodes.
/// </summary>
[System.Serializable]
public class EncounterDifficultyRule
{
	public int minFloor = 0;
	public int maxFloor = 99;
	public RoomDifficulty difficulty = RoomDifficulty.Easy;
}

/// <summary>
/// Validates cooldown spacing constraints along forward and backward graph edges during procedural room assignment.
/// </summary>
public static class MapRuleValidator
{
	/// <summary>
	/// Returns <c>true</c> if placing <paramref name="typeToPlace"/> on <paramref name="targetNode"/> satisfies all configured <see cref="CooldownRule"/> distances.
	/// </summary>
	public static bool CanPlaceNodeType(
		MapNodeData targetNode,
		NodeType typeToPlace,
		List<CooldownRule> cooldownRules,
		List<MapNodeData> allNodes)
	{

		CooldownRule rule = cooldownRules.Find(r => r.nodeType == typeToPlace);
		if (rule == null || rule.minDistanceBetween <= 0)
			return true;

		if (HasTypeInStepsForward(targetNode, typeToPlace, rule.minDistanceBetween))
			return false;

		if (HasTypeInStepsBackward(targetNode, typeToPlace, rule.minDistanceBetween, allNodes))
			return false;

		return true;
	}

	private static bool HasTypeInStepsForward(MapNodeData current, NodeType type, int stepsLeft)
	{
		if (stepsLeft <= 0) return false;
		foreach (var next in current.nextNodes)
		{
			if (next.type == type) return true;
			if (HasTypeInStepsForward(next, type, stepsLeft - 1)) return true;
		}
		return false;
	}

	private static bool HasTypeInStepsBackward(MapNodeData current, NodeType type, int stepsLeft, List<MapNodeData> allNodes)
	{
		if (stepsLeft <= 0) return false;
		foreach (var prev in allNodes)
		{
			if (prev.nextNodes.Contains(current))
			{
				if (prev.type == type) return true;
				if (HasTypeInStepsBackward(prev, type, stepsLeft - 1, allNodes)) return true;
			}
		}
		return false;
	}
}
