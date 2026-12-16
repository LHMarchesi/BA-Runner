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

    private EventBinding<OnLevelUpdateEvent> onLevelUpdateBinding;
    private EventBinding<OnLevelStartEvent> onLevelStartBinding;

    private Level_Scriptable currentLevel =>
        ProgressionManager.Instance != null
            ? ProgressionManager.Instance.CurrentLevel
            : null;

    private void OnEnable()
    {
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

    private void OnLevelUpdate(OnLevelUpdateEvent e)
    {
        IncreaseLevelProgression();
        CheckStageProgress();
        e.levelProgession = levelProgession;
    }

    private void OnLevelStart(OnLevelStartEvent e)
    {
        Level_Scriptable level = currentLevel;

        if (level == null || level.stages == null || level.stages.Count == 0)
        {
            Debug.LogError("[LevelManager] Current level has no configured stages.", this);
            return;
        }

        levelProgession = 0f;
        completionTime = 0f;
        currentStageIndex = 0;
        levelCompleted = false;

        currentStage = level.stages[0];

        if (WorldSpeed != null && currentStage.speedData != null)
            WorldSpeed.SetSpeedData(currentStage.speedData);

        RaiseEnvironmentChanged(currentStage.environment);

        EventBus<OnRoadStageChanged>.Raise(
            new OnRoadStageChanged { stage = currentStage });

        ShowSpeedSign(currentStage);
    }

    private void CheckStageProgress()
    {
        Level_Scriptable level = currentLevel;
        if (level == null || level.stages == null)
            return;

        if (currentStageIndex >= level.stages.Count - 1)
            return;

        if (level.maxLevelProgession <= 0f)
            return;

        float normalized = levelProgession / level.maxLevelProgession;
        LevelStage nextStage = level.stages[currentStageIndex + 1];

        if (normalized >= nextStage.progressionRequired)
        {
            currentStageIndex++;
            currentStage = nextStage;

            RaiseEnvironmentChanged(nextStage.environment);

            EventBus<OnRoadStageChanged>.Raise(
                new OnRoadStageChanged { stage = nextStage });

            if (WorldSpeed != null && nextStage.speedData != null)
                WorldSpeed.SetSpeedData(nextStage.speedData);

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
        if (level == null || currentStage == null || WorldSpeed == null)
            return;

        completionTime += Time.deltaTime;

        if (levelProgession < level.maxLevelProgession)
        {
            SpeedData speedData = currentStage.speedData;
            levelProgession += WorldSpeed.DistanceThisFrame;

            if (speedData != null)
            {
                float normalized = levelProgession / level.maxLevelProgession;
                WorldSpeed.SetProgression(normalized);
            }

            if (progessBar != null)
                progessBar.UpdateProgess(levelProgession, level.maxLevelProgession);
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
        levelProgession = Mathf.Max(levelProgession, level.maxLevelProgession);

        if (progessBar != null && level.maxLevelProgession > 0f)
            progessBar.UpdateProgess(levelProgession, level.maxLevelProgession);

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
        if (level == null || level.starRequirements == null)
            return false;

        float fastestFiveStarThreshold = float.PositiveInfinity;

        foreach (StarRequirement requirement in level.starRequirements)
        {
            if (requirement == null || requirement.stars < 5 ||
                requirement.maxTime <= 0f ||
                float.IsNaN(requirement.maxTime) ||
                float.IsInfinity(requirement.maxTime))
                continue;

            fastestFiveStarThreshold =
                Mathf.Min(fastestFiveStarThreshold, requirement.maxTime);
        }

        if (float.IsInfinity(fastestFiveStarThreshold))
            return false;

        // Slightly under the configured threshold to avoid float-edge failures.
        time = fastestFiveStarThreshold * 0.99f;
        if (time <= 0f)
            time = fastestFiveStarThreshold;

        return level.GetStarsForTime(time) >= 5;
    }

    private int CalculateStars(float time)
    {
        if (currentLevel == null ||
            currentLevel.starRequirements == null ||
            currentLevel.starRequirements.Length == 0)
            return 1;

        int bestStars = 0;

        foreach (StarRequirement requirement in currentLevel.starRequirements)
        {
            if (requirement != null && time <= requirement.maxTime)
                bestStars = Mathf.Max(bestStars, requirement.stars);
        }

        return bestStars > 0 ? Mathf.Clamp(bestStars, 1, 5) : 1;
    }
}
