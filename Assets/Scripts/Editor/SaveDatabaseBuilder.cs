using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Automaticky napĺňa Assets/Resources/SaveDatabase.asset všetkými postavami, itemami,
// gridmi (zbrane, HP gridy, tvary) a mapami z projektu.
// Spúšťa sa pred každým Play módom a pred buildom - netreba nič robiť ručne.
[InitializeOnLoad]
public static class SaveDatabaseBuilder
{
    private const string AssetPath = "Assets/Resources/SaveDatabase.asset";

    // Typy assetov, ktoré sa ukladajú (podtriedy, napr. ConsumableData, sa nájdu cez ItemData)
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
                if (!seen.Add(guid)) continue;
                Object asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null || asset is SaveDatabase) continue;
                entries.Add(new SaveDatabase.Entry { id = guid, asset = asset });
            }
        }
        entries.Sort((a, b) => string.CompareOrdinal(a.id, b.id));

        if (!IsSame(db.entries, entries))
        {
            db.entries = entries;
            db.Invalidate();
            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            Debug.Log($"SaveDatabase: aktualizovaná ({entries.Count} assetov).");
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

    private class BuildHook : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Refresh();
    }
}
