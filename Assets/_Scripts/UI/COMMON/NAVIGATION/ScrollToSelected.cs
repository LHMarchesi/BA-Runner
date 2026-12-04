using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Compatibility component retained for scenes that already serialize it.
/// Mobile v1 scrolls ScrollRect content directly by touch drag; there is no
/// selected-item scrolling because the UI does not use keyboard/gamepad focus.
/// </summary>
[RequireComponent(typeof(ScrollRect))]
public sealed class ScrollToSelected : MonoBehaviour
{
    [Header("References — retained for scene compatibility")]
    [SerializeField] private ScrollRect scrollRect;

    [Header("Legacy movement values — retained for scene compatibility")]
    [SerializeField, Min(0f)] private float scrollDuration = 0.18f;
    [SerializeField, Range(0.1f, 0.5f)] private float focusWhenMovingRight = 0.30f;
    [SerializeField] private float focusWhenMovingLeft;
    [SerializeField, Min(0f)] private float horizontalDirectionThreshold = 5f;

    private void Reset()
    {
        scrollRect = GetComponent<ScrollRect>();
    }

    private void Awake()
    {
        if (scrollRect == null)
            scrollRect = GetComponent<ScrollRect>();
    }
}
