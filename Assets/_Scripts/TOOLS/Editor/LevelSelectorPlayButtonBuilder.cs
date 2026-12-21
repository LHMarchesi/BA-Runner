#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class LevelSelectorPlayButtonBuilder
{
    private const string PanelName = "SelectedLevelPlayPanel";

    [MenuItem("BA Runner/Level Selector/Create or Rebuild Shared Play Button")]
    public static void CreateOrRebuild()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            Debug.LogError("[LevelSelect Builder] No hay una escena abierta.");
            return;
        }

        LevelSelectManager manager = Object.FindObjectOfType<LevelSelectManager>(true);
        if (manager == null || manager.gameObject.scene != scene)
        {
            Debug.LogError("[LevelSelect Builder] No se encontró LevelSelectManager en la escena activa.");
            return;
        }

        Canvas canvas = null;
        foreach (Canvas candidate in Object.FindObjectsOfType<Canvas>(true))
        {
            if (candidate != null && candidate.gameObject.scene == scene && candidate.isRootCanvas)
            {
                canvas = candidate;
                break;
            }
        }

        if (canvas == null)
        {
            Debug.LogError("[LevelSelect Builder] No se encontró un Canvas raíz en la escena activa.");
            return;
        }

        Transform existing = canvas.transform.Find(PanelName);
        GameObject panel = existing != null ? existing.gameObject : CreateUIObject(PanelName, canvas.transform);
        Undo.RegisterFullObjectHierarchyUndo(panel, "Build Level Selector Play Button");

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.045f);
        panelRect.anchorMax = new Vector2(0.5f, 0.045f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 0f);
        panelRect.sizeDelta = new Vector2(420f, 132f);

        Image panelImage = GetOrAdd<Image>(panel);
        panelImage.color = new Color(0.035f, 0.055f, 0.075f, 0.94f);
        panelImage.raycastTarget = false;

        TextMeshProUGUI selectedName = GetOrCreateTMP(panel.transform, "SelectedLevelName");
        RectTransform nameRect = selectedName.rectTransform;
        nameRect.anchorMin = new Vector2(0.05f, 0.67f);
        nameRect.anchorMax = new Vector2(0.95f, 0.96f);
        nameRect.offsetMin = Vector2.zero;
        nameRect.offsetMax = Vector2.zero;
        selectedName.text = "SELECCIONÁ UN NIVEL";
        selectedName.fontSize = 19f;
        selectedName.fontStyle = FontStyles.Bold;
        selectedName.alignment = TextAlignmentOptions.Center;
        selectedName.color = new Color(0.82f, 0.88f, 0.94f, 1f);
        selectedName.raycastTarget = false;

        GameObject buttonObject = FindOrCreateChild(panel.transform, "PlaySelectedLevelButton");
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0.08f, 0.08f);
        buttonRect.anchorMax = new Vector2(0.92f, 0.65f);
        buttonRect.offsetMin = Vector2.zero;
        buttonRect.offsetMax = Vector2.zero;

        Image buttonImage = GetOrAdd<Image>(buttonObject);
        buttonImage.color = new Color(0.78f, 0.08f, 0.13f, 1f);
        Button button = GetOrAdd<Button>(buttonObject);
        button.targetGraphic = buttonImage;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.82f, 0.09f, 0.14f, 1f);
        colors.highlightedColor = new Color(0.95f, 0.18f, 0.21f, 1f);
        colors.pressedColor = new Color(0.58f, 0.045f, 0.08f, 1f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(0.25f, 0.25f, 0.27f, 0.8f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        TextMeshProUGUI buttonLabel = GetOrCreateTMP(buttonObject.transform, "Label");
        RectTransform labelRect = buttonLabel.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = Vector2.zero;
        labelRect.offsetMax = Vector2.zero;
        buttonLabel.text = "JUGAR  ▶";
        buttonLabel.fontSize = 31f;
        buttonLabel.fontStyle = FontStyles.Bold;
        buttonLabel.alignment = TextAlignmentOptions.Center;
        buttonLabel.color = Color.white;
        buttonLabel.raycastTarget = false;

        panel.SetActive(false);
        panel.transform.SetAsLastSibling();

        SerializedObject serializedManager = new SerializedObject(manager);
        serializedManager.FindProperty("playSelectionRoot").objectReferenceValue = panel;
        serializedManager.FindProperty("playSelectedLevelButton").objectReferenceValue = button;
        serializedManager.FindProperty("selectedLevelNameText").objectReferenceValue = selectedName;
        serializedManager.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[LevelSelect Builder] Botón compartido JUGAR creado y conectado. Guardá la escena.", panel);
        Selection.activeGameObject = panel;
    }

    private static GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject FindOrCreateChild(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        return existing != null ? existing.gameObject : CreateUIObject(name, parent);
    }

    private static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        if (component == null)
            component = Undo.AddComponent<T>(go);
        return component;
    }

    private static TextMeshProUGUI GetOrCreateTMP(Transform parent, string name)
    {
        GameObject go = FindOrCreateChild(parent, name);
        TextMeshProUGUI text = GetOrAdd<TextMeshProUGUI>(go);
        if (text.font == null && TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;
        return text;
    }
}
#endif
