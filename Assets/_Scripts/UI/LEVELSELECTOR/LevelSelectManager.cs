using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class LevelSelectManager : MonoBehaviour
{
    [Header("Nodes")]
    [SerializeField] private List<LevelNodeUI> levelNodes = new List<LevelNodeUI>();

    [Header("Connections")]
    [Tooltip("Asigná acá únicamente las líneas que dibujaste y posicionaste manualmente en la escena.")]
    [SerializeField] private List<LevelConnectionUI> levelConnections = new List<LevelConnectionUI>();

    [Header("Mobile Preview")]
    [SerializeField] private LevelBackgroundController backgroundController;

    [Header("Campaign Mode Switch")]
    [Tooltip("Se muestra únicamente cuando Story Mode cumple el requisito de desbloqueo de NG+.")]
    [SerializeField] private GameObject campaignModeSwitchRoot;
    [SerializeField] private Button campaignModeSwitchButton;
    [SerializeField] private TextMeshProUGUI campaignModeSwitchText;
    [SerializeField] private Image campaignModeSwitchAccent;
    [SerializeField] private string localizationTable = "LocalizationTableBARUNNER";
    [SerializeField] private string switchToNewGamePlusEntryKey = "LEVELSELECT_SWITCH_TO_NGPLUS";
    [SerializeField] private string switchToStoryEntryKey = "LEVELSELECT_SWITCH_TO_STORY";
    [SerializeField] private Color storySwitchAccent = new Color(0.91f, 0.70f, 0.27f, 1f);
    [SerializeField] private Color newGamePlusSwitchAccent = new Color(0.68f, 0.45f, 0.93f, 1f);

    [Header("Selected Level / Play")]
    [Tooltip("Panel único que contiene el botón grande JUGAR y el nombre del nivel seleccionado.")]
    [SerializeField] private GameObject playSelectionRoot;
    [SerializeField] private Button playSelectedLevelButton;
    [SerializeField] private TextMeshProUGUI selectedLevelNameText;

    [Header("Selected Level Records")]
    [Tooltip("Panel que contiene ambos récords. Se oculta si el nivel no tiene tiempos registrados.")]
    [SerializeField] private GameObject selectedLevelRecordsRoot;
    [SerializeField] private TextMeshProUGUI storyBestTimeText;
    [SerializeField] private TextMeshProUGUI newGamePlusBestTimeText;

    private bool hasStarted;
    private LevelNodeUI selectedNode;
    private CampaignMode selectedCampaignMode = CampaignMode.Story;
    private Coroutine campaignModeLocalizationCoroutine;

    public CampaignMode SelectedCampaignMode => selectedCampaignMode;

    private void Awake()
    {
        if (backgroundController == null)
            backgroundController = FindObjectOfType<LevelBackgroundController>();

        ResolvePlaySelectionReferences();
        ResolveCampaignModeSwitchReferences();
        InitializeNodes();
        DisableUnassignedConnections();

        if (playSelectedLevelButton != null)
        {
            playSelectedLevelButton.onClick.RemoveListener(PlaySelectedLevel);
            playSelectedLevelButton.onClick.AddListener(PlaySelectedLevel);
        }

        if (campaignModeSwitchButton != null)
        {
            campaignModeSwitchButton.onClick.RemoveListener(ToggleCampaignMode);
            campaignModeSwitchButton.onClick.AddListener(ToggleCampaignMode);
        }

        SetPlaySelectionVisible(false);
    }

    private void Start()
    {
        hasStarted = true;
        InitializeCampaignModeFromProgress();
        RefreshCampaignModeSwitchUI();
        RefreshLevelSelector();
        PreviewFirstAvailableLevel();
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;

        if (!hasStarted)
            return;

        InitializeCampaignModeFromProgress();
        RefreshCampaignModeSwitchUI();
        RefreshLevelSelector();
        PreviewFirstAvailableLevel();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        StopCampaignModeLocalization();
    }

    private void OnDestroy()
    {
        if (playSelectedLevelButton != null)
            playSelectedLevelButton.onClick.RemoveListener(PlaySelectedLevel);

        if (campaignModeSwitchButton != null)
            campaignModeSwitchButton.onClick.RemoveListener(ToggleCampaignMode);

        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        StopCampaignModeLocalization();
    }

    private void ResolvePlaySelectionReferences()
    {
        if (playSelectionRoot == null)
        {
            Transform found = FindSceneTransform("SelectedLevelPlayPanel");
            if (found != null)
                playSelectionRoot = found.gameObject;
        }

        if (playSelectionRoot == null)
            return;

        if (playSelectedLevelButton == null)
            playSelectedLevelButton = playSelectionRoot.GetComponentInChildren<Button>(true);

        TextMeshProUGUI[] texts = playSelectionRoot.GetComponentsInChildren<TextMeshProUGUI>(true);
        foreach (TextMeshProUGUI text in texts)
        {
            if (text == null)
                continue;

            if (selectedLevelNameText == null && text.gameObject.name == "SelectedLevelName")
                selectedLevelNameText = text;
            else if (storyBestTimeText == null && text.gameObject.name == "StoryBestTime")
                storyBestTimeText = text;
            else if (newGamePlusBestTimeText == null && text.gameObject.name == "NewGamePlusBestTime")
                newGamePlusBestTimeText = text;
        }

        if (selectedLevelRecordsRoot == null)
        {
            Transform records = playSelectionRoot.transform.Find("SelectedLevelRecords");
            if (records != null)
                selectedLevelRecordsRoot = records.gameObject;
        }
    }

    private void ResolveCampaignModeSwitchReferences()
    {
        if (campaignModeSwitchRoot == null)
        {
            Transform found = FindSceneTransform("CampaignModeSwitch");
            if (found != null)
                campaignModeSwitchRoot = found.gameObject;
        }

        if (campaignModeSwitchRoot == null)
            return;

        if (campaignModeSwitchButton == null)
            campaignModeSwitchButton = campaignModeSwitchRoot.GetComponent<Button>();

        if (campaignModeSwitchText == null)
        {
            Transform label = campaignModeSwitchRoot.transform.Find("CampaignModeSwitchLabel");
            if (label != null)
                campaignModeSwitchText = label.GetComponent<TextMeshProUGUI>();

            if (campaignModeSwitchText == null)
                campaignModeSwitchText = campaignModeSwitchRoot.GetComponentInChildren<TextMeshProUGUI>(true);
        }

        if (campaignModeSwitchAccent == null)
        {
            Transform accent = campaignModeSwitchRoot.transform.Find("CampaignModeSwitchAccent");
            if (accent != null)
                campaignModeSwitchAccent = accent.GetComponent<Image>();
        }
    }

    private Transform FindSceneTransform(string objectName)
    {
        if (string.IsNullOrWhiteSpace(objectName))
            return null;

        GameObject[] roots = gameObject.scene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform candidate in transforms)
            {
                if (candidate != null && candidate.name == objectName)
                    return candidate;
            }
        }

        return null;
    }

    private void InitializeCampaignModeFromProgress()
    {
        ProgressionManager progression = ProgressionManager.Instance;
        if (progression == null)
        {
            selectedCampaignMode = CampaignMode.Story;
            return;
        }

        bool newGamePlusUnlocked = progression.CanUnlockNewGamePlus();
        if (!newGamePlusUnlocked)
        {
            selectedCampaignMode = CampaignMode.Story;
            if (progression.IsNewGamePlusActive)
                progression.TrySetNewGamePlusActive(false);
            return;
        }

        // Preserve the player's last selected campaign. A never-started NG+ defaults to Story
        // until the player explicitly toggles the switch.
        selectedCampaignMode = progression.ActiveCampaignMode;
        progression.TrySetNewGamePlusActive(selectedCampaignMode == CampaignMode.NewGamePlus);
    }

    private void RefreshCampaignModeSwitchUI()
    {
        ProgressionManager progression = ProgressionManager.Instance;
        bool unlocked = progression != null && progression.CanUnlockNewGamePlus();

        if (campaignModeSwitchRoot != null)
            campaignModeSwitchRoot.SetActive(unlocked);

        if (!unlocked)
        {
            StopCampaignModeLocalization();
            return;
        }

        if (campaignModeSwitchButton != null)
            campaignModeSwitchButton.interactable = true;

        bool isNewGamePlus = selectedCampaignMode == CampaignMode.NewGamePlus;
        Color accent = isNewGamePlus ? newGamePlusSwitchAccent : storySwitchAccent;

        if (campaignModeSwitchAccent != null)
            campaignModeSwitchAccent.color = accent;

        Image background = campaignModeSwitchButton != null
            ? campaignModeSwitchButton.targetGraphic as Image
            : null;
        if (background != null)
            background.color = isNewGamePlus
                ? new Color(0.12f, 0.09f, 0.19f, 0.96f)
                : new Color(0.08f, 0.13f, 0.18f, 0.96f);

        RefreshCampaignModeLocalizedLabel();
    }

    private void RefreshCampaignModeLocalizedLabel()
    {
        if (campaignModeSwitchText == null)
            return;

        bool isNewGamePlus = selectedCampaignMode == CampaignMode.NewGamePlus;
        string entryKey = isNewGamePlus
            ? switchToStoryEntryKey
            : switchToNewGamePlusEntryKey;
        string fallback = isNewGamePlus
            ? "NEW GAME+  →  STORY MODE"
            : "STORY MODE  →  NEW GAME+";

        campaignModeSwitchText.text = fallback;
        StopCampaignModeLocalization();
        campaignModeLocalizationCoroutine = StartCoroutine(
            RefreshCampaignModeLocalizedLabelRoutine(entryKey, fallback));
    }

    private IEnumerator RefreshCampaignModeLocalizedLabelRoutine(string entryKey, string fallback)
    {
        yield return LocalizationSettings.InitializationOperation;

        if (campaignModeSwitchText == null)
        {
            campaignModeLocalizationCoroutine = null;
            yield break;
        }

        string currentEntryKey = selectedCampaignMode == CampaignMode.NewGamePlus
            ? switchToStoryEntryKey
            : switchToNewGamePlusEntryKey;
        if (currentEntryKey != entryKey)
        {
            campaignModeLocalizationCoroutine = null;
            yield break;
        }

        string localized = string.IsNullOrWhiteSpace(localizationTable) || string.IsNullOrWhiteSpace(entryKey)
            ? fallback
            : LocalizationSettings.StringDatabase.GetLocalizedString(localizationTable, entryKey);

        if (string.IsNullOrWhiteSpace(localized) || localized == entryKey)
            localized = fallback;

        campaignModeSwitchText.text = localized;
        campaignModeLocalizationCoroutine = null;
    }

    private void StopCampaignModeLocalization()
    {
        if (campaignModeLocalizationCoroutine == null)
            return;

        StopCoroutine(campaignModeLocalizationCoroutine);
        campaignModeLocalizationCoroutine = null;
    }

    private void OnSelectedLocaleChanged(Locale locale)
    {
        RefreshCampaignModeLocalizedLabel();
    }

    public void ToggleCampaignMode()
    {
        ProgressionManager progression = ProgressionManager.Instance;
        if (progression == null || !progression.CanUnlockNewGamePlus())
        {
            RefreshCampaignModeSwitchUI();
            return;
        }

        CampaignMode targetMode = selectedCampaignMode == CampaignMode.Story
            ? CampaignMode.NewGamePlus
            : CampaignMode.Story;

        if (!progression.TrySetNewGamePlusActive(targetMode == CampaignMode.NewGamePlus))
            return;

        selectedCampaignMode = targetMode;
        Debug.Log($"[LevelSelect] Campaign switch changed to {selectedCampaignMode}.", this);

        RefreshCampaignModeSwitchUI();
        RefreshLevelSelector();
        PreviewFirstAvailableLevel();
    }

    private void InitializeNodes()
    {
        foreach (LevelNodeUI node in levelNodes)
        {
            if (node != null)
                node.Initialize(this);
        }
    }

    /// <summary>
    /// Only Inspector-assigned connections are used. Any LevelConnectionUI
    /// component in this scene that is not in the serialized list is disabled.
    /// Hand-authored line transforms are never moved or resized.
    /// </summary>
    private void DisableUnassignedConnections()
    {
        HashSet<LevelConnectionUI> assigned = new HashSet<LevelConnectionUI>();

        if (levelConnections != null)
        {
            foreach (LevelConnectionUI connection in levelConnections)
            {
                if (connection != null)
                    assigned.Add(connection);
            }
        }

        LevelConnectionUI[] sceneConnections = FindObjectsOfType<LevelConnectionUI>(true);
        int disabledCount = 0;

        foreach (LevelConnectionUI connection in sceneConnections)
        {
            if (connection == null || connection.gameObject.scene != gameObject.scene)
                continue;

            if (assigned.Contains(connection))
                continue;

            if (connection.gameObject.activeSelf)
            {
                connection.gameObject.SetActive(false);
                disabledCount++;
            }
        }

        Debug.Log(
            $"[LevelSelect] Modo conexiones manuales: {assigned.Count} conexión(es) " +
            $"asignada(s) en Inspector; {disabledCount} objeto(s) no asignado(s) desactivado(s). " +
            "No se generaron ni reposicionaron líneas."
        );
    }

    public void RefreshLevelSelector()
    {
        ProgressionManager progression = ProgressionManager.Instance;
        if (progression == null)
            return;

        foreach (LevelNodeUI node in levelNodes)
        {
            if (node == null || node.Level == null)
                continue;

            node.SetState(
                GetStateForLevel(node.Level, selectedCampaignMode),
                selectedCampaignMode,
                selectedCampaignMode == CampaignMode.NewGamePlus);
        }

        foreach (LevelConnectionUI connection in levelConnections)
        {
            if (connection != null)
                connection.Refresh(selectedCampaignMode);
        }

        if (selectedNode != null && !selectedNode.IsMobileInteractable)
            ClearSelectedLevel();
        else if (selectedNode != null)
            UpdatePlaySelectionUI();

    }

    private LevelNodeState GetStateForLevel(Level_Scriptable level, CampaignMode mode)
    {
        ProgressionManager progression = ProgressionManager.Instance;
        if (progression == null || !progression.IsLevelDiscovered(level, mode))
            return LevelNodeState.Hidden;

        if (progression.GetCurrentLevelForCampaign(mode) == level &&
            !progression.IsLevelCompleted(level, mode))
        {
            return LevelNodeState.Current;
        }

        if (progression.IsLevelCompleted(level, mode))
            return LevelNodeState.Completed;

        return LevelNodeState.Unlocked;
    }

    private void PreviewFirstAvailableLevel()
    {
        if (backgroundController == null)
            return;

        if (selectedNode != null && selectedNode.IsMobileInteractable)
        {
            PreviewLevel(selectedNode);
            return;
        }

        foreach (LevelNodeUI node in levelNodes)
        {
            if (node != null && node.IsMobileInteractable)
            {
                PreviewLevel(node);
                return;
            }
        }
    }

    public void PreviewLevel(LevelNodeUI node)
    {
        if (node == null || !node.IsMobileInteractable)
            return;

        if (backgroundController != null && node.BackgroundSprite != null)
            backgroundController.ShowPreview(node.BackgroundSprite);
    }

    /// <summary>
    /// Called when a level node is tapped. This only selects and previews the level;
    /// gameplay starts exclusively through the shared Play button.
    /// </summary>
    public void SelectLevelForPreview(LevelNodeUI node)
    {
        if (node == null || node.Level == null || !node.IsMobileInteractable)
            return;

        if (selectedNode != null && selectedNode != node)
            selectedNode.SetSelected(false);

        selectedNode = node;
        selectedNode.SetSelected(true);
        PreviewLevel(node);
        UpdatePlaySelectionUI();
        SetPlaySelectionVisible(true);
    }

    private void UpdatePlaySelectionUI()
    {
        if (selectedNode == null || selectedNode.Level == null)
            return;

        if (selectedLevelNameText != null)
            selectedLevelNameText.text = selectedNode.Level.LevelID.ToUpperInvariant();

        if (playSelectedLevelButton != null)
            playSelectedLevelButton.interactable = selectedNode.IsMobileInteractable;

        RefreshSelectedLevelRecords();
    }

    private void RefreshSelectedLevelRecords()
    {
        if (selectedNode == null || selectedNode.Level == null || ProgressionManager.Instance == null)
        {
            SetRecordTextVisible(storyBestTimeText, false);
            SetRecordTextVisible(newGamePlusBestTimeText, false);
            if (selectedLevelRecordsRoot != null)
                selectedLevelRecordsRoot.SetActive(false);
            return;
        }

        Level_Scriptable level = selectedNode.Level;
        ProgressionManager progression = ProgressionManager.Instance;

        bool hasStoryTime = progression.TryGetBestTimeForCampaign(
            level, CampaignMode.Story, out float storyTime);
        bool hasNewGamePlusTime = progression.TryGetBestTimeForCampaign(
            level, CampaignMode.NewGamePlus, out float newGamePlusTime);

        if (storyBestTimeText != null)
        {
            storyBestTimeText.text = hasStoryTime
                ? $"<color=#E7B84B>BEST</color>  {FormatTime(storyTime)}"
                : string.Empty;
            SetRecordTextVisible(storyBestTimeText, hasStoryTime);
        }

        if (newGamePlusBestTimeText != null)
        {
            newGamePlusBestTimeText.text = hasNewGamePlusTime
                ? $"<color=#B58AF2>NG+ BEST</color>  {FormatTime(newGamePlusTime)}"
                : string.Empty;
            SetRecordTextVisible(newGamePlusBestTimeText, hasNewGamePlusTime);
        }

        bool hasAnyRecord = hasStoryTime || hasNewGamePlusTime;
        if (selectedLevelRecordsRoot != null)
            selectedLevelRecordsRoot.SetActive(hasAnyRecord);

        Debug.Log(
            $"[LevelSelect] Records for {level.LevelID}: " +
            $"Story={(hasStoryTime ? FormatTime(storyTime) : "none")}, " +
            $"NG+={(hasNewGamePlusTime ? FormatTime(newGamePlusTime) : "none")}.");
    }

    private static void SetRecordTextVisible(TextMeshProUGUI text, bool visible)
    {
        if (text != null && text.gameObject.activeSelf != visible)
            text.gameObject.SetActive(visible);
    }

    private static string FormatTime(float totalSeconds)
    {
        totalSeconds = Mathf.Max(0f, totalSeconds);
        int minutes = Mathf.FloorToInt(totalSeconds / 60f);
        int seconds = Mathf.FloorToInt(totalSeconds % 60f);
        int centiseconds = Mathf.FloorToInt(totalSeconds * 100f) % 100;
        return string.Format("{0:00}:{1:00}.{2:00}", minutes, seconds, centiseconds);
    }

    private void SetPlaySelectionVisible(bool visible)
    {
        if (playSelectionRoot != null && playSelectionRoot.activeSelf != visible)
            playSelectionRoot.SetActive(visible);
        else if (playSelectedLevelButton != null && playSelectionRoot == null)
            playSelectedLevelButton.gameObject.SetActive(visible);
    }

    private void ClearSelectedLevel()
    {
        if (selectedNode != null)
            selectedNode.SetSelected(false);

        selectedNode = null;
        RefreshSelectedLevelRecords();
        SetPlaySelectionVisible(false);
    }

    /// <summary>Invoked by the single shared Play button.</summary>
    public void PlaySelectedLevel()
    {
        if (selectedNode == null || selectedNode.Level == null ||
            !selectedNode.IsMobileInteractable)
        {
            ClearSelectedLevel();
            return;
        }

        if (playSelectedLevelButton != null)
            playSelectedLevelButton.interactable = false;

        SelectLevel(selectedNode.Level);
    }

    /// <summary>
    /// Keeps the public direct-load API for existing callers, but always applies
    /// the campaign currently selected in this Level Selector.
    /// </summary>
    public void SelectLevel(Level_Scriptable level)
    {
        ProgressionManager progression = ProgressionManager.Instance;
        if (level == null || progression == null)
            return;

        if (!progression.IsLevelDiscovered(level, selectedCampaignMode))
        {
            Debug.LogWarning(
                $"[LevelSelect] {level.LevelID} no está descubierto en {selectedCampaignMode}.", this);
            return;
        }

        if (!progression.TrySetNewGamePlusActive(selectedCampaignMode == CampaignMode.NewGamePlus))
            return;

        progression.LoadLevel(level);
    }
}
