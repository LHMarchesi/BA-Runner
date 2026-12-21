#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Creates the mobile-first Story / New Game+ switch in the existing LevelSelector Canvas.
/// It does not modify level nodes, map connections, previews, or the shared Play / records panel.
/// </summary>
public static class LevelSelectorCampaignModeSwitchBuilder
{
    private const string SwitchRootName = "CampaignModeSwitch";
    private const string SwitchLabelName = "CampaignModeSwitchLabel";
    private const string SwitchAccentName = "CampaignModeSwitchAccent";

    [MenuItem("BA Runner/Level Selector/Create or Update Campaign Mode Switch")]
    public static void Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[LevelSelect Mode Switch Builder] No hay una escena abierta.");
            return;
        }

        LevelSelectManager manager = Object.FindObjectOfType<LevelSelectManager>(true);
        if (manager == null || manager.gameObject.scene != scene)
        {
            Debug.LogError("[LevelSelect Mode Switch Builder] No se encontró LevelSelectManager en la escena activa.");
            return;
        }

        Canvas canvas = FindSceneCanvas(scene);
        if (canvas == null)
        {
            Debug.LogError("[LevelSelect Mode Switch Builder] No se encontró un Canvas en la escena activa.");
            return;
        }

        Transform existing = FindSceneObject(scene, SwitchRootName);
        GameObject root = existing != null
            ? existing.gameObject
            : new GameObject(SwitchRootName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));

        if (existing == null)
            Undo.RegisterCreatedObjectUndo(root, "Create Campaign Mode Switch");
        else
            Undo.RegisterFullObjectHierarchyUndo(root, "Update Campaign Mode Switch");

        root.transform.SetParent(canvas.transform, false);
        root.transform.SetAsLastSibling();

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(1f, 1f);
        rootRect.anchorMax = new Vector2(1f, 1f);
        rootRect.pivot = new Vector2(1f, 1f);
        rootRect.anchoredPosition = new Vector2(-42f, -42f);
        rootRect.sizeDelta = new Vector2(410f, 72f);
        rootRect.localScale = Vector3.one;

        Image background = root.GetComponent<Image>();
        if (background == null)
            background = Undo.AddComponent<Image>(root);
        background.color = new Color(0.08f, 0.13f, 0.18f, 0.96f);
        background.raycastTarget = true;

        Button button = root.GetComponent<Button>();
        if (button == null)
            button = Undo.AddComponent<Button>(root);
        button.targetGraphic = background;
        button.transition = Selectable.Transition.ColorTint;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.interactable = true;
        button.colors = new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = new Color(0.94f, 0.98f, 1f, 1f),
            pressedColor = new Color(0.76f, 0.82f, 0.9f, 1f),
            selectedColor = Color.white,
            disabledColor = new Color(0.55f, 0.58f, 0.62f, 0.45f),
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };

        // Mobile tap feedback only (pointer down/up). No hover behavior is added.
        if (root.GetComponent<UIButtonFeedback>() == null)
            Undo.AddComponent<UIButtonFeedback>(root);

        GameObject accentObject = FindOrCreateChild(SwitchAccentName, root.transform);
        Image accent = GetOrAddImage(accentObject);
        RectTransform accentRect = accent.rectTransform;
        accentRect.anchorMin = new Vector2(0f, 0.12f);
        accentRect.anchorMax = new Vector2(0f, 0.88f);
        accentRect.pivot = new Vector2(0f, 0.5f);
        accentRect.anchoredPosition = new Vector2(10f, 0f);
        accentRect.sizeDelta = new Vector2(6f, 0f);
        accent.color = new Color(0.91f, 0.70f, 0.27f, 1f);
        accent.raycastTarget = false;

        GameObject labelObject = FindOrCreateChild(SwitchLabelName, root.transform);
        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        if (label == null)
            label = Undo.AddComponent<TextMeshProUGUI>(labelObject);

        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0.055f, 0f);
        labelRect.anchorMax = new Vector2(0.97f, 1f);
        labelRect.offsetMin = new Vector2(12f, 0f);
        labelRect.offsetMax = new Vector2(-8f, 0f);
        labelRect.localScale = Vector3.one;

        TextMeshProUGUI fontSource = FindFontSource(scene, label);
        if (label.font == null && fontSource != null)
        {
            label.font = fontSource.font;
            if (fontSource.fontSharedMaterial != null)
                label.fontSharedMaterial = fontSource.fontSharedMaterial;
        }
        else if (label.font == null && TMP_Settings.defaultFontAsset != null)
        {
            label.font = TMP_Settings.defaultFontAsset;
        }

        label.text = "STORY MODE  →  NEW GAME+";
        label.fontSize = 23f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.color = new Color(0.91f, 0.70f, 0.27f, 1f);
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSizeMax = 23f;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;

        SerializedObject serializedManager = new SerializedObject(manager);
        SetReference(serializedManager, "campaignModeSwitchRoot", root);
        SetReference(serializedManager, "campaignModeSwitchButton", button);
        SetReference(serializedManager, "campaignModeSwitchText", label);
        SetReference(serializedManager, "campaignModeSwitchAccent", accent);
        serializedManager.ApplyModifiedProperties();

        root.SetActive(true);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root;

        Debug.Log(
            "[LevelSelect Mode Switch Builder] Switch Story / New Game+ creado y conectado. " +
            "Solo aparecerá en Play Mode cuando los nueve niveles de Story tengan cinco estrellas. Guardá la escena.",
            root);
    }

    private static Canvas FindSceneCanvas(Scene scene)
    {
        Canvas[] canvases = Object.FindObjectsOfType<Canvas>(true);
        foreach (Canvas canvas in canvases)
            if (canvas != null && canvas.gameObject.scene == scene)
                return canvas;
        return null;
    }

    private static Transform FindSceneObject(Scene scene, string objectName)
    {
        foreach (GameObject sceneRoot in scene.GetRootGameObjects())
        {
            Transform[] transforms = sceneRoot.GetComponentsInChildren<Transform>(true);
            foreach (Transform candidate in transforms)
                if (candidate != null && candidate.name == objectName)
                    return candidate;
        }
        return null;
    }

    private static GameObject FindOrCreateChild(string objectName, Transform parent)
    {
        Transform existing = parent.Find(objectName);
        if (existing != null)
            return existing.gameObject;

        GameObject created = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer));
        Undo.RegisterCreatedObjectUndo(created, "Create " + objectName);
        created.transform.SetParent(parent, false);
        return created;
    }

    private static Image GetOrAddImage(GameObject target)
    {
        Image image = target.GetComponent<Image>();
        if (image == null)
            image = Undo.AddComponent<Image>(target);
        return image;
    }

    private static TextMeshProUGUI FindFontSource(Scene scene, TextMeshProUGUI excluded)
    {
        TextMeshProUGUI[] texts = Object.FindObjectsOfType<TextMeshProUGUI>(true);
        foreach (TextMeshProUGUI text in texts)
            if (text != null && text != excluded && text.gameObject.scene == scene && text.font != null)
                return text;
        return null;
    }

    private static void SetReference(SerializedObject serializedObject, string propertyName, Object value)
    {
        SerializedProperty property = serializedObject.FindProperty(propertyName);
        if (property != null)
            property.objectReferenceValue = value;
        else
            Debug.LogWarning(
                "[LevelSelect Mode Switch Builder] No se encontró el campo serializado '" + propertyName + "'.");
    }
}
#endif
