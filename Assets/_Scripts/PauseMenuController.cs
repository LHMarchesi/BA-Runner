using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Central pause menu controller.
/// Place this component on an always-active object, never on a panel that is hidden.
/// </summary>
[DisallowMultipleComponent]
public sealed class PauseMenuController : MonoBehaviour
{
    [Header("Panels — assign the visible ROOT objects")]
    [SerializeField] private GameObject pausePanelRoot;
    [Tooltip("Assign the always-toggleable Settings Canvas/root (e.g. SettingCanvas), not an inactive child below it.")]
    [SerializeField] private GameObject settingsPanelRoot;
    [SerializeField] private GameObject exitConfirmationPanelRoot;

    [Header("Pause Menu Buttons")]
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button exitButton;

    [Header("Settings / Exit Buttons")]
    [SerializeField] private Button settingsBackButton;
    [SerializeField] private Button confirmExitButton;
    [SerializeField] private Button cancelExitButton;

    [Header("Input")]
    [SerializeField] private bool allowEscapeKey = true;

    private EventBinding<OnPauseEvent> pauseEventBinding;
    private bool isHandlingPauseEvent;

    private void OnEnable()
    {
        pauseEventBinding = new EventBinding<OnPauseEvent>(HandlePauseEvent);
        EventBus<OnPauseEvent>.Register(pauseEventBinding);

        BindButton(resumeButton, Resume);
        BindButton(retryButton, Retry);
        BindButton(settingsButton, OpenSettings);
        BindButton(exitButton, RequestExit);
        BindButton(settingsBackButton, ReturnToPause);
        BindButton(confirmExitButton, ConfirmExit);
        BindButton(cancelExitButton, CancelExit);

        SyncWithCurrentState();
    }

    private void OnDisable()
    {
        if (pauseEventBinding != null)
        {
            EventBus<OnPauseEvent>.Deregister(pauseEventBinding);
            pauseEventBinding = null;
        }

        UnbindButton(resumeButton, Resume);
        UnbindButton(retryButton, Retry);
        UnbindButton(settingsButton, OpenSettings);
        UnbindButton(exitButton, RequestExit);
        UnbindButton(settingsBackButton, ReturnToPause);
        UnbindButton(confirmExitButton, ConfirmExit);
        UnbindButton(cancelExitButton, CancelExit);
    }

    private void Update()
    {
        if (!allowEscapeKey || Keyboard.current == null || GameManager.Instance == null)
            return;

        if (!Keyboard.current.escapeKey.wasPressedThisFrame)
            return;

        if (GameManager.Instance.CurrentState != GameState.Pause)
        {
            GameManager.Instance.PauseGame();
            return;
        }

        // Escape from a subpanel returns to the pause menu first.
        if (IsActive(settingsPanelRoot))
        {
            ReturnToPause();
            return;
        }

        if (IsActive(exitConfirmationPanelRoot))
        {
            CancelExit();
            return;
        }

        Resume();
    }

    private void HandlePauseEvent(OnPauseEvent pauseEvent)
    {
        if (isHandlingPauseEvent)
            return;

        isHandlingPauseEvent = true;

        if (pauseEvent.isPaused)
        {
            SetActive(settingsPanelRoot, false);
            SetActive(exitConfirmationPanelRoot, false);
            SetPauseMenuButtonsInteractable(true);
            RefreshRetryButtonVisibility();
            SetActive(pausePanelRoot, true);
            SelectFirstInteractable(pausePanelRoot);
        }
        else
        {
            SetActive(exitConfirmationPanelRoot, false);
            SetActive(settingsPanelRoot, false);
            SetActive(pausePanelRoot, false);
            SetActive(retryButton != null ? retryButton.gameObject : null, true);
            SetPauseMenuButtonsInteractable(true);
        }

        isHandlingPauseEvent = false;
    }

    private void SyncWithCurrentState()
    {
        bool isPaused = GameManager.Instance != null &&
                        GameManager.Instance.CurrentState == GameState.Pause;

        SetActive(settingsPanelRoot, false);
        SetActive(exitConfirmationPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        if (isPaused)
            RefreshRetryButtonVisibility();
        else
            SetActive(retryButton != null ? retryButton.gameObject : null, true);
        SetActive(pausePanelRoot, isPaused);

        if (isPaused)
            SelectFirstInteractable(pausePanelRoot);
    }

    private void Resume()
    {
        if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Pause)
            return;

        GameManager.Instance.ResumeGame();
    }

    private void Retry()
    {
        if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Pause)
            return;

        if (GameManager.Instance.StateBeforePause == GameState.Cinematic)
            return;

        GameManager.Instance.RestartCurrentSession();
    }

    private void RefreshRetryButtonVisibility()
    {
        bool isCinematicPause =
            GameManager.Instance != null &&
            GameManager.Instance.StateBeforePause == GameState.Cinematic;

        SetActive(
            retryButton != null ? retryButton.gameObject : null,
            !isCinematicPause
        );
    }

    private void OpenSettings()
    {
        if (settingsPanelRoot == null)
        {
            Debug.LogWarning("[PauseMenuController] Settings Panel Root is not assigned. Assign the Settings Canvas/root, not an inactive child.", this);
            return;
        }

        SetActive(exitConfirmationPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        SetActive(pausePanelRoot, false);
        SetActive(settingsPanelRoot, true);
        SelectFirstInteractable(settingsPanelRoot);
    }

    private void ReturnToPause()
    {
        SetActive(settingsPanelRoot, false);
        SetActive(exitConfirmationPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        SetActive(pausePanelRoot, true);
        SelectFirstInteractable(pausePanelRoot);
    }

    private void RequestExit()
    {
        if (exitConfirmationPanelRoot == null)
        {
            Debug.LogWarning("[PauseMenuController] Exit Confirmation Panel Root is not assigned. Returning directly to MainMenu.", this);
            ConfirmExit();
            return;
        }

        SetActive(settingsPanelRoot, false);

        // If ConfirmationRoot is nested inside PauseRoot, PauseRoot must remain active
        // or Unity will hide the confirmation panel along with its parent.
        bool confirmationIsChildOfPauseRoot = pausePanelRoot != null &&
            exitConfirmationPanelRoot.transform.IsChildOf(pausePanelRoot.transform);

        if (confirmationIsChildOfPauseRoot)
        {
            SetActive(pausePanelRoot, true);
            SetPauseMenuButtonsInteractable(false);
        }
        else
        {
            SetActive(pausePanelRoot, false);
            SetPauseMenuButtonsInteractable(true);
        }

        SetActive(exitConfirmationPanelRoot, true);
        SelectFirstInteractable(exitConfirmationPanelRoot);
    }

    private void CancelExit()
    {
        SetActive(exitConfirmationPanelRoot, false);
        SetActive(settingsPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        SetActive(pausePanelRoot, true);
        SelectFirstInteractable(pausePanelRoot);
    }

    private void ConfirmExit()
    {
        if (GameManager.Instance == null)
        {
            Debug.LogError("[PauseMenuController] GameManager.Instance is null; cannot return to MainMenu.", this);
            return;
        }

        if (GameManager.Instance.StateBeforePause == GameState.Cinematic)
        {
            DialogueManager dialogueManager = FindObjectOfType<DialogueManager>();
            if (dialogueManager != null)
                dialogueManager.SaveCurrentStoryCheckpoint();
        }

        GameManager.Instance.ExitToMainMenu();
    }

    private void SetPauseMenuButtonsInteractable(bool interactable)
    {
        SetInteractable(resumeButton, interactable);
        SetInteractable(retryButton, interactable);
        SetInteractable(settingsButton, interactable);
        SetInteractable(exitButton, interactable);
    }

    private static void SetInteractable(Selectable selectable, bool interactable)
    {
        if (selectable != null)
            selectable.interactable = interactable;
    }

    private static bool IsActive(GameObject target)
    {
        return target != null && target.activeInHierarchy;
    }

    private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;

        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static void UnbindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
            button.onClick.RemoveListener(action);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }

    private static void SelectFirstInteractable(GameObject root)
    {
        if (root == null || !root.activeInHierarchy || EventSystem.current == null)
            return;

        Button[] buttons = root.GetComponentsInChildren<Button>(false);
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null || !button.isActiveAndEnabled || !button.interactable)
                continue;

            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(button.gameObject);
            button.Select();
            return;
        }
    }
}
