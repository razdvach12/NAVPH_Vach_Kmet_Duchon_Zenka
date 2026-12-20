using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Root JSON-serializable payload representing a saved run on disk.
/// Project assets are referenced by persistent GUIDs resolved via <see cref="SaveDatabase"/>.
/// </summary>
[Serializable]
public class RunSaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public string savedAt;

    [Header("Hráč")]
    public string characterId;
    public int money;
    public int maxStamina;
    public int encountersDefeated;
    public int maxConsumables;

    public GridSave healthGrid;
    public bool hasCurrentHp;
    public int[] currentHp;

    public List<GridSave> weapons = new List<GridSave>();
    public List<string> relicIds = new List<string>();
    public List<ConsumableSave> consumables = new List<ConsumableSave>();

    [Header("Štatistiky runu")]
    public int encountersVisited;
    public int shopsVisited;
    public int meadowsUsed;
    public int damageDone;
    public int damageTaken;
    public List<string> uniquePotionIds = new List<string>();
    public List<string> uniqueRelicIds = new List<string>();

    [Header("Mapa")]
    public string mapPresetId;
    public List<NodeSave> nodes = new List<NodeSave>();
    public int bossIndex = -1;
    public int currentIndex = -1;
    public bool introPlayed;
}

/// <summary>
/// Serialized representation of a <see cref="GridPreset"/> (weapon or player health grid),
/// storing full cell data so runtime upgrades, added cells, and element changes are preserved.
/// </summary>
[Serializable]
public class GridSave
{
    public string assetId;   // Non-empty when referencing an unmodified catalog asset directly.
    public string name;      // Runtime clones retain the original asset's name for icon and metadata lookup.
    public int width;
    public int height;
    public int staminaCost;
    public CellSetup.Gridtype actionType;
    public CellSetup[] cells;
}

/// <summary>
/// Serialized consumable entry preserving optional shop-locked footprint shapes.
/// </summary>
[Serializable]
public class ConsumableSave
{
    public string assetId;                                  // Source ConsumableData catalog GUID.
    public bool lockedShape;                                // True when purchased from the shop with a single pre-rolled footprint.
    public List<string> shapeIds = new List<string>();
}

/// <summary>
/// Serialized overworld map node and its outgoing edge indices within <see cref="RunSaveData.nodes"/>.
/// </summary>
[Serializable]
public class NodeSave
{
    public int x;
    public int y;
    public NodeType type;
    public Vector2 uiPosition;
    public List<int> next = new List<int>();               // Indices of connected next-floor nodes.
    public bool visited;
    public bool revealed;
}
