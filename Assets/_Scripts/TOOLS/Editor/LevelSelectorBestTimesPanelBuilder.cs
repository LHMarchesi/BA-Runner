#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Adds the two campaign best-time labels to the existing shared Play panel.
/// It intentionally preserves the existing button component, colors and feedback.
/// </summary>
public static class LevelSelectorBestTimesPanelBuilder
{
    private const string PanelName = "SelectedLevelPlayPanel";
    private const string RecordsRootName = "SelectedLevelRecords";

    [MenuItem("BA Runner/Level Selector/Add or Update Campaign Best Times Panel")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[LevelSelect Records Builder] No hay una escena abierta.");
            return;
        }

        LevelSelectManager manager = Object.FindObjectOfType<LevelSelectManager>(true);
        if (manager == null || manager.gameObject.scene != scene)
        {
            Debug.LogError("[LevelSelect Records Builder] No se encontró LevelSelectManager en la escena activa.");
            return;
        }

        Transform panelTransform = FindSceneObject(scene, PanelName);
        if (panelTransform == null)
        {
            Debug.LogError(
                "[LevelSelect Records Builder] No se encontró SelectedLevelPlayPanel. " +
                "Primero ejecutá BA Runner → Level Selector → Create or Rebuild Shared Play Button.");
            return;
        }

        GameObject panel = panelTransform.gameObject;
        Undo.RegisterFullObjectHierarchyUndo(panel, "Add Campaign Best Times Panel");

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        if (panelRect != null)
            panelRect.sizeDelta = new Vector2(Mathf.Max(panelRect.sizeDelta.x, 540f), Mathf.Max(panelRect.sizeDelta.y, 174f));

        Transform nameTransform = panelTransform.Find("SelectedLevelName");
        TextMeshProUGUI selectedName = nameTransform != null
            ? nameTransform.GetComponent<TextMeshProUGUI>()
            : FindTMP(panelTransform, "SelectedLevelName");

        if (selectedName != null)
        {
            RectTransform rect = selectedName.rectTransform;
            rect.anchorMin = new Vector2(0.04f, 0.76f);
            rect.anchorMax = new Vector2(0.96f, 0.96f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        Transform buttonTransform = panelTransform.Find("PlaySelectedLevelButton");
        Button playButton = buttonTransform != null
            ? buttonTransform.GetComponent<Button>()
            : panel.GetComponentInChildren<Button>(true);

        if (playButton != null)
        {
            RectTransform rect = playButton.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.08f, 0.055f);
            rect.anchorMax = new Vector2(0.92f, 0.42f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            // Deliberately do not overwrite Button colors, transition or feedback components.
        }

        GameObject recordsRoot = FindOrCreateUIObject(RecordsRootName, panelTransform);
        RectTransform recordsRect = recordsRoot.GetComponent<RectTransform>();
        recordsRect.anchorMin = new Vector2(0.025f, 0.455f);
        recordsRect.anchorMax = new Vector2(0.975f, 0.715f);
        recordsRect.offsetMin = Vector2.zero;
        recordsRect.offsetMax = Vector2.zero;

        TextMeshProUGUI storyText = CreateOrUpdateRecordText(
            recordsRoot.transform,
            "StoryBestTime",
            new Vector2(0.0f, 0f),
            new Vector2(0.49f, 1f),
            "BEST  --:--.--",
            new Color(0.94f, 0.78f, 0.38f, 1f),
            selectedName);

        TextMeshProUGUI ngPlusText = CreateOrUpdateRecordText(
            recordsRoot.transform,
            "NewGamePlusBestTime",
            new Vector2(0.51f, 0f),
            new Vector2(1f, 1f),
            "NG+ BEST  --:--.--",
            new Color(0.72f, 0.55f, 0.95f, 1f),
            selectedName);

        recordsRoot.SetActive(false);
        recordsRoot.transform.SetAsLastSibling();
        panel.transform.SetAsLastSibling();

        SerializedObject serializedManager = new SerializedObject(manager);
        SetReference(serializedManager, "playSelectionRoot", panel);
        SetReference(serializedManager, "playSelectedLevelButton", playButton);
        SetReference(serializedManager, "selectedLevelNameText", selectedName);
        SetReference(serializedManager, "selectedLevelRecordsRoot", recordsRoot);
        SetReference(serializedManager, "storyBestTimeText", storyText);
        SetReference(serializedManager, "newGamePlusBestTimeText", ngPlusText);
        serializedManager.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = panel;
        Debug.Log(
            "[LevelSelect Records Builder] Panel de récords Story / NG+ agregado. " +
            "Se conservó el botón JUGAR existente. Guardá la escena.", panel);
    }

    private static Transform FindSceneObject(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform candidate in transforms)
                if (candidate != null && candidate.name == objectName)
                    return candidate;
        }
        return null;
    }

    private static GameObject FindOrCreateUIObject(string objectName, Transform parent)
    {
        Transform existing = parent.Find(objectName);
        if (existing != null)
            return existing.gameObject;

        GameObject created = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer));
        Undo.RegisterCreatedObjectUndo(created, "Create " + objectName);
        created.transform.SetParent(parent, false);
        return created;
    }

    private static TextMeshProUGUI FindTMP(Transform parent, string objectName)
    {
        TextMeshProUGUI[] texts = parent.GetComponentsInChildren<TextMeshProUGUI>(true);
        foreach (TextMeshProUGUI text in texts)
            if (text != null && text.gameObject.name == objectName)
                return text;
        return null;
    }

    private static TextMeshProUGUI CreateOrUpdateRecordText(
        Transform parent,
        string objectName,
        Vector2 anchorMin,
        Vector2 anchorMax,
        string placeholder,
        Color color,
        TextMeshProUGUI fontSource)
    {
        GameObject textObject = FindOrCreateUIObject(objectName, parent);
        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        if (text == null)
            text = Undo.AddComponent<TextMeshProUGUI>(textObject);

        RectTransform rect = text.rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = new Vector2(4f, 0f);
        rect.offsetMax = new Vector2(-4f, 0f);

        if (text.font == null)
        {
            if (fontSource != null && fontSource.font != null)
                text.font = fontSource.font;
            else if (TMP_Settings.defaultFontAsset != null)
                text.font = TMP_Settings.defaultFontAsset;
        }

        text.text = placeholder;
        text.fontSize = 16f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.enableAutoSizing = true;
        text.fontSizeMin = 11f;
        text.fontSizeMax = 16f;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        text.gameObject.SetActive(false);
        return text;
    }

    private static void SetReference(SerializedObject serializedObject, string propertyName, Object value)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property != null)
            property.objectReferenceValue = value;
        else
            Debug.LogWarning("[LevelSelect Records Builder] No se encontró el campo serialized '" + propertyName + "'.");
    }
}
#endif
