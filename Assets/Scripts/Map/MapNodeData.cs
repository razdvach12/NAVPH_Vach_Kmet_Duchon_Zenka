using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Room category represented by a node on the overworld map.
public enum NodeType
{
	Encounter,
	Shop,
	Treasure,
	Mystery,
	Rest,
	Boss,
	MediumEncounter
}

// Runtime data for a single node in the generated map graph, storing its grid coordinates, room type,
// outgoing path connections, UI button references, and visited/revealed state.
public class MapNodeData
{
	public int x;
	public int y;
	public NodeType type;
	public Vector2 uiPosition;

	public List<MapNodeData> nextNodes = new List<MapNodeData>();

	public Button spawnedButton;
	public Image spawnedImage;
	public bool isVisited = false;
	public bool isRevealed = false;

	public MapNodeData(int x, int y, Vector2 uiPos)
	{
		this.x = x;
		this.y = y;
		this.uiPosition = uiPos;
		this.type = NodeType.Encounter;
	}
}