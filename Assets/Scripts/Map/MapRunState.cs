using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Static cross-scene store holding the active run's generated map graph, current player node, and intro-pan flag.
/// Generated when leaving character selection and preserved across room transitions until the run ends or resets.
/// </summary>
public static class MapRunState
{
	public static MapPreset Preset { get; private set; }
	public static List<MapNodeData> Nodes { get; private set; }
	public static MapNodeData BossNode { get; private set; }

	// Node the player currently occupies (null before selecting a starting node on floor 0).
	public static MapNodeData CurrentNode;

	// Ensures the top-to-bottom intro pan plays at most once per run.
	public static bool IntroPlayed;

	public static bool HasActiveMap => Nodes != null && Nodes.Count > 0;

	/// <summary>
	/// Clears previous map state and procedurally generates a fresh run map from <paramref name="preset"/>.
	/// </summary>
	public static void StartNewRun(MapPreset preset)
	{
		Clear();

		if (preset == null)
		{
			Debug.LogError("MapRunState: nie je priradený MapPreset - mapa sa nevygenerovala.");
			return;
		}

		GeneratedMap map = MapGenerator.Generate(preset);
		Preset = preset;
		Nodes = map.nodes;
		BossNode = map.bossNode;
	}

	/// <summary>
	/// Restores a previously serialized map graph and player position from <see cref="SaveSystem"/>.
	/// </summary>
	public static void RestoreRun(MapPreset preset, List<MapNodeData> nodes, MapNodeData bossNode, MapNodeData currentNode, bool introPlayed)
	{
		Preset = preset;
		Nodes = nodes;
		BossNode = bossNode;
		CurrentNode = currentNode;
		IntroPlayed = introPlayed;
	}

	/// <summary>
	/// Clears all active map graph state.
	/// </summary>
	public static void Clear()
	{
		Preset = null;
		Nodes = null;
		BossNode = null;
		CurrentNode = null;
		IntroPlayed = false;
	}

	// Resets static state on entering Play Mode even when Editor Domain Reload is disabled.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetOnPlay() => Clear();
}
