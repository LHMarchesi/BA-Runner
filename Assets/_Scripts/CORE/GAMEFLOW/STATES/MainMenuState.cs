using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuState : IState
{
    private readonly GameManager gm;
    private const string MainMenuSceneName = "Menu";

    public MainMenuState(GameManager gm)
    {
        this.gm = gm;
    }

    public void Awake()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // LevelSelector also uses GameState.MainMenu, but must not trigger the
        // actual Menu's splash/video sequence.
        if (!string.Equals(scene.name, MainMenuSceneName, System.StringComparison.Ordinal))
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;

        if (AudioManager.Instance != null)
            AudioManager.Instance.PlayMusic(AudioManager.Instance.menuMusicClip);

        EventBus<OnEnterMenuEvent>.Raise(new OnEnterMenuEvent());
    }

    public void Execute() { }

    public void Sleep()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }
}
