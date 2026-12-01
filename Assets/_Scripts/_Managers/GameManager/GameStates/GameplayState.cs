using UnityEngine;
using UnityEngine.SceneManagement;

public class GameplayState : IState
{
    private GameManager gm;
    private bool gameplayInitialized;
    public GameplayState(GameManager gm) { this.gm = gm; }
    public void Awake()
    {
        // State-machine re-entry after Pause: preserve the running level.
        if (gm.IsPausing) { gm.IsPausing = false; return; }
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Level_Scriptable level = ProgressionManager.Instance.CurrentLevel;
        if (AudioManager.Instance != null && level.levelMusic != null)
            AudioManager.Instance.PlayMusic(level.levelMusic);
        gameplayInitialized = true;
        EventBus<OnLevelStartEvent>.Raise(new OnLevelStartEvent());
    }
    public void Execute()
    {
        if (gameplayInitialized) EventBus<OnLevelUpdateEvent>.Raise(new OnLevelUpdateEvent());
    }
    public void Sleep()
    {
        // Entering Pause must not tear down the active level.
        if (gm.IsPausing) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        gameplayInitialized = false;
        if (AudioManager.Instance != null) AudioManager.Instance.StopMusic();
    }
}
