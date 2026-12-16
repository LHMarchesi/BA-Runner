using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Runtime-generated developer tools panel.
/// Available only in the Unity Editor and Development Builds.
/// Press F1 to toggle it. No scene references or manual UI setup are required.
/// </summary>
public sealed class DeveloperConsole : MonoBehaviour
{
    private static DeveloperConsole instance;

    private GameObject canvasRoot;
    private GameObject overlayRoot;
    private GameObject mainButtonsRoot;
    private GameObject confirmationButtonsRoot;
    private TMP_Text statusText;

    private bool isOpen;
    private bool pausedByConsole;
    private float previousTimeScale = 1f;
    private bool previousCursorVisible;
    private CursorLockMode previousCursorLockState;
    private string actionMessage = string.Empty;
    private float actionMessageTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        // Do not include or activate developer tools in release builds.
        if (!Application.isEditor && !Debug.isDebugBuild)
            return;

        if (instance != null)
            return;

        GameObject root = new GameObject("[BA Runner] Developer Console");
        root.AddComponent<DeveloperConsole>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        BuildInterface();
        SetOpen(false);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.f1Key.wasPressedThisFrame)
                SetOpen(!isOpen);
            else if (isOpen && keyboard.escapeKey.wasPressedThisFrame)
                SetOpen(false);
        }

        if (!isOpen)
            return;

        if (!string.IsNullOrEmpty(actionMessage) && Time.unscaledTime - actionMessageTime > 4f)
            actionMessage = string.Empty;

        RefreshStatus();
    }

    private void OnDestroy()
    {
        if (pausedByConsole)
            Time.timeScale = previousTimeScale;

        if (instance == this)
            instance = null;
    }

    private void BuildInterface()
    {
        GameObject canvasObject = new GameObject(
            "DeveloperConsoleCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster)
        );
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 32000;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasRoot = canvasObject;

        overlayRoot = CreateUIObject("Dim Background", canvasRoot.transform);
        RectTransform overlayRect = overlayRoot.GetComponent<RectTransform>();
        Stretch(overlayRect);

        Image overlayImage = overlayRoot.AddComponent<Image>();
        overlayImage.color = new Color(0.015f, 0.02f, 0.035f, 0.78f);
        overlayImage.raycastTarget = true;

        GameObject panel = CreateUIObject("Developer Panel", overlayRoot.transform);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.08f, 0.07f);
        panelRect.anchorMax = new Vector2(0.92f, 0.93f);
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        Image panelImage = panel.AddComponent<Image>();
        panelImage.color = new Color(0.055f, 0.07f, 0.10f, 0.99f);
        panelImage.raycastTarget = true;

        VerticalLayoutGroup panelLayout = panel.AddComponent<VerticalLayoutGroup>();
        panelLayout.padding = new RectOffset(28, 28, 24, 22);
        panelLayout.spacing = 12f;
        panelLayout.childAlignment = TextAnchor.UpperCenter;
        panelLayout.childControlWidth = true;
        panelLayout.childControlHeight = true;
        panelLayout.childForceExpandWidth = true;
        panelLayout.childForceExpandHeight = false;

        CreateText(
            "Title",
            panel.transform,
            "BA RUNNER  /  DEVELOPER TOOLS",
            30,
            48f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            new Color(0.45f, 0.88f, 1f)
        );

        statusText = CreateText(
            "Status",
            panel.transform,
            string.Empty,
            17,
            90f,
            FontStyles.Normal,
            TextAlignmentOptions.Center,
            Color.white
        );
        statusText.enableWordWrapping = true;

        mainButtonsRoot = CreateUIObject("Main Actions", panel.transform);
        VerticalLayoutGroup mainLayout = mainButtonsRoot.AddComponent<VerticalLayoutGroup>();
        ConfigureButtonLayout(mainLayout);
        LayoutElement mainLayoutElement = mainButtonsRoot.AddComponent<LayoutElement>();
        mainLayoutElement.flexibleHeight = 1f;

        AddActionButton(mainButtonsRoot.transform, "RESET PROGRESS + STARS + COINS", new Color(0.62f, 0.18f, 0.20f), ShowResetConfirmation);
        AddActionButton(mainButtonsRoot.transform, "UNLOCK ALL LEVELS", new Color(0.16f, 0.34f, 0.49f), UnlockAllLevels);
        AddActionButton(mainButtonsRoot.transform, "MAX STARS ALL LEVELS  (+ MISSING COINS)", new Color(0.48f, 0.34f, 0.12f), MaxStarsAllLevels);
        AddActionButton(mainButtonsRoot.transform, "WIN CURRENT LEVEL  /  5 STARS", new Color(0.14f, 0.43f, 0.29f), WinCurrentLevelWithFiveStars);
        AddActionButton(mainButtonsRoot.transform, "CLOSE  [F1 / ESC]", new Color(0.20f, 0.22f, 0.27f), () => SetOpen(false));

        confirmationButtonsRoot = CreateUIObject("Reset Confirmation", panel.transform);
        VerticalLayoutGroup confirmationLayout = confirmationButtonsRoot.AddComponent<VerticalLayoutGroup>();
        ConfigureButtonLayout(confirmationLayout);
        LayoutElement confirmationElement = confirmationButtonsRoot.AddComponent<LayoutElement>();
        confirmationElement.flexibleHeight = 1f;

        AddActionButton(confirmationButtonsRoot.transform, "CONFIRM RESET  /  DELETE PROGRESSION + CURRENCY", new Color(0.72f, 0.12f, 0.16f), ConfirmReset);
        AddActionButton(confirmationButtonsRoot.transform, "CANCEL", new Color(0.20f, 0.22f, 0.27f), CancelReset);
        confirmationButtonsRoot.SetActive(false);

        TMP_Text footer = CreateText(
            "Footer",
            panel.transform,
            "F1: toggle console     ESC: close     Available in Editor / Development Builds",
            14,
            28f,
            FontStyles.Normal,
            TextAlignmentOptions.Center,
            new Color(0.62f, 0.68f, 0.75f)
        );
        footer.enableWordWrapping = true;

        overlayRoot.SetActive(false);
    }

    private static void ConfigureButtonLayout(VerticalLayoutGroup layout)
    {
        layout.padding = new RectOffset(0, 0, 0, 0);
        layout.spacing = 11f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
    }

    private void AddActionButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = CreateUIObject(label, parent);
        LayoutElement layoutElement = buttonObject.AddComponent<LayoutElement>();
        layoutElement.minHeight = 62f;
        layoutElement.preferredHeight = 70f;
        layoutElement.flexibleWidth = 1f;

        Image image = buttonObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = true;

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);

        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.16f);
        colors.pressedColor = Color.Lerp(color, Color.black, 0.20f);
        colors.selectedColor = colors.highlightedColor;
        colors.disabledColor = new Color(color.r, color.g, color.b, 0.45f);
        colors.colorMultiplier = 1f;
        button.colors = colors;

        TMP_Text labelText = CreateText(
            "Label",
            buttonObject.transform,
            label,
            20,
            0f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            Color.white
        );
        RectTransform labelRect = labelText.rectTransform;
        Stretch(labelRect);
        labelRect.offsetMin = new Vector2(12f, 4f);
        labelRect.offsetMax = new Vector2(-12f, -4f);
        labelText.enableAutoSizing = true;
        labelText.fontSizeMin = 14f;
        labelText.fontSizeMax = 20f;
        labelText.raycastTarget = false;
    }

    private TMP_Text CreateText(
        string objectName,
        Transform parent,
        string value,
        float fontSize,
        float preferredHeight,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color
    )
    {
        GameObject textObject = CreateUIObject(objectName, parent);
        TMP_Text text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.enableAutoSizing = false;
        text.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null)
            text.font = TMP_Settings.defaultFontAsset;
        else
            text.font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");

        if (preferredHeight > 0f)
        {
            LayoutElement layoutElement = textObject.AddComponent<LayoutElement>();
            layoutElement.minHeight = preferredHeight;
            layoutElement.preferredHeight = preferredHeight;
        }

        return text;
    }

    private static GameObject CreateUIObject(string objectName, Transform parent)
    {
        GameObject result = new GameObject(objectName, typeof(RectTransform));
        result.transform.SetParent(parent, false);
        return result;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private void SetOpen(bool open)
    {
        if (isOpen == open)
            return;

        isOpen = open;

        if (open)
        {
            previousTimeScale = Time.timeScale;
            pausedByConsole = previousTimeScale > 0f;
            if (pausedByConsole)
                Time.timeScale = 0f;

            previousCursorVisible = Cursor.visible;
            previousCursorLockState = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            mainButtonsRoot.SetActive(true);
            confirmationButtonsRoot.SetActive(false);
            RefreshStatus();
        }
        else
        {
            if (pausedByConsole)
            {
                Time.timeScale = previousTimeScale;
                pausedByConsole = false;
            }

            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLockState;
        }

        overlayRoot.SetActive(open);
    }

    private void RefreshStatus()
    {
        if (statusText == null)
            return;

        string currentLevelName = ProgressionManager.Instance != null &&
                                  ProgressionManager.Instance.CurrentLevel != null
            ? ProgressionManager.Instance.CurrentLevel.LevelID
            : "(no active level)";

        int coins = StarCurrencyManager.Instance != null
            ? StarCurrencyManager.Instance.Balance
            : 0;

        string message =
            $"SCENE: {SceneManager.GetActiveScene().name}\n" +
            $"CURRENT LEVEL: {currentLevelName}\n" +
            $"CURRENCY: {coins:N0} coins";

        if (!string.IsNullOrEmpty(actionMessage))
            message += "\n\n" + actionMessage;

        statusText.text = message;
    }

    private void SetMessage(string message)
    {
        actionMessage = message;
        actionMessageTime = Time.unscaledTime;
        RefreshStatus();
    }

    private void ShowResetConfirmation()
    {
        mainButtonsRoot.SetActive(false);
        confirmationButtonsRoot.SetActive(true);
        SetMessage(
            "This removes campaign progress, flags, narrative saves, stars, records and coins. " +
            "Audio, language and tutorial preferences are preserved."
        );
    }

    private void CancelReset()
    {
        confirmationButtonsRoot.SetActive(false);
        mainButtonsRoot.SetActive(true);
        SetMessage("Reset cancelled. No saved data was changed.");
    }

    private void ConfirmReset()
    {
        if (ProgressionManager.Instance == null)
        {
            SetMessage("ERROR: ProgressionManager is not available.");
            return;
        }

        // Resetting while LevelManager is actively running could cause that
        // gameplay session to write fresh data into the newly reset profile.
        if (FindObjectOfType<LevelManager>() != null)
        {
            SetMessage("RESET BLOCKED: return to the Menu or Level Selector before resetting the save.");
            return;
        }

        ProgressionManager.Instance.ResetProgress();

        if (StarCurrencyManager.Instance != null)
            StarCurrencyManager.Instance.ResetWalletForNewProfile();

        PlayerPrefs.Save();
        confirmationButtonsRoot.SetActive(false);
        mainButtonsRoot.SetActive(true);
        SetMessage("Save reset complete: campaign, stars, records, narrative saves and coins cleared. Settings preserved.");
        RefreshLevelSelectorIfPresent();
    }

    private void UnlockAllLevels()
    {
        if (ProgressionManager.Instance == null)
        {
            SetMessage("ERROR: ProgressionManager is not available.");
            return;
        }

        int count = ProgressionManager.Instance.DeveloperUnlockAllLevels();
        SetMessage(count > 0
            ? $"Unlocked {count} levels. They are available to select, but are not marked completed."
            : "No levels were found. Check the startingLevel reference on ProgressionManager.");
        RefreshLevelSelectorIfPresent();
    }

    private void MaxStarsAllLevels()
    {
        if (ProgressionManager.Instance == null)
        {
            SetMessage("ERROR: ProgressionManager is not available.");
            return;
        }

        int balanceBefore = StarCurrencyManager.Instance != null
            ? StarCurrencyManager.Instance.Balance
            : 0;

        int count = ProgressionManager.Instance.DeveloperMaxStarsAllLevels();

        int balanceAfter = StarCurrencyManager.Instance != null
            ? StarCurrencyManager.Instance.Balance
            : balanceBefore;

        SetMessage(count > 0
            ? $"Set {count} levels to 5 stars and completed. Missing star rewards credited: +{Mathf.Max(0, balanceAfter - balanceBefore)} coins."
            : "No levels were found. Check the startingLevel reference on ProgressionManager.");
        RefreshLevelSelectorIfPresent();
    }

    private void WinCurrentLevelWithFiveStars()
    {
        LevelManager levelManager = FindObjectOfType<LevelManager>();
        if (levelManager == null)
        {
            SetMessage("This action is only available during an active Story Mode level.");
            return;
        }

        // Hide the debug overlay before the standard victory UI is raised.
        SetOpen(false);
        bool completed = levelManager.DeveloperWinCurrentLevelWithFiveStars();

        if (!completed)
            SetOpen(true);
    }

    private static void RefreshLevelSelectorIfPresent()
    {
        LevelSelectManager selector = FindObjectOfType<LevelSelectManager>();
        if (selector != null)
            selector.RefreshLevelSelector();
    }
}
