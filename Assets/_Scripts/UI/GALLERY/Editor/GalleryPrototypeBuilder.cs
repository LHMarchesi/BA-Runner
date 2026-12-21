#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class GalleryPrototypeBuilder
{
    private const string RootFolder = "Assets/_Data/GALLERY";
    private const string CollectionsFolder = RootFolder + "/Collections";
    private const string ResourcesFolder = RootFolder + "/Resources";
    private const string CatalogPath = ResourcesFolder + "/GalleryCatalog.asset";
    private const string ThemePath = ResourcesFolder + "/GalleryTheme.asset";
    private const string SceneFolder = "Assets/Scenes";
    private const string ScenePath = SceneFolder + "/Gallery.unity";

    [MenuItem("BA Runner/Gallery/Create or Rebuild Gallery Prototype Scene")]
    public static void CreateOrRebuildGallery()
    {
        EnsureFolders();
        GalleryTheme theme = GetOrCreateTheme();
        GalleryCatalog catalog = GetOrCreateCatalog();
        List<Level_Scriptable> levels = FindStoryLevels();
        if (levels.Count == 0)
        {
            EditorUtility.DisplayDialog(
                "Gallery Builder",
                "No Level_Scriptable assets were found. Import the Story Mode level assets before building Gallery.",
                "OK");
            return;
        }

        List<GalleryCollectionDefinition> collections = BuildOrRefreshCollections(levels);
        catalog.collections = collections;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();

        CreateScene(catalog, theme);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(
            "[Gallery Builder] Prototype scene created at " + ScenePath + ". " +
            collections.Count + " collection definition(s) were linked. " +
            "Artwork and EnvironmentPresentation lists were left empty intentionally; " +
            "runtime uses Level_Scriptable.winLevelImage and stage EnvironmentProfiles as temporary sources.");

        EditorUtility.DisplayDialog(
            "Gallery Prototype Created",
            "Gallery.unity was created and added to Build Settings.\n\n" +
            "Collections: " + collections.Count + "\n" +
            "Artwork entries: intentionally empty\n" +
            "Environment presentation overrides: intentionally empty\n\n" +
            "The prototype reads level win images and stage EnvironmentProfiles automatically. " +
            "Open the scene and press Play to preview it.",
            "Open Gallery Scene");

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    [MenuItem("BA Runner/Gallery/Refresh Gallery Catalog From Level Assets")]
    public static void RefreshCatalogOnly()
    {
        EnsureFolders();
        GalleryCatalog catalog = GetOrCreateCatalog();
        List<Level_Scriptable> levels = FindStoryLevels();
        List<GalleryCollectionDefinition> collections = BuildOrRefreshCollections(levels);
        catalog.collections = collections;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Gallery Builder] Catalog refreshed. Existing artwork/environment assignments were preserved.");
    }

    [MenuItem("BA Runner/Gallery/Validate Gallery Catalog")]
    public static void ValidateGalleryCatalog()
    {
        GalleryCatalog catalog = AssetDatabase.LoadAssetAtPath<GalleryCatalog>(CatalogPath);
        if (catalog == null)
        {
            Debug.LogError("[Gallery Validation] GalleryCatalog.asset was not found. Run Create or Rebuild Gallery Prototype Scene.");
            return;
        }

        int valid = 0;
        int invalid = 0;
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GalleryCollectionDefinition collection in catalog.collections)
        {
            if (collection == null || collection.level == null)
            {
                invalid++;
                Debug.LogError("[Gallery Validation] Collection entry has no asset or Level_Scriptable reference.", collection);
                continue;
            }

            if (string.IsNullOrWhiteSpace(collection.collectionId) || !ids.Add(collection.collectionId))
            {
                invalid++;
                Debug.LogError("[Gallery Validation] Missing or duplicate Collection ID: " + collection.collectionId, collection);
                continue;
            }

            valid++;
        }

        if (invalid == 0)
            Debug.Log("[Gallery Validation] Catalog valid. Collections: " + valid + ". Artwork/image fields can remain empty in this prototype.");
        else
            Debug.LogError("[Gallery Validation] " + invalid + " invalid collection(s), " + valid + " valid.");
    }

    private static void EnsureFolders()
    {
        CreateFolderIfMissing("Assets", "_Data");
        CreateFolderIfMissing("Assets/_Data", "GALLERY");
        CreateFolderIfMissing(RootFolder, "Collections");
        CreateFolderIfMissing(RootFolder, "Resources");
        CreateFolderIfMissing("Assets", "Scenes");
    }

    private static void CreateFolderIfMissing(string parent, string folder)
    {
        string path = parent + "/" + folder;
        if (!AssetDatabase.IsValidFolder(path))
            AssetDatabase.CreateFolder(parent, folder);
    }

    private static GalleryTheme GetOrCreateTheme()
    {
        GalleryTheme theme = AssetDatabase.LoadAssetAtPath<GalleryTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<GalleryTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }

        if (theme.displayFont == null)
        {
            string[] fontGuids = AssetDatabase.FindAssets("Jersey10-Regular SDF t:TMP_FontAsset");
            if (fontGuids.Length > 0)
            {
                string fontPath = AssetDatabase.GUIDToAssetPath(fontGuids[0]);
                theme.displayFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(fontPath);
            }
        }

        EditorUtility.SetDirty(theme);
        return theme;
    }

    private static GalleryCatalog GetOrCreateCatalog()
    {
        GalleryCatalog catalog = AssetDatabase.LoadAssetAtPath<GalleryCatalog>(CatalogPath);
        if (catalog != null)
            return catalog;

        catalog = ScriptableObject.CreateInstance<GalleryCatalog>();
        AssetDatabase.CreateAsset(catalog, CatalogPath);
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    private static List<Level_Scriptable> FindStoryLevels()
    {
        string[] guids = AssetDatabase.FindAssets("t:Level_Scriptable");
        List<Level_Scriptable> all = new List<Level_Scriptable>();
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Level_Scriptable level = AssetDatabase.LoadAssetAtPath<Level_Scriptable>(path);
            if (level != null && !all.Contains(level))
                all.Add(level);
        }

        if (all.Count <= 1)
            return all;

        Level_Scriptable root = all.FirstOrDefault(level =>
            string.Equals(level.LevelID, "Constitucion", StringComparison.OrdinalIgnoreCase));
        if (root == null)
            root = all.FirstOrDefault(level => level.name.IndexOf("Level1", StringComparison.OrdinalIgnoreCase) >= 0);

        if (root == null)
        {
            Debug.LogWarning("[Gallery Builder] Could not identify the Story Mode root level. Using all Level_Scriptable assets sorted by LevelID.");
            return all.OrderBy(level => level.LevelID, StringComparer.OrdinalIgnoreCase).ToList();
        }

        List<Level_Scriptable> ordered = new List<Level_Scriptable>();
        HashSet<Level_Scriptable> visited = new HashSet<Level_Scriptable>();
        Queue<Level_Scriptable> queue = new Queue<Level_Scriptable>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            Level_Scriptable level = queue.Dequeue();
            if (level == null || !visited.Add(level))
                continue;

            ordered.Add(level);

            if (level.Variants != null)
            {
                foreach (LevelVariant variant in level.Variants)
                {
                    if (variant != null && variant.NextLevel != null && !visited.Contains(variant.NextLevel))
                        queue.Enqueue(variant.NextLevel);
                }
            }

            if (level.DefaultNextLevel != null && !visited.Contains(level.DefaultNextLevel))
                queue.Enqueue(level.DefaultNextLevel);
        }

        // Preserve disconnected level assets as well instead of silently omitting content.
        foreach (Level_Scriptable level in all.OrderBy(item => item.LevelID, StringComparer.OrdinalIgnoreCase))
        {
            if (level != null && visited.Add(level))
            {
                Debug.LogWarning("[Gallery Builder] Level asset is not reachable from the Story root and was appended to the archive: " + level.LevelID, level);
                ordered.Add(level);
            }
        }

        return ordered;
    }

    private static List<GalleryCollectionDefinition> BuildOrRefreshCollections(List<Level_Scriptable> levels)
    {
        List<GalleryCollectionDefinition> result = new List<GalleryCollectionDefinition>();
        for (int i = 0; i < levels.Count; i++)
        {
            Level_Scriptable level = levels[i];
            if (level == null)
                continue;

            string safe = SafeFileName(level.name);
            string path = CollectionsFolder + "/Collection_" + safe + ".asset";
            GalleryCollectionDefinition collection = AssetDatabase.LoadAssetAtPath<GalleryCollectionDefinition>(path);
            if (collection == null)
            {
                collection = ScriptableObject.CreateInstance<GalleryCollectionDefinition>();
                collection.collectionId = safe;
                collection.displayName = level.LevelID;
                collection.sortOrder = i;
                collection.includeInArchive = true;
                collection.level = level;
                // coverImage, artworks and environmentPresentations remain empty by design.
                AssetDatabase.CreateAsset(collection, path);
            }
            else
            {
                // Refresh only missing metadata and the Level link. Preserve manual names,
                // ordering, visibility, cover art, artwork entries and environment previews.
                collection.collectionId = string.IsNullOrWhiteSpace(collection.collectionId) ? safe : collection.collectionId;
                collection.displayName = string.IsNullOrWhiteSpace(collection.displayName) ? level.LevelID : collection.displayName;
                if (collection.sortOrder < 0)
                    collection.sortOrder = i;
                collection.level = level;
                if (collection.artworks == null)
                    collection.artworks = new List<GalleryArtworkEntry>();
                if (collection.environmentPresentations == null)
                    collection.environmentPresentations = new List<GalleryEnvironmentPresentation>();
            }

            EditorUtility.SetDirty(collection);
            result.Add(collection);
        }

        return result;
    }

    private static void CreateScene(GalleryCatalog catalog, GalleryTheme theme)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject root = new GameObject("GalleryRoot");
        GallerySceneController controller = root.AddComponent<GallerySceneController>();
        SerializedObject serialized = new SerializedObject(controller);
        serialized.FindProperty("catalog").objectReferenceValue = catalog;
        serialized.FindProperty("theme").objectReferenceValue = theme;
        serialized.FindProperty("menuSceneName").stringValue = "Menu";
        serialized.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuildSettings(ScenePath);
        Selection.activeGameObject = root;
    }

    private static void AddSceneToBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(scene => scene.path == scenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }

    private static string SafeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "LevelCollection";
        foreach (char invalid in Path.GetInvalidFileNameChars())
            value = value.Replace(invalid, '_');
        return value.Replace(' ', '_').Replace('.', '_').Replace('/', '_').Replace('\\', '_');
    }
}
#endif
