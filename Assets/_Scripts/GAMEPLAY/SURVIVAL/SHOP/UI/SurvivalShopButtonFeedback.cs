using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum SurvivalShopButtonRole
{
    Standard,
    Navigation,
    Category,
    Product,
    PrimaryAction,
    EquipAction
}

/// <summary>
/// Reusable shop-only pointer, keyboard/gamepad selection and press feedback.
/// Uses EventSystem callbacks rather than Button.onClick, so business code may
/// safely rebuild UI or call RemoveAllListeners without removing SFX feedback.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class SurvivalShopButtonFeedback : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler,
    ISubmitHandler,
    ISelectHandler,
    IDeselectHandler
{
    [SerializeField] private SurvivalShopButtonRole role = SurvivalShopButtonRole.Standard;
    [SerializeField] private bool animateScale = true;
    [SerializeField] private bool playClickAudio = true;

    private Button button;
    [SerializeField] private SurvivalShopInteractionFeedback feedback;
    private Vector3 baseScale;
    private bool pointerInside;
    private bool selected;
    private bool pointerPressed;
    private bool wasInteractableAtLastUpdate;

    private Transform VisualTarget => transform;
    public bool HasFeedbackReference => feedback != null;

    private void Awake()
    {
        button = GetComponent<Button>();
        baseScale = VisualTarget.localScale;
        if (feedback == null)
            feedback = GetComponentInParent<SurvivalShopInteractionFeedback>();
    }

    private void OnEnable()
    {
        if (button == null)
            button = GetComponent<Button>();

        if (feedback == null)
            feedback = GetComponentInParent<SurvivalShopInteractionFeedback>();

        baseScale = VisualTarget.localScale;
        pointerInside = false;
        selected = false;
        pointerPressed = false;
        wasInteractableAtLastUpdate = button != null && button.interactable;
        RestoreScaleImmediately();
    }

    private void Update()
    {
        wasInteractableAtLastUpdate = button != null && button.interactable;
    }

    public void Configure(
        SurvivalShopInteractionFeedback interactionFeedback,
        SurvivalShopButtonRole buttonRole,
        bool shouldAnimateScale = true,
        bool shouldPlayClickAudio = true)
    {
        feedback = interactionFeedback;
        role = buttonRole;
        animateScale = shouldAnimateScale;
        playClickAudio = shouldPlayClickAudio;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!CanRespond())
            return;

        pointerInside = true;
        if (!selected && feedback != null)
            feedback.PlayButtonHover();

        if (!pointerPressed)
            AnimateTo(baseScale * HoverScale, HoverDuration, Ease.OutQuad);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        if (!pointerPressed)
            AnimateTo(selected ? baseScale * HoverScale : baseScale, ReleaseDuration, Ease.OutQuad);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!CanRespond())
            return;

        pointerPressed = true;
        // Play on press, before Button.onClick can disable the action button.
        PlayClickFeedback();
        AnimateTo(baseScale * PressedScale, PressDuration, Ease.OutQuad);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!pointerPressed)
            return;

        pointerPressed = false;
        AnimateTo(pointerInside || selected ? baseScale * HoverScale : baseScale, ReleaseDuration, Ease.OutBack);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        // Button.OnSubmit may invoke its onClick listeners before this callback,
        // and those listeners can temporarily disable the button. The active
        // EventSystem submit itself is sufficient proof that it was selectable.
        if (isActiveAndEnabled && button != null && button.gameObject.activeInHierarchy && wasInteractableAtLastUpdate)
            PlayClickFeedback(ignoreCurrentInteractable: true);
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!CanRespond())
            return;

        selected = true;
        // Pointer-driven selection already receives hover feedback. This cue is
        // reserved for keyboard/gamepad focus movement.
        if (!pointerInside && feedback != null)
            feedback.PlayButtonSelection();

        if (!pointerPressed)
            AnimateTo(baseScale * HoverScale, HoverDuration, Ease.OutQuad);
    }

    public void OnDeselect(BaseEventData eventData)
    {
        selected = false;
        if (!pointerPressed && !pointerInside)
            AnimateTo(baseScale, ReleaseDuration, Ease.OutQuad);
    }

    private void PlayClickFeedback(bool ignoreCurrentInteractable = false)
    {
        bool canPlay = ignoreCurrentInteractable
            ? isActiveAndEnabled && button != null && button.gameObject.activeInHierarchy
            : CanRespond();
        if (!canPlay || feedback == null || !playClickAudio)
            return;

        if (role == SurvivalShopButtonRole.Navigation)
            feedback.PlayNavigation();
        else
            feedback.PlayButtonClick();
    }

    private bool CanRespond()
    {
        return button != null && button.interactable && isActiveAndEnabled;
    }

    private float HoverScale => feedback != null ? feedback.ButtonHoverScale : 1.025f;
    private float PressedScale => feedback != null ? feedback.ButtonPressedScale : 0.955f;
    private float HoverDuration => feedback != null ? feedback.ButtonHoverDuration : 0.12f;
    private float PressDuration => feedback != null ? feedback.ButtonPressDuration : 0.075f;
    private float ReleaseDuration => feedback != null ? feedback.ButtonReleaseDuration : 0.14f;

    private void AnimateTo(Vector3 targetScale, float duration, Ease ease)
    {
        if (!animateScale || VisualTarget == null)
            return;

        DOTween.Kill(this);
        VisualTarget.DOScale(targetScale, Mathf.Max(0f, duration))
            .SetEase(ease)
            .SetUpdate(true)
            .SetTarget(this);
    }

    private void RestoreScaleImmediately()
    {
        DOTween.Kill(this);
        if (VisualTarget != null)
            VisualTarget.localScale = baseScale;
    }

    private void OnDisable()
    {
        pointerInside = false;
        selected = false;
        pointerPressed = false;
        wasInteractableAtLastUpdate = false;
        RestoreScaleImmediately();
    }

    private void OnDestroy()
    {
        DOTween.Kill(this);
    }
}
