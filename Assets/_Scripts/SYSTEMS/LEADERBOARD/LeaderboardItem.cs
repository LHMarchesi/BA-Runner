using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Compact, tappable row for the global Survival leaderboard.
/// The root Image is the only raycast target and this component receives the
/// pointer event directly. The root RectTransform is also resized to cover the
/// full visible row; the old prefab was only 100x100 while its labels overflowed it.
/// </summary>
[DisallowMultipleComponent]
public sealed class LeaderboardItem : MonoBehaviour, IPointerClickHandler
{
    private const float RowWidth = 524f;
    private const float RowHeight = 52f;
    private const float ColumnGap = 12f;

    private const float RankWidth = 52f;
    private const float NameWidth = 330f;
    private const float ScoreWidth = 118f;

    [SerializeField] private TMP_Text rankText;
    [SerializeField] private TMP_Text playerNameText;
    [SerializeField] private TMP_Text scoreText;

    private Image hitGraphic;
    private Action selectedCallback;
    private string currentPlayerLabel = "PLAYER";

    private static readonly Color PrimaryText = new Color(0.90f, 0.93f, 0.95f, 1f);
    private static readonly Color SecondaryText = new Color(0.62f, 0.68f, 0.72f, 1f);
    private static readonly Color AccentCyan = new Color(0.28f, 0.84f, 0.83f, 1f);
    private static readonly Color FirstPlace = new Color(0.94f, 0.78f, 0.40f, 1f);
    private static readonly Color SecondPlace = new Color(0.72f, 0.79f, 0.83f, 1f);
    private static readonly Color ThirdPlace = new Color(0.79f, 0.53f, 0.39f, 1f);

    private void Awake()
    {
        EnsureClickableSurface();
        ConfigureRowGeometry();
    }

    // Compatibility with the legacy local leaderboard API.
    public void Setup(int rank, LeaderboardEntry entry)
    {
        if (entry == null)
            return;

        Setup(rank, entry.playerName, entry.score, false, null);
    }

    public void Setup(int rank, string playerName, double score, bool isCurrentPlayer)
    {
        Setup(rank, playerName, score, isCurrentPlayer, null);
    }

    public void Setup(
        int rank,
        string playerName,
        double score,
        bool isCurrentPlayer,
        Action onSelected)
    {
        string safeName = string.IsNullOrWhiteSpace(playerName) ? "PLAYER" : playerName.Trim();
        safeName = safeName.Replace("\n", " ").Replace("\r", " ");
        currentPlayerLabel = safeName;
        selectedCallback = onSelected;

        if (rankText != null)
        {
            rankText.text = Mathf.Max(1, rank).ToString("00");
            rankText.color = GetRankColor(rank);
            rankText.fontStyle = rank <= 3 ? FontStyles.Bold : FontStyles.Normal;
            rankText.enableWordWrapping = false;
            rankText.overflowMode = TextOverflowModes.Overflow;
            rankText.raycastTarget = false;
        }

        if (playerNameText != null)
        {
            playerNameText.enableWordWrapping = false;
            playerNameText.overflowMode = TextOverflowModes.Ellipsis;
            playerNameText.fontStyle = isCurrentPlayer ? FontStyles.Bold : FontStyles.Normal;
            playerNameText.color = isCurrentPlayer ? AccentCyan : PrimaryText;
            playerNameText.text = isCurrentPlayer
                ? safeName + "  <color=#A4E9E5>(YOU)</color>"
                : safeName;
            playerNameText.raycastTarget = false;
        }

        if (scoreText != null)
        {
            scoreText.text = Math.Max(0d, score).ToString("N0");
            scoreText.color = isCurrentPlayer ? AccentCyan : SecondaryText;
            scoreText.fontStyle = isCurrentPlayer ? FontStyles.Bold : FontStyles.Normal;
            scoreText.enableWordWrapping = false;
            scoreText.overflowMode = TextOverflowModes.Overflow;
            scoreText.raycastTarget = false;
        }

        EnsureClickableSurface();
        ConfigureRowGeometry();

        Debug.Log(
            "[LeaderboardItem] Row configured | Player: " + currentPlayerLabel +
            " | Detail callback bound: " + (selectedCallback != null) +
            " | Hit area: " + RowWidth + "x" + RowHeight,
            this);
    }

    private void EnsureClickableSurface()
    {
        // Disable child TMP/Graphic raycasts. The row root is the single hit target.
        Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            Graphic graphic = graphics[i];
            if (graphic == null || graphic.transform == transform)
                continue;

            graphic.raycastTarget = false;
        }

        hitGraphic = GetComponent<Image>();
        if (hitGraphic == null)
            hitGraphic = gameObject.AddComponent<Image>();

        hitGraphic.raycastTarget = true;
        hitGraphic.color = new Color(1f, 1f, 1f, 0.012f);

        // Old Fix 02/03 prototypes created a nested target. Remove it so there is
        // only one predictable raycast surface on the prefab root.
        Transform legacyTarget = transform.Find("__LeaderboardRowClickTarget");
        if (legacyTarget != null)
            Destroy(legacyTarget.gameObject);
    }

    private void ConfigureRowGeometry()
    {
        RectTransform rowRect = transform as RectTransform;
        if (rowRect != null)
            rowRect.sizeDelta = new Vector2(RowWidth, RowHeight);

        LayoutElement layoutElement = GetComponent<LayoutElement>();
        if (layoutElement == null)
            layoutElement = gameObject.AddComponent<LayoutElement>();

        layoutElement.ignoreLayout = false;
        layoutElement.minWidth = RowWidth;
        layoutElement.minHeight = RowHeight;
        layoutElement.preferredWidth = RowWidth;
        layoutElement.preferredHeight = RowHeight;
        layoutElement.flexibleWidth = 0f;
        layoutElement.flexibleHeight = 0f;

        HorizontalLayoutGroup rowLayout = GetComponent<HorizontalLayoutGroup>();
        if (rowLayout != null)
        {
            rowLayout.spacing = ColumnGap;
            rowLayout.childControlWidth = false;
            rowLayout.childControlHeight = false;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childScaleWidth = false;
            rowLayout.childScaleHeight = false;
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
        }

        SetColumnSize(rankText, RankWidth);
        SetColumnSize(playerNameText, NameWidth);
        SetColumnSize(scoreText, ScoreWidth);

        LayoutRebuilder.MarkLayoutForRebuild(rowRect);
        if (rowRect != null && rowRect.parent is RectTransform parentRect)
            LayoutRebuilder.MarkLayoutForRebuild(parentRect);
    }

    private static void SetColumnSize(TMP_Text target, float width)
    {
        if (target == null)
            return;

        RectTransform rect = target.transform as RectTransform;
        if (rect != null)
            rect.sizeDelta = new Vector2(width, RowHeight);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
            return;

        Debug.Log(
            "[LeaderboardItem] POINTER CLICK RECEIVED | Player: " + currentPlayerLabel +
            " | Pointer: " + eventData.pointerId +
            " | Position: " + eventData.position,
            this);

        if (selectedCallback == null)
        {
            Debug.LogWarning(
                "[LeaderboardItem] Pointer reached the row, but no detail callback was bound. Check LeaderboardUI.Setup().",
                this);
            return;
        }

        Debug.Log("[LeaderboardItem] Opening details for " + currentPlayerLabel, this);
        selectedCallback.Invoke();
    }

    private static Color GetRankColor(int rank)
    {
        switch (rank)
        {
            case 1: return FirstPlace;
            case 2: return SecondPlace;
            case 3: return ThirdPlace;
            default: return SecondaryText;
        }
    }
}
