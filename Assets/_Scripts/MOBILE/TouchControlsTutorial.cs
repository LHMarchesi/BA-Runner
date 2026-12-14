using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Displays the three non-interactive touch-control hints (up, down and forward).
/// Level Mode is triggered by OnLevelStartEvent; Survival calls ShowTutorial()
/// from SurvivalManager. Attach this component to the tutorial overlay root.
/// </summary>
[DisallowMultipleComponent]
public sealed class TouchControlsTutorial : MonoBehaviour
{
    [Header("Visuals - assign the three arrow graphics")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private RectTransform upArrow;
    [SerializeField] private RectTransform downArrow;
    [SerializeField] private RectTransform forwardArrow;

    [Header("Timing")]
    [SerializeField, Min(0f)] private float fadeInDuration = 0.3f;
    [SerializeField, Min(0f)] private float visibleDuration = 2.5f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.45f;

    [Header("Subtle pulse")]
    [Tooltip("Scale multiplier at the peak of each pulse. 1.04 = 4% larger.")]
    [SerializeField, Range(1f, 1.15f)] private float pulseScale = 1.04f;
    [SerializeField, Min(0.1f)] private float pulseDuration = 0.65f;
    [Tooltip("Small delay between each arrow's pulse, to make the hints feel gently staggered.")]
    [SerializeField, Min(0f)] private float pulseStagger = 0.10f;

    private Sequence visibilitySequence;
    private Tween upPulse;
    private Tween downPulse;
    private Tween forwardPulse;
    private Vector3 upBaseScale;
    private Vector3 downBaseScale;
    private Vector3 forwardBaseScale;
    private bool scalesCached;
    private EventBinding<OnLevelStartEvent> levelStartBinding;

    private void Awake()
    {
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        CacheScales();
        SetNonInteractive();
        canvasGroup.alpha = 0f;
    }

    private void OnEnable()
    {
        levelStartBinding = new EventBinding<OnLevelStartEvent>(OnLevelStart);
        EventBus<OnLevelStartEvent>.Register(levelStartBinding);
    }

    private void OnDisable()
    {
        if (levelStartBinding != null)
        {
            EventBus<OnLevelStartEvent>.Deregister(levelStartBinding);
            levelStartBinding = null;
        }
        KillAnimations();
    }

    private void OnLevelStart(OnLevelStartEvent e) => ShowTutorial();

    /// <summary>Call at the beginning of a Survival run.</summary>
    public void ShowTutorial()
    {
        if (!TouchControlsTutorialSettings.IsEnabled)
        {
            HideImmediately();
            return;
        }

        KillAnimations();
        CacheScales();
        SetNonInteractive();
        gameObject.SetActive(true);
        canvasGroup.alpha = 0f;
        StartPulseAnimations();

        visibilitySequence = DOTween.Sequence()
            .SetUpdate(true)
            .Append(canvasGroup.DOFade(1f, fadeInDuration))
            .AppendInterval(visibleDuration)
            .Append(canvasGroup.DOFade(0f, fadeOutDuration))
            .OnComplete(() =>
            {
                if (canvasGroup != null)
                    canvasGroup.alpha = 0f;
                KillPulseAnimations();
                visibilitySequence = null;
            });
    }

    public void HideImmediately()
    {
        KillAnimations();
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
        // Keep this component active so it remains subscribed to Level Mode start events.
    }

    private void CacheScales()
    {
        if (scalesCached) return;
        if (upArrow != null) upBaseScale = upArrow.localScale;
        if (downArrow != null) downBaseScale = downArrow.localScale;
        if (forwardArrow != null) forwardBaseScale = forwardArrow.localScale;
        scalesCached = true;
    }

    private void StartPulseAnimations()
    {
        upPulse = CreatePulse(upArrow, upBaseScale, 0f);
        downPulse = CreatePulse(downArrow, downBaseScale, pulseStagger);
        forwardPulse = CreatePulse(forwardArrow, forwardBaseScale, pulseStagger * 2f);
    }

    private Tween CreatePulse(RectTransform target, Vector3 baseScale, float delay)
    {
        if (target == null) return null;
        target.localScale = baseScale;
        return target.DOScale(baseScale * pulseScale, pulseDuration)
            .SetDelay(delay)
            .SetEase(Ease.InOutSine)
            .SetLoops(-1, LoopType.Yoyo)
            .SetUpdate(true);
    }

    private void SetNonInteractive()
    {
        if (canvasGroup != null)
        {
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        DisableRaycastTarget(upArrow);
        DisableRaycastTarget(downArrow);
        DisableRaycastTarget(forwardArrow);
    }

    private static void DisableRaycastTarget(RectTransform arrow)
    {
        if (arrow == null) return;
        Image image = arrow.GetComponent<Image>();
        if (image != null) image.raycastTarget = false;
    }

    private void KillPulseAnimations()
    {
        upPulse?.Kill(); upPulse = null;
        downPulse?.Kill(); downPulse = null;
        forwardPulse?.Kill(); forwardPulse = null;
        if (upArrow != null && scalesCached) upArrow.localScale = upBaseScale;
        if (downArrow != null && scalesCached) downArrow.localScale = downBaseScale;
        if (forwardArrow != null && scalesCached) forwardArrow.localScale = forwardBaseScale;
    }

    private void KillAnimations()
    {
        visibilitySequence?.Kill();
        visibilitySequence = null;
        KillPulseAnimations();
    }

    private void OnDestroy() => KillAnimations();
}
