using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays the metadata stored with a player's current global Survival personal-best.
/// Equipment and paint icons are resolved from SurvivalShopCatalog, so adding sprites
/// to the existing ScriptableObject definitions later requires no code changes.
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
    [Tooltip("Optional image slot for a future paint icon. Paint tint continues to work without it.")]
    [SerializeField] private Image paintIconImage;
    [Tooltip("Optional fallback label shown until a paint icon is assigned in the catalog.")]
    [SerializeField] private TMP_Text paintIconFallbackText;

    [Header("Equipment Labels")]
    [SerializeField] private TMP_Text engineText;
    [SerializeField] private TMP_Text defenseText;
    [SerializeField] private TMP_Text utilityText;

    [Header("Equipment Icon Slots")]
    [Tooltip("Assign empty Image components now. They will display the corresponding catalog icon once one is assigned to the equipment definition.")]
    [SerializeField] private Image engineIconImage;
    [SerializeField] private Image defenseIconImage;
    [SerializeField] private Image utilityIconImage;
    [Tooltip("Optional fallback labels displayed while the corresponding catalog icon is empty.")]
    [SerializeField] private TMP_Text engineIconFallbackText;
    [SerializeField] private TMP_Text defenseIconFallbackText;
    [SerializeField] private TMP_Text utilityIconFallbackText;

    [Header("MK Badges")]
    [Tooltip("Optional separate MK labels. If omitted, the MK tier remains appended to the equipment name.")]
    [SerializeField] private TMP_Text engineLevelText;
    [SerializeField] private TMP_Text defenseLevelText;
    [SerializeField] private TMP_Text utilityLevelText;

    [Header("Shop Catalog")]
    [Tooltip("Optional. If empty, loads Resources/SurvivalShopCatalog automatically.")]
    [SerializeField] private SurvivalShopCatalog shopCatalog;
    [SerializeField] private string catalogResourcesPath = "SurvivalShopCatalog";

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

    private readonly Dictionary<string, SurvivalEquipmentDefinition> equipmentById =
        new Dictionary<string, SurvivalEquipmentDefinition>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SurvivalCarColorDefinition> colorsById =
        new Dictionary<string, SurvivalCarColorDefinition>(StringComparer.OrdinalIgnoreCase);
    private bool catalogCacheBuilt;

    private void Awake()
    {
        if (panelRoot == null)
            panelRoot = gameObject;

        ResolveShopCatalog();
        EnsureOverlayCanvas();
        BindCloseButton();
    }

    private void OnEnable()
    {
        ResolveShopCatalog();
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

        ResolveShopCatalog();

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

    private void ResolveShopCatalog()
    {
        if (shopCatalog == null && !string.IsNullOrWhiteSpace(catalogResourcesPath))
            shopCatalog = Resources.Load<SurvivalShopCatalog>(catalogResourcesPath.Trim());

        if (shopCatalog == null)
        {
            if (!catalogCacheBuilt)
                Debug.LogWarning(
                    "[LeaderboardLoadoutDetailUI] SurvivalShopCatalog was not found. Text fallback will be used; assign the catalog or place it under a Resources folder.",
                    this);
            return;
        }

        if (catalogCacheBuilt)
            return;

        equipmentById.Clear();
        colorsById.Clear();

        if (shopCatalog.equipment != null)
        {
            for (int i = 0; i < shopCatalog.equipment.Count; i++)
            {
                SurvivalEquipmentDefinition definition = shopCatalog.equipment[i];
                if (definition == null)
                    continue;

                string id = definition.equipmentId.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                    equipmentById[id] = definition;
            }
        }

        if (shopCatalog.carColors != null)
        {
            for (int i = 0; i < shopCatalog.carColors.Count; i++)
            {
                SurvivalCarColorDefinition definition = shopCatalog.carColors[i];
                if (definition == null)
                    continue;

                string id = definition.colorId.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                    colorsById[id] = definition;
            }
        }

        catalogCacheBuilt = true;
        Debug.Log(
            "[LeaderboardLoadoutDetailUI] Shop catalog resolved | Equipment: " + equipmentById.Count +
            " | Paints: " + colorsById.Count,
            this);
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

        SurvivalCarColorDefinition colorDefinition = FindColor(metadata.PaintId);
        string paintName = colorDefinition != null && !string.IsNullOrWhiteSpace(colorDefinition.displayName)
            ? colorDefinition.displayName.ToUpperInvariant()
            : GetPaintName(metadata.PaintId);

        Color paintColor;
        if (colorDefinition != null)
        {
            paintColor = colorDefinition.tint;
        }
        else
        {
            string tint = NormalizeHex(metadata.PaintTint);
            paintColor = ColorUtility.TryParseHtmlString("#" + tint, out Color parsedTint)
                ? parsedTint
                : Color.white;
        }

        SetText(paintText, paintName);

        if (paintSwatch != null)
            paintSwatch.color = paintColor;

        SetPaintIcon(colorDefinition != null ? colorDefinition.icon : null, paintName);

        PopulateEquipment(
            metadata.EngineId,
            metadata.EngineLevel,
            engineText,
            engineLevelText,
            engineIconImage,
            engineIconFallbackText,
            "ENG");

        PopulateEquipment(
            metadata.DefenseId,
            metadata.DefenseLevel,
            defenseText,
            defenseLevelText,
            defenseIconImage,
            defenseIconFallbackText,
            "DEF");

        PopulateEquipment(
            metadata.UtilityId,
            metadata.UtilityLevel,
            utilityText,
            utilityLevelText,
            utilityIconImage,
            utilityIconFallbackText,
            "UTL");

        string stage = metadata.StageReached > 0 ? metadata.StageReached.ToString() : "—";
        string distance = Math.Max(0d, metadata.Distance).ToString("N1") + " m";
        string time = FormatTime(metadata.SurvivalTimeSeconds);
        string country = string.IsNullOrWhiteSpace(metadata.Country)
            ? string.Empty
            : "   ·   " + metadata.Country.ToUpperInvariant();

        SetText(runDetailsText, "STAGE " + stage + "   ·   DISTANCE " + distance + "   ·   TIME " + time + country);
    }

    private void PopulateEquipment(
        string equipmentId,
        int level,
        TMP_Text nameText,
        TMP_Text levelText,
        Image iconImage,
        TMP_Text iconFallbackText,
        string fallbackCode)
    {
        if (IsNotEquipped(equipmentId))
        {
            SetText(nameText, "NOT EQUIPPED");
            SetText(levelText, "STOCK");
            SetIcon(iconImage, null, iconFallbackText, "—");
            return;
        }

        SurvivalEquipmentDefinition definition = FindEquipment(equipmentId);
        string displayName = definition != null && !string.IsNullOrWhiteSpace(definition.displayName)
            ? definition.displayName.ToUpperInvariant()
            : GetEquipmentName(equipmentId);
        string mkLabel = FormatMk(level);

        // Keep the original single text field usable. A separate badge is optional.
        SetText(nameText, levelText != null ? displayName : displayName + "  ·  " + mkLabel);
        SetText(levelText, levelText != null ? mkLabel : string.Empty);

        Sprite icon = definition != null ? definition.icon : null;
        SetIcon(iconImage, icon, iconFallbackText, fallbackCode);
    }

    private void SetPaintIcon(Sprite icon, string fallbackLabel)
    {
        SetIcon(paintIconImage, icon, paintIconFallbackText, GetFallbackCode(fallbackLabel, "PAINT"));
    }

    private static void SetIcon(Image target, Sprite sprite, TMP_Text fallbackText, string fallbackLabel)
    {
        if (target != null)
        {
            target.sprite = sprite;
            target.enabled = sprite != null;
            target.preserveAspect = true;
            if (sprite != null)
                target.color = Color.white;
        }

        if (fallbackText != null)
        {
            fallbackText.text = fallbackLabel ?? string.Empty;
            fallbackText.gameObject.SetActive(sprite == null);
        }
    }

    private SurvivalEquipmentDefinition FindEquipment(string equipmentId)
    {
        if (string.IsNullOrWhiteSpace(equipmentId) || shopCatalog == null)
            return null;

        if (equipmentById.TryGetValue(equipmentId.Trim(), out SurvivalEquipmentDefinition definition))
            return definition;

        return null;
    }

    private SurvivalCarColorDefinition FindColor(string paintId)
    {
        if (string.IsNullOrWhiteSpace(paintId) || shopCatalog == null)
            return null;

        if (colorsById.TryGetValue(paintId.Trim(), out SurvivalCarColorDefinition definition))
            return definition;

        return null;
    }

    private void ClearLoadout()
    {
        SetText(vehicleText, "BA RUNNER");
        SetText(paintText, "—");
        SetText(engineText, "—");
        SetText(defenseText, "—");
        SetText(utilityText, "—");
        SetText(engineLevelText, string.Empty);
        SetText(defenseLevelText, string.Empty);
        SetText(utilityLevelText, string.Empty);
        SetText(runDetailsText, "RUN DETAILS UNAVAILABLE");

        if (paintSwatch != null)
            paintSwatch.color = Color.white;

        SetIcon(paintIconImage, null, paintIconFallbackText, "PAINT");
        SetIcon(engineIconImage, null, engineIconFallbackText, "ENG");
        SetIcon(defenseIconImage, null, defenseIconFallbackText, "DEF");
        SetIcon(utilityIconImage, null, utilityIconFallbackText, "UTL");
    }

    private void BindCloseButton()
    {
        if (closeButton == null)
            return;

        closeButton.onClick.RemoveListener(Hide);
        closeButton.onClick.AddListener(Hide);
    }

    /// <summary>Safely updates an optional TMP field assigned in the Inspector.</summary>
    private static void SetText(TMP_Text target, string value)
    {
        if (target != null)
            target.text = value ?? string.Empty;
    }

    private static bool IsNotEquipped(string equipmentId)
    {
        return string.IsNullOrWhiteSpace(equipmentId) ||
               string.Equals(equipmentId.Trim(), "NONE", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatMk(int level)
    {
        int clampedLevel = Mathf.Clamp(level, 1, 3);
        switch (clampedLevel)
        {
            case 1: return "MK I";
            case 2: return "MK II";
            default: return "MK III";
        }
    }

    private static string GetEquipmentName(string equipmentId)
    {
        switch ((equipmentId ?? string.Empty).Trim())
        {
            case "TurboIgnition": return "TURBO IGNITION";
            case "NitroReserve": return "NITRO RESERVE";
            case "OverchargeEngine": return "OVERCHARGE ENGINE";
            case "ReinforcedBumper": return "REINFORCED BUMPER";
            case "ScoreMultiplier": return "SCORE MULTIPLIER";
            default: return string.IsNullOrWhiteSpace(equipmentId)
                ? "UNKNOWN EQUIPMENT"
                : equipmentId.Replace('_', ' ').ToUpperInvariant();
        }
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

    private static string GetFallbackCode(string value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        string normalized = value.Trim().ToUpperInvariant();
        return normalized.Length <= 4 ? normalized : normalized.Substring(0, 4);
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
