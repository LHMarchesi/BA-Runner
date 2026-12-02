using UnityEngine;
using UnityEngine.SceneManagement;

public class SurvivalState : IState
{
    private GameManager gm;
    public SurvivalState(GameManager gm) { this.gm = gm; }
    public void Awake()
    {
        // Resume the existing Survival session without waiting for sceneLoaded.
        if (gm.IsPausing) { gm.IsPausing = false; return; }
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Debug.Log("[SurvivalState] Esperando Survival Scene...");
    }
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Debug.Log($"[SurvivalState] Scene Loaded: {scene.name}");
        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayMusic(AudioManager.Instance.survivalSong);
    }
    public void Execute() { }
    public void Sleep()
    {
        // Pausing is not leaving Survival.
        if (gm.IsPausing) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Debug.Log("[SurvivalState] Exit Survival.");
    }
}
