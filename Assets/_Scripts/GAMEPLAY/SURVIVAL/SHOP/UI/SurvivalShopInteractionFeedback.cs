using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum SurvivalShopFeedbackCue
{
    Hover,
    Selection,
    Click,
    Navigation,
    UnlockSuccess,
    UpgradeSuccess,
    EquipSuccess,
    InsufficientStars,
    Locked,
    MaxLevel,
    AlreadyEquipped,
    InvalidAction
}

/// <summary>
/// Central presentation layer for the Survival Shop. Owns configurable SFX,
/// DOTween transitions, balance animation and inline action confirmations.
/// It does not contain purchase/equipment rules.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalShopInteractionFeedback : MonoBehaviour
{
    [SerializeField] private SurvivalShopFeedbackProfile profile;

    [SerializeField] private AudioSource fallbackAudioSource;
    private float nextHoverSoundTime;
    private Tween screenTransitionTween;
    private Tween categoryTransitionTween;
    private Tween detailsTransitionTween;
    private Tween inlineFeedbackTween;

    public float ButtonHoverScale => profile != null ? profile.hoverScale : 1.025f;
    public float ButtonPressedScale => profile != null ? profile.pressedScale : 0.955f;
    public float ButtonHoverDuration => profile != null ? profile.hoverDuration : 0.12f;
    public float ButtonPressDuration => profile != null ? profile.pressDuration : 0.075f;
    public float ButtonReleaseDuration => profile != null ? profile.releaseDuration : 0.14f;
    public float ActionDebounceSeconds => profile != null ? Mathf.Max(0.42f, profile.actionDebounceSeconds) : 0.48f;

    public void ConfigureProfile(SurvivalShopFeedbackProfile newProfile, AudioSource persistentFallbackSource = null)
    {
        profile = newProfile;
        if (persistentFallbackSource != null)
            fallbackAudioSource = persistentFallbackSource;
    }

    public SurvivalShopFeedbackProfile Profile => profile;
    public bool HasAudioFallback => fallbackAudioSource != null;

    public void PlayCue(SurvivalShopFeedbackCue cue)
    {
        AudioClip clip = GetClip(cue);
        if (clip == null)
            return;

        if (AudioManager.Instance != null && AudioManager.Instance.HasSFXSource)
        {
            AudioManager.Instance.PlaySFX(clip);
            return;
        }

        if (fallbackAudioSource == null)
        {
            fallbackAudioSource = GetComponent<AudioSource>();
            if (fallbackAudioSource == null)
                fallbackAudioSource = gameObject.AddComponent<AudioSource>();

            fallbackAudioSource.playOnAwake = false;
            fallbackAudioSource.loop = false;
            fallbackAudioSource.spatialBlend = 0f;
        }

        fallbackAudioSource.PlayOneShot(clip);
    }

    public void PlayButtonHover()
    {
        float cooldown = profile != null ? profile.hoverSoundCooldown : 0.075f;
        if (Time.unscaledTime < nextHoverSoundTime)
            return;
        nextHoverSoundTime = Time.unscaledTime + cooldown;
        PlayCue(SurvivalShopFeedbackCue.Hover);
    }

    public void PlayButtonSelection() => PlayCue(SurvivalShopFeedbackCue.Selection);
    public void PlayButtonClick() => PlayCue(SurvivalShopFeedbackCue.Click);
    public void PlayNavigation() => PlayCue(SurvivalShopFeedbackCue.Navigation);

    public void PlayActionResult(SurvivalShopFeedbackCue cue, Transform pulseTarget = null)
    {
        PlayCue(cue);
        if (pulseTarget != null && profile != null && profile.pulseDuration > 0f)
        {
            DOTween.Kill(pulseTarget);
            pulseTarget.DOPunchScale(
                    Vector3.one * profile.pulseStrength,
                    profile.pulseDuration,
                    5,
                    0.72f)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .SetTarget(pulseTarget);
        }
    }

    public void AnimateScreenIn(RectTransform screen, CanvasGroup canvasGroup, Action onComplete)
    {
        if (screen == null || canvasGroup == null)
        {
            onComplete?.Invoke();
            return;
        }

        screenTransitionTween?.Kill();
        DOTween.Kill(screen);
        DOTween.Kill(canvasGroup);

        float duration = profile != null ? profile.screenOpenDuration : 0.24f;
        float startScale = profile != null ? profile.screenStartScale : 0.975f;
        screen.localScale = Vector3.one * startScale;
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = true;

        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Join(canvasGroup.DOFade(1f, duration).SetEase(Ease.OutQuad));
        sequence.Join(screen.DOScale(Vector3.one, duration).SetEase(Ease.OutBack));
        sequence.OnComplete(() =>
        {
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            onComplete?.Invoke();
        });
        sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
        screenTransitionTween = sequence;
    }

    public void AnimateScreenOut(RectTransform screen, CanvasGroup canvasGroup, Action onComplete)
    {
        if (screen == null || canvasGroup == null)
        {
            onComplete?.Invoke();
            return;
        }

        screenTransitionTween?.Kill();
        DOTween.Kill(screen);
        DOTween.Kill(canvasGroup);
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        float duration = profile != null ? profile.screenCloseDuration : 0.16f;
        float endScale = profile != null ? profile.screenStartScale : 0.975f;

        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Join(canvasGroup.DOFade(0f, duration).SetEase(Ease.InQuad));
        sequence.Join(screen.DOScale(Vector3.one * endScale, duration).SetEase(Ease.InQuad));
        sequence.OnComplete(() => onComplete?.Invoke());
        sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
        screenTransitionTween = sequence;
    }

    public void AnimateCategorySwap(RectTransform content, CanvasGroup canvasGroup, Action rebuild)
    {
        if (content == null || canvasGroup == null)
        {
            rebuild?.Invoke();
            return;
        }

        categoryTransitionTween?.Kill();
        DOTween.Kill(content);
        DOTween.Kill(canvasGroup);

        Vector2 originalPosition = content.anchoredPosition;
        float fadeOut = profile != null ? profile.categoryFadeOutDuration : 0.08f;
        float fadeIn = profile != null ? profile.categoryFadeInDuration : 0.16f;
        float slide = profile != null ? profile.categorySlideDistance : 16f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Join(canvasGroup.DOFade(0f, fadeOut).SetEase(Ease.InQuad));
        sequence.Join(content.DOAnchorPos(originalPosition + Vector2.left * slide, fadeOut).SetEase(Ease.InQuad));
        sequence.AppendCallback(() =>
        {
            rebuild?.Invoke();
            content.anchoredPosition = originalPosition + Vector2.right * slide;
            canvasGroup.alpha = 0f;
        });
        sequence.Append(canvasGroup.DOFade(1f, fadeIn).SetEase(Ease.OutQuad));
        sequence.Join(content.DOAnchorPos(originalPosition, fadeIn).SetEase(Ease.OutCubic));
        sequence.OnComplete(() =>
        {
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
        });
        sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
        categoryTransitionTween = sequence;
    }

    public void AnimateDetailsSwap(RectTransform details, CanvasGroup canvasGroup, Action rebuild)
    {
        if (details == null || canvasGroup == null)
        {
            rebuild?.Invoke();
            return;
        }

        detailsTransitionTween?.Kill();
        DOTween.Kill(details);
        DOTween.Kill(canvasGroup);

        Vector3 originalScale = Vector3.one;
        float duration = profile != null ? profile.detailsTransitionDuration : 0.14f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(canvasGroup.DOFade(0f, duration * 0.45f));
        sequence.AppendCallback(() =>
        {
            rebuild?.Invoke();
            details.localScale = originalScale * 0.99f;
        });
        sequence.Append(canvasGroup.DOFade(1f, duration * 0.55f));
        sequence.Join(details.DOScale(originalScale, duration * 0.55f).SetEase(Ease.OutQuad));
        sequence.OnComplete(() =>
        {
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
        });
        sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
        detailsTransitionTween = sequence;
    }

    public void AnimateCardEntrance(Transform card, int index)
    {
        if (card == null)
            return;

        CanvasGroup group = card.GetComponent<CanvasGroup>();
        if (group == null)
            group = card.gameObject.AddComponent<CanvasGroup>();

        float duration = profile != null ? profile.cardEntranceDuration : 0.16f;
        float stagger = profile != null ? profile.cardEntranceStagger : 0.025f;
        float delay = Mathf.Max(0, index) * stagger;

        DOTween.Kill(card);
        DOTween.Kill(group);
        card.localScale = Vector3.one * 0.985f;
        group.alpha = 0f;

        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.AppendInterval(delay);
        sequence.Join(group.DOFade(1f, duration).SetEase(Ease.OutQuad));
        sequence.Join(card.DOScale(Vector3.one, duration).SetEase(Ease.OutBack));
        sequence.SetLink(card.gameObject, LinkBehaviour.KillOnDisable);
    }

    public void AnimateBalance(TMP_Text label, int from, int to)
    {
        if (label == null)
            return;

        DOTween.Kill(label);
        if (from == to)
        {
            label.text = "+  STARS: " + to.ToString("N0");
            return;
        }

        float duration = profile != null ? profile.balanceCountDuration : 0.38f;
        DOTween.To(() => from, value => label.text = "+  STARS: " + value.ToString("N0"), to, duration)
            .SetEase(Ease.OutCubic)
            .SetUpdate(true)
            .SetTarget(label)
            .SetLink(label.gameObject, LinkBehaviour.KillOnDisable);

        DOTween.Kill(label.rectTransform);
        label.rectTransform.DOPunchScale(Vector3.one * 0.075f, Mathf.Max(0.18f, duration * 0.8f), 5, 0.7f)
            .SetUpdate(true)
            .SetTarget(label.rectTransform)
            .SetLink(label.gameObject, LinkBehaviour.KillOnDisable);
    }

    public void ShowInlineFeedback(TMP_Text label, CanvasGroup group, string message, Color color)
    {
        if (label == null)
            return;

        label.text = message ?? string.Empty;
        label.color = color;

        if (group == null)
        {
            label.gameObject.SetActive(true);
            return;
        }

        inlineFeedbackTween?.Kill();
        DOTween.Kill(group);
        DOTween.Kill(label.rectTransform);
        group.alpha = 0f;
        label.rectTransform.localScale = Vector3.one * 0.97f;

        float fadeIn = profile != null ? profile.inlineFeedbackFadeIn : 0.12f;
        float hold = profile != null ? profile.inlineFeedbackHold : 1.65f;
        float fadeOut = profile != null ? profile.inlineFeedbackFadeOut : 0.18f;

        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Append(group.DOFade(1f, fadeIn).SetEase(Ease.OutQuad));
        sequence.Join(label.rectTransform.DOScale(Vector3.one, fadeIn + 0.03f).SetEase(Ease.OutBack));
        sequence.AppendInterval(hold);
        sequence.Append(group.DOFade(0f, fadeOut).SetEase(Ease.InQuad));
        sequence.OnComplete(() =>
        {
            if (label != null)
                label.text = string.Empty;
        });
        sequence.SetLink(gameObject, LinkBehaviour.KillOnDisable);
        inlineFeedbackTween = sequence;
    }

    public void ClearInlineFeedback(TMP_Text label, CanvasGroup group)
    {
        inlineFeedbackTween?.Kill();
        if (group != null)
        {
            DOTween.Kill(group);
            group.alpha = 0f;
        }
        if (label != null)
        {
            DOTween.Kill(label.rectTransform);
            label.text = string.Empty;
            label.color = Color.white;
            label.rectTransform.localScale = Vector3.one;
        }
    }

    private void OnDisable()
    {
        screenTransitionTween?.Kill();
        categoryTransitionTween?.Kill();
        detailsTransitionTween?.Kill();
        inlineFeedbackTween?.Kill();
    }

    private AudioClip GetClip(SurvivalShopFeedbackCue cue)
    {
        if (profile == null)
            return null;

        switch (cue)
        {
            case SurvivalShopFeedbackCue.Hover: return profile.hoverClip;
            case SurvivalShopFeedbackCue.Selection: return profile.selectClip;
            case SurvivalShopFeedbackCue.Click: return profile.clickClip;
            case SurvivalShopFeedbackCue.Navigation: return profile.navigationClip;
            case SurvivalShopFeedbackCue.UnlockSuccess: return profile.unlockSuccessClip;
            case SurvivalShopFeedbackCue.UpgradeSuccess: return profile.upgradeSuccessClip;
            case SurvivalShopFeedbackCue.EquipSuccess: return profile.equipSuccessClip;
            case SurvivalShopFeedbackCue.InsufficientStars: return profile.insufficientStarsClip;
            case SurvivalShopFeedbackCue.Locked: return profile.lockedClip;
            case SurvivalShopFeedbackCue.MaxLevel: return profile.maxLevelClip;
            case SurvivalShopFeedbackCue.AlreadyEquipped: return profile.alreadyEquippedClip;
            case SurvivalShopFeedbackCue.InvalidAction: return profile.invalidActionClip;
            default: return null;
        }
    }
}
