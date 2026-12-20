#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor utility that converts "*Description" child objects under "Description"
/// in the currently open scene (e.g. ChoosingCharacterScene) into reusable prefabs
/// and reconnects the scene objects to those prefabs.
/// </summary>
public static class CreateDescriptionPrefabs
{
    private const string Folder = "Assets/Prefabs/CharacterDescriptions";

    [MenuItem("Tools/Create Character Description Prefabs")]
    private static void Create()
    {
        GameObject root = GameObject.Find("Description");
        if (root == null)
        {
            EditorUtility.DisplayDialog("Description prefaby", "V otvorenej scéne sa nenašiel objekt 'Description'.", "OK");
            return;
        }

        if (!AssetDatabase.IsValidFolder(Folder))
        {
            Directory.CreateDirectory(Folder);
            AssetDatabase.Refresh();
        }

        int created = 0;
        string report = "";
        foreach (Transform child in root.transform)
        {
            GameObject go = child.gameObject;
            if (!go.name.EndsWith("Description") || go.name == "Description") continue;

			// Skip objects that are already the root of an existing prefab instance to avoid overwriting or nesting.
            if (PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.GetOutermostPrefabInstanceRoot(go) == go)
            {
                report += $"• {go.name} – už je prefab, preskočené\n";
                continue;
            }

            string path = $"{Folder}/{go.name}.prefab";
            if (File.Exists(path))
            {
                report += $"• {go.name} – {path} už existuje, preskočené\n";
                continue;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(go, path, InteractionMode.UserAction);
            if (prefab != null)
            {
                created++;
                report += $"• {go.name} → {path}\n";
            }
            else
            {
                report += $"• {go.name} – CHYBA pri ukladaní\n";
            }
        }

		// Mark the scene dirty so Unity prompts to save the new prefab instance links.
        EditorSceneManager.MarkSceneDirty(root.scene);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Description prefaby",
            $"Vytvorených prefabov: {created}\n\n{report}\nNezabudni uložiť scénu (Ctrl+S).", "OK");
    }
}
#endif
