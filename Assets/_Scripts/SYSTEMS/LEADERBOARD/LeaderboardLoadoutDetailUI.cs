using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays metadata stored with a player's current global Survival personal-best.
/// Uses an overriding child Canvas so the detail panel is rendered above the
/// leaderboard, the second defeat image, and the separate score HUD Canvas.
/// </summary>
public sealed class LeaderboardLoadoutDetailUI : MonoBehaviour
{
    [Header("Panel")]
    [Tooltip("Optional. Leave empty to use this GameObject as the panel root.")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private Button closeButton;
    [SerializeField, Min(1)] private int overlaySortingOrder = 500;

    [Header("Player / Record")]
    [SerializeField] private TMP_Text playerNameText;
    [SerializeField] private TMP_Text rankText;
    [SerializeField] private TMP_Text scoreText;

    [Header("Vehicle")]
    [SerializeField] private TMP_Text vehicleText;
    [SerializeField] private TMP_Text paintText;
    [SerializeField] private Image paintSwatch;

    [Header("Equipment")]
    [SerializeField] private TMP_Text engineText;
    [SerializeField] private TMP_Text defenseText;
    [SerializeField] private TMP_Text utilityText;

    [Header("Run Details")]
    [SerializeField] private TMP_Text runDetailsText;
    [SerializeField] private TMP_Text unavailableText;

    [Header("Future Vehicle Preview")]
    [Tooltip("Reserved anchor for a future 3D BA RUNNER preview. It is not used yet.")]
    [SerializeField] private Transform vehiclePreviewAnchor;

    private GameObject Root => panelRoot != null ? panelRoot : gameObject;
    private Canvas overlayCanvas;
    private GraphicRaycaster overlayRaycaster;
    private CanvasGroup panelCanvasGroup;

    private void Awake()
    {
        if (panelRoot == null)
            panelRoot = gameObject;

        EnsureOverlayCanvas();
        BindCloseButton();
    }

    private void OnEnable()
    {
        EnsureOverlayCanvas();
        BindCloseButton();
    }

    private void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Hide);
    }

    public void Show(string playerName, int rank, double score, string metadataJson)
    {
        SetText(playerNameText, string.IsNullOrWhiteSpace(playerName) ? "PLAYER" : playerName);
        SetText(rankText, "RANK  #" + Mathf.Max(1, rank));
        SetText(scoreText, Math.Max(0d, score).ToString("N0"));

        LeaderboardLoadoutMetadata metadata = ParseMetadata(metadataJson);
        bool hasLoadout = metadata != null && metadata.SchemaVersion == 1;

        if (unavailableText != null)
            unavailableText.gameObject.SetActive(!hasLoadout);

        if (hasLoadout)
        {
            PopulateLoadout(metadata);
            Debug.Log(
                "[LeaderboardLoadoutDetailUI] Loaded record details | Player: " + playerName +
                " | Score: " + score.ToString("N0") +
                " | Engine: " + metadata.EngineId + " MK" + metadata.EngineLevel +
                " | Defense: " + metadata.DefenseId + " MK" + metadata.DefenseLevel +
                " | Utility: " + metadata.UtilityId + " MK" + metadata.UtilityLevel,
                this);
        }
        else
        {
            ClearLoadout();
            Debug.LogWarning(
                "[LeaderboardLoadoutDetailUI] The panel opened, but this record has no supported loadout metadata. Metadata may be empty or the record may predate loadout capture.",
                this);
        }

        EnsureOverlayCanvas();
        ActivateHierarchyPath(Root);
        Root.SetActive(true);
        Root.transform.SetAsLastSibling();

        if (overlayCanvas != null)
        {
            overlayCanvas.overrideSorting = true;
            overlayCanvas.sortingOrder = overlaySortingOrder;
        }

        if (overlayRaycaster != null)
            overlayRaycaster.enabled = true;

        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.alpha = 1f;
            panelCanvasGroup.interactable = true;
            panelCanvasGroup.blocksRaycasts = true;
        }

        Canvas.ForceUpdateCanvases();

        Debug.Log(
            "[LeaderboardLoadoutDetailUI] DETAIL PANEL OPEN | Active: " + Root.activeInHierarchy +
            " | Overlay Canvas: " + (overlayCanvas != null && overlayCanvas.overrideSorting) +
            " | Sorting Order: " + (overlayCanvas != null ? overlayCanvas.sortingOrder : -1) +
            " | Raycaster: " + (overlayRaycaster != null && overlayRaycaster.enabled),
            this);
    }

    public void Hide()
    {
        if (panelCanvasGroup != null)
        {
            panelCanvasGroup.interactable = false;
            panelCanvasGroup.blocksRaycasts = false;
        }

        if (Root != null)
            Root.SetActive(false);

        Debug.Log("[LeaderboardLoadoutDetailUI] DETAIL PANEL CLOSED", this);
    }

    private void EnsureOverlayCanvas()
    {
        GameObject root = Root;
        if (root == null)
            return;

        overlayCanvas = root.GetComponent<Canvas>();
        if (overlayCanvas == null)
            overlayCanvas = root.AddComponent<Canvas>();

        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = overlaySortingOrder;

        overlayRaycaster = root.GetComponent<GraphicRaycaster>();
        if (overlayRaycaster == null)
            overlayRaycaster = root.AddComponent<GraphicRaycaster>();
        overlayRaycaster.enabled = true;

        panelCanvasGroup = root.GetComponent<CanvasGroup>();
        if (panelCanvasGroup == null)
            panelCanvasGroup = root.AddComponent<CanvasGroup>();
    }

    private static LeaderboardLoadoutMetadata ParseMetadata(string metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
            return null;

        try
        {
            string normalizedJson = metadataJson.Trim();
            JToken token = JToken.Parse(normalizedJson);

            // Support a JSON object and a JSON object wrapped as a JSON string.
            if (token.Type == JTokenType.String)
            {
                normalizedJson = token.Value<string>();
                token = JToken.Parse(normalizedJson);
            }

            return token.Type == JTokenType.Object
                ? token.ToObject<LeaderboardLoadoutMetadata>()
                : null;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[LeaderboardLoadoutDetailUI] Could not parse leaderboard metadata. " + exception.Message);
            return null;
        }
    }

    private static void ActivateHierarchyPath(GameObject target)
    {
        if (target == null)
            return;

        Transform current = target.transform;
        while (current != null)
        {
            if (!current.gameObject.activeSelf)
                current.gameObject.SetActive(true);
            current = current.parent;
        }
    }

    private void PopulateLoadout(LeaderboardLoadoutMetadata metadata)
    {
        SetText(vehicleText, string.IsNullOrWhiteSpace(metadata.Vehicle) ? "BA RUNNER" : metadata.Vehicle);

        string paintName = GetPaintName(metadata.PaintId);
        string tint = NormalizeHex(metadata.PaintTint);
        SetText(paintText, paintName + "  ·  #" + tint);

        if (paintSwatch != null)
        {
            Color tintColor;
            paintSwatch.color = ColorUtility.TryParseHtmlString("#" + tint, out tintColor)
                ? tintColor
                : Color.white;
        }

        SetText(engineText, FormatEquipment(metadata.EngineId, metadata.EngineLevel));
        SetText(defenseText, FormatEquipment(metadata.DefenseId, metadata.DefenseLevel));
        SetText(utilityText, FormatEquipment(metadata.UtilityId, metadata.UtilityLevel));

        string stage = metadata.StageReached > 0 ? metadata.StageReached.ToString() : "—";
        string distance = Math.Max(0d, metadata.Distance).ToString("N1") + " m";
        string time = FormatTime(metadata.SurvivalTimeSeconds);
        string country = string.IsNullOrWhiteSpace(metadata.Country)
            ? string.Empty
            : "   ·   " + metadata.Country.ToUpperInvariant();

        SetText(runDetailsText, "STAGE " + stage + "   ·   DISTANCE " + distance + "   ·   TIME " + time + country);
    }

    private void ClearLoadout()
    {
        SetText(vehicleText, "BA RUNNER");
        SetText(paintText, "—");
        SetText(engineText, "—");
        SetText(defenseText, "—");
        SetText(utilityText, "—");
        SetText(runDetailsText, "RUN DETAILS UNAVAILABLE");

        if (paintSwatch != null)
            paintSwatch.color = Color.white;
    }

    private void BindCloseButton()
    {
        if (closeButton == null)
            return;

        closeButton.onClick.RemoveListener(Hide);
        closeButton.onClick.AddListener(Hide);
    }

    private static void SetText(TMP_Text target, string value)
    {
        if (target != null)
            target.text = value ?? string.Empty;
    }

    private static string GetPaintName(string paintId)
    {
        switch ((paintId ?? string.Empty).Trim())
        {
            case "Original": return "ORIGINAL";
            case "Red": return "RED";
            case "Blue": return "BLUE";
            case "Yellow": return "YELLOW";
            case "Green": return "GREEN";
            case "Purple": return "PURPLE";
            default: return string.IsNullOrWhiteSpace(paintId) ? "UNKNOWN PAINT" : paintId.ToUpperInvariant();
        }
    }

    private static string FormatEquipment(string equipmentId, int level)
    {
        if (string.IsNullOrWhiteSpace(equipmentId) || equipmentId == "NONE")
            return "NOT EQUIPPED";

        string displayName;
        switch (equipmentId)
        {
            case "TurboIgnition": displayName = "TURBO IGNITION"; break;
            case "NitroReserve": displayName = "NITRO RESERVE"; break;
            case "OverchargeEngine": displayName = "OVERCHARGE ENGINE"; break;
            case "ReinforcedBumper": displayName = "REINFORCED BUMPER"; break;
            case "ScoreMultiplier": displayName = "SCORE MULTIPLIER"; break;
            default: displayName = equipmentId.Replace('_', ' ').ToUpperInvariant(); break;
        }

        return displayName + "  ·  MK" + Mathf.Clamp(level, 1, 3);
    }

    private static string NormalizeHex(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "FFFFFF";

        string normalized = value.Trim().TrimStart('#');
        return normalized.Length == 6 ? normalized.ToUpperInvariant() : "FFFFFF";
    }

    private static string FormatTime(double seconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.FloorToInt((float)seconds));
        int minutes = totalSeconds / 60;
        int remainingSeconds = totalSeconds % 60;
        return minutes.ToString("00") + ":" + remainingSeconds.ToString("00");
    }

    [Serializable]
    private sealed class LeaderboardLoadoutMetadata
    {
        [JsonProperty("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonProperty("vehicle")] public string Vehicle { get; set; }
        [JsonProperty("paintId")] public string PaintId { get; set; }
        [JsonProperty("paintTint")] public string PaintTint { get; set; }
        [JsonProperty("engineId")] public string EngineId { get; set; }
        [JsonProperty("engineLevel")] public int EngineLevel { get; set; }
        [JsonProperty("defenseId")] public string DefenseId { get; set; }
        [JsonProperty("defenseLevel")] public int DefenseLevel { get; set; }
        [JsonProperty("utilityId")] public string UtilityId { get; set; }
        [JsonProperty("utilityLevel")] public int UtilityLevel { get; set; }
        [JsonProperty("country")] public string Country { get; set; }
        [JsonProperty("stageReached")] public int StageReached { get; set; }
        [JsonProperty("distance")] public double Distance { get; set; }
        [JsonProperty("survivalTimeSeconds")] public double SurvivalTimeSeconds { get; set; }
    }
}
