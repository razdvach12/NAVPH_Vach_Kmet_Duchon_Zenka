using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Single-slot JSON save/load system persisting the active run to <c>Application.persistentDataPath/save.json</c>.
/// Saving is permitted only while idle on the overworld map (<see cref="CanSaveNow"/>); the save file is deleted
/// automatically on starting a new run, dying in combat, or defeating the final boss.
/// </summary>
public static class SaveSystem
{
    private const string FileName = "save.json";

    public static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

    public static bool HasSave => File.Exists(SavePath);

    public static bool CanSaveNow =>
        SceneManager.GetActiveScene().buildIndex == SceneIds.Map
        && MapRunState.HasActiveMap
        && MapController.IsWaitingForPlayer
        && PlayerStats.Instance != null
        && PlayerStats.Instance.selectedCharacter != null
        && !LoadingScene.IsBusy;

    // --- SAVING ---

    /// <summary>
    /// Serializes the current player state and map graph atomically to disk if <see cref="CanSaveNow"/> is true.
    /// </summary>
    public static bool Save()
    {
        if (!CanSaveNow)
        {
            Debug.LogWarning("SaveSystem: uložiť sa dá iba na mape, keď vyberáš ďalšiu miestnosť.");
            return false;
        }

        SaveDatabase db = SaveDatabase.Get();
        if (db == null) return false;

        try
        {
            RunSaveData data = new RunSaveData { savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            WritePlayer(data, PlayerStats.Instance, db);
            WriteMap(data, db);

            // Write to a temporary file first so an interrupted write never corrupts an existing valid save.
            string tempPath = SavePath + ".tmp";
            File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));
            if (File.Exists(SavePath)) File.Delete(SavePath);
            File.Move(tempPath, SavePath);

            Debug.Log($"SaveSystem: hra uložená ({SavePath})");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"SaveSystem: uloženie zlyhalo - {e}");
            return false;
        }
    }

    private static void WritePlayer(RunSaveData data, PlayerStats p, SaveDatabase db)
    {
        data.characterId = Id(db, p.selectedCharacter);
        data.money = p.money;
        data.maxStamina = p.maxStamina;
        data.encountersDefeated = p.encountersDefeated;
        data.maxConsumables = p.maxConsumables;

        data.healthGrid = WriteGrid(p.playerHealthPreset, db);
        data.hasCurrentHp = p.playerCurrentHp != null && p.playerCurrentHp.Length > 0;
        data.currentHp = data.hasCurrentHp ? (int[])p.playerCurrentHp.Clone() : new int[0];

        foreach (GridPreset weapon in p.unlockedWeapons)
        {
            if (weapon != null) data.weapons.Add(WriteGrid(weapon, db));
        }

        foreach (ItemData relic in p.relics)
        {
            string id = Id(db, relic);
            if (id != null) data.relicIds.Add(id);
        }

        foreach (ConsumableData c in p.consumables)
        {
            ConsumableSave cs = WriteConsumable(c, db);
            if (cs != null) data.consumables.Add(cs);
        }

        data.encountersVisited = p.encountersVisited;
        data.shopsVisited = p.shopsVisited;
        data.meadowsUsed = p.meadowsUsed;
        data.damageDone = p.damageDone;
        data.damageTaken = p.damageTaken;

        foreach (ConsumableData c in p.UniquePotions)
        {
            string id = Id(db, c.sourceAsset != null ? c.sourceAsset : c);
            if (id != null) data.uniquePotionIds.Add(id);
        }
        foreach (ItemData r in p.UniqueRelics)
        {
            string id = Id(db, r);
            if (id != null) data.uniqueRelicIds.Add(id);
        }
    }

    private static GridSave WriteGrid(GridPreset grid, SaveDatabase db)
    {
        if (grid == null) return null;
        return new GridSave
        {
            assetId = db.GetId(grid),
            name = grid.name,
            width = grid.width,
            height = grid.height,
            staminaCost = grid.staminaCost,
            actionType = grid.actionType,
            cells = grid.cells != null ? (CellSetup[])grid.cells.Clone() : new CellSetup[0]
        };
    }

    private static ConsumableSave WriteConsumable(ConsumableData c, SaveDatabase db)
    {
        if (c == null) return null;

        // Direct unmodified catalog asset.
        string directId = db.GetId(c);
        if (directId != null) return new ConsumableSave { assetId = directId };

        // Runtime clone with a single pre-rolled shop footprint.
        ConsumableData source = c.sourceAsset;
        string sourceId = Id(db, source);
        if (sourceId == null) return null;

        ConsumableSave cs = new ConsumableSave { assetId = sourceId, lockedShape = true };
        if (c.consumableShapes != null)
        {
            foreach (GridPreset shape in c.consumableShapes)
            {
                string shapeId = db.GetId(shape);
                if (shapeId != null) cs.shapeIds.Add(shapeId);
            }
        }
        return cs;
    }

    private static void WriteMap(RunSaveData data, SaveDatabase db)
    {
        List<MapNodeData> nodes = MapRunState.Nodes;
        var index = new Dictionary<MapNodeData, int>();
        for (int i = 0; i < nodes.Count; i++) index[nodes[i]] = i;

        foreach (MapNodeData n in nodes)
        {
            NodeSave ns = new NodeSave
            {
                x = n.x,
                y = n.y,
                type = n.type,
                uiPosition = n.uiPosition,
                visited = n.isVisited,
                revealed = n.isRevealed
            };
            foreach (MapNodeData next in n.nextNodes)
            {
                if (next != null && index.TryGetValue(next, out int ni)) ns.next.Add(ni);
            }
            data.nodes.Add(ns);
        }

        data.mapPresetId = Id(db, MapRunState.Preset);
        data.bossIndex = MapRunState.BossNode != null && index.TryGetValue(MapRunState.BossNode, out int b) ? b : -1;
        data.currentIndex = MapRunState.CurrentNode != null && index.TryGetValue(MapRunState.CurrentNode, out int c) ? c : -1;
        data.introPlayed = MapRunState.IntroPlayed;
    }

    private static string Id(SaveDatabase db, UnityEngine.Object asset)
    {
        if (asset == null) return null;
        string id = db.GetId(asset);
        if (id == null) Debug.LogWarning($"SaveSystem: '{asset.name}' nie je v SaveDatabase - neuloží sa. (Tools -> Save System -> Refresh Save Database)");
        return id;
    }

    // --- LOADING ---

    /// <summary>
    /// Deserializes the saved run, restores <see cref="PlayerStats"/> and <see cref="MapRunState"/>, and loads <c>MapScene</c>.
    /// Returns <c>false</c> if the save file is missing, unreadable, or incompatible.
    /// </summary>
    public static bool LoadAndContinue()
    {
        if (!HasSave || LoadingScene.IsBusy) return false;

        SaveDatabase db = SaveDatabase.Get();
        if (db == null) return false;

        RunSaveData data;
        try
        {
            data = JsonUtility.FromJson<RunSaveData>(File.ReadAllText(SavePath));
        }
        catch (Exception e)
        {
            Debug.LogError($"SaveSystem: save sa nedá prečítať - {e.Message}");
            return false;
        }

        if (data == null || data.version != RunSaveData.CurrentVersion || data.nodes == null || data.nodes.Count == 0)
        {
            Debug.LogError("SaveSystem: save je poškodený alebo zo staršej verzie hry.");
            return false;
        }

        CharacterData character = db.Find<CharacterData>(data.characterId);
        if (character == null)
        {
            Debug.LogError("SaveSystem: uložená postava sa nenašla v SaveDatabase.");
            return false;
        }

        ReadPlayer(data, character, db);
        ReadMap(data, db);

        LoadingScene.Load(SceneIds.Map);
        return true;
    }

    private static void ReadPlayer(RunSaveData data, CharacterData character, SaveDatabase db)
    {
        PlayerStats p = PlayerStats.EnsureInstance();

        p.selectedCharacter = character;
        p.playerSprite = character.characterSprite;
        p.money = data.money;
        p.maxStamina = data.maxStamina;
        p.encountersDefeated = data.encountersDefeated;
        p.maxConsumables = data.maxConsumables;

        // Always deserialize the player's health grid into a mutable runtime copy.
        GridPreset hpTemplate = character.healthGridPreset != null
            ? character.healthGridPreset
            : db.FindGridByName(data.healthGrid?.name, CellSetup.Gridtype.Character);
        p.SetRuntimeHealthPreset(ReadGrid(data.healthGrid, hpTemplate, db, forceCopy: true));
        p.playerCurrentHp = data.hasCurrentHp ? data.currentHp : null;

        p.unlockedWeapons.Clear();
        foreach (GridSave w in data.weapons)
        {
            GridPreset weapon = ReadGrid(w, null, db, forceCopy: false);
            if (weapon != null) p.unlockedWeapons.Add(weapon);
        }

        p.relics.Clear();
        foreach (string id in data.relicIds)
        {
            ItemData relic = db.Find<ItemData>(id);
            if (relic != null) p.relics.Add(relic);
        }

        p.consumables.Clear();
        foreach (ConsumableSave cs in data.consumables)
        {
            ConsumableData c = ReadConsumable(cs, db);
            if (c != null) p.consumables.Add(c);
        }

        p.encountersVisited = data.encountersVisited;
        p.shopsVisited = data.shopsVisited;
        p.meadowsUsed = data.meadowsUsed;
        p.damageDone = data.damageDone;
        p.damageTaken = data.damageTaken;

        var potions = new List<ConsumableData>();
        foreach (string id in data.uniquePotionIds) potions.Add(db.Find<ConsumableData>(id));
        var relics = new List<ItemData>();
        foreach (string id in data.uniqueRelicIds) relics.Add(db.Find<ItemData>(id));
        p.RestoreUniqueItems(potions, relics);

        p.NotifyAllChanged();
    }

    private static GridPreset ReadGrid(GridSave gs, GridPreset template, SaveDatabase db, bool forceCopy)
    {
        // JsonUtility serializes null references as default empty objects (width = 0).
        if (gs == null || gs.width <= 0 || gs.height <= 0)
        {
            return template != null ? UnityEngine.Object.Instantiate(template) : null;
        }

        // Unmodified catalog asset (e.g., an unupgraded starting weapon) — return the asset reference directly.
        GridPreset asset = db.Find<GridPreset>(gs.assetId);
        if (asset != null && !forceCopy) return asset;

        if (template == null) template = asset != null ? asset : db.FindGridByName(gs.name, gs.actionType);

        GridPreset grid = template != null ? UnityEngine.Object.Instantiate(template) : ScriptableObject.CreateInstance<GridPreset>();
        if (template == null) Debug.LogWarning($"SaveSystem: originál gridu '{gs.name}' sa nenašiel - chýba ikona.");

        grid.name = gs.name;
        grid.width = gs.width;
        grid.height = gs.height;
        grid.staminaCost = gs.staminaCost;
        grid.actionType = gs.actionType;
        grid.cells = gs.cells != null ? (CellSetup[])gs.cells.Clone() : new CellSetup[gs.width * gs.height];
        return grid;
    }

    private static ConsumableData ReadConsumable(ConsumableSave cs, SaveDatabase db)
    {
        ConsumableData source = db.Find<ConsumableData>(cs.assetId);
        if (source == null || !cs.lockedShape) return source;

        var shapes = new List<GridPreset>();
        foreach (string id in cs.shapeIds)
        {
            GridPreset shape = db.Find<GridPreset>(id);
            if (shape != null) shapes.Add(shape);
        }
        if (shapes.Count == 0) return source;

        // Reconstruct a shop-locked consumable clone matching ShopSlotUI.CreatePurchasedItemWithLockedShape.
        ConsumableData copy = UnityEngine.Object.Instantiate(source);
        copy.name = source.name;
        copy.consumableShapes = shapes.ToArray();
        copy.sourceAsset = source;
        return copy;
    }

    private static void ReadMap(RunSaveData data, SaveDatabase db)
    {
        var nodes = new List<MapNodeData>(data.nodes.Count);
        foreach (NodeSave ns in data.nodes)
        {
            nodes.Add(new MapNodeData(ns.x, ns.y, ns.uiPosition)
            {
                type = ns.type,
                isVisited = ns.visited,
                isRevealed = ns.revealed
            });
        }

        for (int i = 0; i < data.nodes.Count; i++)
        {
            foreach (int ni in data.nodes[i].next)
            {
                if (ni >= 0 && ni < nodes.Count) nodes[i].nextNodes.Add(nodes[ni]);
            }
        }

        MapNodeData boss = data.bossIndex >= 0 && data.bossIndex < nodes.Count ? nodes[data.bossIndex] : null;
        MapNodeData current = data.currentIndex >= 0 && data.currentIndex < nodes.Count ? nodes[data.currentIndex] : null;

        // Skip the top-to-bottom intro pan when resuming a loaded run.
        MapRunState.RestoreRun(db.Find<MapPreset>(data.mapPresetId), nodes, boss, current, introPlayed: true);
    }

    // --- DELETION ---

    /// <summary>
    /// Deletes the active save file from disk if one exists.
    /// </summary>
    public static void DeleteSave()
    {
        try
        {
            if (File.Exists(SavePath))
            {
                File.Delete(SavePath);
                Debug.Log("SaveSystem: uložená hra zmazaná.");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"SaveSystem: save sa nepodarilo zmazať - {e.Message}");
        }
    }
}
