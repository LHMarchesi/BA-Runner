using UnityEngine;

/// <summary>
/// Legacy compatibility component. BA RUNNER Mobile v1 uses MobileGameplayButton
/// to call PlayerController directly; keyboard movement is intentionally disabled.
/// Kept with the same class and serialized field names so existing scenes/prefabs
/// do not acquire Missing Script components.
/// </summary>
[DisallowMultipleComponent]
public class SurvivalKeyboardInput : MonoBehaviour
{
    public enum KeyboardLayout
    {
        WASD,
        Arrows
    }

    [SerializeField] private KeyboardLayout layout;
    [SerializeField] private PlayerController player;

    private void Awake()
    {
        enabled = false;
    }
}
