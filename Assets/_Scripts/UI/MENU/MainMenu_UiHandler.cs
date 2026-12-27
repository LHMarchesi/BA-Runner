using DG.Tweening;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UI;
using UnityEngine.Video;

public class MainMenu_UiHandler : MonoBehaviour
{
    // =========================================================
    // PRESS ANY KEY
    // =========================================================

    [Header("Press Any Key")]
    [SerializeField]
    private Image pressAnyKeyRawImage;


    // =========================================================
    // MAIN MENU VIDEO
    // =========================================================

    [Header("Main Menu Video")]
    [SerializeField]
    private VideoPlayer modeSelectVideo;

    [SerializeField]
    private RawImage modeSelectRawImage;


    // =========================================================
    // VIDEO LOADING IMAGES
    // =========================================================

    [Header("Video Loading Images")]
    [SerializeField]
    private Image firstVideoLoadingImage;
    [SerializeField] private TextMeshProUGUI firstVideoLoadingText;
    [SerializeField] private float loadingDotsInterval = 0.4f;
    [SerializeField]
    private Image modeVideoLoadingImage;


    // =========================================================
    // VIDEO URLS
    // =========================================================

    [Header("Video URLs")]
    [SerializeField]
    private VideoClip pressAnyKeyVideoURL;

    [SerializeField]
    private VideoClip modeSelectVideoURL;


    // =========================================================
    // MAIN MENU
    // =========================================================

    [Header("Story Button Localization")]
    [SerializeField] private string localizationTable = "LocalizationTableBARUNNER";
    [SerializeField] private string storyEntryKey = "MENU_STORY";
    [SerializeField] private string continueEntryKey = "MENU_CONTINUE";
    [SerializeField] private string newGamePlusEntryKey = "MENU_NEW_GAME_PLUS";
    [SerializeField] private string continueNewGamePlusEntryKey = "MENU_CONTINUE_NEW_GAME_PLUS";
    [SerializeField] private string replayNewGamePlusEntryKey = "MENU_REPLAY_NEW_GAME_PLUS";

    private TMP_Text storyButtonLabel;
    private Coroutine storyLabelLocalizationCoroutine;

    [Header("Main Menu")]
    [Tooltip(
        "0 = Historia\n" +
        "1 = Survival\n" +
        "2 = Exit\n" +
        "3 = Level Selector"
    )]
    [SerializeField]
    private Button[] buttons;

    [SerializeField]
    private MenuNavigation navigation;

    [SerializeField]
    private GameObject indicator;


    // =========================================================
    // SURVIVAL MENU
    // =========================================================

    [Header("Survival Menu")]
    [SerializeField]
    private CanvasGroup survivalMenuGroup;

    [Tooltip(
        "0 = Solo\n" +
        "1 = Coop\n" +
        "2 = Versus\n" +
        "3 = Back"
    )]
    [SerializeField]
    private Button[] survivalButtons;

    [SerializeField]
    private MenuNavigation survivalNavigation;

    [SerializeField]
    private GameObject survivalIndicator;


    // =========================================================
    // BACKGROUND
    // =========================================================

    [Header("Background")]
    [SerializeField]
    private RawImage firstBackgroundRawImage;

    [SerializeField]
    private VideoPlayer firstBackgroundVideo;


    // =========================================================
    // AUDIO
    // =========================================================

    [Header("Audio")]
    [SerializeField]
    private AudioClip menuAppearSFX;


    // =========================================================
    // TRANSITION
    // =========================================================

    [Header("Scene Transition")]
    [SerializeField]
    private SceneTransition transition;

    [Header("Menu Fade")]
    [SerializeField]
    private float survivalMenuFadeDuration = 0.4f;

    [Header("Intro Presentation")]
    [SerializeField, Min(0.1f)] private float videoPrepareTimeout = 12f;
    [SerializeField, Min(0.1f)] private float introVideoFadeDuration = 0.7f;
    [SerializeField, Min(0.1f)] private float buttonRevealSyncTimeout = 1.25f;
    [SerializeField, Min(0.1f)] private float promptFadeDuration = 0.35f;
    [SerializeField, Min(0.1f)] private float promptPulseDuration = 1.25f;
    [SerializeField, Range(0.35f, 0.95f)] private float promptPulseMinimumAlpha = 0.72f;

    [Header("Main Menu Presentation")]
    [SerializeField, Min(0.1f)] private float mainMenuButtonFadeDuration = 0.45f;
    [SerializeField, Min(0f)] private float mainMenuButtonStagger = 0.07f;
    [SerializeField, Range(0.9f, 1f)] private float mainMenuButtonStartScale = 0.97f;


    // =========================================================
    // EVENTS
    // =========================================================

    private EventBinding<OnEnterMenuEvent>
        onEnterMenuBinding;


    // =========================================================
    // STATE
    // =========================================================

    private bool isMenuActive;
    private bool isTransitioning;
    private bool canAcceptInitialInput;

    private Coroutine menuTransitionRoutine;
    private Coroutine entrySequenceRoutine;
    private Coroutine modeVideoPreparationCoroutine;
    private Coroutine firstLoadingTextCoroutine;

    private CanvasGroup pressAnyKeyCanvasGroup;
    private CanvasGroup[] mainButtonCanvasGroups;
    private bool modeVideoPreparationRequested;
    private bool modeSelectionVideoRevealReady;
    private bool isSurvivalMenuActive;

    // Static state survives scene reloads, but is reset once per application session.
    private static bool hasPlayedInitialIntroThisSession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSessionIntroState()
    {
        hasPlayedInitialIntroThisSession = false;
    }


    // =========================================================
    // AWAKE
    // =========================================================

    private void Awake()
    {
        EnsureCampaignLocalizationKeys();
        CacheMainButtonCanvasGroups();
        InitializeVisualState();

        PrepareVideos();

        PrepareMainMenu();

        PrepareSurvivalMenu();
    }


    private IEnumerator Start()
    {
        // Let all scene singletons (especially ProgressionManager) finish Awake
        // before resolving the campaign-dependent label shown on the first menu frame.
        yield return null;
        DisableStoryButtonLocalizeEvent();
        RefreshStoryButtonLabel();
    }


    // =========================================================
    // INITIAL STATE
    // =========================================================

    private void InitializeVisualState()
    {
        isMenuActive = false;
        isTransitioning = false;
        isSurvivalMenuActive = false;

        canAcceptInitialInput = false;

        // The prompt must remain hidden until the intro video is fully visible.
        if (pressAnyKeyRawImage != null)
        {
            pressAnyKeyCanvasGroup = pressAnyKeyRawImage.GetComponent<CanvasGroup>();
            if (pressAnyKeyCanvasGroup == null)
                pressAnyKeyCanvasGroup = pressAnyKeyRawImage.gameObject.AddComponent<CanvasGroup>();

            pressAnyKeyRawImage.raycastTarget = false;
            pressAnyKeyRawImage.gameObject.SetActive(false);
            pressAnyKeyCanvasGroup.alpha = 0f;
            pressAnyKeyCanvasGroup.interactable = false;
            pressAnyKeyCanvasGroup.blocksRaycasts = false;
        }

        if (firstBackgroundRawImage != null)
        {
            firstBackgroundRawImage.raycastTarget = false;
            Color videoColor = firstBackgroundRawImage.color;
            videoColor.a = 0f;
            firstBackgroundRawImage.color = videoColor;
            firstBackgroundRawImage.gameObject.SetActive(false);
        }

        // -----------------------------------------------------
        // MAIN INDICATOR
        // -----------------------------------------------------

        if (indicator != null)
        {
            indicator.SetActive(false);
        }


        // -----------------------------------------------------
        // SURVIVAL INDICATOR
        // -----------------------------------------------------

        if (survivalIndicator != null)
        {
            survivalIndicator.SetActive(false);
        }


        // -----------------------------------------------------
        // SURVIVAL PANEL
        // -----------------------------------------------------

        if (survivalMenuGroup != null)
        {
            survivalMenuGroup
                .gameObject
                .SetActive(true);

            survivalMenuGroup.alpha = 0f;

            survivalMenuGroup.interactable = false;

            survivalMenuGroup.blocksRaycasts = false;
        }


        // -----------------------------------------------------
        // LOADING IMAGES
        // -----------------------------------------------------

        bool showFirstSessionLoading = !hasPlayedInitialIntroThisSession;
        if (firstVideoLoadingImage != null)
        {
            firstVideoLoadingImage.raycastTarget = false;
            firstVideoLoadingImage.gameObject.SetActive(showFirstSessionLoading);
            SetImageAlpha(firstVideoLoadingImage, 1f);
        }

        if (firstVideoLoadingText != null)
        {
            firstVideoLoadingText.raycastTarget = false;
            if (showFirstSessionLoading)
                StartLoadingAnimation(firstVideoLoadingText, ref firstLoadingTextCoroutine);
            else
                firstVideoLoadingText.gameObject.SetActive(false);
        }

        SetMainButtonsVisible(false);
        SetMainButtonsAlpha(0f);
        SetMainButtonsInteractable(false);


        /*
         * El segundo solamente aparece cuando
         * vamos a utilizar el segundo video.
         */
        if (modeVideoLoadingImage != null)
        {
            modeVideoLoadingImage.raycastTarget = false;
            modeVideoLoadingImage.gameObject.SetActive(false);
            SetImageAlpha(modeVideoLoadingImage, 1f);
        }
    }


    // =========================================================
    // VIDEOS
    // =========================================================
    private IEnumerator LoadingDotsRoutine(
    TextMeshProUGUI text
)
    {
        int dots = 0;

        while (text != null)
        {
            dots++;

            if (dots > 3)
                dots = 1;

            text.text =
                "CARGANDO" +
                new string('.', dots);

            yield return new WaitForSecondsRealtime(loadingDotsInterval);
        }
    }
    private void StartLoadingAnimation(
    TextMeshProUGUI text,
    ref Coroutine coroutine
)
    {
        if (text == null)
            return;

        if (coroutine != null)
        {
            StopCoroutine(coroutine);
        }

        text.gameObject.SetActive(true);

        coroutine =
            StartCoroutine(
                LoadingDotsRoutine(text)
            );
    }
    private void StopLoadingAnimation(
    TextMeshProUGUI text,
    ref Coroutine coroutine
)
    {
        if (coroutine != null)
        {
            StopCoroutine(coroutine);
            coroutine = null;
        }

        if (text != null)
        {
            text.gameObject.SetActive(false);
        }
    }

    private void PrepareVideos()
    {
        /*
         * IMPORTANTE:
         *
         * Primero asignamos las URLs.
         * Después llamamos Prepare().
         */

        if (firstBackgroundVideo != null)
        {
            firstBackgroundVideo.clip =
                pressAnyKeyVideoURL;
        }


        if (modeSelectVideo != null)
        {
            modeSelectVideo.clip =
                modeSelectVideoURL;
        }


        PrepareVideo(
            firstBackgroundVideo,
            firstBackgroundRawImage
        );


        PrepareVideo(
            modeSelectVideo,
            modeSelectRawImage
        );


        // Prepare both clips in parallel so the second menu video is ready
        // by the time the player dismisses the intro.
        if (firstBackgroundVideo != null && firstBackgroundVideo.clip != null)
            firstBackgroundVideo.Prepare();

        if (modeSelectVideo != null && modeSelectVideo.clip != null)
        {
            modeVideoPreparationRequested = true;
            modeSelectVideo.Prepare();
        }
    }


    private void PrepareVideo(
        VideoPlayer videoPlayer,
        RawImage rawImage
    )
    {
        if (
            videoPlayer == null ||
            rawImage == null
        )
        {
            return;
        }


        rawImage.gameObject.SetActive(false);


        Color color =
            rawImage.color;

        color.a = 0f;

        rawImage.color =
            color;


        videoPlayer.playOnAwake = false;

        videoPlayer.isLooping = true;

        videoPlayer.renderMode =
            VideoRenderMode.RenderTexture;
    }


    // =========================================================
    // VIDEO READY
    // =========================================================




    private IEnumerator WaitForVideoPrepared(
        VideoPlayer videoPlayer
    )
    {
        if (videoPlayer == null)
            yield break;

        if (videoPlayer.clip == null)
            yield break;

        if (!videoPlayer.isPrepared && !modeVideoPreparationRequested)
        {
            modeVideoPreparationRequested = true;
            videoPlayer.Prepare();
        }

        float elapsed = 0f;
        while (!videoPlayer.isPrepared && elapsed < videoPrepareTimeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!videoPlayer.isPrepared)
            Debug.LogWarning($"[MainMenu] Video '{videoPlayer.name}' did not prepare before timeout.", this);
    }



    private void SetImageAlpha(
        Image image,
        float alpha
    )
    {
        if (image == null)
            return;

        Color color =
            image.color;

        color.a = alpha;

        image.color =
            color;
    }


    private void CacheMainButtonCanvasGroups()
    {
        if (buttons == null)
        {
            mainButtonCanvasGroups = null;
            return;
        }

        mainButtonCanvasGroups = new CanvasGroup[buttons.Length];
        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null)
                continue;

            CanvasGroup group = button.GetComponent<CanvasGroup>();
            if (group == null)
                group = button.gameObject.AddComponent<CanvasGroup>();

            mainButtonCanvasGroups[i] = group;
        }
    }


    // =========================================================
    // PREPARE MAIN MENU
    // =========================================================
    public void ResetProgession()
    {
        if (ProgressionManager.Instance != null)
            ProgressionManager.Instance.ResetProgress();
    }

    private void PrepareStoryButton(Button button)
    {
        if (button == null)
            return;

        // This label is controlled dynamically by campaign state. A serialized
        // LocalizeStringEvent on the TMP child can overwrite it with MENU_STORY
        // after the campaign label is refreshed, so the controller owns it alone.
        DisableStoryButtonLocalizeEvent(button);

        button.gameObject.SetActive(false);
        button.interactable = false;
        button.onClick.RemoveListener(StartStoryFromMenu);
        button.onClick.AddListener(StartStoryFromMenu);
    }

    private void DisableStoryButtonLocalizeEvent(Button button = null)
    {
        if (button == null && buttons != null && buttons.Length > 0)
            button = buttons[0];
        if (button == null)
            return;

        LocalizeStringEvent localizeEvent =
            button.GetComponentInChildren<LocalizeStringEvent>(true);
        if (localizeEvent != null && localizeEvent.enabled)
        {
            localizeEvent.enabled = false;
            Debug.Log(
                "[MainMenu] Disabled static LocalizeStringEvent on the Story/NG+ CTA. " +
                "MainMenu_UiHandler now controls its localized campaign label.",
                this);
        }
    }

    private void EnsureCampaignLocalizationKeys()
    {
        // Existing Menu scenes may predate these serialized fields. Restore safe
        // defaults when the scene does not yet serialize the newer NG+ keys.
        if (string.IsNullOrWhiteSpace(localizationTable))
            localizationTable = "LocalizationTableBARUNNER";
        if (string.IsNullOrWhiteSpace(storyEntryKey))
            storyEntryKey = "MENU_STORY";
        if (string.IsNullOrWhiteSpace(continueEntryKey))
            continueEntryKey = "MENU_CONTINUE";
        if (string.IsNullOrWhiteSpace(newGamePlusEntryKey))
            newGamePlusEntryKey = "MENU_NEW_GAME_PLUS";
        if (string.IsNullOrWhiteSpace(continueNewGamePlusEntryKey))
            continueNewGamePlusEntryKey = "MENU_CONTINUE_NEW_GAME_PLUS";
        if (string.IsNullOrWhiteSpace(replayNewGamePlusEntryKey))
            replayNewGamePlusEntryKey = "MENU_REPLAY_NEW_GAME_PLUS";
    }

    private void RefreshStoryButtonLabel()
    {
        DisableStoryButtonLocalizeEvent();
        EnsureCampaignLocalizationKeys();
        if (buttons == null || buttons.Length == 0 || buttons[0] == null)
            return;

        if (storyButtonLabel == null)
            storyButtonLabel = buttons[0].GetComponentInChildren<TMP_Text>(true);

        if (storyButtonLabel == null)
        {
            Debug.LogWarning(
                "[MainMenu] El botón Historia/New Game+ no tiene un TMP_Text hijo asignado.",
                this
            );
            return;
        }

        ProgressionManager progression = ProgressionManager.Instance;
        string entryKey;
        string fallbackText;

        // Once NG+ is unlocked, the main menu must never resume an old Story checkpoint.
        // Story remains replayable from the Level Selector's explicit campaign switch.
        if (progression != null && progression.CanUnlockNewGamePlus())
        {
            if (!progression.IsNewGamePlusStarted)
            {
                entryKey = newGamePlusEntryKey;
                fallbackText = "NEW GAME+";
            }
            else if (progression.IsNewGamePlusCampaignCompleted)
            {
                entryKey = replayNewGamePlusEntryKey;
                fallbackText = "REPLAY NG+";
            }
            else
            {
                entryKey = continueNewGamePlusEntryKey;
                fallbackText = "CONTINUE NG+";
            }
        }
        else
        {
            bool canContinueStory = progression != null &&
                                    progression.HasCheckpointForCampaign(CampaignMode.Story);
            entryKey = canContinueStory ? continueEntryKey : storyEntryKey;
            fallbackText = canContinueStory ? "Continuar" : "Historia";
        }

        // Set an immediate safe label before the localization lookup completes.
        // This prevents a stale Story label from remaining visible during menu re-entry.
        storyButtonLabel.text = fallbackText;

        bool ngPlusUnlocked = progression != null && progression.CanUnlockNewGamePlus();
        Debug.Log(
            $"[MainMenu] Campaign CTA refresh | NG+ Unlocked={ngPlusUnlocked} | " +
            $"NG+ Started={progression?.IsNewGamePlusStarted ?? false} | " +
            $"NG+ Completed={progression?.IsNewGamePlusCampaignCompleted ?? false} | " +
            $"Key={entryKey} | Fallback='{fallbackText}'.",
            this);

        if (storyLabelLocalizationCoroutine != null)
        {
            StopCoroutine(storyLabelLocalizationCoroutine);
            storyLabelLocalizationCoroutine = null;
        }

        storyLabelLocalizationCoroutine = StartCoroutine(
            RefreshStoryButtonLabelRoutine(entryKey, fallbackText)
        );
    }

    private IEnumerator RefreshStoryButtonLabelRoutine(
        string entryKey,
        string fallbackText
    )
    {
        // Wait until Unity Localization has initialized its selected locale and tables.
        yield return LocalizationSettings.InitializationOperation;

        if (storyButtonLabel == null)
        {
            storyLabelLocalizationCoroutine = null;
            yield break;
        }

        if (string.IsNullOrWhiteSpace(localizationTable) ||
            string.IsNullOrWhiteSpace(entryKey))
        {
            Debug.LogWarning(
                "[MainMenu] Falta configurar la tabla o la Entry Key de localización del botón Historia.",
                this
            );
            storyButtonLabel.text = fallbackText;
            storyLabelLocalizationCoroutine = null;
            yield break;
        }

        // Load the selected campaign key asynchronously. The fixed LocalizeStringEvent
        // on this TMP label is disabled, so this routine is the only localization owner.
        AsyncOperationHandle<string> localizedOperation =
            LocalizationSettings.StringDatabase.GetLocalizedStringAsync(
                localizationTable,
                entryKey
            );
        yield return localizedOperation;

        string localizedText = localizedOperation.Status == AsyncOperationStatus.Succeeded
            ? localizedOperation.Result
            : null;

        if (string.IsNullOrWhiteSpace(localizedText) || localizedText == entryKey)
        {
            Debug.LogWarning(
                $"[MainMenu] No se encontró la entrada '{entryKey}' en la tabla '{localizationTable}'. Se usará '{fallbackText}'.",
                this
            );
            localizedText = fallbackText;
        }

        storyButtonLabel.text = localizedText;
        Debug.Log(
            $"[MainMenu] Campaign CTA localized | Key={entryKey} | Text='{localizedText}'.",
            this);
        storyLabelLocalizationCoroutine = null;
    }

    private void OnSelectedLocaleChanged(Locale locale)
    {
        // Refresh the dynamic label whenever the player changes language.
        RefreshStoryButtonLabel();
    }

    private void StartStoryFromMenu()
    {
        if (isTransitioning)
            return;

        // Re-evaluate immediately on press so the selected campaign never
        // depends on a possibly stale localized label.
        RefreshStoryButtonLabel();

        ProgressionManager progression = ProgressionManager.Instance;
        if (progression == null)
        {
            Debug.LogError("[MainMenu] ProgressionManager.Instance es null.", this);
            return;
        }

        if (transition == null)
        {
            Debug.LogError("[MainMenu] SceneTransition no está asignado.", this);
            return;
        }

        // After mastering all nine Story levels, the main CTA is exclusively NG+.
        // Old Story checkpoints are intentionally not resumable from this button.
        if (progression.CanUnlockNewGamePlus())
        {
            Debug.Log("[MainMenu] Primary campaign button selected NEW GAME+ route.", this);
            StartOrContinueNewGamePlusFromMenu(progression);
            return;
        }

        // Before NG+ unlock, the main CTA continues or starts Story as before.
        Debug.Log("[MainMenu] Primary campaign button selected STORY route.", this);
        if (!progression.TrySetNewGamePlusActive(false))
            return;

        if (!progression.HasCheckpointForCampaign(CampaignMode.Story))
        {
            progression.StartNewStory();
            Level_Scriptable startingLevel = progression.GetCurrentLevelForCampaign(CampaignMode.Story);
            PrepareLevelAndTransitionToCinematics(progression, startingLevel, CampaignMode.Story);
            return;
        }

        ContinueCampaignFromCheckpoint(progression, CampaignMode.Story);
    }

    private void StartOrContinueNewGamePlusFromMenu(ProgressionManager progression)
    {
        if (!progression.IsNewGamePlusStarted)
        {
            if (!progression.StartNewGamePlus())
                return;

            Level_Scriptable startingLevel = progression.GetCurrentLevelForCampaign(CampaignMode.NewGamePlus);
            PrepareLevelAndTransitionToCinematics(progression, startingLevel, CampaignMode.NewGamePlus);
            return;
        }

        if (progression.IsNewGamePlusCampaignCompleted)
        {
            if (!progression.RestartNewGamePlusCampaign())
                return;

            Level_Scriptable startingLevel = progression.GetCurrentLevelForCampaign(CampaignMode.NewGamePlus);
            PrepareLevelAndTransitionToCinematics(progression, startingLevel, CampaignMode.NewGamePlus);
            return;
        }

        if (!progression.TryContinueNewGamePlus())
        {
            Debug.LogWarning("[MainMenu] No se pudo continuar New Game+.", this);
            return;
        }

        ContinueCampaignFromCheckpoint(progression, CampaignMode.NewGamePlus);
    }

    private void PrepareLevelAndTransitionToCinematics(
        ProgressionManager progression,
        Level_Scriptable level,
        CampaignMode campaignMode)
    {
        if (progression == null || level == null)
        {
            Debug.LogError($"[MainMenu] No hay nivel inicial configurado para {campaignMode}.", this);
            return;
        }

        if (!progression.TrySetNewGamePlusActive(campaignMode == CampaignMode.NewGamePlus))
            return;

        if (!progression.PrepareLevelForLaunch(level))
            return;

        if (GameManager.Instance != null)
            GameManager.Instance.IsOutro = false;

        isTransitioning = true;
        transition.StartTransition(SceneTransition.transitionTo.Cinematics);
    }

    private void ContinueCampaignFromCheckpoint(ProgressionManager progression, CampaignMode campaignMode)
    {
        if (progression == null)
            return;

        if (!progression.TrySetNewGamePlusActive(campaignMode == CampaignMode.NewGamePlus))
            return;

        if (!progression.HasCheckpointForCampaign(campaignMode))
        {
            Level_Scriptable currentLevel = progression.GetCurrentLevelForCampaign(campaignMode);
            PrepareLevelAndTransitionToCinematics(progression, currentLevel, campaignMode);
            return;
        }

        StoryCheckpointStage checkpointStage = progression.GetCheckpointStageForCampaign(campaignMode);
        SceneTransition.transitionTo target;

        switch (checkpointStage)
        {
            case StoryCheckpointStage.Intro:
                if (GameManager.Instance != null) GameManager.Instance.IsOutro = false;
                target = SceneTransition.transitionTo.Cinematics;
                break;

            case StoryCheckpointStage.Outro:
                if (GameManager.Instance != null) GameManager.Instance.IsOutro = true;
                target = SceneTransition.transitionTo.Cinematics;
                break;

            case StoryCheckpointStage.Gameplay:
                if (GameManager.Instance != null) GameManager.Instance.IsOutro = false;
                target = SceneTransition.transitionTo.Gameplay;
                break;

            default:
                Debug.LogWarning(
                    $"[MainMenu] Checkpoint inválido para {campaignMode}. Se reiniciará el nivel guardado desde Intro.",
                    this);
                Level_Scriptable fallbackLevel = progression.GetCurrentLevelForCampaign(campaignMode);
                PrepareLevelAndTransitionToCinematics(progression, fallbackLevel, campaignMode);
                return;
        }

        isTransitioning = true;
        transition.StartTransition(target);
    }

    private void PrepareMainMenu()
    {
        if (buttons == null || buttons.Length < 3)
        {
            Debug.LogError(
                "[MainMenu] Buttons necesita al menos 3 referencias: 0 = Historia, 1 = Survival, 2 = Level Selector.",
                this);
            return;
        }

        PrepareStoryButton(buttons[0]);
        PrepareSurvivalButton(buttons[1]);
        PrepareSceneButton(buttons[2], SceneTransition.transitionTo.LevelSelector);
    }



    private void PrepareSceneButton(
        Button button,
        SceneTransition.transitionTo target
    )
    {
        if (button == null)
            return;


        button.gameObject.SetActive(false);

        button.interactable = false;


        button.onClick.AddListener(
            () =>
            {
                if (isTransitioning)
                    return;

                isTransitioning = true;

                transition.StartTransition(
                    target
                );
            }
        );
    }


    private void PrepareSurvivalButton(
        Button button
    )
    {
        if (button == null)
            return;


        button.gameObject.SetActive(false);

        button.interactable = false;


        button.onClick.AddListener(
            OpenSurvivalMenu
        );
    }


    // =========================================================
    // PREPARE SURVIVAL MENU
    // =========================================================

    private void PrepareSurvivalMenu()
    {
        // Keep the existing four-slot Inspector array to preserve scene references.
        // Mobile v1 exposes only Solo and Back; Coop/Versus are intentionally hidden.
        if (
            survivalButtons == null ||
            survivalButtons.Length < 4
        )
        {
            Debug.LogError(
                "[MainMenu] Survival Buttons necesita conservar 4 referencias " +
                "en este orden: 0 = Solo, 1 = Coop (oculto), " +
                "2 = Versus (oculto), 3 = Back."
            );

            return;
        }

        if (survivalButtons[0] != null)
        {
            survivalButtons[0].onClick.RemoveListener(StartSoloSurvival);
            survivalButtons[0].onClick.AddListener(StartSoloSurvival);
        }

        // This branch is the Mobile Single Player build. Keep the serialized
        // references but remove unsupported modes from the visible UI.
        HideUnsupportedSurvivalButton(survivalButtons[1]);
        HideUnsupportedSurvivalButton(survivalButtons[2]);

        if (survivalButtons[3] != null)
        {
            survivalButtons[3].onClick.RemoveListener(CloseSurvivalMenu);
            survivalButtons[3].onClick.AddListener(CloseSurvivalMenu);
        }

        SetSurvivalButtonsInteractable(false);
    }

    private void StartSoloSurvival()
    {
        StartSurvival(SurvivalMode.Solo);
    }

    private static void HideUnsupportedSurvivalButton(Button button)
    {
        if (button == null)
            return;

        button.interactable = false;
        button.gameObject.SetActive(false);
    }


    private void SetSurvivalButtonsInteractable(
        bool value
    )
    {
        if (survivalButtons == null)
            return;


        foreach (
            Button button
            in survivalButtons
        )
        {
            if (button != null)
            {
                button.interactable =
                    value;
            }
        }
    }


    // =========================================================
    // EVENTS
    // =========================================================

    private void OnEnable()
    {
        onEnterMenuBinding =
            new EventBinding<OnEnterMenuEvent>(
                OnEnterMenu
            );


        EventBus<OnEnterMenuEvent>
            .Register(
                onEnterMenuBinding
            );

        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
    }


    private void OnDisable()
    {
        EventBus<OnEnterMenuEvent>
            .Deregister(
                onEnterMenuBinding
            );

        LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;

        if (storyLabelLocalizationCoroutine != null)
        {
            StopCoroutine(storyLabelLocalizationCoroutine);
            storyLabelLocalizationCoroutine = null;
        }

        StopLoadingAnimation(firstVideoLoadingText, ref firstLoadingTextCoroutine);

        if (modeSelectVideo != null)
        {
            modeSelectVideo.Stop();
            modeVideoPreparationRequested = false;
        }


        if (firstBackgroundVideo != null)
        {
            firstBackgroundVideo.Stop();
        }


        if (menuTransitionRoutine != null)
        {
            StopCoroutine(menuTransitionRoutine);
            menuTransitionRoutine = null;
        }

        if (entrySequenceRoutine != null)
        {
            StopCoroutine(entrySequenceRoutine);
            entrySequenceRoutine = null;
        }

        if (modeVideoPreparationCoroutine != null)
        {
            StopCoroutine(modeVideoPreparationCoroutine);
            modeVideoPreparationCoroutine = null;
        }

        DOTween.Kill(this);
        if (pressAnyKeyCanvasGroup != null) DOTween.Kill(pressAnyKeyCanvasGroup);
        if (firstBackgroundRawImage != null) DOTween.Kill(firstBackgroundRawImage);
        if (modeSelectRawImage != null) DOTween.Kill(modeSelectRawImage);
        if (modeVideoLoadingImage != null) DOTween.Kill(modeVideoLoadingImage);
        if (firstVideoLoadingImage != null) DOTween.Kill(firstVideoLoadingImage);
        if (survivalMenuGroup != null) DOTween.Kill(survivalMenuGroup);
        if (mainButtonCanvasGroups != null)
        {
            foreach (CanvasGroup group in mainButtonCanvasGroups)
            {
                if (group != null) DOTween.Kill(group);
            }
        }
    }


    // =========================================================
    // INPUT
    // =========================================================

    private void Update()
    {
        if (!canAcceptInitialInput || isMenuActive || isTransitioning)
            return;

        if (!WasPressAnyKeyInputPressedThisFrame())
            return;

        canAcceptInitialInput = false;
        isTransitioning = true;
        entrySequenceRoutine = StartCoroutine(ModeSelectionSequence());
    }

    /// <summary>
    /// Accepts the original keyboard shortcut and equivalent pointer/touch input
    /// while the initial Press Any Key screen is visible.
    /// Menu buttons remain handled by Unity UI Button + EventSystem.
    /// </summary>
    private static bool WasPressAnyKeyInputPressedThisFrame()
    {
        bool keyboardPressed =
            Keyboard.current != null &&
            Keyboard.current.anyKey.wasPressedThisFrame;

        bool mousePressed =
            Mouse.current != null &&
            Mouse.current.leftButton.wasPressedThisFrame;

        bool touchPressed =
            Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.wasPressedThisFrame;

        bool gamepadPressed =
            Gamepad.current != null &&
            (
                Gamepad.current.buttonSouth.wasPressedThisFrame ||
                Gamepad.current.startButton.wasPressedThisFrame
            );

        return keyboardPressed || mousePressed || touchPressed || gamepadPressed;
    }


    // =========================================================
    // ENTER MENU
    // =========================================================

    private void OnEnterMenu(
        OnEnterMenuEvent e
    )
    {
        RefreshStoryButtonLabel();

        // Consume the return hint even though every re-entry after the first
        // session intro now goes directly to mode selection.
        if (GameManager.Instance != null)
            GameManager.Instance.ConsumeModeSelectionOnNextMenuLoad();

        if (entrySequenceRoutine != null)
            return;

        if (modeVideoPreparationCoroutine != null)
        {
            StopCoroutine(modeVideoPreparationCoroutine);
            modeVideoPreparationCoroutine = null;
        }

        // A previous scene transition may have left the menu controller in a
        // transitioning state when this object is reused across scene loads.
        isTransitioning = false;
        isMenuActive = false;
        isSurvivalMenuActive = false;
        canAcceptInitialInput = false;

        if (!hasPlayedInitialIntroThisSession)
            entrySequenceRoutine = StartCoroutine(InitialIntroSequence());
        else
            entrySequenceRoutine = StartCoroutine(ReturnToModeSelectionSequence());
    }

    /// <summary>
    /// First entry in an application session: black loading screen, prepared
    /// intro video fade-in, then a fade-in of the Press To Start prompt.
    /// </summary>
    private IEnumerator InitialIntroSequence()
    {
        hasPlayedInitialIntroThisSession = true;
        isMenuActive = false;
        isTransitioning = true;
        canAcceptInitialInput = false;

        SetMainButtonsVisible(false);
        SetMainButtonsInteractable(false);

        if (indicator != null) indicator.SetActive(false);
        if (survivalIndicator != null) survivalIndicator.SetActive(false);
        if (survivalMenuGroup != null)
        {
            survivalMenuGroup.alpha = 0f;
            survivalMenuGroup.interactable = false;
            survivalMenuGroup.blocksRaycasts = false;
        }
        SetSurvivalButtonsInteractable(false);

        if (pressAnyKeyRawImage != null)
        {
            if (pressAnyKeyCanvasGroup == null)
                pressAnyKeyCanvasGroup = pressAnyKeyRawImage.GetComponent<CanvasGroup>() ??
                                         pressAnyKeyRawImage.gameObject.AddComponent<CanvasGroup>();
            pressAnyKeyCanvasGroup.alpha = 0f;
            pressAnyKeyCanvasGroup.interactable = false;
            pressAnyKeyCanvasGroup.blocksRaycasts = false;
            pressAnyKeyRawImage.gameObject.SetActive(false);
        }

        if (firstBackgroundRawImage != null)
        {
            firstBackgroundRawImage.gameObject.SetActive(false);
            Color color = firstBackgroundRawImage.color;
            color.a = 0f;
            firstBackgroundRawImage.color = color;
        }

        if (modeSelectRawImage != null)
        {
            modeSelectRawImage.gameObject.SetActive(false);
            Color color = modeSelectRawImage.color;
            color.a = 0f;
            modeSelectRawImage.color = color;
            modeSelectRawImage.raycastTarget = false;
        }
        if (modeVideoLoadingImage != null)
            modeVideoLoadingImage.gameObject.SetActive(false);

        if (firstVideoLoadingImage != null)
        {
            firstVideoLoadingImage.raycastTarget = false;
            firstVideoLoadingImage.gameObject.SetActive(true);
            SetImageAlpha(firstVideoLoadingImage, 1f);
        }
        bool videoReady = false;
        if (firstBackgroundVideo != null && firstBackgroundRawImage != null &&
            firstBackgroundVideo.clip != null)
        {
            float elapsed = 0f;
            while (!firstBackgroundVideo.isPrepared && elapsed < videoPrepareTimeout)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            videoReady = firstBackgroundVideo.isPrepared;
        }
        else
        {
            Debug.LogWarning(
                "[MainMenu] Intro video or RenderTexture target is not configured. The start prompt will use the black background.",
                this);
        }

        StopLoadingAnimation(firstVideoLoadingText, ref firstLoadingTextCoroutine);
        if (firstVideoLoadingImage != null)
            firstVideoLoadingImage.gameObject.SetActive(false);

        if (videoReady)
        {
            firstBackgroundRawImage.raycastTarget = false;
            firstBackgroundRawImage.gameObject.SetActive(true);
            Color color = firstBackgroundRawImage.color;
            color.a = 0f;
            firstBackgroundRawImage.color = color;

            firstBackgroundVideo.Play();
            yield return firstBackgroundRawImage
                .DOFade(1f, introVideoFadeDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .WaitForCompletion();
        }
        else if (firstBackgroundVideo != null)
        {
            Debug.LogWarning(
                "[MainMenu] Intro video did not prepare before timeout. Continuing with the black start screen.",
                this);
        }

        if (pressAnyKeyRawImage != null)
        {
            pressAnyKeyRawImage.gameObject.SetActive(true);
            pressAnyKeyCanvasGroup.alpha = 0f;
            yield return pressAnyKeyCanvasGroup
                .DOFade(1f, promptFadeDuration)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .WaitForCompletion();

            pressAnyKeyCanvasGroup
                .DOFade(promptPulseMinimumAlpha, promptPulseDuration)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetUpdate(true);
        }
        else
        {
            Debug.LogWarning("[MainMenu] Press To Start visual is not assigned. The start input will still be enabled.", this);
        }

        canAcceptInitialInput = true;
        isTransitioning = false;
        entrySequenceRoutine = null;
    }

    /// <summary>
    /// Re-entry in the same application session: skip the intro and show the
    /// mode-selection menu directly. Button input is unlocked after its fade.
    /// </summary>
    private IEnumerator ReturnToModeSelectionSequence()
    {
        isTransitioning = true;
        isMenuActive = false;
        canAcceptInitialInput = false;

        if (firstBackgroundVideo != null) firstBackgroundVideo.Stop();
        if (firstBackgroundRawImage != null) firstBackgroundRawImage.gameObject.SetActive(false);
        if (pressAnyKeyRawImage != null) pressAnyKeyRawImage.gameObject.SetActive(false);
        if (firstVideoLoadingImage != null) firstVideoLoadingImage.gameObject.SetActive(false);
        StopLoadingAnimation(firstVideoLoadingText, ref firstLoadingTextCoroutine);

        if (indicator != null) indicator.SetActive(false);
        if (survivalIndicator != null) survivalIndicator.SetActive(false);
        if (survivalMenuGroup != null)
        {
            survivalMenuGroup.alpha = 0f;
            survivalMenuGroup.interactable = false;
            survivalMenuGroup.blocksRaycasts = false;
        }
        SetSurvivalButtonsInteractable(false);

        if (modeSelectVideo != null)
        {
            modeSelectVideo.Stop();
            modeVideoPreparationRequested = false;
        }
        if (modeSelectRawImage != null)
        {
            modeSelectRawImage.raycastTarget = false;
            modeSelectRawImage.gameObject.SetActive(false);
            Color color = modeSelectRawImage.color;
            color.a = 0f;
            modeSelectRawImage.color = color;
        }

        if (modeVideoLoadingImage != null)
        {
            modeVideoLoadingImage.raycastTarget = false;
            modeVideoLoadingImage.gameObject.SetActive(true);
            SetImageAlpha(modeVideoLoadingImage, 1f);
        }

        RefreshStoryButtonLabel();
        SetMainButtonsVisible(true);
        SetMainButtonsAlpha(0f);
        SetMainButtonsInteractable(false);

        modeSelectionVideoRevealReady = false;
        if (modeSelectVideo != null && modeSelectRawImage != null)
            StartModeVideoPreparation();
        else
            modeSelectionVideoRevealReady = true;

        yield return WaitForMenuVideoRevealWindow();
        yield return FadeInMainButtons();

        if (menuAppearSFX != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(menuAppearSFX);

        SelectInitialMainButton();
        isMenuActive = true;
        isTransitioning = false;
        entrySequenceRoutine = null;
    }

    private void StartModeVideoPreparation()
    {
        if (modeVideoPreparationCoroutine != null)
            StopCoroutine(modeVideoPreparationCoroutine);

        modeVideoPreparationCoroutine = StartCoroutine(PrepareAndPlayModeSelectionVideo());
    }


    private IEnumerator PrepareAndPlayModeSelectionVideo()
    {
        if (modeSelectVideo == null || modeSelectRawImage == null)
        {
            modeSelectionVideoRevealReady = true;
            yield break;
        }

        if (modeSelectVideo.clip == null)
        {
            modeSelectionVideoRevealReady = true;
            Debug.LogWarning("[MainMenu] Mode-selection video clip is not assigned. Keeping the placeholder background.", this);
            yield break;
        }

        if (!modeSelectVideo.isPrepared && !modeVideoPreparationRequested)
        {
            modeVideoPreparationRequested = true;
            modeSelectVideo.Prepare();
        }

        float elapsed = 0f;
        while (!modeSelectVideo.isPrepared && elapsed < videoPrepareTimeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (!modeSelectVideo.isPrepared)
        {
            modeSelectionVideoRevealReady = true;
            Debug.LogWarning(
                "[MainMenu] Mode-selection video did not prepare before timeout. The buttons remain available over the placeholder.",
                this);
            yield break;
        }

        modeSelectionVideoRevealReady = true;
        if (isSurvivalMenuActive || (isMenuActive && isTransitioning))
            yield break;

        modeSelectRawImage.raycastTarget = false;
        modeSelectRawImage.gameObject.SetActive(true);
        Color color = modeSelectRawImage.color;
        color.a = 0f;
        modeSelectRawImage.color = color;

        modeSelectVideo.Play();

        Sequence videoReveal = DOTween.Sequence();
        videoReveal.SetUpdate(true);
        videoReveal.Join(
            modeSelectRawImage
                .DOFade(1f, introVideoFadeDuration)
                .SetEase(Ease.OutCubic));

        if (modeVideoLoadingImage != null)
        {
            videoReveal.Join(
                modeVideoLoadingImage
                    .DOFade(0f, introVideoFadeDuration)
                    .SetEase(Ease.OutQuad));
        }

        yield return videoReveal.WaitForCompletion();

        if (modeVideoLoadingImage != null)
            modeVideoLoadingImage.gameObject.SetActive(false);
    }



    // =========================================================
    // PRESS ANY KEY → MAIN MENU
    // =========================================================

    private IEnumerator WaitForMenuVideoRevealWindow()
    {
        float elapsed = 0f;
        while (!modeSelectionVideoRevealReady && elapsed < buttonRevealSyncTimeout)
        {
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
    }


    private IEnumerator ModeSelectionSequence()
    {
        canAcceptInitialInput = false;

        // Fade out the intro video and prompt together.
        if (pressAnyKeyCanvasGroup != null)
            DOTween.Kill(pressAnyKeyCanvasGroup);

        Sequence exitSequence = DOTween.Sequence();
        exitSequence.SetUpdate(true);
        if (firstBackgroundRawImage != null && firstBackgroundRawImage.gameObject.activeInHierarchy)
            exitSequence.Join(firstBackgroundRawImage.DOFade(0f, 0.35f).SetEase(Ease.InQuad));
        if (pressAnyKeyCanvasGroup != null && pressAnyKeyRawImage != null && pressAnyKeyRawImage.gameObject.activeInHierarchy)
            exitSequence.Join(pressAnyKeyCanvasGroup.DOFade(0f, 0.25f).SetEase(Ease.InQuad));
        if (exitSequence.Duration() > 0f)
            yield return exitSequence.WaitForCompletion();
        else
            exitSequence.Kill();

        if (firstBackgroundRawImage != null)
            firstBackgroundRawImage.gameObject.SetActive(false);
        if (firstBackgroundVideo != null)
            firstBackgroundVideo.Stop();
        if (pressAnyKeyRawImage != null)
            pressAnyKeyRawImage.gameObject.SetActive(false);
        if (firstVideoLoadingImage != null)
            firstVideoLoadingImage.gameObject.SetActive(false);
        StopLoadingAnimation(firstVideoLoadingText, ref firstLoadingTextCoroutine);

        // The placeholder stays visible while the main menu video prepares.
        if (modeVideoLoadingImage != null)
        {
            modeVideoLoadingImage.raycastTarget = false;
            modeVideoLoadingImage.gameObject.SetActive(true);
            SetImageAlpha(modeVideoLoadingImage, 1f);
        }

        RefreshStoryButtonLabel();
        SetMainButtonsVisible(true);
        SetMainButtonsAlpha(0f);
        SetMainButtonsInteractable(false);

        // Start the video reveal first. If it is already prepared, its fade and
        // the button fade begin together. Slow preparation never blocks the menu.
        modeSelectionVideoRevealReady = false;
        if (modeSelectVideo != null && modeSelectRawImage != null)
            StartModeVideoPreparation();
        else
        {
            modeSelectionVideoRevealReady = true;
            Debug.LogWarning("[MainMenu] Main menu video or RawImage is not assigned. Showing buttons over the placeholder.", this);
        }

        yield return WaitForMenuVideoRevealWindow();
        yield return FadeInMainButtons();

        if (menuAppearSFX != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(menuAppearSFX);

        SelectInitialMainButton();
        isMenuActive = true;
        isTransitioning = false;
        entrySequenceRoutine = null;
    }



    // =========================================================
    // OPEN SURVIVAL MENU
    // =========================================================

    public void OpenSurvivalMenu()
    {
        if (
            isTransitioning ||
            menuTransitionRoutine != null
        )
        {
            return;
        }


        menuTransitionRoutine =
            StartCoroutine(
                OpenSurvivalMenuSequence()
            );
    }


    private IEnumerator OpenSurvivalMenuSequence()
    {
        isTransitioning = true;
        isSurvivalMenuActive = true;


        // -----------------------------------------------------
        // DISABLE MAIN INPUT
        // -----------------------------------------------------

        SetMainButtonsInteractable(
            false
        );


        if (indicator != null)
        {
            indicator.SetActive(false);
        }


        // -----------------------------------------------------
        // HIDE MAIN BUTTONS
        // -----------------------------------------------------

        SetMainButtonsVisible(
            false
        );


        // -----------------------------------------------------
        // SURVIVAL PANEL
        // -----------------------------------------------------

        if (survivalMenuGroup != null)
        {
            survivalMenuGroup.alpha = 0f;

            survivalMenuGroup.interactable =
                false;

            survivalMenuGroup.blocksRaycasts =
                false;
        }


        // -----------------------------------------------------
        // CROSS FADE
        // -----------------------------------------------------

        Sequence sequence =
            DOTween.Sequence();


        if (modeSelectRawImage != null)
        {
            sequence.Join(
                modeSelectRawImage
                    .DOFade(
                        0f,
                        survivalMenuFadeDuration
                    )
            );
        }


        if (survivalMenuGroup != null)
        {
            sequence.Join(
                survivalMenuGroup
                    .DOFade(
                        1f,
                        survivalMenuFadeDuration
                    )
            );
        }

        if (modeVideoLoadingImage != null && modeVideoLoadingImage.gameObject.activeInHierarchy)
        {
            sequence.Join(
                modeVideoLoadingImage.DOFade(0f, survivalMenuFadeDuration)
            );
        }


        yield return sequence
            .SetEase(Ease.InOutQuad)
            .WaitForCompletion();

        if (modeVideoLoadingImage != null)
            modeVideoLoadingImage.gameObject.SetActive(false);


        // -----------------------------------------------------
        // PAUSE MAIN VIDEO
        // -----------------------------------------------------

        if (
            modeSelectVideo != null &&
            modeSelectVideo.isPlaying
        )
        {
            modeSelectVideo.Pause();
        }


        // -----------------------------------------------------
        // ENABLE SURVIVAL UI
        // -----------------------------------------------------

        if (survivalMenuGroup != null)
        {
            survivalMenuGroup.interactable =
                true;

            survivalMenuGroup.blocksRaycasts =
                true;
        }


        SetSurvivalButtonsInteractable(
            true
        );


        yield return null;

        Canvas.ForceUpdateCanvases();


        if (
            survivalNavigation != null &&
            survivalButtons != null &&
            survivalButtons.Length > 0 &&
            survivalButtons[0] != null
        )
        {
            survivalNavigation.AssignButton(
                survivalButtons[0].gameObject
            );


            Debug.Log(
                $"[MainMenu] Survival selected → " +
                $"{survivalButtons[0].gameObject.name}"
            );
        }


        menuTransitionRoutine = null;

        isTransitioning = false;
    }


    // =========================================================
    // CLOSE SURVIVAL MENU
    // =========================================================

    public void CloseSurvivalMenu()
    {
        if (
            isTransitioning ||
            menuTransitionRoutine != null
        )
        {
            return;
        }


        menuTransitionRoutine =
            StartCoroutine(
                CloseSurvivalMenuSequence()
            );
    }


    private IEnumerator CloseSurvivalMenuSequence()
    {
        isTransitioning = true;


        // -----------------------------------------------------
        // DISABLE SURVIVAL
        // -----------------------------------------------------

        SetSurvivalButtonsInteractable(
            false
        );


        if (survivalMenuGroup != null)
        {
            survivalMenuGroup.interactable =
                false;

            survivalMenuGroup.blocksRaycasts =
                false;
        }


        if (survivalIndicator != null)
        {
            survivalIndicator.SetActive(false);
        }


        // -----------------------------------------------------
        // MAIN VIDEO
        // -----------------------------------------------------

        if (modeSelectRawImage != null)
        {
            modeSelectRawImage.gameObject.SetActive(true);
            Color rawColor = modeSelectRawImage.color;
            rawColor.a = 0f;
            modeSelectRawImage.color = rawColor;
        }


        if (modeSelectVideo != null)
        {
            /*
             * Ya fue preparado al iniciar el menú.
             */
            if (!modeSelectVideo.isPrepared)
                yield return WaitForVideoPrepared(modeSelectVideo);

            if (modeSelectVideo.isPrepared)
                modeSelectVideo.Play();
        }


        // -----------------------------------------------------
        // CROSS FADE
        // -----------------------------------------------------

        Sequence sequence =
            DOTween.Sequence();


        if (survivalMenuGroup != null)
        {
            sequence.Join(
                survivalMenuGroup
                    .DOFade(
                        0f,
                        survivalMenuFadeDuration
                    )
            );
        }


        if (modeSelectRawImage != null)
        {
            sequence.Join(
                modeSelectRawImage
                    .DOFade(
                        1f,
                        survivalMenuFadeDuration
                    )
            );
        }

        if (modeVideoLoadingImage != null && modeVideoLoadingImage.gameObject.activeInHierarchy)
        {
            sequence.Join(
                modeVideoLoadingImage.DOFade(0f, survivalMenuFadeDuration)
            );
        }


        yield return sequence
            .SetEase(Ease.InOutQuad)
            .WaitForCompletion();


        if (modeVideoLoadingImage != null)
            modeVideoLoadingImage.gameObject.SetActive(false);

        // -----------------------------------------------------
        // MAIN BUTTONS
        // -----------------------------------------------------

        yield return FadeInMainButtons();


        if (
            navigation != null &&
            buttons != null &&
            buttons.Length > 1 &&
            buttons[1] != null
        )
        {
            navigation.AssignButton(buttons[1].gameObject);
        }


        menuTransitionRoutine = null;
        isSurvivalMenuActive = false;

        isTransitioning = false;
    }


    // =========================================================
    // START SURVIVAL
    // =========================================================

    private void StartSurvival(
        SurvivalMode selectedMode
    )
    {
        if (isTransitioning)
            return;


        isTransitioning = true;


        SurvivalRunConfig.SetMode(
            selectedMode
        );


        Debug.Log(
            $"[MainMenu] Survival Mode → " +
            $"{selectedMode}"
        );


        switch (selectedMode)
        {
            case SurvivalMode.Solo:

                transition.StartTransition(
                    SceneTransition.transitionTo.Survival
                );

                break;


            case SurvivalMode.Coop:

                transition.StartTransition(
                    SceneTransition.transitionTo.SurvivalCoop
                );

                break;


            case SurvivalMode.Versus:

                transition.StartTransition(
                    SceneTransition.transitionTo.SurvivalCoop
                );

                break;
        }
    }


    // =========================================================
    // MAIN BUTTON HELPERS
    // =========================================================

    private void SetMainButtonsVisible(
        bool value
    )
    {
        if (buttons == null)
            return;


        foreach (
            Button button
            in buttons
        )
        {
            if (button != null)
            {
                button.gameObject.SetActive(value);
                if (!value)
                {
                    button.interactable = false;
                    CanvasGroup group = button.GetComponent<CanvasGroup>();
                    if (group != null)
                    {
                        group.interactable = false;
                        group.blocksRaycasts = false;
                    }
                }
            }
        }
    }


    private void SetMainButtonsInteractable(
        bool value
    )
    {
        if (buttons == null)
            return;

        if (mainButtonCanvasGroups == null || mainButtonCanvasGroups.Length != buttons.Length)
            CacheMainButtonCanvasGroups();

        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button != null)
                button.interactable = value;

            CanvasGroup group = mainButtonCanvasGroups != null && i < mainButtonCanvasGroups.Length
                ? mainButtonCanvasGroups[i]
                : null;
            if (group != null)
            {
                group.interactable = value;
                group.blocksRaycasts = value;
            }
        }
    }

    private void SetMainButtonsAlpha(float alpha)
    {
        if (mainButtonCanvasGroups == null)
            return;

        foreach (CanvasGroup group in mainButtonCanvasGroups)
        {
            if (group != null)
                group.alpha = alpha;
        }
    }

    private IEnumerator FadeInMainButtons()
    {
        if (buttons == null)
            yield break;

        if (mainButtonCanvasGroups == null || mainButtonCanvasGroups.Length != buttons.Length)
            CacheMainButtonCanvasGroups();

        SetMainButtonsVisible(true);
        SetMainButtonsInteractable(false);

        Sequence sequence = DOTween.Sequence();
        sequence.SetUpdate(true);
        int tweenCount = 0;

        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            CanvasGroup group = mainButtonCanvasGroups != null && i < mainButtonCanvasGroups.Length
                ? mainButtonCanvasGroups[i]
                : null;

            if (button == null || group == null)
                continue;

            Transform buttonTransform = button.transform;
            Vector3 targetScale = buttonTransform.localScale;
            Vector3 startScale = targetScale * mainMenuButtonStartScale;
            float startTime = i * mainMenuButtonStagger;

            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            buttonTransform.localScale = startScale;

            sequence.Insert(startTime, group.DOFade(1f, mainMenuButtonFadeDuration).SetEase(Ease.OutCubic));
            sequence.Insert(startTime, buttonTransform.DOScale(targetScale, mainMenuButtonFadeDuration).SetEase(Ease.OutBack));
            tweenCount++;
        }

        if (tweenCount > 0)
            yield return sequence.WaitForCompletion();
        else
            sequence.Kill();

        SetMainButtonsInteractable(true);
    }

    private void SelectInitialMainButton()
    {
        if (navigation == null || buttons == null || buttons.Length == 0 || buttons[0] == null)
            return;

        navigation.AssignButton(buttons[0].gameObject);
    }



}
