#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public static class LevelModeDefinitionBuilder
{
    private const string OutputFolder = "Assets/_GameplaySettings/LevelModes";

    [MenuItem("BA Runner/New Game Plus/Create or Repair Level Mode Definitions")]
    public static void CreateOrRepairDefinitions()
    {
        EnsureFolder(OutputFolder);

        string[] guids = AssetDatabase.FindAssets("t:Level_Scriptable");
        int createdStory = 0;
        int createdNewGamePlus = 0;
        int alreadyConfigured = 0;
        int skipped = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Level_Scriptable level = AssetDatabase.LoadAssetAtPath<Level_Scriptable>(path);
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID))
            {
                skipped++;
                continue;
            }

            SerializedObject serializedLevel = new SerializedObject(level);
            SerializedProperty storyProperty = serializedLevel.FindProperty("storyModeDefinition");
            SerializedProperty ngProperty = serializedLevel.FindProperty("newGamePlusModeDefinition");
            if (storyProperty == null || ngProperty == null)
            {
                Debug.LogError(
                    $"[NG+ Mode Builder] '{level.name}' does not expose the mode definition fields. " +
                    "Replace Level_Scriptable.cs and recompile before running the builder.", level);
                skipped++;
                continue;
            }

            LevelModeDefinition storyDefinition = storyProperty.objectReferenceValue as LevelModeDefinition;
            LevelModeDefinition ngDefinition = ngProperty.objectReferenceValue as LevelModeDefinition;

            if (storyDefinition == null)
            {
                string assetPath = AssetDatabase.GenerateUniqueAssetPath(
                    $"{OutputFolder}/{Sanitize(level.LevelID)}_Story.asset");
                storyDefinition = ScriptableObject.CreateInstance<LevelModeDefinition>();
                storyDefinition.name = Sanitize(level.LevelID) + "_Story";
                storyDefinition.CopyFromLegacy(level, CampaignMode.Story, false);
                AssetDatabase.CreateAsset(storyDefinition, assetPath);
                storyProperty.objectReferenceValue = storyDefinition;
                createdStory++;
            }
            else
            {
                storyDefinition.campaignMode = CampaignMode.Story;
            }

            if (ngDefinition == null)
            {
                string assetPath = AssetDatabase.GenerateUniqueAssetPath(
                    $"{OutputFolder}/{Sanitize(level.LevelID)}_NewGamePlus.asset");
                ngDefinition = ScriptableObject.CreateInstance<LevelModeDefinition>();
                ngDefinition.name = Sanitize(level.LevelID) + "_NewGamePlus";
                ngDefinition.CopyFromDefinition(storyDefinition, CampaignMode.NewGamePlus, true);
                AssetDatabase.CreateAsset(ngDefinition, assetPath);
                ngProperty.objectReferenceValue = ngDefinition;
                createdNewGamePlus++;
            }
            else
            {
                ngDefinition.campaignMode = CampaignMode.NewGamePlus;
            }

            serializedLevel.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(level);
            EditorUtility.SetDirty(storyDefinition);
            EditorUtility.SetDirty(ngDefinition);
            alreadyConfigured++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log(
            "[NG+ Mode Builder] Definitions ready. " +
            $"Story created: {createdStory}, NG+ templates created: {createdNewGamePlus}, " +
            $"levels processed: {alreadyConfigured}, skipped: {skipped}. " +
            "NG+ assets are independent copies of the current Story configuration and are marked as template copies.");

        EditorUtility.DisplayDialog(
            "BA Runner — Level Mode Definitions",
            "Mode definitions created/repaired.\n\n" +
            $"Story definitions created: {createdStory}\n" +
            $"NG+ templates created: {createdNewGamePlus}\n" +
            $"Levels processed: {alreadyConfigured}\n" +
            $"Skipped: {skipped}\n\n" +
            "Review the generated NG+ assets before enabling the campaign. " +
            "Their initial data is copied from Story so the mode has a safe playable template.",
            "OK");
    }

    [MenuItem("BA Runner/New Game Plus/Validate Level Mode Definitions")]
    public static void ValidateDefinitions()
    {
        string[] guids = AssetDatabase.FindAssets("t:Level_Scriptable");
        int missingStory = 0;
        int missingNg = 0;
        int emptyStory = 0;
        int emptyNg = 0;
        int ngTemplates = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Level_Scriptable level = AssetDatabase.LoadAssetAtPath<Level_Scriptable>(path);
            if (level == null) continue;

            SerializedObject serializedLevel = new SerializedObject(level);
            LevelModeDefinition story = serializedLevel.FindProperty("storyModeDefinition")?.objectReferenceValue as LevelModeDefinition;
            LevelModeDefinition ng = serializedLevel.FindProperty("newGamePlusModeDefinition")?.objectReferenceValue as LevelModeDefinition;

            if (story == null) missingStory++;
            else if (story.stages == null || story.stages.Count == 0) emptyStory++;

            if (ng == null) missingNg++;
            else
            {
                if (ng.stages == null || ng.stages.Count == 0) emptyNg++;
                if (ng.isTemplateCopy) ngTemplates++;
            }
        }

        Debug.Log(
            "[NG+ Mode Validation] " +
            $"Level identities: {guids.Length} | Missing Story: {missingStory} | " +
            $"Empty Story: {emptyStory} | Missing NG+: {missingNg} | " +
            $"Empty NG+: {emptyNg} | NG+ templates awaiting authoring: {ngTemplates}");

        EditorUtility.DisplayDialog(
            "BA Runner — Mode Definition Validation",
            $"Level identities: {guids.Length}\n" +
            $"Missing Story definitions: {missingStory}\n" +
            $"Empty Story definitions: {emptyStory}\n" +
            $"Missing NG+ definitions: {missingNg}\n" +
            $"Empty NG+ definitions: {emptyNg}\n" +
            $"NG+ template copies: {ngTemplates}\n\n" +
            (missingStory == 0 && emptyStory == 0 && missingNg == 0 && emptyNg == 0
                ? "All level identities have both mode definitions. NG+ template copies still need their own stages/patterns/cinematics before release."
                : "Some definitions are missing or incomplete. Run Create or Repair first."),
            "OK");
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
            return;

        string parent = Path.GetDirectoryName(folderPath)?.Replace("\\", "/");
        string folderName = Path.GetFileName(folderPath);
        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(folderName))
            return;

        if (!AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);

        AssetDatabase.CreateFolder(parent, folderName);
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Level";

        foreach (char invalid in Path.GetInvalidFileNameChars())
            value = value.Replace(invalid, '_');

        value = value.Replace('/', '_').Replace('\\', '_').Replace('.', '_');
        return value.Trim().Replace(' ', '_');
    }
}
#endif
