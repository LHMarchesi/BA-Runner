using DG.Tweening;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using BARunner.Survival;

public class SurvivalUIManager : MonoBehaviour
{
    [Header("Background")]
    [SerializeField] private MeshRenderer backgroundImage;

    [Header("Run UI")]
    [SerializeField] private TextMeshProUGUI distanceText;
    [SerializeField] private TextMeshProUGUI scoreText;
    [SerializeField] private TextMeshProUGUI loopText;
    [SerializeField] private TextMeshProUGUI timeText;
    [SerializeField] private SceneTransition sceneTransition;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button menuButton;

    [Header("End Screen")]
    [SerializeField] private GameObject endScreen;
    [SerializeField] private InputField enterNameField;
    [SerializeField] private GameObject PausePanel;

    [Header("Mobile Controls")]
    [SerializeField] private GameObject mobilePauseButtonRoot;
    [Tooltip("Root of the large touch controls (MobileControls). Disabled after death so its full-screen button raycasts cannot cover the leaderboard.")]
    [SerializeField] private GameObject mobileGameplayControlsRoot;
    [Tooltip("Optional visual-only score HUD Canvas. Its graphics are made non-raycastable while keeping the current run stats visible above the leaderboard.")]
    [SerializeField] private GameObject scoreHudVisualRoot;
    [Tooltip("Optional CanvasGroup on Score HUD. If empty, it is added automatically at runtime so the current-run score fades in with the first defeat image.")]
    [SerializeField] private CanvasGroup scoreHudCanvasGroup;

    [Header("Party / BA Runner Result UI")]
    [Tooltip("Optional. If empty, the manager is found in the active scene.")]
    [SerializeField] private SurvivalManager survivalManager;
    [Tooltip("Create a TMP text under End Screen and assign it here to show the personal best.")]
    [SerializeField] private TextMeshProUGUI bestSurvivalScoreText;
    [Tooltip("Create a TMP text under End Screen and assign it here to show NEW RECORD! with a pulse.")]
    [SerializeField] private TextMeshProUGUI newRecordText;
    [SerializeField, Range(1.02f, 1.5f)] private float newRecordPulseScale = 1.14f;
    [SerializeField, Min(0.05f)] private float newRecordPulseDuration = 0.42f;

    private EventBinding<OnRoadEnvironmentChanged> envBinding;
    private EventBinding<OnPlayerDeathEvent> onDeathBinding;
    private EventBinding<OnRoadSectionChanged> sectionBinding;
    private EventBinding<OnLevelUpdateEvent> updateEventBinding;
    private EventBinding<OnPauseEvent> pauseEventBinding;

    private float survivalTime;
    private bool timerRunning;
    private bool hasHandledEnd;
    private bool scoreSaved;
    private float lastScore;
    private Tween newRecordPulseTween;
    private Vector3 newRecordBaseScale;
    private bool hasNewRecordBaseScale;

    [SerializeField] private Image despedidoImage;
    [SerializeField] private TextMeshProUGUI countDownText;
    [SerializeField] private Image countDown;
    [SerializeField] private AudioClip countdownBeep;
    [SerializeField] private LeaderboardUI leaderboardUI;

    [Header("Defeat Sequence - First Image")]
    [Tooltip("Root GameObject for the first defeat image. Keep it under the same Canvas/sequence container as the second image.")]
    [SerializeField] private GameObject firstDefeatImageRoot;
    [Tooltip("CanvasGroup attached to the first image root. It stays at Alpha 1 while the second image fades over it.")]
    [SerializeField] private CanvasGroup firstDefeatImageCanvasGroup;
    [SerializeField, Min(0f)] private float firstDefeatImageInitialDelay = 0.35f;
    [SerializeField, Min(0f)] private float firstDefeatImageFadeInDuration = 0.55f;
    [SerializeField, Min(0f)] private float firstDefeatImageHoldDuration = 2.0f;

    [Header("Defeat Sequence - Second Image")]
    [Tooltip("Root GameObject for the second defeat image. It is brought to the front and fades in over the first image.")]
    [SerializeField] private GameObject secondDefeatImageRoot;
    [Tooltip("CanvasGroup attached to the second image root. Its Alpha animates from 0 to 1.")]
    [SerializeField] private CanvasGroup secondDefeatImageCanvasGroup;
    [SerializeField, Min(0.01f)] private float secondDefeatImageFadeInDuration = 0.65f;
    [SerializeField, HideInInspector] private float secondDefeatImageHoldDuration = 0f; // Legacy: ranking now appears with image #2.

    [Header("Defeat Sequence Transition")]
    [SerializeField, Min(0.01f)] private float defeatLayersFadeOutDuration = 0.28f;
    [Tooltip("Optional. Assign the root of the gameplay HUD (stage, distance, time and score) to hide it after the run ends.")]
    [SerializeField] private GameObject gameplayHudRoot;

    // Legacy serialized fields are retained so existing scene data is not discarded.
    // The new two-layer sequence takes priority when First/Second Image Root are assigned.
    [SerializeField, HideInInspector] private GameObject defeatIntroRoot;
    [SerializeField, HideInInspector] private CanvasGroup defeatIntroCanvasGroup;
    [SerializeField, HideInInspector] private float defeatIntroFadeOutDuration = 0.25f;
    [SerializeField, HideInInspector] private float defeatIntroHoldDuration = 1.25f;

    [Header("Global Leaderboard Reveal")]
    [Tooltip("Assign the complete leaderboard panel root, not Content. If empty, the script resolves it from LeaderboardUI.")]
    [SerializeField] private GameObject leaderboardPanelRoot;
    [Tooltip("The leaderboard is preloaded while the first defeat image is visible. If the request is slower than this limit, the second image still appears and the list completes when the request returns.")]
    [SerializeField, Min(0f)] private float leaderboardPreloadWaitLimit = 5f;
    [Tooltip("Optional CanvasGroup on the leaderboard root. If empty, it is added automatically and fades in at exactly the same time as the second defeat image.")]
    [SerializeField] private CanvasGroup leaderboardCanvasGroup;

    // Retained only for compatibility with older scene serialization. The final
    // leaderboard reveal no longer uses an independent delay or fade duration.
    [SerializeField, HideInInspector] private float leaderboardRevealDelay = 0f;
    [SerializeField, HideInInspector] private float leaderboardFadeInDuration = 0.24f;

    private void Awake()
    {
        if (survivalManager == null)
            survivalManager = FindObjectOfType<SurvivalManager>();

        ResolveMobileGameplayControlsRoot();
        MakeScoreHudVisualsNonRaycastable();
    }

    private void OnEnable()
    {

        // Keep the legacy event path for any other mode/system that still raises it.
        // Survival Solo now uses SurvivalManager.SoloRunEnded instead.

        updateEventBinding = new EventBinding<OnLevelUpdateEvent>(OnUpdateEvent);
        EventBus<OnLevelUpdateEvent>.Register(updateEventBinding);

        pauseEventBinding = new EventBinding<OnPauseEvent>(OnPauseEventTriggered);
        EventBus<OnPauseEvent>.Register(pauseEventBinding);

        BindButton(retryButton, RetrySurvival);
        BindButton(menuButton, ReturnToMainMenu);

        if (survivalManager == null)
            survivalManager = FindObjectOfType<SurvivalManager>();

        if (survivalManager != null)
        {
            survivalManager.SoloRunEnded -= HandleSoloRunEnded;
            survivalManager.SoloRunEnded += HandleSoloRunEnded;
        }
        else
        {
            Debug.LogError("[SurvivalUIManager] No SurvivalManager found. Solo result UI cannot receive the completed run.", this);
        }
    }

    private void Start()
    {
        survivalTime = 0f;
        timerRunning = true;
        hasHandledEnd = false;
        scoreSaved = false;
        lastScore = 0f;

        if (endScreen != null)
            endScreen.SetActive(false);
        else
            Debug.LogError("[SurvivalUIManager] End Screen is not assigned in the Inspector.", this);

        if (newRecordText != null)
            newRecordText.gameObject.SetActive(false);

        HideLegacyContinueCountdown();
        HideLeaderboardPanel();
        ResetDefeatSequenceVisuals();

        CanvasGroup scoreGroup = GetScoreHudCanvasGroup();
        if (scoreGroup != null)
        {
            scoreGroup.DOKill();
            scoreGroup.alpha = 1f;
            scoreGroup.interactable = true;
            scoreGroup.blocksRaycasts = false;
        }

        if (mobileGameplayControlsRoot != null)
            mobileGameplayControlsRoot.SetActive(true);

        if (mobilePauseButtonRoot != null)
            mobilePauseButtonRoot.SetActive(true);

        SetDistance(0f);
        SetLoop(0);
        SetScore(0);
        SetTime(0f);
    }

    private void Update()
    {
        if (!timerRunning)
            return;

        survivalTime += Time.deltaTime;
        SetTime(survivalTime);
    }

    public void PauseGame()
    {
        if (hasHandledEnd || GameManager.Instance == null)
            return;

        GameManager.Instance.PauseGame();
    }

    public void ResumeGame()
    {
        if (GameManager.Instance != null)
            GameManager.Instance.ResumeGame();
    }

    private void OnPauseEventTriggered(OnPauseEvent pauseEvent)
    {
        if (PausePanel != null)
            PausePanel.SetActive(pauseEvent.isPaused);
    }

    public void SetDistance(float value)
    {
        if (distanceText != null)
            distanceText.text = $"{value:0.0} m";
    }

    public void SetTime(float seconds)
    {
        if (timeText == null) return;

        int minutes = Mathf.FloorToInt(seconds / 60f);
        int secs = Mathf.FloorToInt(seconds % 60f);
        timeText.text = $"TIME: {minutes:00}:{secs:00}";
    }

    public void SetScore(int value)
    {
        if (scoreText != null)
            scoreText.text = value.ToString();
    }

    public void SetLoop(int loop)
    {
        if (loopText == null) return;
        loopText.text = $"LOOP {loop}";
        loopText.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
    }


    /// <summary>
    /// Called by SurvivalManager after the Party-linked result has been recorded.
    /// This is the canonical Solo completion path for this UI.
    /// </summary>
    private void HandleSoloRunEnded(
        SurvivalRunResult result,
        BARunnerStatistics statistics,
        bool isNewRecord)
    {
        if (hasHandledEnd)
            return;

        if (result == null)
        {
            Debug.LogError("[SurvivalUIManager] Received a null SurvivalRunResult.", this);
            return;
        }

        hasHandledEnd = true;
        timerRunning = false;
        DisableMobileGameplayControls();

        // Use the exact same score that BA Runner stored as the profile record.
        // This keeps the local leaderboard and Party-linked statistics consistent.
        lastScore = result.Score;
        survivalTime = result.SurvivalTimeSeconds;

        if (scoreText != null)
            scoreText.text = $"SCORE: {result.Score:N0}";
        if (distanceText != null)
            distanceText.text = $"DISTANCE: {result.Distance:0.0} m";
        if (loopText != null)
            loopText.text = $"STAGE: {result.StagesCompleted}";
        SetTime(survivalTime);

        if (bestSurvivalScoreText != null)
        {
            bestSurvivalScoreText.text = statistics != null
                ? $"BEST SCORE: {statistics.bestSurvivalScore:N0}"
                : "BEST SCORE: —";
        }

        if (newRecordText != null)
        {
            newRecordText.text = "NEW RECORD!";
            newRecordText.gameObject.SetActive(isNewRecord);
        }
        else if (isNewRecord)
        {
            Debug.LogWarning(
                "[SurvivalUIManager] New record saved, but New Record Text is not assigned. Create a TextMeshProUGUI under End Screen and assign it in the Inspector.",
                this);
        }

        Debug.Log(
            "[SurvivalUIManager] Received SoloRunEnded | Score: " + result.Score +
            " | Distance: " + result.Distance.ToString("F1") +
            " | Stages: " + result.StagesCompleted +
            " | Time: " + result.SurvivalTimeSeconds.ToString("F1") +
            " | New record: " + isNewRecord,
            this);

        // The current-run HUD must not appear before the first defeat image.
        // Its CanvasGroup is animated in sync with the first image inside LoseSequence.
        CanvasGroup scoreHudGroup = GetScoreHudCanvasGroup();
        if (scoreHudGroup != null)
        {
            scoreHudGroup.DOKill();
            scoreHudGroup.alpha = 0f;
            scoreHudGroup.interactable = false;
            scoreHudGroup.blocksRaycasts = false;
        }

        if (AudioManager.Instance != null)
            AudioManager.Instance.StopMusic();

        StartCoroutine(LoseSequence());
    }

    // Legacy fallback for systems that still raise OnPlayerDeathEvent.
    // PlayerController's Survival branch does not raise this event.
    private void OnUpdateEvent(OnLevelUpdateEvent e)
    {
        // Do not let late HUD broadcasts overwrite the final result screen.
        if (hasHandledEnd)
            return;

        lastScore = e.score;
        if (scoreText != null) scoreText.text = $"SCORE: {e.score}";
        if (distanceText != null) distanceText.text = $"DISTANCE: {e.distance:0.0} m";
        if (loopText != null) loopText.text = $"STAGE: {e.loops}";
    }

    private IEnumerator LoseSequence()
    {
        if (endScreen == null)
        {
            Debug.LogError("[SurvivalUIManager] Cannot show defeat sequence because End Screen is not assigned.", this);
            yield break;
        }

        endScreen.SetActive(true);
        HideLegacyContinueCountdown();
        HideLeaderboardPanel();
        DisableMobileGameplayControls();

        if (gameplayHudRoot != null)
            gameplayHudRoot.SetActive(false);

        // Start the online request while the first defeat image is being shown.
        // The leaderboard root stays active but fully transparent, so OnEnable can
        // fetch and instantiate its rows before the second image is revealed.
        PrepareLeaderboardForPreload();

        if (firstDefeatImageInitialDelay > 0f)
            yield return new WaitForSecondsRealtime(firstDefeatImageInitialDelay);

        GameObject firstRoot = GetFirstDefeatImageRoot();
        CanvasGroup firstGroup = GetFirstDefeatCanvasGroup();
        CanvasGroup scoreGroup = GetScoreHudCanvasGroup();

        if (firstRoot != null)
        {
            ActivateHierarchyPath(firstRoot);
            firstRoot.SetActive(true);
            SetRootGraphicsRaycastTarget(firstRoot, false);
        }
        else if (despedidoImage != null)
        {
            despedidoImage.gameObject.SetActive(true);
        }

        // First image and current-run score/stats begin fading on the same frame.
        bool hasFirstLayerFade = false;
        Sequence firstLayerFade = DOTween.Sequence().SetUpdate(true);

        if (firstGroup != null)
        {
            firstGroup.DOKill();
            firstGroup.alpha = firstDefeatImageFadeInDuration > 0f ? 0f : 1f;
            firstGroup.interactable = false;
            firstGroup.blocksRaycasts = false;

            if (firstDefeatImageFadeInDuration > 0f)
            {
                firstLayerFade.Join(firstGroup.DOFade(1f, firstDefeatImageFadeInDuration));
                hasFirstLayerFade = true;
            }
        }
        else if (firstRoot != null)
        {
            Debug.LogWarning(
                "[SurvivalUIManager] First Defeat Image CanvasGroup is not assigned. The first image will appear instantly.",
                firstRoot);
        }

        if (scoreGroup != null)
        {
            scoreGroup.DOKill();
            scoreGroup.alpha = firstDefeatImageFadeInDuration > 0f ? 0f : 1f;
            scoreGroup.interactable = false;
            scoreGroup.blocksRaycasts = false;

            if (firstDefeatImageFadeInDuration > 0f)
            {
                firstLayerFade.Join(scoreGroup.DOFade(1f, firstDefeatImageFadeInDuration));
                hasFirstLayerFade = true;
            }
        }

        if (hasFirstLayerFade)
            yield return firstLayerFade.WaitForCompletion();
        else
            firstLayerFade.Kill();

        if (newRecordText != null && newRecordText.gameObject.activeInHierarchy)
            StartNewRecordPulse();

        float firstHoldDuration = firstDefeatImageRoot == null && defeatIntroRoot != null
            ? defeatIntroHoldDuration
            : firstDefeatImageHoldDuration;
        if (firstHoldDuration > 0f)
            yield return new WaitForSecondsRealtime(firstHoldDuration);

        // Wait for the leaderboard request during the first-image hold, not after
        // the second image is already on screen. This synchronizes image #2 + rows.
        yield return WaitForLeaderboardPreload();

        if (enterNameField != null)
            enterNameField.gameObject.SetActive(false);

        if (newRecordText != null)
        {
            StopNewRecordPulse();
            newRecordText.gameObject.SetActive(false);
        }

        // The second image and the already-loaded leaderboard fade in together.
        // The second image remains visible permanently behind the ranking and score.
        yield return RevealSecondImageAndLeaderboard();
    }

    private CanvasGroup GetScoreHudCanvasGroup()
    {
        if (scoreHudVisualRoot == null)
            return scoreHudCanvasGroup;

        if (scoreHudCanvasGroup == null)
            scoreHudCanvasGroup = scoreHudVisualRoot.GetComponent<CanvasGroup>();

        if (scoreHudCanvasGroup == null)
            scoreHudCanvasGroup = scoreHudVisualRoot.AddComponent<CanvasGroup>();

        return scoreHudCanvasGroup;
    }

    private GameObject GetFirstDefeatImageRoot()
    {
        if (firstDefeatImageRoot != null)
            return firstDefeatImageRoot;

        if (defeatIntroRoot != null)
            return defeatIntroRoot;

        return despedidoImage != null ? despedidoImage.gameObject : null;
    }

    private CanvasGroup GetFirstDefeatCanvasGroup()
    {
        if (firstDefeatImageCanvasGroup != null)
            return firstDefeatImageCanvasGroup;

        return defeatIntroCanvasGroup;
    }

    private void ResetDefeatSequenceVisuals()
    {
        GameObject firstRoot = GetFirstDefeatImageRoot();
        if (firstRoot != null)
            firstRoot.SetActive(false);

        if (secondDefeatImageRoot != null)
            secondDefeatImageRoot.SetActive(false);

        // If a previous scene version still has a separate legacy intro object
        // assigned, keep it from appearing when End Screen is activated.
        if (defeatIntroRoot != null &&
            defeatIntroRoot != firstRoot &&
            !IsInsideRoot(firstRoot, defeatIntroRoot) &&
            !IsInsideRoot(secondDefeatImageRoot, defeatIntroRoot))
        {
            defeatIntroRoot.SetActive(false);
        }

        if (despedidoImage != null &&
            !IsInsideRoot(despedidoImage.gameObject, firstRoot) &&
            !IsInsideRoot(despedidoImage.gameObject, secondDefeatImageRoot))
        {
            despedidoImage.gameObject.SetActive(false);
        }

        CanvasGroup firstGroup = GetFirstDefeatCanvasGroup();
        if (firstGroup != null)
        {
            firstGroup.DOKill();
            firstGroup.alpha = 1f;
            firstGroup.interactable = false;
            firstGroup.blocksRaycasts = false;
        }

        if (secondDefeatImageCanvasGroup != null)
        {
            secondDefeatImageCanvasGroup.DOKill();
            secondDefeatImageCanvasGroup.alpha = 0f;
            secondDefeatImageCanvasGroup.interactable = false;
            secondDefeatImageCanvasGroup.blocksRaycasts = false;
        }

        if (leaderboardCanvasGroup != null)
        {
            leaderboardCanvasGroup.DOKill();
            leaderboardCanvasGroup.alpha = 0f;
            leaderboardCanvasGroup.interactable = false;
            leaderboardCanvasGroup.blocksRaycasts = false;
        }
    }

    private static bool IsInsideRoot(GameObject candidate, GameObject root)
    {
        if (candidate == null || root == null)
            return false;

        return candidate == root || candidate.transform.IsChildOf(root.transform);
    }

    private void HideLegacyContinueCountdown()
    {
        if (countDown != null)
        {
            countDown.DOKill();
            countDown.gameObject.SetActive(false);
        }

        if (countDownText != null)
        {
            countDownText.transform.DOKill();
            countDownText.gameObject.SetActive(false);
        }
    }


    private GameObject GetLeaderboardPanelRoot()
    {
        if (leaderboardPanelRoot != null)
            return leaderboardPanelRoot;

        if (leaderboardUI == null)
            return null;

        // When the leaderboard is inside End Screen, activate the direct child panel
        // so its background/title/content are revealed together.
        if (endScreen != null)
        {
            Transform current = leaderboardUI.transform;
            Transform endScreenTransform = endScreen.transform;

            if (current == endScreenTransform)
                return endScreen;

            if (current.IsChildOf(endScreenTransform))
            {
                while (current.parent != null && current.parent != endScreenTransform)
                    current = current.parent;

                if (current.parent == endScreenTransform)
                    return current.gameObject;
            }
        }

        // If the leaderboard lives elsewhere in the Canvas, find the highest
        // inactive object below the nearest active ancestor. Activating only the
        // LeaderboardUI component GameObject is insufficient when a parent panel
        // is inactive.
        Transform panelRoot = leaderboardUI.transform;
        while (panelRoot.parent != null && !panelRoot.parent.gameObject.activeInHierarchy)
            panelRoot = panelRoot.parent;

        return panelRoot.gameObject;
    }

    private CanvasGroup GetLeaderboardCanvasGroup(GameObject root)
    {
        if (root == null)
            return leaderboardCanvasGroup;

        if (leaderboardCanvasGroup == null)
            leaderboardCanvasGroup = root.GetComponent<CanvasGroup>();

        if (leaderboardCanvasGroup == null)
            leaderboardCanvasGroup = root.AddComponent<CanvasGroup>();

        return leaderboardCanvasGroup;
    }

    private void HideLeaderboardPanel()
    {
        GameObject root = GetLeaderboardPanelRoot();
        if (root != null && root != endScreen)
            root.SetActive(false);

        CanvasGroup group = GetLeaderboardCanvasGroup(root);
        if (group != null)
        {
            group.DOKill();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }
    }

    private void PrepareLeaderboardForPreload()
    {
        if (leaderboardUI == null)
        {
            Debug.LogError(
                "[SurvivalUIManager] Cannot preload the global leaderboard: Leaderboard UI is not assigned.",
                this);
            return;
        }

        GameObject root = GetLeaderboardPanelRoot();
        if (root == null)
        {
            Debug.LogError("[SurvivalUIManager] Could not resolve a root for the global leaderboard panel.", this);
            return;
        }

        CanvasGroup group = GetLeaderboardCanvasGroup(root);
        if (group != null)
        {
            group.DOKill();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        bool wasAlreadyActive = leaderboardUI.isActiveAndEnabled;
        ActivateHierarchyPath(root);
        root.SetActive(true);

        // OnEnable automatically starts the first refresh. If this UI was already
        // active, explicitly request one. RefreshAsync guards overlapping requests.
        if (wasAlreadyActive)
            leaderboardUI.Refresh();

        Canvas.ForceUpdateCanvases();
        Debug.Log(
            "[SurvivalUIManager] Leaderboard preload started | Root: " + GetHierarchyPath(root.transform) +
            " | Active: " + leaderboardUI.isActiveAndEnabled,
            this);
    }

    private IEnumerator WaitForLeaderboardPreload()
    {
        if (leaderboardUI == null)
            yield break;

        float elapsed = 0f;
        while (!leaderboardUI.HasCompletedInitialLoad && elapsed < leaderboardPreloadWaitLimit)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (leaderboardUI.HasCompletedInitialLoad)
        {
            Debug.Log("[SurvivalUIManager] Leaderboard data ready before second image reveal.", this);
        }
        else
        {
            Debug.LogWarning(
                "[SurvivalUIManager] Leaderboard preload exceeded " + leaderboardPreloadWaitLimit.ToString("F1") +
                " seconds. Showing second image now; rows will populate when the request completes.",
                this);
        }
    }

    private IEnumerator RevealSecondImageAndLeaderboard()
    {
        GameObject root = GetLeaderboardPanelRoot();
        if (leaderboardUI == null || root == null)
        {
            Debug.LogError("[SurvivalUIManager] Cannot reveal leaderboard: UI or panel root is missing.", this);
            yield break;
        }

        ActivateHierarchyPath(root);
        root.SetActive(true);

        if (secondDefeatImageRoot != null)
        {
            ActivateHierarchyPath(secondDefeatImageRoot);
            secondDefeatImageRoot.SetActive(true);
            secondDefeatImageRoot.transform.SetAsLastSibling();
            SetRootGraphicsRaycastTarget(secondDefeatImageRoot, false);
        }

        // Leaderboard is a sibling above image #2. Both alpha values start at zero
        // and reach one together; no extra reveal delay or post-image refresh wait.
        root.transform.SetAsLastSibling();

        CanvasGroup secondGroup = secondDefeatImageCanvasGroup;
        CanvasGroup boardGroup = GetLeaderboardCanvasGroup(root);
        float sharedDuration = Mathf.Max(0f, secondDefeatImageFadeInDuration);

        Sequence revealSequence = DOTween.Sequence().SetUpdate(true);
        bool hasRevealTween = false;

        if (secondDefeatImageRoot != null && secondGroup != null)
        {
            secondGroup.DOKill();
            secondGroup.alpha = sharedDuration > 0f ? 0f : 1f;
            secondGroup.interactable = false;
            secondGroup.blocksRaycasts = false;

            if (sharedDuration > 0f)
            {
                revealSequence.Join(secondGroup.DOFade(1f, sharedDuration));
                hasRevealTween = true;
            }
        }
        else if (secondDefeatImageRoot != null)
        {
            Debug.LogWarning(
                "[SurvivalUIManager] Second image CanvasGroup is missing. Image will appear instantly while the leaderboard fades in.",
                secondDefeatImageRoot);
        }

        if (boardGroup != null)
        {
            boardGroup.DOKill();
            boardGroup.alpha = sharedDuration > 0f ? 0f : 1f;
            boardGroup.interactable = false;
            boardGroup.blocksRaycasts = false;

            if (sharedDuration > 0f)
            {
                revealSequence.Join(boardGroup.DOFade(1f, sharedDuration));
                hasRevealTween = true;
            }
        }

        if (hasRevealTween)
            yield return revealSequence.WaitForCompletion();
        else
            revealSequence.Kill();

        if (secondGroup != null)
        {
            secondGroup.alpha = 1f;
            secondGroup.interactable = true;
            // The background graphic itself is non-raycastable; child Retry/Menu
            // controls remain interactive if present.
            secondGroup.blocksRaycasts = true;
        }

        if (boardGroup != null)
        {
            boardGroup.alpha = 1f;
            boardGroup.interactable = true;
            boardGroup.blocksRaycasts = true;
        }

        if (secondDefeatImageRoot != null)
            SetRootGraphicsRaycastTarget(secondDefeatImageRoot, false);

        Canvas.ForceUpdateCanvases();
        Debug.Log(
            "[SurvivalUIManager] Second image + leaderboard revealed together | Image active: " +
            (secondDefeatImageRoot != null && secondDefeatImageRoot.activeInHierarchy) +
            " | Leaderboard active: " + leaderboardUI.isActiveAndEnabled +
            " | Rows loaded: " + leaderboardUI.HasCompletedInitialLoad,
            this);
    }

    private void ResolveMobileGameplayControlsRoot()
    {
        if (mobileGameplayControlsRoot != null)
            return;

        // The supplied Survival scene uses this exact root name. Keeping the
        // fallback makes the fix resilient if the Inspector reference is omitted.
        GameObject found = GameObject.Find("MobileControls");
        if (found != null)
            mobileGameplayControlsRoot = found;
    }

    private void DisableMobileGameplayControls()
    {
        ResolveMobileGameplayControlsRoot();

        if (mobileGameplayControlsRoot != null && mobileGameplayControlsRoot.activeSelf)
        {
            mobileGameplayControlsRoot.SetActive(false);
            Debug.Log(
                "[SurvivalUIManager] Disabled MobileControls to release touch raycasts for the results UI.",
                mobileGameplayControlsRoot);
        }
        else if (mobileGameplayControlsRoot == null)
        {
            Debug.LogWarning(
                "[SurvivalUIManager] MobileControls root was not assigned/found. Full-screen touch buttons may still intercept leaderboard taps.",
                this);
        }

        if (mobilePauseButtonRoot != null)
            mobilePauseButtonRoot.SetActive(false);
    }

    private void MakeScoreHudVisualsNonRaycastable()
    {
        if (scoreHudVisualRoot == null)
            return;

        Graphic[] graphics = scoreHudVisualRoot.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            if (graphics[i] != null)
                graphics[i].raycastTarget = false;
        }
    }

    private static void SetRootGraphicsRaycastTarget(GameObject root, bool raycastTarget)
    {
        if (root == null)
            return;

        // Only touch Graphics on the image root itself. Child Retry/Menu buttons
        // retain their own raycast targets and therefore remain usable.
        Graphic[] rootGraphics = root.GetComponents<Graphic>();
        for (int i = 0; i < rootGraphics.Length; i++)
        {
            if (rootGraphics[i] != null)
                rootGraphics[i].raycastTarget = raycastTarget;
        }
    }

    private static void ActivateHierarchyPath(GameObject target)
    {
        if (target == null || target.activeInHierarchy)
            return;

        List<Transform> inactivePath = new List<Transform>();
        Transform current = target.transform;

        // Collect inactive objects up to the nearest active ancestor.
        while (current != null && !current.gameObject.activeInHierarchy)
        {
            inactivePath.Add(current);
            current = current.parent;
        }

        // Activate from the outermost inactive parent down to the target.
        for (int i = inactivePath.Count - 1; i >= 0; i--)
        {
            GameObject gameObject = inactivePath[i].gameObject;
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }
    }

    private static string GetHierarchyPath(Transform target)
    {
        if (target == null)
            return "<null>";

        string path = target.name;
        Transform parent = target.parent;
        while (parent != null)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }

        return path;
    }

    private void StartNewRecordPulse()
    {
        if (newRecordText == null) return;

        StopNewRecordPulse();
        newRecordBaseScale = newRecordText.transform.localScale;
        hasNewRecordBaseScale = true;

        newRecordPulseTween = newRecordText.transform
            .DOScale(newRecordBaseScale * newRecordPulseScale, newRecordPulseDuration)
            .SetEase(Ease.InOutSine)
            .SetLoops(-1, LoopType.Yoyo)
            .SetUpdate(true);
    }

    private void StopNewRecordPulse()
    {
        if (newRecordPulseTween != null)
        {
            newRecordPulseTween.Kill();
            newRecordPulseTween = null;
        }

        if (newRecordText != null && hasNewRecordBaseScale)
            newRecordText.transform.localScale = newRecordBaseScale;

        hasNewRecordBaseScale = false;
    }

    // Kept public so any existing UnityEvent binding remains valid. Global Survival
    // scores are submitted by Cloud Code; this method only refreshes the online board.
    public void SaveScore()
    {
        if (scoreSaved)
            return;

        scoreSaved = true;
        if (enterNameField != null)
            enterNameField.gameObject.SetActive(false);

        if (leaderboardUI != null)
            leaderboardUI.Refresh();
    }

    private void ReturnToMainMenu()
    {
        SceneTransition transition = sceneTransition != null
            ? sceneTransition
            : FindObjectOfType<SceneTransition>();

        if (transition != null)
        {
            transition.StartTransition(SceneTransition.transitionTo.MainMenu);
            return;
        }

        Debug.LogWarning("[SurvivalUIManager] SceneTransition not found. Loading Menu without fade.", this);
        if (GameManager.Instance != null)
            GameManager.Instance.ChangeState(GameState.MainMenu);
        SceneManager.LoadScene("Menu");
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

    private void RetrySurvival()
    {
        if (sceneTransition != null)
            sceneTransition.StartTransition(SceneTransition.transitionTo.Survival);
        else
            Debug.LogError("[SurvivalUIManager] SceneTransition is not assigned; cannot retry Survival.", this);
    }


    private void OnDisable()
    {
        UnbindButton(retryButton, RetrySurvival);
        UnbindButton(menuButton, ReturnToMainMenu);

        if (survivalManager != null)
            survivalManager.SoloRunEnded -= HandleSoloRunEnded;

        StopNewRecordPulse();

        if (envBinding != null)
            EventBus<OnRoadEnvironmentChanged>.Deregister(envBinding);
        if (sectionBinding != null)
            EventBus<OnRoadSectionChanged>.Deregister(sectionBinding);
        if (pauseEventBinding != null)
            EventBus<OnPauseEvent>.Deregister(pauseEventBinding);
        if (updateEventBinding != null)
            EventBus<OnLevelUpdateEvent>.Deregister(updateEventBinding);
    }
}
