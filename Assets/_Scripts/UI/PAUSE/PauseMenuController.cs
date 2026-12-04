using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Touch-first pause menu controller for BA RUNNER Mobile.
/// Place this component on an always-active object, never on a panel that is hidden.
/// All navigation is performed through visible UGUI Buttons.
/// </summary>
[DisallowMultipleComponent]
public sealed class PauseMenuController : MonoBehaviour
{
    [Header("Panels — assign visible ROOT objects")]
    [SerializeField] private GameObject pausePanelRoot;
    [Tooltip("Assign the Settings root. It may be outside or nested inside Pause Panel.")]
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

    [Header("Scene Navigation")]
    [SerializeField] private SceneTransition mainMenuTransition;
    [SerializeField] private string mainMenuSceneName = "Menu";

    private EventBinding<OnPauseEvent> pauseEventBinding;
    private bool isHandlingPauseEvent;
    private bool isLeavingPause;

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

    private void HandlePauseEvent(OnPauseEvent pauseEvent)
    {
        if (isHandlingPauseEvent)
            return;

        isHandlingPauseEvent = true;
        isLeavingPause = false;

        if (pauseEvent.isPaused)
        {
            SetActive(settingsPanelRoot, false);
            SetActive(exitConfirmationPanelRoot, false);
            SetPauseMenuButtonsInteractable(true);
            RefreshRetryButtonVisibility();
            SetActive(pausePanelRoot, true);
        }
        else
        {
            SetActive(exitConfirmationPanelRoot, false);
            SetActive(settingsPanelRoot, false);
            SetActive(pausePanelRoot, false);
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
        else if (retryButton != null)
            retryButton.gameObject.SetActive(true);

        SetActive(pausePanelRoot, isPaused);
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
        bool isCinematicPause = GameManager.Instance != null &&
                                GameManager.Instance.StateBeforePause == GameState.Cinematic;

        if (retryButton != null)
            retryButton.gameObject.SetActive(!isCinematicPause);
    }

    private void OpenSettings()
    {
        if (settingsPanelRoot == null)
        {
            Debug.LogWarning("[PauseMenuController] Settings Panel Root is not assigned.", this);
            return;
        }

        SetActive(exitConfirmationPanelRoot, false);

        bool settingsIsNested = IsChildOf(settingsPanelRoot, pausePanelRoot);
        if (settingsIsNested)
        {
            SetActive(pausePanelRoot, true);
            SetPauseMenuButtonsInteractable(false);
        }
        else
        {
            SetPauseMenuButtonsInteractable(true);
            SetActive(pausePanelRoot, false);
        }

        SetActive(settingsPanelRoot, true);
    }

    private void ReturnToPause()
    {
        SetActive(settingsPanelRoot, false);
        SetActive(exitConfirmationPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        SetActive(pausePanelRoot, true);
    }

    private void RequestExit()
    {
        if (exitConfirmationPanelRoot == null)
        {
            ConfirmExit();
            return;
        }

        SetActive(settingsPanelRoot, false);

        bool confirmationIsNested = IsChildOf(exitConfirmationPanelRoot, pausePanelRoot);
        if (confirmationIsNested)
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
    }

    private void CancelExit()
    {
        SetActive(exitConfirmationPanelRoot, false);
        SetActive(settingsPanelRoot, false);
        SetPauseMenuButtonsInteractable(true);
        SetActive(pausePanelRoot, true);
    }

    private void ConfirmExit()
    {
        if (isLeavingPause)
            return;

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

        isLeavingPause = true;
        SetPauseMenuButtonsInteractable(false);
        SetActive(settingsPanelRoot, false);
        SetActive(exitConfirmationPanelRoot, false);

        SceneTransition transition = mainMenuTransition != null
            ? mainMenuTransition
            : FindObjectOfType<SceneTransition>();

        if (transition != null)
        {
            transition.StartTransition(SceneTransition.transitionTo.MainMenu);
            return;
        }

        Debug.LogWarning("[PauseMenuController] SceneTransition not found. Loading Main Menu without fade.", this);
        GameManager.Instance.ExitToMainMenu();
        if (!string.IsNullOrWhiteSpace(mainMenuSceneName))
            SceneManager.LoadScene(mainMenuSceneName);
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

    private static bool IsChildOf(GameObject candidate, GameObject parent)
    {
        return candidate != null && parent != null &&
               candidate.transform.IsChildOf(parent.transform);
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
}
