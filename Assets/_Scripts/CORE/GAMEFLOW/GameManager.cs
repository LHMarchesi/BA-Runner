using UnityEngine;
using UnityEngine.SceneManagement;

public enum GameState
{
    MainMenu,
    Cinematic,
    Playing,
    Win,
    Lose,
    Credits,
    Survival,
    Pause
}

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    private StateMachine<GameState> stateMachine = new();

    public bool IsOutro { get; set; }
    public bool IsPausing { get; set; }
    public GameState CurrentState { get; private set; }
    public GameState StateBeforePause => hasStateBeforePause ? stateBeforePause : CurrentState;

    // Set by a mode exit and consumed by MainMenu_UiHandler after Menu loads.
    // It skips the initial Press Any Key splash and opens the mode-selection screen.
    private bool openModeSelectionOnNextMenuLoad;

    public void RequestModeSelectionOnNextMenuLoad()
    {
        openModeSelectionOnNextMenuLoad = true;
    }

    public bool ConsumeModeSelectionOnNextMenuLoad()
    {
        bool requested = openModeSelectionOnNextMenuLoad;
        openModeSelectionOnNextMenuLoad = false;
        return requested;
    }

    private GameState stateBeforePause;
    private bool hasStateBeforePause;

    private EventBinding<OnLevelCompletedEvent> levelResultBinding;
    private EventBinding<OnPlayerDeathEvent> playerDeathBinding;
    private bool eventsRegistered;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        InitializeStates();
        RegisterEvents();
    }

    private void RegisterEvents()
    {
        if (eventsRegistered)
            return;

        levelResultBinding = new EventBinding<OnLevelCompletedEvent>(OnLevelCompleted);
        EventBus<OnLevelCompletedEvent>.Register(levelResultBinding);

        playerDeathBinding = new EventBinding<OnPlayerDeathEvent>(OnPlayerDeath);
        EventBus<OnPlayerDeathEvent>.Register(playerDeathBinding);

        eventsRegistered = true;
    }

    private void UnregisterEvents()
    {
        if (!eventsRegistered)
            return;

        EventBus<OnLevelCompletedEvent>.Deregister(levelResultBinding);
        EventBus<OnPlayerDeathEvent>.Deregister(playerDeathBinding);
        eventsRegistered = false;
    }

    private void OnDestroy()
    {
        if (Instance != this)
            return;

        UnregisterEvents();
        Instance = null;
    }

    private void InitializeStates()
    {
        stateMachine.AddState(new MainMenuState(this), GameState.MainMenu);
        stateMachine.AddState(new CinematicState(this), GameState.Cinematic);
        stateMachine.AddState(new GameplayState(this), GameState.Playing);
        stateMachine.AddState(new WinState(this), GameState.Win);
        stateMachine.AddState(new LoseState(this), GameState.Lose);
        stateMachine.AddState(new CreditsState(this), GameState.Credits);
        stateMachine.AddState(new SurvivalState(this), GameState.Survival);
        stateMachine.AddState(new PauseState(this), GameState.Pause);

        // Do not skip the initial state transition. The state machine must enter MainMenu once.
        ChangeState(GameState.MainMenu);
    }

    private void Update()
    {
        stateMachine.Update();
    }

    private void OnLevelCompleted(OnLevelCompletedEvent e)
    {
        bool pausedFromSurvival = CurrentState == GameState.Pause &&
                                  hasStateBeforePause &&
                                  stateBeforePause == GameState.Survival;

        if (CurrentState == GameState.Survival || pausedFromSurvival)
            return;

        ClearPauseSnapshotForTerminalTransition();
        IsOutro = true;

        // The story has left Gameplay and is now waiting to enter this level's Outro.
        // Save this transition before WinState/UI can be interrupted by an app exit.
        if (ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.SaveStoryCheckpoint(
                StoryCheckpointStage.Outro,
                string.Empty,
                0f,
                false
            );
        }

        ChangeState(GameState.Win);
    }

    private void OnPlayerDeath(OnPlayerDeathEvent e)
    {
        bool pausedFromSurvival = CurrentState == GameState.Pause &&
                                  hasStateBeforePause &&
                                  stateBeforePause == GameState.Survival;

        if (CurrentState == GameState.Survival || pausedFromSurvival)
            return;

        ClearPauseSnapshotForTerminalTransition();
        ChangeState(GameState.Lose);
    }

    private void ClearPauseSnapshotForTerminalTransition()
    {
        if (CurrentState != GameState.Pause)
            return;

        hasStateBeforePause = false;
        IsPausing = false;
    }

    /// <summary>
    /// Pauses Story Gameplay, Survival Solo, or a Cinematic without discarding its current state.
    /// </summary>
    public void PauseGame()
    {
        if (CurrentState != GameState.Playing &&
            CurrentState != GameState.Survival &&
            CurrentState != GameState.Cinematic)
        {
            return;
        }

        if (CurrentState == GameState.Pause || IsPausing)
            return;

        stateBeforePause = CurrentState;
        hasStateBeforePause = true;
        IsPausing = true;
        ChangeState(GameState.Pause);
    }

    /// <summary>
    /// Resumes the exact state that was active before opening Pause.
    /// IsPausing is always cleared after the transition, so future pause requests remain available.
    /// </summary>
    public void ResumeGame()
    {
        if (CurrentState != GameState.Pause || !hasStateBeforePause)
            return;

        GameState resumeState = stateBeforePause;
        hasStateBeforePause = false;
        IsPausing = true;

        try
        {
            ChangeState(resumeState);
        }
        finally
        {
            // GameplayState, SurvivalState and CinematicState also clear this during Awake.
            // This final reset guarantees that a later PauseGame() call is not blocked if a
            // state implementation forgets to clear the transition flag.
            IsPausing = false;
        }
    }

    /// <summary>
    /// Restarts the currently active session from its current scene.
    /// </summary>
    public void RestartCurrentSession()
    {
        if (CurrentState != GameState.Pause || !hasStateBeforePause)
            return;

        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid() ||
            string.IsNullOrEmpty(activeScene.name) ||
            activeScene.buildIndex < 0)
        {
            Debug.LogError("[GameManager] Cannot restart: active scene is invalid or is not included in Build Settings.");
            return;
        }

        GameState restartState = stateBeforePause;
        hasStateBeforePause = false;
        IsPausing = false;

        // A retry from Pause must resume Unity's clock before reloading the scene.
        Time.timeScale = 1f;

        ChangeState(restartState);
        SceneManager.LoadScene(activeScene.buildIndex);
    }

    /// <summary>
    /// Leaves the current mode and loads the Menu scene, returning directly to
    /// the mode-selection screen rather than replaying the initial splash.
    /// State changes are performed by SceneTransition immediately before loading.
    /// </summary>
    public void ExitToMainMenu()
    {
        hasStateBeforePause = false;
        IsPausing = false;
        RequestModeSelectionOnNextMenuLoad();

        SceneTransition transition =
            SceneTransition.FindForTarget(SceneTransition.transitionTo.MainMenu);

        if (transition != null)
        {
            transition.StartTransition(SceneTransition.transitionTo.MainMenu);
            return;
        }

        Debug.LogWarning(
            "[GameManager] No MainMenu SceneTransition was found. " +
            "Loading 'Menu' directly after changing state.",
            this);

        Time.timeScale = 1f;
        ChangeState(GameState.MainMenu);
        SceneManager.LoadScene("Menu");
    }

    public void ChangeState(GameState newState)
    {
        CurrentState = newState;
        stateMachine.ChangeState(newState);
    }
}
