#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor utility that converts "*Description" child objects under "Description"
// in the currently open scene (e.g. ChoosingCharacterScene) into reusable prefabs
// and reconnects the scene objects to those prefabs.
public static class CreateDescriptionPrefabs
{
    private const string Folder = "Assets/Prefabs/CharacterDescriptions";

    [MenuItem("Tools/Create Character Description Prefabs")]
    private static void Create()
    {
        GameObject root = GameObject.Find("Description");
        if (root == null)
        {
            EditorUtility.DisplayDialog("Description prefabs", "No 'Description' object was found in the open scene.", "OK");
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
                report += $"• {go.name} – already a prefab, skipped\n";
                continue;
            }

            string path = $"{Folder}/{go.name}.prefab";
            if (File.Exists(path))
            {
                report += $"• {go.name} – {path} already exists, skipped\n";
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
                report += $"• {go.name} – ERROR while saving\n";
            }
        }

		// Mark the scene dirty so Unity prompts to save the new prefab instance links.
        EditorSceneManager.MarkSceneDirty(root.scene);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Description prefabs",
            $"Prefabs created: {created}\n\n{report}\nDon't forget to save the scene (Ctrl+S).", "OK");
    }
}
#endif
