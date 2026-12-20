using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Compact, screen-space overtake feedback.
/// Rewards are grouped into one top-center notification while a persistent
/// combo counter remains visible for the configured combo window.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalOvertakeHUD : MonoBehaviour
{
    private const float PopupMergeWindow = 0.42f;
    private const float PopupVisibleDuration = 0.78f;
    private const float PopupFadeDuration = 0.20f;
    private const float ComboFadeDuration = 0.22f;

    private SurvivalOvertakeManager overtakeManager;
    private Canvas canvas;
    private RectTransform popupRoot;
    private TextMeshProUGUI rewardText;
    private TextMeshProUGUI comboText;
    private CanvasGroup rewardGroup;
    private CanvasGroup comboGroup;
    private Tween rewardTween;
    private Tween comboTween;
    private bool initialized;

    private float lastPopupTime = float.NegativeInfinity;
    private int aggregatedPoints;
    private int aggregatedRewardCount;
    private bool aggregatedNearMiss;
    private float comboRemaining;
    private bool comboVisible;

    private static readonly Color OvertakeColor = new Color(0.28f, 0.88f, 1f, 1f);
    private static readonly Color NearMissColor = new Color(1f, 0.72f, 0.28f, 1f);
    private static readonly Color ComboColor = new Color(0.45f, 0.88f, 1f, 1f);
    private static readonly Color OutlineColor = new Color(0f, 0f, 0f, 0.88f);

    public void Initialize(SurvivalOvertakeManager manager)
    {
        if (overtakeManager != null)
            overtakeManager.RewardAwarded -= HandleRewardAwarded;

        overtakeManager = manager;
        if (overtakeManager == null)
            return;

        BuildPopupRoot();
        overtakeManager.RewardAwarded += HandleRewardAwarded;
        initialized = true;
    }

    private void Update()
    {
        if (!initialized || !comboVisible)
            return;

        comboRemaining = Mathf.Max(0f, comboRemaining - Time.deltaTime);
        if (comboRemaining <= 0f)
            HideCombo();
        else if (comboRemaining <= ComboFadeDuration && comboGroup != null)
            comboGroup.alpha = Mathf.Clamp01(comboRemaining / ComboFadeDuration);
    }

    private void BuildPopupRoot()
    {
        canvas = FindGameplayCanvas();
        if (canvas == null)
            canvas = CreateFallbackCanvas();

        GameObject rootObject = new GameObject(
            "[BA Runner] Overtake Combo HUD",
            typeof(RectTransform));

        popupRoot = rootObject.GetComponent<RectTransform>();
        popupRoot.SetParent(canvas.transform, false);
        popupRoot.anchorMin = Vector2.zero;
        popupRoot.anchorMax = Vector2.one;
        popupRoot.offsetMin = Vector2.zero;
        popupRoot.offsetMax = Vector2.zero;
        popupRoot.SetAsLastSibling();

        // Centered horizontally and top-anchored directly below the upper
        // status panel. This keeps the notification out of the road area and
        // stable across different screen heights. It is independent of the car.
        RectTransform notificationRect = CreateChildRect(
            popupRoot,
            "Overtake Notification",
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(520f, 76f));
        notificationRect.anchoredPosition = new Vector2(0f, -220f);

        GameObject rewardObject = new GameObject(
            "Reward Text",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI),
            typeof(CanvasGroup));
        RectTransform rewardRect = rewardObject.GetComponent<RectTransform>();
        rewardRect.SetParent(notificationRect, false);
        rewardRect.anchorMin = new Vector2(0f, 0.42f);
        rewardRect.anchorMax = new Vector2(1f, 1f);
        rewardRect.offsetMin = new Vector2(8f, 0f);
        rewardRect.offsetMax = new Vector2(-8f, -2f);

        rewardText = rewardObject.GetComponent<TextMeshProUGUI>();
        ConfigureText(rewardText, 26f, 20f, 27f, FontStyles.Bold, TextAlignmentOptions.Center);
        rewardText.color = OvertakeColor;
        rewardGroup = rewardObject.GetComponent<CanvasGroup>();
        rewardGroup.alpha = 0f;
        rewardGroup.interactable = false;
        rewardGroup.blocksRaycasts = false;

        GameObject comboObject = new GameObject(
            "Combo Text",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI),
            typeof(CanvasGroup));
        RectTransform comboRect = comboObject.GetComponent<RectTransform>();
        comboRect.SetParent(notificationRect, false);
        comboRect.anchorMin = new Vector2(0f, 0f);
        comboRect.anchorMax = new Vector2(1f, 0.48f);
        comboRect.offsetMin = new Vector2(8f, 0f);
        comboRect.offsetMax = new Vector2(-8f, 0f);

        comboText = comboObject.GetComponent<TextMeshProUGUI>();
        ConfigureText(comboText, 18f, 15f, 19f, FontStyles.Bold, TextAlignmentOptions.Center);
        comboText.color = ComboColor;
        comboGroup = comboObject.GetComponent<CanvasGroup>();
        comboGroup.alpha = 0f;
        comboGroup.interactable = false;
        comboGroup.blocksRaycasts = false;
    }

    private void HandleRewardAwarded(SurvivalOvertakeReward reward, Vector3 worldPosition)
    {
        if (!initialized || popupRoot == null || rewardText == null)
            return;

        // Merge closely spaced rewards into the same compact notification.
        // This avoids a stack of labels competing with the road and traffic.
        float now = Time.unscaledTime;
        if (now - lastPopupTime <= PopupMergeWindow)
        {
            aggregatedPoints += reward.DisplayedPoints;
            aggregatedRewardCount++;
            aggregatedNearMiss |= reward.IsNearMiss;
        }
        else
        {
            aggregatedPoints = reward.DisplayedPoints;
            aggregatedRewardCount = 1;
            aggregatedNearMiss = reward.IsNearMiss;
        }
        lastPopupTime = now;

        rewardText.text = (aggregatedNearMiss ? "NEAR MISS  +" : "OVERTAKE  +") +
                          aggregatedPoints.ToString("N0");
        if (aggregatedRewardCount > 1)
            rewardText.text += "  ×" + aggregatedRewardCount;

        rewardText.color = aggregatedNearMiss ? NearMissColor : OvertakeColor;
        ShowRewardPopup(aggregatedNearMiss);
        ShowCombo(reward.Streak);
    }

    private void ShowRewardPopup(bool nearMiss)
    {
        rewardTween?.Kill();
        rewardGroup.alpha = 1f;
        rewardText.rectTransform.localScale = Vector3.one * (nearMiss ? 1.04f : 0.96f);

        float scaleTarget = nearMiss ? 1.08f : 1f;
        rewardTween = DOTween.Sequence()
            .Append(rewardText.rectTransform.DOScale(scaleTarget, nearMiss ? 0.16f : 0.12f).SetEase(Ease.OutBack))
            .AppendInterval(PopupVisibleDuration)
            .Append(rewardGroup.DOFade(0f, PopupFadeDuration))
            .SetUpdate(true)
            .SetLink(rewardText.gameObject, LinkBehaviour.KillOnDestroy);
    }

    private void ShowCombo(int streak)
    {
        comboRemaining = overtakeManager != null ? overtakeManager.ComboWindowSeconds : 3f;
        comboText.text = "COMBO  ×" + Mathf.Max(1, streak);
        comboGroup.DOKill();
        comboGroup.alpha = 1f;
        comboText.rectTransform.DOKill();
        comboText.rectTransform.localScale = Vector3.one * 0.96f;
        comboText.rectTransform.DOScale(1f, 0.12f).SetEase(Ease.OutCubic).SetUpdate(true);
        comboVisible = true;
    }

    private void HideCombo()
    {
        if (!comboVisible)
            return;

        comboVisible = false;
        comboTween?.Kill();
        if (comboGroup != null)
            comboGroup.alpha = 0f;
    }

    private static RectTransform CreateChildRect(
        Transform parent,
        string objectName,
        Vector2 anchor,
        Vector2 pivot,
        Vector2 size)
    {
        GameObject child = new GameObject(objectName, typeof(RectTransform));
        RectTransform rect = child.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
        return rect;
    }

    private static void ConfigureText(
        TextMeshProUGUI text,
        float size,
        float minSize,
        float maxSize,
        FontStyles style,
        TextAlignmentOptions alignment)
    {
        text.font = TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.fontSizeMin = minSize;
        text.fontSizeMax = maxSize;
        text.enableAutoSizing = true;
        text.fontStyle = style;
        text.alignment = alignment;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        text.outlineWidth = 0.16f;
        text.outlineColor = OutlineColor;
        text.extraPadding = true;
    }

    private Canvas FindGameplayCanvas()
    {
        Canvas[] canvases = FindObjectsOfType<Canvas>();
        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas candidate = canvases[i];
            if (candidate != null && candidate.isActiveAndEnabled && candidate.gameObject.activeInHierarchy &&
                candidate.renderMode == RenderMode.ScreenSpaceOverlay)
                return candidate;
        }

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas candidate = canvases[i];
            if (candidate != null && candidate.isActiveAndEnabled && candidate.gameObject.activeInHierarchy)
                return candidate;
        }

        return null;
    }

    private Canvas CreateFallbackCanvas()
    {
        GameObject canvasObject = new GameObject(
            "[BA Runner] Overtake HUD Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));

        Canvas fallback = canvasObject.GetComponent<Canvas>();
        fallback.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return fallback;
    }

    private void OnDisable()
    {
        if (overtakeManager != null)
            overtakeManager.RewardAwarded -= HandleRewardAwarded;

        initialized = false;
        rewardTween?.Kill();
        comboTween?.Kill();
        if (popupRoot != null)
        {
            popupRoot.DOKill();
            for (int i = popupRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = popupRoot.GetChild(i);
                child.DOKill();
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
    }

    private void OnDestroy()
    {
        if (overtakeManager != null)
            overtakeManager.RewardAwarded -= HandleRewardAwarded;

        rewardTween?.Kill();
        comboTween?.Kill();
        if (popupRoot != null)
            Destroy(popupRoot.gameObject);
    }
}
