using DG.Tweening;
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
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
    [SerializeField] private GameObject mobilePauseButtonRoot;
    [SerializeField] AudioClip countdownBeep;
    [SerializeField] private AudioClip starCollectSFX;
    [SerializeField] private AudioClip lvlCompleted;
    EventBinding<OnLevelCompletedEvent> levelResultBinding;
    EventBinding<OnPlayerDeathEvent> playerDeathBinding;
    private EventBinding<OnRoadEnvironmentChanged> envBinding;
    private EventBinding<OnPauseEvent> pauseEventBinding;
    private bool isContinuing;
    private bool hasRunEnded;

    private void OnEnable() { InitializeEvents(); }
    private void OnPauseEventTriggered(OnPauseEvent e)
    {
        if (e.isPaused)
        {
            if (pausePanel == null) return;
            pausePanel.SetActive(true);
            Button button = pausePanel.GetComponentInChildren<Button>();
            if (button != null)
            {
                button.Select();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(button.gameObject);
            }
        }
        else if (pausePanel != null) pausePanel.SetActive(false);
    }
    private void Start()
    {
        if (loseScreen != null) loseScreen.SetActive(false);
        if (indicator != null) indicator.SetActive(false);
        if (completionTime != null) completionTime.gameObject.SetActive(false);
        isContinuing = false;
        hasRunEnded = false;
        if (mobilePauseButtonRoot != null) mobilePauseButtonRoot.SetActive(true);
        if (winBtnContinue != null)
        {
            winBtnContinue.onClick.RemoveListener(ContinueAfterWin);
            winBtnContinue.onClick.AddListener(ContinueAfterWin);
        }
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
        if (isContinuing) return;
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
        if (loseRestartBtn != null)
        {
            loseRestartBtn.Select();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(loseRestartBtn.gameObject);
        }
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
        SceneManager.LoadScene("SampleScene");
        if (GameManager.Instance != null) GameManager.Instance.ChangeState(GameState.Playing);
    }
    IEnumerator WinSequence(int starsEarned, float completionTimeValue)
    {
        foreach (var star in stars) if (star != null) star.gameObject.SetActive(false);
        if (winBtnContinue != null) winBtnContinue.gameObject.SetActive(false);
        if (winRestartBtn != null) winRestartBtn.gameObject.SetActive(false);
        if (WinImage != null)
        {
            WinImage.sprite = ProgressionManager.Instance.CurrentLevel.winLevelImage;
            WinImage.gameObject.SetActive(true);
            WinImage.color = new Color(1, 1, 1, 0);
            yield return WinImage.DOFade(1, 0.5f).WaitForCompletion();
        }
        yield return new WaitForSeconds(0.5f);
        for (int i = 0; i < starsEarned && i < stars.Length; i++)
        {
            var star = stars[i]; if (star == null) continue;
            star.gameObject.SetActive(true); star.transform.localScale = Vector3.zero; star.color = new Color(1, 1, 1, 0);
        }
        for (int i = 0; i < starsEarned && i < stars.Length; i++)
        {
            var star = stars[i]; if (star == null) continue;
            star.DOFade(1, 0.5f).WaitForCompletion();
            DG.Tweening.Sequence seq = DOTween.Sequence();
            seq.Append(star.transform.DOScale(1.3f, 0.2f).SetEase(Ease.OutBack));
            seq.Append(star.transform.DOScale(1.4f, 0.1f));
            seq.Join(star.transform.DOScaleY(0.8f, 0.1f).SetLoops(2, LoopType.Yoyo));
            yield return seq.WaitForCompletion();
            if (AudioManager.Instance != null && starCollectSFX != null) AudioManager.Instance.PlaySFX(starCollectSFX);
            yield return new WaitForSeconds(0.5f);
        }
        if (AudioManager.Instance != null && lvlCompleted != null) AudioManager.Instance.PlaySFX(lvlCompleted);
        if (completionTime != null)
        {
            completionTime.gameObject.SetActive(true);
            TimeSpan time = TimeSpan.FromSeconds(completionTimeValue);
            completionTime.text += $"{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds / 10:00}";
        }
        yield return new WaitForSeconds(.2f);
        if (winBtnContinue != null)
        {
            winBtnContinue.gameObject.SetActive(true); winBtnContinue.Select();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(winBtnContinue.gameObject);
        }
        if (indicator != null) indicator.SetActive(true);
        yield return new WaitForSeconds(.5f);
        if (winRestartBtn != null) winRestartBtn.gameObject.SetActive(true);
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
        hasRunEnded = true;
        if (mobilePauseButtonRoot != null) mobilePauseButtonRoot.SetActive(false);
        StartCoroutine(WinSequence(e.stars, e.completionTime));
    }
    void OnPlayerDeath(OnPlayerDeathEvent e)
    {
        hasRunEnded = true;
        if (mobilePauseButtonRoot != null) mobilePauseButtonRoot.SetActive(false);
        StartCoroutine(LoseSequence());
    }
    private void OnDisable()
    {
        EventBus<OnLevelCompletedEvent>.Deregister(levelResultBinding);
        EventBus<OnRoadEnvironmentChanged>.Deregister(envBinding);
        EventBus<OnPlayerDeathEvent>.Deregister(playerDeathBinding);
        EventBus<OnPauseEvent>.Deregister(pauseEventBinding);
        if (winBtnContinue != null) winBtnContinue.onClick.RemoveListener(ContinueAfterWin);
    }
}
