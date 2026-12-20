using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Optional desktop controls for Solo Survival testing.
/// W / Up = upper lane; S / Down = lower lane.
/// D / Right = hold the normal Forward input; A / Left = release Forward.
/// Touch controls continue to use MobileGameplayButton unchanged.
/// </summary>
[DisallowMultipleComponent]
public class SurvivalKeyboardInput : MonoBehaviour
{
    // Retained for serialized-scene compatibility with the previous stub.
    public enum KeyboardLayout
    {
        WASD,
        Arrows
    }

    [SerializeField] private KeyboardLayout layout;
    [SerializeField] private PlayerController player;

    public void Initialize(PlayerController target)
    {
        player = target != null ? target : GetComponent<PlayerController>();
        enabled = player != null;
    }

    private void Awake()
    {
        if (player == null)
            player = GetComponent<PlayerController>();

        // Do not activate this legacy component in Story/other modes merely
        // because it may already exist on a serialized player prefab.
        enabled = false;
    }

    private void Update()
    {
        if (player == null || Keyboard.current == null)
            return;

        Keyboard keyboard = Keyboard.current;

        bool releaseForward = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
        bool forwardHeld = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) && !releaseForward;
        player.SetKeyboardForwardInput(forwardHeld);

        bool moveUp = keyboard.wKey.wasPressedThisFrame || keyboard.upArrowKey.wasPressedThisFrame;
        bool moveDown = keyboard.sKey.wasPressedThisFrame || keyboard.downArrowKey.wasPressedThisFrame;

        if (moveUp && !moveDown)
            player.TryChangeLane(1);
        else if (moveDown && !moveUp)
            player.TryChangeLane(-1);
    }

    private void OnDisable()
    {
        if (player != null)
            player.SetKeyboardForwardInput(false);
    }
}
