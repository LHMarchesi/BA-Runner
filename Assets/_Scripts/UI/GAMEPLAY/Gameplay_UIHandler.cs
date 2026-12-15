using DG.Tweening;
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class Gameplay_UIHandler : MonoBehaviour
{
    [SerializeField] GameObject loseScreen;
    [SerializeField] GameObject indicator;
    [SerializeField] Button winBtnContinue;
    [SerializeField] Button winRestartBtn;
    [SerializeField] Button loseRestartBtn;
    [SerializeField] MeshRenderer BackgroundImage;
    [SerializeField] Image despedidoImage;
    [SerializeField] GameObject pausePanel;
    [SerializeField] Image countDown;
    [SerializeField] Image WinImage;
    [SerializeField] Image[] stars;
    [SerializeField] TextMeshProUGUI countDownText;
    [SerializeField] TextMeshProUGUI completionTime;
    [SerializeField] SceneTransition transitionToCinematics;
    [Header("Mobile Controls")]
    [Tooltip("Root container for the large touch hitboxes. If left empty, the handler looks for a GameObject named 'MobileControls'.")]
    [SerializeField] private GameObject mobileControlsRoot;
    [SerializeField] private GameObject mobilePauseButtonRoot;

    private WorldSpeed[] worldSpeedSystems;
    [SerializeField] AudioClip countdownBeep;
    [SerializeField] private AudioClip starCollectSFX;
    [SerializeField] private AudioClip lvlCompleted;
    EventBinding<OnLevelCompletedEvent> levelResultBinding;
    EventBinding<OnPlayerDeathEvent> playerDeathBinding;
    private EventBinding<OnRoadEnvironmentChanged> envBinding;
    private EventBinding<OnPauseEvent> pauseEventBinding;
    private bool isContinuing;
    private bool hasRunEnded;
    private bool restartRequested;
    private Coroutine loseSequenceCoroutine;

    private void Awake()
    {
        ResolveMobileControlsRoot();
    }

    private void ResolveMobileControlsRoot()
    {
        if (mobileControlsRoot != null)
            return;

        // The current SampleScene has a full-screen RectTransform named MobileControls.
        // Disabling this parent disables all three oversized transparent touch hitboxes.
        GameObject found = GameObject.Find("MobileControls");
        if (found != null)
        {
            mobileControlsRoot = found;
            Debug.Log("[Gameplay UI] MobileControls root found automatically.", this);
        }
        else
        {
            Debug.LogWarning(
                "[Gameplay UI] MobileControls root was not assigned and no active GameObject named 'MobileControls' was found. " +
                "Assign the root in the Inspector so touch hitboxes cannot block the result UI.",
                this);
        }
    }

    private void SetMobileGameplayControlsActive(bool active)
    {
        if (mobileControlsRoot == null)
            ResolveMobileControlsRoot();

        if (mobileControlsRoot != null && mobileControlsRoot.activeSelf != active)
            mobileControlsRoot.SetActive(active);

        if (mobilePauseButtonRoot != null && mobilePauseButtonRoot.activeSelf != active)
            mobilePauseButtonRoot.SetActive(active);
    }

    private void CacheWorldSpeedSystems()
    {
        if (worldSpeedSystems == null || worldSpeedSystems.Length == 0)
            worldSpeedSystems = FindObjectsOfType<WorldSpeed>(true);
    }

    private void FreezeGameplayWorld()
    {
        CacheWorldSpeedSystems();

        if (worldSpeedSystems != null)
        {
            for (int i = 0; i < worldSpeedSystems.Length; i++)
            {
                if (worldSpeedSystems[i] != null)
                    worldSpeedSystems[i].SetFrozen(true);
            }
        }

        // Stops scaled-time movement and generation in the road, obstacles,
        // and the scrolling background materials. The win UI uses unscaled time.
        Time.timeScale = 0f;
        Debug.Log("[Gameplay UI] Gameplay world frozen after level completion.", this);
    }

    private void RestoreGameplayWorldClock()
    {
        Time.timeScale = 1f;
        CacheWorldSpeedSystems();

        if (worldSpeedSystems != null)
        {
            for (int i = 0; i < worldSpeedSystems.Length; i++)
            {
                if (worldSpeedSystems[i] != null)
                    worldSpeedSystems[i].SetFrozen(false);
            }
        }
    }

    private void OnEnable()
    {
        InitializeEvents();

        // Bind result buttons here so they also work after component re-enabling.
        // Touch UI uses visible buttons and does not depend on EventSystem selection.
        BindButton(winBtnContinue, ContinueAfterWin);
        BindButton(winRestartBtn, RestartStoryLevel);
        BindButton(loseRestartBtn, RestartStoryLevel);
    }

    private void OnPauseEventTriggered(OnPauseEvent e)
    {
        if (pausePanel != null)
            pausePanel.SetActive(e.isPaused);
    }
    private void Start()
    {
        // SceneTransition restores the clock before loading a gameplay scene.
        // Keep this reset as a safety net for direct scene launches in the Editor.
        RestoreGameplayWorldClock();

        if (loseScreen != null) loseScreen.SetActive(false);
        if (indicator != null) indicator.SetActive(false);
        if (completionTime != null) completionTime.gameObject.SetActive(false);
        isContinuing = false;
        hasRunEnded = false;
        restartRequested = false;
        loseSequenceCoroutine = null;
        SetMobileGameplayControlsActive(true);
    }
    public void PauseGame()
    {
        if (!hasRunEnded && GameManager.Instance != null) GameManager.Instance.PauseGame();
    }
    public void ResumeGame()
    {
        if (GameManager.Instance != null) GameManager.Instance.ResumeGame();
    }
    public void ContinueAfterWin()
    {
        if (isContinuing || restartRequested) return;
        isContinuing = true;
        if (winBtnContinue != null) winBtnContinue.interactable = false;
        if (GameManager.Instance == null)
        {
            Debug.LogError("[Gameplay UI] GameManager.Instance es null.");
            isContinuing = false;
            return;
        }
        if (transitionToCinematics == null)
        {
            Debug.LogError("[Gameplay UI] transitionToCinematics no está asignado.");
            isContinuing = false;
            if (winBtnContinue != null)
                winBtnContinue.interactable = true;
            return;
        }
        GameManager.Instance.IsOutro = true;
        Debug.Log($"[Gameplay UI] Continue Win | Level: {ProgressionManager.Instance?.CurrentLevel?.name ?? "NULL"} | IsOutro: {GameManager.Instance.IsOutro}");
        transitionToCinematics.StartTransition(SceneTransition.transitionTo.Cinematics);
    }
    IEnumerator LoseSequence()
    {
        if (loseScreen != null) loseScreen.SetActive(true);
        if (despedidoImage != null)
        {
            despedidoImage.gameObject.SetActive(true);
            despedidoImage.color = new Color(1, 1, 1, 0);
            yield return despedidoImage.DOFade(1, 0.5f).WaitForCompletion();
        }
        yield return new WaitForSeconds(3f);
        if (countDown != null) countDown.gameObject.SetActive(true);
        if (countDownText != null) countDownText.gameObject.SetActive(true);
        if (countDown != null) countDown.color = new Color(1, 1, 1, 0);
        if (countDownText != null) countDownText.alpha = 0;
        if (countDown != null) yield return countDown.DOFade(1, 0.5f).WaitForCompletion();
        if (countDownText != null) yield return countDownText.DOFade(1, 0.5f).WaitForCompletion();
        for (int i = 10; i >= 0; i--)
        {
            if (countDownText != null)
            {
                countDownText.text = "CONTINUE " + i.ToString() + "?";
                countDownText.transform.localScale = Vector3.one * 1.5f;
                countDownText.transform.DOScale(1f, 0.2f);
            }
            if (AudioManager.Instance != null && countdownBeep != null) AudioManager.Instance.PlaySFX(countdownBeep);
            yield return new WaitForSeconds(1f);
        }
        loseSequenceCoroutine = null;
        RestartStoryLevel();
    }

    /// <summary>
    /// Restarts the current story level through SceneTransition. The state changes
    /// before SampleScene loads, allowing GameplayState to receive sceneLoaded and
    /// raise OnLevelStartEvent for LevelManager, SpawnManager and WorldSpeed.
    /// </summary>
    private void RestartStoryLevel()
    {
        if (restartRequested || isContinuing)
            return;

        if (GameManager.Instance == null)
        {
            Debug.LogError("[Gameplay UI] GameManager.Instance is null. Cannot restart Story Mode.", this);
            return;
        }

        if (transitionToCinematics == null)
        {
            Debug.LogError("[Gameplay UI] SceneTransition is not assigned. Cannot safely restart Story Mode.", this);
            return;
        }

        restartRequested = true;
        isContinuing = true;

        if (loseSequenceCoroutine != null)
        {
            StopCoroutine(loseSequenceCoroutine);
            loseSequenceCoroutine = null;
        }

        GameManager.Instance.IsOutro = false;

        // The old Lose Retry UnityEvent hid this panel independently. Keep that
        // behavior here so the button has a single, deterministic code path.
        if (loseScreen != null)
            loseScreen.SetActive(false);

        SetButtonInteractable(winBtnContinue, false);
        SetButtonInteractable(winRestartBtn, false);
        SetButtonInteractable(loseRestartBtn, false);

        transitionToCinematics.StartTransition(SceneTransition.transitionTo.Gameplay);
    }

    private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static void UnbindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
            button.onClick.RemoveListener(action);
    }

    private static void SetButtonInteractable(Button button, bool interactable)
    {
        if (button != null)
            button.interactable = interactable;
    }

    private IEnumerator WinSequence(int starsEarned, float completionTimeValue)
    {
        if (stars != null)
        {
            foreach (Image star in stars)
            {
                if (star != null)
                    star.gameObject.SetActive(false);
            }
        }

        if (winBtnContinue != null)
            winBtnContinue.gameObject.SetActive(false);

        if (winRestartBtn != null)
            winRestartBtn.gameObject.SetActive(false);

        if (WinImage != null)
        {
            if (ProgressionManager.Instance != null &&
                ProgressionManager.Instance.CurrentLevel != null)
            {
                WinImage.sprite = ProgressionManager.Instance.CurrentLevel.winLevelImage;
            }

            WinImage.gameObject.SetActive(true);
            WinImage.color = new Color(1f, 1f, 1f, 0f);
            yield return WinImage.DOFade(1f, 0.5f)
                .SetUpdate(true)
                .WaitForCompletion();
        }

        yield return new WaitForSecondsRealtime(0.5f);

        int starCount = stars != null
            ? Mathf.Clamp(starsEarned, 0, stars.Length)
            : 0;

        for (int i = 0; i < starCount; i++)
        {
            Image star = stars[i];
            if (star == null)
                continue;

            star.gameObject.SetActive(true);
            star.transform.localScale = Vector3.zero;
            star.color = new Color(1f, 1f, 1f, 0f);
        }

        for (int i = 0; i < starCount; i++)
        {
            Image star = stars[i];
            if (star == null)
                continue;

            Sequence sequence = DOTween.Sequence().SetUpdate(true);
            sequence.Join(star.DOFade(1f, 0.5f));
            sequence.Append(star.transform.DOScale(1.3f, 0.2f).SetEase(Ease.OutBack));
            sequence.Append(star.transform.DOScale(1.4f, 0.1f));
            sequence.Join(
                star.transform.DOScaleY(0.8f, 0.1f)
                    .SetLoops(2, LoopType.Yoyo));

            yield return sequence.WaitForCompletion();

            if (AudioManager.Instance != null && starCollectSFX != null)
                AudioManager.Instance.PlaySFX(starCollectSFX);

            yield return new WaitForSecondsRealtime(0.5f);
        }

        if (AudioManager.Instance != null && lvlCompleted != null)
            AudioManager.Instance.PlaySFX(lvlCompleted);

        if (completionTime != null)
        {
            completionTime.gameObject.SetActive(true);
            TimeSpan time = TimeSpan.FromSeconds(completionTimeValue);
            completionTime.text =
                $"{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds / 10:00}";
        }

        yield return new WaitForSecondsRealtime(0.2f);

        if (winBtnContinue != null)
            winBtnContinue.gameObject.SetActive(true);

        if (indicator != null)
            indicator.SetActive(true);

        yield return new WaitForSecondsRealtime(0.5f);

        if (winRestartBtn != null)
            winRestartBtn.gameObject.SetActive(true);
    }

    void InitializeEvents()
    {
        levelResultBinding = new EventBinding<OnLevelCompletedEvent>(OnLevelResult);
        EventBus<OnLevelCompletedEvent>.Register(levelResultBinding);
        playerDeathBinding = new EventBinding<OnPlayerDeathEvent>(OnPlayerDeath);
        EventBus<OnPlayerDeathEvent>.Register(playerDeathBinding);
        pauseEventBinding = new EventBinding<OnPauseEvent>(OnPauseEventTriggered);
        EventBus<OnPauseEvent>.Register(pauseEventBinding);
    }
    void OnLevelResult(OnLevelCompletedEvent e)
    {
        if (hasRunEnded)
            return;

        hasRunEnded = true;
        SetMobileGameplayControlsActive(false);
        FreezeGameplayWorld();
        StartCoroutine(WinSequence(e.stars, e.completionTime));
    }

    void OnPlayerDeath(OnPlayerDeathEvent e)
    {
        hasRunEnded = true;
        SetMobileGameplayControlsActive(false);

        if (loseSequenceCoroutine == null)
            loseSequenceCoroutine = StartCoroutine(LoseSequence());
    }
    private void OnDisable()
    {
        if (loseSequenceCoroutine != null)
        {
            StopCoroutine(loseSequenceCoroutine);
            loseSequenceCoroutine = null;
        }

        EventBus<OnLevelCompletedEvent>.Deregister(levelResultBinding);
        EventBus<OnRoadEnvironmentChanged>.Deregister(envBinding);
        EventBus<OnPlayerDeathEvent>.Deregister(playerDeathBinding);
        EventBus<OnPauseEvent>.Deregister(pauseEventBinding);

        UnbindButton(winBtnContinue, ContinueAfterWin);
        UnbindButton(winRestartBtn, RestartStoryLevel);
        UnbindButton(loseRestartBtn, RestartStoryLevel);
    }
}
