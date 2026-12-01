using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Touch control for BA RUNNER.
/// Forward is held while the pointer is down. Up and Down are single tap actions.
/// Add one instance to each UI button and assign the matching ControlType.
/// </summary>
[DisallowMultipleComponent]
public sealed class MobileGameplayButton : MonoBehaviour,
    IPointerDownHandler,
    IPointerUpHandler
{
    public enum ControlType
    {
        Forward,
        Up,
        Down
    }

    [Header("Control")]
    [SerializeField] private PlayerController player;
    [SerializeField] private ControlType controlType;

    private int activePointerId = int.MinValue;

    public void SetPlayer(PlayerController target)
    {
        player = target;
        ReleaseControl();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (player == null || activePointerId != int.MinValue)
            return;

        activePointerId = eventData.pointerId;

        switch (controlType)
        {
            case ControlType.Forward:
                player.SetHorizontalInput(1f);
                break;
            case ControlType.Up:
                player.TryChangeLane(1);
                break;
            case ControlType.Down:
                player.TryChangeLane(-1);
                break;
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.pointerId != activePointerId)
            return;

        ReleaseControl();
    }

    private void ReleaseControl()
    {
        if (controlType == ControlType.Forward && player != null)
            player.SetHorizontalInput(0f);

        activePointerId = int.MinValue;
    }

    private void OnDisable()
    {
        ReleaseControl();
    }
}
