using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Reusable scale-only press feedback for Unity UI Buttons.
/// Add this component to the same GameObject as the Button.
/// Does not modify Button.onClick or any gameplay/menu logic.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class UIButtonFeedback : MonoBehaviour,
    IPointerDownHandler,
    IPointerUpHandler,
    IPointerExitHandler
{
    [Header("Visual Target")]
    [Tooltip("Optional child Transform to scale. Leave empty to scale this Button's Transform.")]
    [SerializeField] private Transform visualTarget;

    [Header("Scale Feedback")]
    [Range(0.80f, 1f)]
    [SerializeField] private float pressedScale = 0.94f;

    [Min(0f)]
    [SerializeField] private float pressDuration = 0.10f;

    [Min(0f)]
    [SerializeField] private float releaseDuration = 0.14f;

    [SerializeField] private Ease pressEase = Ease.OutQuad;
    [SerializeField] private Ease releaseEase = Ease.OutBack;

    [Header("Behavior")]
    [Tooltip("Keeps the feedback animation running while Time.timeScale is zero.")]
    [SerializeField] private bool ignoreTimeScale = true;

    private Button button;
    private Vector3 originalScale;
    private bool isPointerPressed;
    private bool initialized;

    private Transform Target => visualTarget != null ? visualTarget : transform;

    private void Awake()
    {
        button = GetComponent<Button>();
        CacheOriginalScale();
    }

    private void OnEnable()
    {
        if (!initialized)
            CacheOriginalScale();

        isPointerPressed = false;
        RestoreImmediately();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!CanAnimate())
            return;

        isPointerPressed = true;
        AnimateTo(originalScale * pressedScale, pressDuration, pressEase);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!isPointerPressed)
            return;

        isPointerPressed = false;
        AnimateTo(originalScale, releaseDuration, releaseEase);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!isPointerPressed)
            return;

        isPointerPressed = false;
        AnimateTo(originalScale, releaseDuration, releaseEase);
    }

    private bool CanAnimate()
    {
        return button != null && button.interactable && isActiveAndEnabled && Target != null;
    }

    private void CacheOriginalScale()
    {
        if (Target == null)
            return;

        originalScale = Target.localScale;
        initialized = true;
    }

    private void AnimateTo(Vector3 scale, float duration, Ease ease)
    {
        Transform target = Target;
        if (target == null)
            return;

        // Kill only tweens owned by this component, not unrelated scale animations.
        DOTween.Kill(this);

        if (duration <= 0f)
        {
            target.localScale = scale;
            return;
        }

        target.DOScale(scale, duration)
            .SetEase(ease)
            .SetUpdate(ignoreTimeScale)
            .SetTarget(this);
    }

    private void RestoreImmediately()
    {
        if (Target == null || !initialized)
            return;

        DOTween.Kill(this);
        Target.localScale = originalScale;
    }

    private void OnDisable()
    {
        isPointerPressed = false;
        RestoreImmediately();
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }
}
