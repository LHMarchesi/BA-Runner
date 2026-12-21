using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class LevelManager : MonoBehaviour
{
    public LevelStage CurrentStage => currentStage;

    [SerializeField] private ProgessBar progessBar;
    [SerializeField] private Transform signSpawnTransfomr;
    [SerializeField] private ObstacleConfig singConfig;
    [SerializeField] private LevelStage currentStage;
    [SerializeField] private WorldSpeed WorldSpeed;

    private float levelProgession;
    private float completionTime;
    private bool levelCompleted;
    private int currentStageIndex;
    private LevelModeDefinition currentModeDefinition;
    private bool initializedForCurrentScene;

    private List<LevelStage> ActiveStages
    {
        get
        {
            if (currentModeDefinition != null &&
                currentModeDefinition.stages != null &&
                currentModeDefinition.stages.Count > 0)
                return currentModeDefinition.stages;

            return currentLevel != null ? currentLevel.stages : null;
        }
    }

    private float ActiveMaxProgression
    {
        get
        {
            if (currentModeDefinition != null && currentModeDefinition.maxLevelProgression > 0f)
                return currentModeDefinition.maxLevelProgression;

            return currentLevel != null ? currentLevel.maxLevelProgession : 0f;
        }
    }

    private EnvironmentProfile ResolveStageEnvironment(LevelStage stage, int stageIndex)
    {
        if (stage != null && stage.environment != null)
            return stage.environment;

        // New Game+ can inherit the Story environment at the matching stage index.
        // If neither variant has a profile, LevelManager preserves the active environment.
        if (ProgressionManager.Instance != null &&
            ProgressionManager.Instance.IsNewGamePlusActive &&
            currentLevel != null)
        {
            LevelModeDefinition storyDefinition =
                ProgressionManager.Instance.GetModeDefinition(currentLevel, CampaignMode.Story);

            if (storyDefinition != null && storyDefinition.stages != null &&
                stageIndex >= 0 && stageIndex < storyDefinition.stages.Count)
            {
                LevelStage storyStage = storyDefinition.stages[stageIndex];
                if (storyStage != null && storyStage.environment != null)
                    return storyStage.environment;
            }

            // Compatibility fallback for Story content not yet migrated to mode definitions.
            if (currentLevel.stages != null && stageIndex >= 0 && stageIndex < currentLevel.stages.Count)
                return currentLevel.stages[stageIndex]?.environment;
        }

        return null;
    }

    private EventBinding<OnLevelUpdateEvent> onLevelUpdateBinding;
    private EventBinding<OnLevelStartEvent> onLevelStartBinding;

    private Level_Scriptable currentLevel =>
        ProgressionManager.Instance != null
            ? ProgressionManager.Instance.CurrentLevel
            : null;

    private void OnEnable()
    {
        initializedForCurrentScene = false;
        onLevelStartBinding = new EventBinding<OnLevelStartEvent>(OnLevelStart);
        EventBus<OnLevelStartEvent>.Register(onLevelStartBinding);

        onLevelUpdateBinding = new EventBinding<OnLevelUpdateEvent>(OnLevelUpdate);
        EventBus<OnLevelUpdateEvent>.Register(onLevelUpdateBinding);
    }

    private void OnDisable()
    {
        if (onLevelStartBinding != null)
            EventBus<OnLevelStartEvent>.Deregister(onLevelStartBinding);

        if (onLevelUpdateBinding != null)
            EventBus<OnLevelUpdateEvent>.Deregister(onLevelUpdateBinding);
    }

    private void Start()
    {
        // GameplayState normally raises OnLevelStart after the gameplay scene loads.
        // If this manager missed that event during a scene re-entry (for example,
        // resuming a Gameplay checkpoint), recover once before RoadSegmentController
        // begins its first Update (it runs at execution order 100).
        if (!initializedForCurrentScene &&
            GameManager.Instance != null &&
            GameManager.Instance.CurrentState == GameState.Playing)
        {
            Debug.LogWarning(
                "[LevelManager] OnLevelStartEvent was not received before Start. " +
                "Running the scene-entry initialization fallback.", this);
            InitializeCurrentLevel("LevelManager.Start fallback");
        }
    }

    private void OnLevelUpdate(OnLevelUpdateEvent e)
    {
        IncreaseLevelProgression();
        CheckStageProgress();
        e.levelProgession = levelProgession;
    }

    private SpeedData ResolveStageSpeedData(LevelStage stage, int stageIndex, out string source)
    {
        source = "active stage";
        if (stage != null && IsUsableSpeedData(stage.speedData))
            return stage.speedData;

        ProgressionManager progression = ProgressionManager.Instance;
        Level_Scriptable level = currentLevel;
        if (progression == null || level == null)
            return null;

        // NG+ stages may intentionally inherit Story speed when their own override is empty.
        if (progression.IsNewGamePlusActive)
        {
            LevelModeDefinition storyDefinition = progression.GetModeDefinition(level, CampaignMode.Story);
            if (storyDefinition != null && storyDefinition.stages != null &&
                stageIndex >= 0 && stageIndex < storyDefinition.stages.Count)
            {
                LevelStage storyStage = storyDefinition.stages[stageIndex];
                if (storyStage != null && IsUsableSpeedData(storyStage.speedData))
                {
                    source = "Story mode definition fallback";
                    return storyStage.speedData;
                }
            }
        }

        // Legacy level stages remain the compatibility source for existing Story content
        // and for template NG+ assets that have not been authored yet.
        if (level.stages != null && stageIndex >= 0 && stageIndex < level.stages.Count)
        {
            LevelStage legacyStage = level.stages[stageIndex];
            if (legacyStage != null && IsUsableSpeedData(legacyStage.speedData))
            {
                source = "legacy Level_Scriptable fallback";
                return legacyStage.speedData;
            }
        }

        return null;
    }

    private static bool IsUsableSpeedData(SpeedData speedData)
    {
        return speedData != null &&
               speedData.baseWorldSpeed > 0.0001f &&
               !float.IsNaN(speedData.baseWorldSpeed) &&
               !float.IsInfinity(speedData.baseWorldSpeed);
    }

    private void OnLevelStart(OnLevelStartEvent e)
    {
        InitializeCurrentLevel("OnLevelStartEvent");
    }

    private void InitializeCurrentLevel(string initializationSource)
    {
        if (initializedForCurrentScene)
        {
            Debug.Log(
                $"[LevelManager] Duplicate level initialization ignored. Source={initializationSource}.",
                this);
            return;
        }

        Level_Scriptable level = currentLevel;
        currentModeDefinition = ProgressionManager.Instance != null
            ? ProgressionManager.Instance.CurrentModeDefinition
            : null;

        List<LevelStage> stages = ActiveStages;
        if (level == null || stages == null || stages.Count == 0)
        {
            Debug.LogError(
                $"[LevelManager] Current level has no configured stages. " +
                $"Campaign={ProgressionManager.Instance?.ActiveCampaignMode}, " +
                $"Level={level?.LevelID ?? "NULL"}, " +
                $"ModeDefinition={currentModeDefinition?.name ?? "LEGACY"}, " +
                $"LegacyStages={level?.stages?.Count ?? 0}, " +
                $"ActiveStages={stages?.Count ?? 0}, Source={initializationSource}.",
                this);
            return;
        }

        levelProgession = 0f;
        completionTime = 0f;
        currentStageIndex = 0;
        levelCompleted = false;
        currentStage = stages[0];

        SpeedData initialSpeedData = ResolveStageSpeedData(
            currentStage,
            currentStageIndex,
            out string speedSource);

        if (WorldSpeed == null)
        {
            Debug.LogError(
                $"[LevelManager] WorldSpeed reference is missing. " +
                $"Campaign={ProgressionManager.Instance?.ActiveCampaignMode}, " +
                $"Level={level.LevelID}, Source={initializationSource}.", this);
        }
        else if (initialSpeedData == null)
        {
            SpeedData activeStageSpeed = currentStage != null ? currentStage.speedData : null;
            SpeedData legacyStageSpeed = level.stages != null && level.stages.Count > 0
                ? level.stages[0]?.speedData
                : null;

            Debug.LogError(
                $"[LevelManager] No valid SpeedData for level start. " +
                $"Campaign={ProgressionManager.Instance?.ActiveCampaignMode}, " +
                $"Level={level.LevelID}, ModeDefinition={currentModeDefinition?.name ?? "LEGACY"}, " +
                $"StageIndex=0, Stage={currentStage?.stageName ?? "NULL"}, " +
                $"ActiveStageSpeed={activeStageSpeed?.name ?? "NULL"}, " +
                $"LegacyStageSpeed={legacyStageSpeed?.name ?? "NULL"}, " +
                $"ModeStageCount={currentModeDefinition?.stages?.Count ?? 0}, " +
                $"LegacyStageCount={level.stages?.Count ?? 0}, " +
                $"Source={initializationSource}.", this);
        }
        else
        {
            WorldSpeed.SetSpeedData(initialSpeedData);
            Debug.Log(
                $"[LevelManager] WorldSpeed initialized | " +
                $"Campaign={ProgressionManager.Instance?.ActiveCampaignMode} | " +
                $"Level={level.LevelID} | Stage={currentStage.stageName} | " +
                $"SpeedData={initialSpeedData.name} | Source={speedSource} | " +
                $"BaseSpeed={initialSpeedData.baseWorldSpeed:0.###} | " +
                $"Init={initializationSource}.", this);
        }

        RaiseEnvironmentChanged(ResolveStageEnvironment(currentStage, currentStageIndex));

        EventBus<OnRoadStageChanged>.Raise(
            new OnRoadStageChanged { stage = currentStage });

        ShowSpeedSign(currentStage);
        initializedForCurrentScene = true;
    }

    private void CheckStageProgress()
    {
        Level_Scriptable level = currentLevel;
        List<LevelStage> stages = ActiveStages;
        float maxProgression = ActiveMaxProgression;
        if (level == null || stages == null)
            return;

        if (currentStageIndex >= stages.Count - 1)
            return;

        if (maxProgression <= 0f)
            return;

        float normalized = levelProgession / maxProgression;
        LevelStage nextStage = stages[currentStageIndex + 1];

        if (normalized >= nextStage.progressionRequired)
        {
            currentStageIndex++;
            currentStage = nextStage;

            RaiseEnvironmentChanged(ResolveStageEnvironment(nextStage, currentStageIndex));

            EventBus<OnRoadStageChanged>.Raise(
                new OnRoadStageChanged { stage = nextStage });

            SpeedData nextSpeedData = ResolveStageSpeedData(nextStage, currentStageIndex, out string speedSource);
            if (WorldSpeed != null && nextSpeedData != null)
            {
                WorldSpeed.SetSpeedData(nextSpeedData);
                Debug.Log(
                    $"[LevelManager] Stage speed updated | Campaign={ProgressionManager.Instance?.ActiveCampaignMode} | " +
                    $"Level={level.LevelID} | Stage={nextStage.stageName} | SpeedData={nextSpeedData.name} | Source={speedSource}", this);
            }
            else if (nextSpeedData == null)
            {
                Debug.Log(
                    $"[LevelManager] Stage '{nextStage.stageName}' has no SpeedData override. Keeping current WorldSpeed.", this);
            }

            ShowSpeedSign(nextStage);
        }
    }


    private void RaiseEnvironmentChanged(EnvironmentProfile profile)
    {
        // A stage without an EnvironmentProfile must preserve
        // the currently active environment and its running sequences.
        if (profile == null)
        {
            string stageName = currentStage != null
                ? currentStage.stageName
                : "Unknown";

            Debug.Log(
                $"[LevelManager] Stage '{stageName}' has no EnvironmentProfile. " +
                "Keeping the current environment and its running sequences.",
                this
            );

            return;
        }

        EventBus<OnRoadEnvironmentChanged>.Raise(
            new OnRoadEnvironmentChanged
            {
                environmentPreset = profile
            }
        );
    }


    private void ShowSpeedSign(LevelStage stage)
    {
        if (singConfig == null || singConfig.prefab == null || signSpawnTransfomr == null)
            return;

        Obstacle sign = Instantiate(
            singConfig.prefab.gameObject,
            signSpawnTransfomr
        ).GetComponent<Obstacle>();

        if (sign == null)
            return;

        TextMeshPro text = sign.GetComponentInChildren<TextMeshPro>();
        sign.Initialize(WorldSpeed, singConfig);

        if (text != null)
            text.text = stage.displayedSpeed.ToString();
    }

    private void IncreaseLevelProgression()
    {
        if (levelCompleted)
            return;

        Level_Scriptable level = currentLevel;
        float maxProgression = ActiveMaxProgression;
        if (level == null || currentStage == null || WorldSpeed == null || maxProgression <= 0f)
            return;

        completionTime += Time.deltaTime;

        if (levelProgession < maxProgression)
        {
            SpeedData speedData = currentStage.speedData;
            levelProgession += WorldSpeed.DistanceThisFrame;

            if (speedData != null)
            {
                float normalized = levelProgession / maxProgression;
                WorldSpeed.SetProgression(normalized);
            }

            if (progessBar != null)
                progessBar.UpdateProgess(levelProgession, maxProgression);
        }
        else
        {
            levelCompleted = true;

            bool isNewRecord =
                ProgressionManager.Instance.RegisterLevelCompletionTime(level, completionTime);

            Debug.Log(
                isNewRecord
                    ? "¡Nuevo mejor tiempo!"
                    : "Nivel completado sin nuevo récord."
            );

            EventBus<OnLevelCompletedEvent>.Raise(
                new OnLevelCompletedEvent
                {
                    stars = CalculateStars(completionTime),
                    completionTime = completionTime,
                    isNewRecord = isNewRecord
                });
        }
    }

    /// <summary>
    /// Developer shortcut: completes the active Story level immediately using
    /// a valid completion time that satisfies its configured five-star tier.
    /// It follows the normal completion event pipeline (UI, currency, saving).
    /// </summary>
    public bool DeveloperWinCurrentLevelWithFiveStars()
    {
        if (levelCompleted)
        {
            Debug.LogWarning("[DeveloperConsole] El nivel ya fue completado.", this);
            return false;
        }

        Level_Scriptable level = currentLevel;
        if (level == null || currentStage == null || ProgressionManager.Instance == null)
        {
            Debug.LogWarning(
                "[DeveloperConsole] No hay un nivel de Story activo para completar.",
                this
            );
            return false;
        }

        if (!TryGetFiveStarCompletionTime(level, out float debugCompletionTime))
        {
            Debug.LogError(
                $"[DeveloperConsole] '{level.name}' no tiene un requisito válido de 5 estrellas.",
                this
            );
            return false;
        }

        levelCompleted = true;
        completionTime = debugCompletionTime;
        levelProgession = Mathf.Max(levelProgession, ActiveMaxProgression);

        if (progessBar != null && ActiveMaxProgression > 0f)
            progessBar.UpdateProgess(levelProgession, ActiveMaxProgression);

        bool isNewRecord =
            ProgressionManager.Instance.RegisterLevelCompletionTime(level, completionTime);

        EventBus<OnLevelCompletedEvent>.Raise(
            new OnLevelCompletedEvent
            {
                stars = 5,
                completionTime = completionTime,
                isNewRecord = isNewRecord
            }
        );

        Debug.Log(
            $"[DeveloperConsole] Victoria instantánea: {level.name} | " +
            $"5 estrellas | tiempo de prueba {completionTime:F2}s | " +
            $"Nuevo récord: {isNewRecord}",
            this
        );

        return true;
    }

    private bool TryGetFiveStarCompletionTime(Level_Scriptable level, out float time)
    {
        time = 0f;
        if (level == null)
            return false;

        if (currentModeDefinition != null &&
            currentModeDefinition.TryGetFiveStarCompletionTime(out time))
            return true;

        if (level.starRequirements == null)
            return false;

        float fastestFiveStarThreshold = float.PositiveInfinity;
        foreach (StarRequirement requirement in level.starRequirements)
        {
            if (requirement == null || requirement.stars < 5 ||
                requirement.maxTime <= 0f ||
                float.IsNaN(requirement.maxTime) ||
                float.IsInfinity(requirement.maxTime))
                continue;

            fastestFiveStarThreshold = Mathf.Min(fastestFiveStarThreshold, requirement.maxTime);
        }

        if (float.IsInfinity(fastestFiveStarThreshold))
            return false;

        time = fastestFiveStarThreshold * 0.99f;
        if (time <= 0f)
            time = fastestFiveStarThreshold;

        return level.GetStarsForTime(time) >= 5;
    }

    private int CalculateStars(float time)
    {
        if (currentLevel == null)
            return 1;

        if (currentModeDefinition != null)
            return currentModeDefinition.GetStarsForTime(time);

        return currentLevel.GetStarsForTime(time);
    }
}
