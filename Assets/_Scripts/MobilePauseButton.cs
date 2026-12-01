using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Attach to a UI Button or raycastable UI object. Calls the centralized GameManager pause flow.</summary>
[DisallowMultipleComponent]
public sealed class MobilePauseButton : MonoBehaviour, IPointerClickHandler
{
    public void OnPointerClick(PointerEventData eventData)
    {
        if (GameManager.Instance != null)
            GameManager.Instance.PauseGame();
    }
}
