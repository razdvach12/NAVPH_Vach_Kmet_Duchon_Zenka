using System;
using System.Collections.Generic;
using UnityEngine;

// Obsah save súboru (ukladá sa ako JSON). Assety sú uložené len cez ID zo SaveDatabase.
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

// Grid (zbraň alebo HP grid). Ukladá sa celý, lebo počas hry sa môže meniť (pridané políčka, živly...)
[Serializable]
public class GridSave
{
    public string assetId;   // Ak je to nezmenený asset z katalógu, použije sa priamo
    public string name;      // Kópie majú meno originálu - podľa neho sa nájde ikona a ostatné nastavenia
    public int width;
    public int height;
    public int staminaCost;
    public CellSetup.Gridtype actionType;
    public CellSetup[] cells;
}

[Serializable]
public class ConsumableSave
{
    public string assetId;                                  // Originálny asset consumable
    public bool lockedShape;                                // Kúpený v shope s jedným pevným tvarom
    public List<string> shapeIds = new List<string>();
}

[Serializable]
public class NodeSave
{
    public int x;
    public int y;
    public NodeType type;
    public Vector2 uiPosition;
    public List<int> next = new List<int>();               // Indexy nasledujúcich uzlov
    public bool visited;
    public bool revealed;
}
