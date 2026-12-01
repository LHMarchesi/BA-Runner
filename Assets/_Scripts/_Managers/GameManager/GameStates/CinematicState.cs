using UnityEngine;
using UnityEngine.SceneManagement;

public class CinematicState : IState
{
    private readonly GameManager gm;

    public CinematicState(GameManager gm)
    {
        this.gm = gm;
    }

    public void Awake()
    {
        // Returning from Pause must preserve the currently running cinematic.
        // Do not subscribe again or reinitialize scene/dialogue flow.
        if (gm.IsPausing)
        {
            gm.IsPausing = false;
            return;
        }

        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Debug.Log($"[CinematicState] Loaded: {scene.name}");
    }

    public void Execute()
    {
    }

    public void Sleep()
    {
        // Keep the current cinematic state intact while entering Pause.
        if (gm.IsPausing)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
    }
}
