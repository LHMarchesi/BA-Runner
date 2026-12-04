using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Temporary diagnostic feedback for touch interactions on menu buttons.
///
/// What the feedback tells us:
/// - Scale-down + PointerDown log: the EventSystem raycast reached this button.
/// - PointerClick log: the EventSystem completed a click on this button.
/// - Button.onClick log: Unity Button invoked its onClick event.
///
/// Remove this component after the menu input issue has been diagnosed.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
[RequireComponent(typeof(Button))]
public sealed class MobileButtonTouchFeedback : MonoBehaviour,
    IPointerDownHandler,
    IPointerUpHandler,
    IPointerExitHandler,
    IPointerClickHandler
{
    [Header("Press Feedback")]
    [SerializeField, Range(0.75f, 1f)]
    private float pressedScale = 0.90f;

    [SerializeField, Min(1f)]
    private float pressSpeed = 30f;

    [SerializeField, Min(1f)]
    private float releaseSpeed = 20f;

    [SerializeField, Min(0f)]
    private float minimumVisiblePressDuration = 0.08f;

    [Header("Diagnostics")]
    [SerializeField]
    private bool logPointerEvents = true;

    [SerializeField]
    private bool logButtonOnClick = true;

    private RectTransform rectTransform;
    private Button button;
    private Vector3 baseScale;
    private bool isPointerDown;
    private bool hasStarted;
    private bool clickListenerRegistered;
    private int activePointerId = int.MinValue;
    private float pressedVisualUntil;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        button = GetComponent<Button>();
        baseScale = rectTransform.localScale;
    }

    private void Start()
    {
        hasStarted = true;
        RegisterClickDiagnostic();
    }

    private void OnEnable()
    {
        isPointerDown = false;
        activePointerId = int.MinValue;
        pressedVisualUntil = 0f;

        if (rectTransform != null)
            rectTransform.localScale = baseScale;

        if (hasStarted)
            RegisterClickDiagnostic();
    }

    private void OnDisable()
    {
        isPointerDown = false;
        activePointerId = int.MinValue;
        pressedVisualUntil = 0f;

        if (rectTransform != null)
            rectTransform.localScale = baseScale;

        UnregisterClickDiagnostic();
    }

    private void OnDestroy()
    {
        UnregisterClickDiagnostic();
    }

    private void Update()
    {
        if (rectTransform == null)
            return;

        bool showPressedState =
            isPointerDown || Time.unscaledTime < pressedVisualUntil;

        Vector3 targetScale = baseScale *
            (showPressedState ? pressedScale : 1f);

        float speed = showPressedState ? pressSpeed : releaseSpeed;
        float blend = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);

        rectTransform.localScale = Vector3.LerpUnclamped(
            rectTransform.localScale,
            targetScale,
            blend
        );

        if (Vector3.SqrMagnitude(rectTransform.localScale - targetScale) < 0.000001f)
            rectTransform.localScale = targetScale;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (activePointerId != int.MinValue && activePointerId != eventData.pointerId)
            return;

        activePointerId = eventData.pointerId;
        isPointerDown = true;
        pressedVisualUntil = Time.unscaledTime + minimumVisiblePressDuration;

        // Apply immediately so even a short tap produces visible feedback.
        rectTransform.localScale = baseScale * pressedScale;

        if (logPointerEvents)
        {
            Debug.Log(
                $"[MobileTouchProbe] POINTER DOWN | Button='{name}' | " +
                $"PointerId={eventData.pointerId} | " +
                $"Interactable={button.interactable} | " +
                $"IsInteractable={button.IsInteractable()} | " +
                $"RaycastTarget='{GetObjectName(eventData.pointerCurrentRaycast.gameObject)}'",
                this
            );
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId)
            return;

        isPointerDown = false;
        pressedVisualUntil = Time.unscaledTime + minimumVisiblePressDuration;

        if (logPointerEvents)
        {
            Debug.Log(
                $"[MobileTouchProbe] POINTER UP | Button='{name}' | PointerId={eventData.pointerId}",
                this
            );
        }

        activePointerId = int.MinValue;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId)
            return;

        isPointerDown = false;
        pressedVisualUntil = Time.unscaledTime + minimumVisiblePressDuration;

        if (logPointerEvents)
        {
            Debug.Log(
                $"[MobileTouchProbe] POINTER EXIT | Button='{name}' | PointerId={eventData.pointerId}",
                this
            );
        }

        activePointerId = int.MinValue;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!logPointerEvents)
            return;

        Debug.Log(
            $"[MobileTouchProbe] POINTER CLICK | Button='{name}' | " +
            $"EligibleForClick={eventData.eligibleForClick} | " +
            $"Interactable={button.interactable} | " +
            $"IsInteractable={button.IsInteractable()}",
            this
        );
    }

    private void RegisterClickDiagnostic()
    {
        if (!logButtonOnClick || button == null || clickListenerRegistered)
            return;

        button.onClick.AddListener(LogButtonOnClick);
        clickListenerRegistered = true;
    }

    private void UnregisterClickDiagnostic()
    {
        if (button == null || !clickListenerRegistered)
            return;

        button.onClick.RemoveListener(LogButtonOnClick);
        clickListenerRegistered = false;
    }

    private void LogButtonOnClick()
    {
        Debug.Log(
            $"[MobileTouchProbe] BUTTON ONCLICK INVOKED | Button='{name}' | " +
            $"Interactable={button.interactable} | IsInteractable={button.IsInteractable()}",
            this
        );
    }

    private static string GetObjectName(GameObject target)
    {
        return target != null ? target.name : "<none>";
    }
}
