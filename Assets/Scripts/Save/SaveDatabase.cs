using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Catalog mapping persistent Unity asset GUIDs to saveable ScriptableObjects (characters, items, weapons/grids, and map presets).
// Automatically generated and refreshed at Assets/Resources/SaveDatabase.asset on entering Play Mode and before builds
// (or manually via Tools -> Save System -> Refresh Save Database).
public class SaveDatabase : ScriptableObject
{
    public const string ResourcesPath = "SaveDatabase";

    [Serializable]
    public struct Entry
    {
        public string id;   // Persistent Unity asset GUID (survives file renames and folder moves).
        public Object asset;
    }

    public List<Entry> entries = new List<Entry>();

    private Dictionary<Object, string> idByAsset;
    private Dictionary<string, Object> assetById;
    private Dictionary<string, List<GridPreset>> gridsByName;

    private static SaveDatabase cached;

    // Loads and caches the global SaveDatabase asset from Resources.
    public static SaveDatabase Get()
    {
        if (cached == null)
        {
            cached = Resources.Load<SaveDatabase>(ResourcesPath);
            if (cached == null) Debug.LogError("SaveDatabase: Assets/Resources/SaveDatabase.asset is missing (it creates itself when Play mode starts).");
        }
        return cached;
    }

    // Called by the Editor builder after refreshing entries so runtime lookup dictionaries rebuild on next access.
    public void Invalidate() => idByAsset = null;

    private void EnsureLookups()
    {
        if (idByAsset != null) return;

        idByAsset = new Dictionary<Object, string>();
        assetById = new Dictionary<string, Object>();
        gridsByName = new Dictionary<string, List<GridPreset>>();

        foreach (Entry e in entries)
        {
            if (e.asset == null || string.IsNullOrEmpty(e.id)) continue;
            idByAsset[e.asset] = e.id;
            assetById[e.id] = e.asset;

            if (e.asset is GridPreset grid)
            {
                if (!gridsByName.TryGetValue(grid.name, out var list)) gridsByName[grid.name] = list = new List<GridPreset>();
                list.Add(grid);
            }
        }
    }

    // Returns the catalog GUID for asset, or null if it is an unregistered runtime clone.
    public string GetId(Object asset)
    {
        if (asset == null) return null;
        EnsureLookups();
        return idByAsset.TryGetValue(asset, out string id) ? id : null;
    }

    // Resolves a catalog GUID back to its typed asset reference, or null if not found.
    public T Find<T>(string id) where T : Object
    {
        if (string.IsNullOrEmpty(id)) return null;
        EnsureLookups();
        return assetById.TryGetValue(id, out Object asset) ? asset as T : null;
    }

    // Finds the original catalog GridPreset matching gridName (used to recover icons/templates for upgraded runtime clones).
    public GridPreset FindGridByName(string gridName, CellSetup.Gridtype preferredType)
    {
        if (string.IsNullOrEmpty(gridName)) return null;
        EnsureLookups();
        if (!gridsByName.TryGetValue(gridName, out var list) || list.Count == 0) return null;

        foreach (GridPreset g in list)
        {
            if (g.actionType == preferredType) return g;
        }
        return list[0];
    }
}
