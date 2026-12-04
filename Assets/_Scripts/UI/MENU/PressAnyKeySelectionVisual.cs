using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Touch feedback for the Press Any Key splash. No keyboard/gamepad selection.</summary>
public class PressAnyKeySelectionVisual : MonoBehaviour,
    IPointerDownHandler,
    IPointerUpHandler,
    IPointerExitHandler
{
    [Header("Touch Visual")]
    [SerializeField] private GameObject selectedArrows;

    [Header("Pulse")]
    [SerializeField] private RectTransform pulseTarget;
    [SerializeField] private float pulseSpeed = 2.5f;
    [SerializeField] private float pulseAmount = 0.05f;

    private bool isPressed;
    private Vector3 originalScale;

    private void Awake()
    {
        if (pulseTarget == null)
            pulseTarget = transform as RectTransform;

        if (pulseTarget != null)
            originalScale = pulseTarget.localScale;

        UpdateVisual();
    }

    private void Update()
    {
        if (pulseTarget == null)
            return;

        if (!isPressed)
            return;

        float pulse = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseAmount;
        pulseTarget.localScale = originalScale * pulse;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        UpdateVisual();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        SetPressed(false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        SetPressed(false);
    }

    private void SetPressed(bool value)
    {
        isPressed = value;
        if (!isPressed && pulseTarget != null)
            pulseTarget.localScale = originalScale;
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        if (selectedArrows != null)
            selectedArrows.SetActive(isPressed);
    }

    private void OnDisable()
    {
        SetPressed(false);
    }
}
