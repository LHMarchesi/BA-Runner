using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Mobile-first zoom and pan for Gallery UI images.
/// - One finger / mouse drag pans while zoomed.
/// - Two-finger pinch zooms on touch devices.
/// - Mouse wheel and UI buttons can also zoom.
/// - FIT always restores the image to its full viewport bounds.
/// Pan is clamped so the image cannot be dragged completely out of view.
/// </summary>
[DisallowMultipleComponent]
public class GalleryImageZoom : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IDragHandler, IScrollHandler
{
    [Header("Zoom")]
    [SerializeField, Min(1f)] private float minimumScale = 1f;
    [SerializeField, Min(1.1f)] private float maximumScale = 4f;
    [SerializeField, Min(0.01f)] private float wheelZoomStep = 0.15f;
    [SerializeField, Min(0.01f)] private float buttonZoomStep = 0.25f;

    private RectTransform target;
    private RectTransform viewport;
    private Image targetImage;
    private readonly Dictionary<int, Vector2> activePointers = new Dictionary<int, Vector2>();
    private float currentScale = 1f;
    private float previousPinchDistance;

    public float CurrentScale => currentScale;
    public bool IsZoomed => currentScale > minimumScale + 0.01f;

    private void Awake()
    {
        target = transform as RectTransform;
        viewport = target != null ? target.parent as RectTransform : null;
        targetImage = GetComponent<Image>();
        FitToScreen();
    }

    private void OnDisable()
    {
        activePointers.Clear();
        previousPinchDistance = 0f;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        activePointers[eventData.pointerId] = eventData.position;
        UpdatePinchBaseline();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        activePointers.Remove(eventData.pointerId);
        UpdatePinchBaseline();
        ClampPan();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (activePointers.ContainsKey(eventData.pointerId))
            activePointers[eventData.pointerId] = eventData.position;

        if (activePointers.Count >= 2)
        {
            float distance = GetPointerDistance();
            if (previousPinchDistance > 0.01f && distance > 0.01f)
            {
                float factor = distance / previousPinchDistance;
                SetScale(currentScale * factor);
            }

            previousPinchDistance = distance;
            return;
        }

        if (IsZoomed && target != null)
        {
            target.anchoredPosition += eventData.delta / GetCanvasScaleFactor();
            ClampPan();
        }
    }

    public void OnScroll(PointerEventData eventData)
    {
        float direction = Mathf.Sign(eventData.scrollDelta.y);
        if (!Mathf.Approximately(direction, 0f))
            SetScale(currentScale + direction * wheelZoomStep);
    }

    public void ZoomIn() => SetScale(currentScale + buttonZoomStep);
    public void ZoomOut() => SetScale(currentScale - buttonZoomStep);

    /// <summary>Restores the whole image inside its current viewport.</summary>
    public void FitToScreen()
    {
        if (target == null)
            target = transform as RectTransform;
        if (target == null)
            return;
        if (targetImage == null)
            targetImage = GetComponent<Image>();

        if (viewport == null)
            viewport = target.parent as RectTransform;

        currentScale = Mathf.Max(1f, minimumScale);
        target.localScale = Vector3.one * currentScale;
        target.anchoredPosition = Vector2.zero;
        activePointers.Clear();
        previousPinchDistance = 0f;
    }

    /// <summary>Backward-compatible alias used by the first Gallery prototype.</summary>
    public void ResetZoom() => FitToScreen();

    private void SetScale(float value)
    {
        if (target == null)
            return;

        currentScale = Mathf.Clamp(value, minimumScale, maximumScale);
        target.localScale = Vector3.one * currentScale;
        ClampPan();
    }

    private void ClampPan()
    {
        if (target == null || viewport == null)
            return;

        Vector2 fittedContentSize = target.rect.size;
        if (targetImage != null && targetImage.preserveAspect && targetImage.sprite != null)
        {
            Rect spriteRect = targetImage.sprite.rect;
            if (spriteRect.width > 0f && spriteRect.height > 0f)
            {
                float spriteAspect = spriteRect.width / spriteRect.height;
                float targetAspect = target.rect.width / Mathf.Max(1f, target.rect.height);
                if (spriteAspect > targetAspect)
                    fittedContentSize.y = target.rect.width / spriteAspect;
                else
                    fittedContentSize.x = target.rect.height * spriteAspect;
            }
        }

        Vector2 scaledSize = fittedContentSize * currentScale;
        Vector2 viewportSize = viewport.rect.size;
        float maxX = Mathf.Max(0f, (scaledSize.x - viewportSize.x) * 0.5f);
        float maxY = Mathf.Max(0f, (scaledSize.y - viewportSize.y) * 0.5f);

        Vector2 position = target.anchoredPosition;
        position.x = Mathf.Clamp(position.x, -maxX, maxX);
        position.y = Mathf.Clamp(position.y, -maxY, maxY);
        target.anchoredPosition = position;
    }

    private float GetCanvasScaleFactor()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        return canvas != null && canvas.scaleFactor > 0.001f ? canvas.scaleFactor : 1f;
    }

    private void UpdatePinchBaseline()
    {
        previousPinchDistance = activePointers.Count >= 2 ? GetPointerDistance() : 0f;
    }

    private float GetPointerDistance()
    {
        if (activePointers.Count < 2)
            return 0f;

        using (var iterator = activePointers.Values.GetEnumerator())
        {
            iterator.MoveNext();
            Vector2 first = iterator.Current;
            iterator.MoveNext();
            Vector2 second = iterator.Current;
            return Vector2.Distance(first, second);
        }
    }
}
