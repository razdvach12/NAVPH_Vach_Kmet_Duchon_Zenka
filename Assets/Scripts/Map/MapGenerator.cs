using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Result of procedural map generation containing all floor nodes and the final top boss node.
/// </summary>
public class GeneratedMap
{
	public List<MapNodeData> nodes = new List<MapNodeData>();
	public MapNodeData bossNode;
}

/// <summary>
/// Procedurally builds a branching overworld map graph from a <see cref="MapPreset"/>.
/// Static so it can be invoked from any scene (such as when starting a run from character selection).
/// </summary>
public static class MapGenerator
{
	/// <summary>
	/// Generates a complete map graph with non-crossing paths, optional pre-boss choice rooms, and rule-validated room types.
	/// </summary>
	public static GeneratedMap Generate(MapPreset preset)
	{
		int width = Mathf.Max(1, preset.mapWidth);
		int height = Mathf.Max(2, preset.mapHeight);

		var grid = new MapNodeData[width, height];
		var allPaths = new List<List<MapNodeData>>();
		var map = new GeneratedMap();

		// Pre-boss choice layout: main paths climb up to floor (height - 3), converge at (height - 2), and branch to choices at (height - 1).
		var finalChoices = preset.finalFloorChoices != null
			? preset.finalFloorChoices.FindAll(t => t != NodeType.Boss)
			: new List<NodeType>();
		bool useFinalChoice = finalChoices.Count > 0 && height >= 3;
		int pathHeight = useFinalChoice ? height - 2 : height;

		// 1. Trace paths upward from floor 0.
		for (int p = 0; p < preset.numberOfPaths; p++)
		{
			var currentPath = new List<MapNodeData>();
			int currX = Random.Range(0, width);

			for (int y = 0; y < pathHeight; y++)
			{
				if (grid[currX, y] == null)
					grid[currX, y] = CreateNodeAt(preset, map, currX, y);

				MapNodeData currentNode = grid[currX, y];
				currentPath.Add(currentNode);

				if (y < pathHeight - 1)
				{
					int nextX = GetValidNextX(grid, width, currX, y);
					if (grid[nextX, y + 1] == null)
						grid[nextX, y + 1] = CreateNodeAt(preset, map, nextX, y + 1);

					MapNodeData nextNode = grid[nextX, y + 1];
					if (!currentNode.nextNodes.Contains(nextNode))
						currentNode.nextNodes.Add(nextNode);

					currX = nextX;
				}
			}
			allPaths.Add(currentPath);
		}

		// 2. Place the Boss node centered above the top floor.
		Vector2 bossPos = new Vector2(0, height * preset.ySpacing + 80f);
		map.bossNode = new MapNodeData(width / 2, height, bossPos) { type = NodeType.Boss };
		map.nodes.Add(map.bossNode);

		// Pre-boss choice nodes have fixed types that preset room-assignment rules must not overwrite.
		var locked = new HashSet<MapNodeData>();

		if (useFinalChoice)
		{
			// 2a. Merge all paths into a single central node on floor (height - 2).
			int mergeY = height - 2;
			MapNodeData mergeNode = CreateNodeAt(preset, map, width / 2, mergeY);
			for (int x = 0; x < width; x++)
			{
				MapNodeData last = grid[x, mergeY - 1];
				if (last != null && !last.nextNodes.Contains(mergeNode)) last.nextNodes.Add(mergeNode);
			}
			foreach (var path in allPaths) path.Add(mergeNode);

			// 2b. Fan out from the merge node to centered pre-boss choice rooms, each leading to the Boss.
			for (int i = 0; i < finalChoices.Count; i++)
			{
				int x = width / 2 + Mathf.RoundToInt((i - (finalChoices.Count - 1) / 2f) * 2f);
				MapNodeData choice = CreateNodeAt(preset, map, x, height - 1);
				choice.type = finalChoices[i];
				locked.Add(choice);

				mergeNode.nextNodes.Add(choice);
				choice.nextNodes.Add(map.bossNode);
			}
		}
		else
		{
			for (int x = 0; x < width; x++)
			{
				if (grid[x, height - 1] != null)
					grid[x, height - 1].nextNodes.Add(map.bossNode);
			}
		}

		// 3. Assign room types across the graph according to the preset's placement rules.
		AssignRoomTypes(preset, map.nodes, allPaths, locked);

		return map;
	}

	private static MapNodeData CreateNodeAt(MapPreset preset, GeneratedMap map, int x, int y)
	{
		float posX = (x - (preset.mapWidth - 1) / 2f) * preset.xSpacing + Random.Range(-preset.jitter, preset.jitter);
		float posY = y * preset.ySpacing + Random.Range(-preset.jitter, preset.jitter);
		var node = new MapNodeData(x, y, new Vector2(posX, posY));
		map.nodes.Add(node);
		return node;
	}

	private static int GetValidNextX(MapNodeData[,] grid, int width, int currX, int currY)
	{
		var validX = new List<int>();
		for (int offset = -1; offset <= 1; offset++)
		{
			int candidateX = currX + offset;
			if (candidateX < 0 || candidateX >= width) continue;

			// Prevent diagonal edges from crossing each other in an X pattern.
			if (offset == -1 && currX > 0 && grid[currX - 1, currY] != null)
			{
				if (grid[currX - 1, currY].nextNodes.Exists(n => n.x == currX && n.y == currY + 1))
					continue;
			}
			if (offset == 1 && currX < width - 1 && grid[currX + 1, currY] != null)
			{
				if (grid[currX + 1, currY].nextNodes.Exists(n => n.x == currX && n.y == currY + 1))
					continue;
			}
			validX.Add(candidateX);
		}
		return validX[Random.Range(0, validX.Count)];
	}

	// Assigns room types while respecting locked nodes (pre-boss choices and fixed-floor rules).
	private static void AssignRoomTypes(MapPreset preset, List<MapNodeData> allNodes, List<List<MapNodeData>> allPaths, HashSet<MapNodeData> locked)
	{
		// Preserve pre-locked choice nodes from before the boss.
		var preLocked = new HashSet<MapNodeData>(locked);

		// STEP A: Default every unlocked non-boss node to a standard Encounter.
		foreach (var node in allNodes)
		{
			if (node.type != NodeType.Boss && !preLocked.Contains(node)) node.type = NodeType.Encounter;
		}

		// STEP B: Apply fixed-floor rules and lock affected nodes.
		foreach (var rule in preset.fixedFloors)
		{
			if (rule == null || rule.nodeType == NodeType.Boss) continue;
			foreach (var node in allNodes)
			{
				if (node.type == NodeType.Boss || node.y != rule.floor || preLocked.Contains(node)) continue;
				node.type = rule.nodeType;
				locked.Add(node);
			}
		}

		// STEP C: Satisfy guaranteed per-path room minimums.
		foreach (var rule in preset.pathCountRules)
		{
			if (rule == null || !IsPlaceableType(rule.nodeType)) continue;
			int totalMax = GetTotalMax(preset, rule.nodeType);

			foreach (var path in allPaths)
			{
				while (CountOnPath(path, rule.nodeType) < rule.minPerPath && CountAll(allNodes, rule.nodeType) < totalMax)
				{
					var candidates = path.FindAll(n =>
						IsFreeCandidate(n, locked, rule.minFloor, rule.maxFloor) &&
						MapRuleValidator.CanPlaceNodeType(n, rule.nodeType, preset.cooldownRules, allNodes) &&
						!WouldExceedMaxOnAnyPath(allPaths, n, rule.nodeType, rule.maxPerPath));

					if (candidates.Count == 0)
					{
						Debug.LogWarning($"[{preset.name}] Na jednej z ciest sa nepodarilo umiestniť {rule.nodeType} (pravidlo 'na každej ceste') - pravidlá sú príliš prísne.");
						break;
					}

					candidates[Random.Range(0, candidates.Count)].type = rule.nodeType;
				}
			}
		}

		// STEP D: Populate global map room counts (any unassigned nodes remain Encounter).
		foreach (var rule in preset.roomCounts)
		{
			if (rule == null || !IsPlaceableType(rule.nodeType)) continue;

			int target = Random.Range(rule.min, rule.max + 1);
			int maxPerPath = GetMaxPerPath(preset, rule.nodeType);
			int current = CountAll(allNodes, rule.nodeType);

			while (current < target)
			{
				var candidates = allNodes.FindAll(n =>
					IsFreeCandidate(n, locked, rule.minFloor, rule.maxFloor) &&
					MapRuleValidator.CanPlaceNodeType(n, rule.nodeType, preset.cooldownRules, allNodes) &&
					!WouldExceedMaxOnAnyPath(allPaths, n, rule.nodeType, maxPerPath));

				if (candidates.Count == 0)
				{
					if (current < rule.min)
						Debug.LogWarning($"[{preset.name}] {rule.nodeType}: umiestnených iba {current} z minimálne {rule.min} - pravidlá (poschodia/rozostupy) sú príliš prísne.");
					break;
				}

				candidates[Random.Range(0, candidates.Count)].type = rule.nodeType;
				current++;
			}
		}

		// STEP E: Upgrade Encounter nodes on Medium-difficulty floors to MediumEncounter so their distinct icon shows on the map.
		foreach (var node in allNodes)
		{
			if (node.type == NodeType.Encounter && preset.GetEncounterDifficulty(node.y) == RoomDifficulty.Medium)
				node.type = NodeType.MediumEncounter;
		}
	}

	private static bool IsPlaceableType(NodeType type) => type != NodeType.Encounter && type != NodeType.Boss;

	// Returns true if n is still a default unlocked Encounter within the allowed [minFloor, maxFloor] range.
	private static bool IsFreeCandidate(MapNodeData n, HashSet<MapNodeData> locked, int minFloor, int maxFloor)
	{
		return n.type == NodeType.Encounter && !locked.Contains(n) && n.y >= minFloor && n.y <= maxFloor;
	}

	private static int CountAll(List<MapNodeData> nodes, NodeType type) => nodes.FindAll(n => n.type == type).Count;

	private static int CountOnPath(List<MapNodeData> path, NodeType type) => path.FindAll(n => n.type == type).Count;

	private static int GetTotalMax(MapPreset preset, NodeType type)
	{
		var rule = preset.roomCounts.Find(r => r != null && r.nodeType == type);
		return rule != null ? rule.max : int.MaxValue;
	}

	private static int GetMaxPerPath(MapPreset preset, NodeType type)
	{
		var rule = preset.pathCountRules.Find(r => r != null && r.nodeType == type);
		return rule != null ? rule.maxPerPath : int.MaxValue;
	}

	// Checks whether assigning type to targetNode would exceed maxPerPath on any path passing through it.
	private static bool WouldExceedMaxOnAnyPath(List<List<MapNodeData>> allPaths, MapNodeData targetNode, NodeType type, int maxPerPath)
	{
		foreach (var path in allPaths)
		{
			if (path.Contains(targetNode) && CountOnPath(path, type) >= maxPerPath)
				return true;
		}
		return false;
	}
}
