using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.Leaderboards;
using UnityEngine;
using UnityEngine.UI;
using BARunner.Survival;
using UgsLeaderboardEntry = Unity.Services.Leaderboards.Models.LeaderboardEntry;

/// <summary>
/// Reads the global Survival leaderboard and opens the selected player's
/// personal-best loadout metadata. Score submissions remain server-side in Cloud Code.
/// </summary>
public class LeaderboardUI : MonoBehaviour
{
    private const string LeaderboardId = "survival_global_all_time";

    [Header("Leaderboard Rows")]
    [SerializeField] private Transform content;
    [SerializeField] private LeaderboardItem itemPrefab;
    [SerializeField, Range(1, 50)] private int entriesToShow = 10;

    [Header("Optional Online Status UI")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text personalEntryText;
    [SerializeField] private Button personalEntryButton;
    [SerializeField] private Button refreshButton;

    [Header("Selected Player Details")]
    [Tooltip("Assign the inactive detail panel here. If empty, the scene is searched including inactive objects.")]
    [SerializeField] private LeaderboardLoadoutDetailUI loadoutDetailPanel;

    [Header("Diagnostics")]
    [SerializeField] private bool logMetadataDiagnostics = true;

    private bool isRefreshing;
    private UgsLeaderboardEntry latestPersonalEntry;

    /// <summary>
    /// True once the first leaderboard request (successful or failed) has completed.
    /// SurvivalUIManager uses this to preload records behind the first defeat image.
    /// </summary>
    public bool HasCompletedInitialLoad { get; private set; }

    private void Awake()
    {
        ResolveLoadoutDetailPanel();
        ConfigureContentLayout();
    }

    private void OnEnable()
    {
        ResolveLoadoutDetailPanel();
        ConfigureContentLayout();

        if (refreshButton != null)
        {
            refreshButton.onClick.RemoveListener(Refresh);
            refreshButton.onClick.AddListener(Refresh);
        }

        if (personalEntryButton != null)
        {
            personalEntryButton.onClick.RemoveListener(OpenPersonalEntryDetails);
            personalEntryButton.onClick.AddListener(OpenPersonalEntryDetails);
        }

        SurvivalCloudCodeClient.ScoreSubmissionCompleted -= HandleScoreSubmissionCompleted;
        SurvivalCloudCodeClient.ScoreSubmissionCompleted += HandleScoreSubmissionCompleted;

        Refresh();
    }

    private void OnDisable()
    {
        if (refreshButton != null)
            refreshButton.onClick.RemoveListener(Refresh);

        if (personalEntryButton != null)
            personalEntryButton.onClick.RemoveListener(OpenPersonalEntryDetails);

        SurvivalCloudCodeClient.ScoreSubmissionCompleted -= HandleScoreSubmissionCompleted;
    }

    private void ConfigureContentLayout()
    {
        if (content == null)
            return;

        // RankMember owns its 524x52 row dimensions. The list layout must not
        // vertically stretch a row or collapse the hit target to the old 100x100 prefab size.
        VerticalLayoutGroup verticalLayout = content.GetComponent<VerticalLayoutGroup>();
        if (verticalLayout != null)
        {
            verticalLayout.childControlWidth = false;
            verticalLayout.childControlHeight = false;
            verticalLayout.childForceExpandWidth = false;
            verticalLayout.childForceExpandHeight = false;
            verticalLayout.spacing = Mathf.Max(0f, verticalLayout.spacing);
        }
    }

    private void ResolveLoadoutDetailPanel()
    {
        if (loadoutDetailPanel != null)
            return;

        loadoutDetailPanel = FindObjectOfType<LeaderboardLoadoutDetailUI>(true);

        if (loadoutDetailPanel == null)
        {
            Debug.LogWarning(
                "[LeaderboardUI] No LeaderboardLoadoutDetailUI was found. Row taps can be received, but no detail panel can open.",
                this);
        }
        else
        {
            Debug.Log("[LeaderboardUI] Resolved loadout detail panel: " + loadoutDetailPanel.name, this);
        }
    }

    /// <summary>Public so existing UnityEvents and SurvivalUIManager references remain valid.</summary>
    public void Refresh()
    {
        _ = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (isRefreshing)
        {
            Debug.Log("[LeaderboardUI] Refresh skipped because a request is already running.", this);
            return;
        }

        isRefreshing = true;
        HasCompletedInitialLoad = false;
        SetRefreshInteractable(false);
        SetStatus("LOADING GLOBAL RANKING...");

        try
        {
            await SurvivalCloudCodeClient.EnsureReadyAsync();

            var topScoresTask = LeaderboardsService.Instance.GetScoresAsync(
                LeaderboardId,
                new GetScoresOptions
                {
                    Offset = 0,
                    Limit = Mathf.Clamp(entriesToShow, 1, 50),
                    IncludeMetadata = true
                });

            Task<UgsLeaderboardEntry> personalScoreTask = FetchPersonalScoreSafelyAsync();
            await Task.WhenAll(topScoresTask, personalScoreTask);

            if (this == null || !isActiveAndEnabled)
                return;

            var scoresPage = topScoresTask.Result;
            latestPersonalEntry = personalScoreTask.Result;

            RenderTopScores(
                scoresPage != null ? scoresPage.Results : null,
                latestPersonalEntry);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[LeaderboardUI] Could not load the global Survival leaderboard. " + exception, this);
            SetStatus("COULD NOT LOAD RANKING — TAP REFRESH");
        }
        finally
        {
            isRefreshing = false;
            if (this != null)
            {
                HasCompletedInitialLoad = true;
                SetRefreshInteractable(true);
            }
        }
    }

    private async Task<UgsLeaderboardEntry> FetchPersonalScoreSafelyAsync()
    {
        try
        {
            return await LeaderboardsService.Instance.GetPlayerScoreAsync(
                LeaderboardId,
                new GetPlayerScoreOptions { IncludeMetadata = true });
        }
        catch (Exception exception)
        {
            Debug.Log("[LeaderboardUI] No personal Survival leaderboard entry was returned. " + exception.Message, this);
            return null;
        }
    }

    private void RenderTopScores(
        IEnumerable<UgsLeaderboardEntry> entries,
        UgsLeaderboardEntry personalEntry)
    {
        if (content == null)
        {
            Debug.LogError("[LeaderboardUI] Content Transform is not assigned.", this);
            SetStatus("LEADERBOARD UI NOT CONFIGURED");
            return;
        }

        if (itemPrefab == null)
        {
            Debug.LogError("[LeaderboardUI] Rank item prefab is not assigned.", this);
            SetStatus("LEADERBOARD UI NOT CONFIGURED");
            return;
        }

        ConfigureContentLayout();
        ClearRows();

        string currentPlayerId = AuthenticationService.Instance.PlayerId;
        int renderedCount = 0;
        int metadataCount = 0;

        if (entries != null)
        {
            foreach (UgsLeaderboardEntry entry in entries)
            {
                if (entry == null)
                    continue;

                bool isCurrentPlayer = !string.IsNullOrEmpty(currentPlayerId) &&
                    string.Equals(entry.PlayerId, currentPlayerId, StringComparison.Ordinal);

                UgsLeaderboardEntry selectedEntry = entry;
                string selectedPlayerName = string.IsNullOrWhiteSpace(entry.PlayerName) ? "PLAYER" : entry.PlayerName;
                int selectedRank = Mathf.Max(1, entry.Rank + 1);
                string metadataJson = NormalizeMetadataJson(entry.Metadata);

                if (!string.IsNullOrWhiteSpace(metadataJson))
                    metadataCount++;

                if (logMetadataDiagnostics)
                {
                    Debug.Log(
                        "[LeaderboardUI] Entry loaded | Rank: " + selectedRank +
                        " | Player: " + selectedPlayerName +
                        " | Score: " + entry.Score.ToString("N0") +
                        " | Metadata chars: " + (metadataJson != null ? metadataJson.Length : 0),
                        this);
                }

                LeaderboardItem item = Instantiate(itemPrefab, content);
                item.Setup(
                    selectedRank,
                    selectedPlayerName,
                    entry.Score,
                    isCurrentPlayer,
                    () => OpenEntryDetails(selectedEntry, selectedPlayerName, selectedRank, metadataJson));

                renderedCount++;
            }
        }

        if (personalEntryText != null)
        {
            if (personalEntry != null)
            {
                personalEntryText.text =
                    "YOUR GLOBAL RANK  #" + Mathf.Max(1, personalEntry.Rank + 1) +
                    "     BEST  " + personalEntry.Score.ToString("N0");
            }
            else
            {
                personalEntryText.text = "YOUR GLOBAL RANK  —     BEST  —";
            }
        }

        if (personalEntryButton != null)
            personalEntryButton.interactable = personalEntry != null && loadoutDetailPanel != null;

        if (logMetadataDiagnostics)
        {
            int personalMetadataLength = personalEntry != null && !string.IsNullOrWhiteSpace(personalEntry.Metadata)
                ? NormalizeMetadataJson(personalEntry.Metadata).Length
                : 0;

            Debug.Log(
                "[LeaderboardUI] Ranking loaded | Entries: " + renderedCount +
                " | Entries with metadata: " + metadataCount +
                " | Personal score: " + (personalEntry != null ? personalEntry.Score.ToString("N0") : "none") +
                " | Personal metadata chars: " + personalMetadataLength,
                this);
        }

        SetStatus(renderedCount > 0 ? "GLOBAL RANKING UPDATED" : "NO GLOBAL SCORES YET");
        Canvas.ForceUpdateCanvases();
    }

    private void OpenEntryDetails(
        UgsLeaderboardEntry entry,
        string playerName,
        int rank,
        string metadataJson)
    {
        ResolveLoadoutDetailPanel();

        if (loadoutDetailPanel == null)
        {
            Debug.LogError(
                "[LeaderboardUI] Row selected, but no LeaderboardLoadoutDetailUI is assigned or present in the scene.",
                this);
            return;
        }

        Debug.Log(
            "[LeaderboardUI] Opening selected record | Player: " + playerName +
            " | Rank: " + rank +
            " | Score: " + (entry != null ? entry.Score.ToString("N0") : "0") +
            " | Metadata chars: " + (metadataJson != null ? metadataJson.Length : 0),
            this);

        loadoutDetailPanel.Show(
            playerName,
            rank,
            entry != null ? entry.Score : 0d,
            metadataJson);
    }

    private void OpenPersonalEntryDetails()
    {
        if (latestPersonalEntry == null)
        {
            Debug.LogWarning("[LeaderboardUI] Personal record detail requested, but there is no personal entry.", this);
            return;
        }

        OpenEntryDetails(
            latestPersonalEntry,
            latestPersonalEntry.PlayerName,
            Mathf.Max(1, latestPersonalEntry.Rank + 1),
            NormalizeMetadataJson(latestPersonalEntry.Metadata));
    }

    private static string NormalizeMetadataJson(string metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata))
            return null;

        string normalized = metadata.Trim();

        if (normalized.Length > 1 && normalized[0] == '"')
        {
            try
            {
                string unwrapped = JsonConvert.DeserializeObject<string>(normalized);
                if (!string.IsNullOrWhiteSpace(unwrapped))
                    normalized = unwrapped.Trim();
            }
            catch
            {
                // Keep the original value; the detail panel reports unsupported JSON.
            }
        }

        return normalized;
    }

    private void ClearRows()
    {
        if (content == null)
            return;

        for (int i = content.childCount - 1; i >= 0; i--)
            Destroy(content.GetChild(i).gameObject);
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
            statusText.text = message;
    }

    private void SetRefreshInteractable(bool interactable)
    {
        if (refreshButton != null)
            refreshButton.interactable = interactable;
    }

    private void HandleScoreSubmissionCompleted()
    {
        if (isActiveAndEnabled)
        {
            Debug.Log("[LeaderboardUI] Cloud Code accepted a run. Refreshing leaderboard.", this);
            Refresh();
        }
    }
}
