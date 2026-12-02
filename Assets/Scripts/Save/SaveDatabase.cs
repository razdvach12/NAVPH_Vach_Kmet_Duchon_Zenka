using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

// Katalóg všetkých assetov, ktoré sa dajú uložiť (postavy, itemy, zbrane/gridy, mapy).
// Save súbor neukladá celé assety, iba ich ID - pri načítaní sa asset nájde tu.
//
// Súbor Assets/Resources/SaveDatabase.asset sa vytvára a NAPĹŇA AUTOMATICKY
// (pri každom spustení Play módu a pri builde) - ručne ho netreba upravovať.
// Ručne: menu Tools -> Save System -> Refresh Save Database.
public class SaveDatabase : ScriptableObject
{
    public const string ResourcesPath = "SaveDatabase";

    [Serializable]
    public struct Entry
    {
        public string id;   // GUID assetu - nemení sa ani pri premenovaní / presune súboru
        public Object asset;
    }

    public List<Entry> entries = new List<Entry>();

    private Dictionary<Object, string> idByAsset;
    private Dictionary<string, Object> assetById;
    private Dictionary<string, List<GridPreset>> gridsByName;

    private static SaveDatabase cached;

    public static SaveDatabase Get()
    {
        if (cached == null)
        {
            cached = Resources.Load<SaveDatabase>(ResourcesPath);
            if (cached == null) Debug.LogError("SaveDatabase: chýba Assets/Resources/SaveDatabase.asset (vytvorí sa sám pri spustení Play módu).");
        }
        return cached;
    }

    // Editor po aktualizácii zoznamu zavolá, aby sa slovníky postavili znova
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

    // ID assetu, alebo null ak to nie je asset z katalógu (napr. kópia vytvorená počas hry)
    public string GetId(Object asset)
    {
        if (asset == null) return null;
        EnsureLookups();
        return idByAsset.TryGetValue(asset, out string id) ? id : null;
    }

    public T Find<T>(string id) where T : Object
    {
        if (string.IsNullOrEmpty(id)) return null;
        EnsureLookups();
        return assetById.TryGetValue(id, out Object asset) ? asset as T : null;
    }

    // Pre kópie zbraní (zväčšené / otočené) - majú rovnaké meno ako originálny asset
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
