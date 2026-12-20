using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;


/// <summary>
/// Automatically populates <c>Assets/Resources/SaveDatabase.asset</c> with all saveable
/// ScriptableObject assets (characters, items, grids, and maps) in the project.
/// Runs automatically before entering Play Mode and before builds.
/// </summary>
[InitializeOnLoad]
public static class SaveDatabaseBuilder
{
    private const string AssetPath = "Assets/Resources/SaveDatabase.asset";

	// Asset type filters to index. Derived types (e.g., ConsumableData) are matched via their base type (ItemData).
	private static readonly string[] SearchFilters =
    {
        "t:CharacterData",
        "t:ItemData",
        "t:GridPreset",
        "t:MapPreset"
    };

    static SaveDatabaseBuilder()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode) Refresh();
        };
    }

	/// <summary>
	/// Scans the project for all matching assets and updates the SaveDatabase asset if any entries changed.
	/// </summary>
	[MenuItem("Tools/Save System/Refresh Save Database")]
    public static void Refresh()
    {
        SaveDatabase db = AssetDatabase.LoadAssetAtPath<SaveDatabase>(AssetPath);
        if (db == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            db = ScriptableObject.CreateInstance<SaveDatabase>();
            AssetDatabase.CreateAsset(db, AssetPath);
        }

        var entries = new List<SaveDatabase.Entry>();
        var seen = new HashSet<string>();

        foreach (string filter in SearchFilters)
        {
            foreach (string guid in AssetDatabase.FindAssets(filter, new[] { "Assets" }))
            {
				// Avoid duplicates if an asset matches multiple filters.
				if (!seen.Add(guid)) continue;
                Object asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null || asset is SaveDatabase) continue;
                entries.Add(new SaveDatabase.Entry { id = guid, asset = asset });
            }
        }

		// Keep deterministic ordering so the asset file doesn't produce noisy diffs in version control.
		entries.Sort((a, b) => string.CompareOrdinal(a.id, b.id));

		// Only write to disk if the database actually changed to avoid unnecessary reimports and dirty states.
		if (!IsSame(db.entries, entries))
        {
            db.entries = entries;
            db.Invalidate();
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
			Debug.Log($"SaveDatabase: updated ({entries.Count} assets).");
		}
    }

    private static bool IsSame(List<SaveDatabase.Entry> a, List<SaveDatabase.Entry> b)
    {
        if (a == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].id != b[i].id || a[i].asset != b[i].asset) return false;
        }
        return true;
    }

	// Ensures the save database is always up to date in standalone builds, even if Play Mode wasn't entered first.
	private class BuildHook : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Refresh();
    }
}
