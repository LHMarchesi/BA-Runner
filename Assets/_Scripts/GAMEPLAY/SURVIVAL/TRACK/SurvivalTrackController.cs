using System;
using UnityEngine;

public class SurvivalTrackController : MonoBehaviour
{
    [Header("Road")]
    [SerializeField] private RoadConfig roadConfig;

    [Header("Systems")]
    [SerializeField] private WorldSpeed worldSpeed;
    [SerializeField] private SpawnManager spawnManager;
    [SerializeField] private ScoreSystem scoreSystem;

    [Header("Fallback")]
    [Tooltip("Used when the distance between two RoadSections cannot be calculated.")]
    [SerializeField] private float fallbackStageDistance = 100f;

    public int TotalStagesCompleted { get; private set; }
    public int CurrentSectionIndex { get; private set; }
    public RoadSection CurrentSection { get; private set; }
    public float CurrentStageProgress { get; private set; }
    public float CurrentStageTargetDistance { get; private set; }
    public float DistanceMultiplier { get; private set; } = 1f;

    public event Action<SurvivalTrackController> StageCompleted;

    private bool running;

    public void StartRun()
    {
        if (roadConfig == null ||
            roadConfig.sections == null ||
            roadConfig.sections.Count == 0)
        {
            Debug.LogError($"[{gameObject.name}] RoadConfig inválido.", this);
            return;
        }

        TotalStagesCompleted = 0;
        CurrentSectionIndex = 0;
        CurrentStageProgress = 0f;
        DistanceMultiplier = 1f;

        if (worldSpeed != null)
            worldSpeed.ResetSurvivalModifiers();

        if (scoreSystem != null)
            scoreSystem.ResetScore();

        running = true;
        ApplyCurrentSection();
    }

    private void Update()
    {
        if (!running || worldSpeed == null || worldSpeed.IsFrozen)
            return;

        float boostImpact = Mathf.Pow(worldSpeed.PlayerBoostMultiplier, 1.5f);

        float baseDelta =
            Time.deltaTime *
            boostImpact *
            worldSpeed.CurrentWorldSpeed;

        if (baseDelta <= 0f)
            return;

        // Overcharge changes effective distance. The same value drives the
        // displayed Distance, ScoreSystem and stage thresholds, as designed.
        float effectiveDelta = baseDelta * DistanceMultiplier;
        CurrentStageProgress += effectiveDelta;

        if (scoreSystem != null)
            scoreSystem.AddDistance(effectiveDelta);

        if (CurrentStageProgress >= CurrentStageTargetDistance)
            CompleteStage();
    }

    public float DistanceToNextStage
    {
        get
        {
            return Mathf.Max(
                0f,
                CurrentStageTargetDistance - CurrentStageProgress
            );
        }
    }

    private void CompleteStage()
    {
        CurrentStageProgress -= CurrentStageTargetDistance;
        TotalStagesCompleted++;

        if (scoreSystem != null)
            scoreSystem.AddStage();

        Debug.Log(
            $"[{gameObject.name}] STAGE COMPLETADO → {TotalStagesCompleted}",
            this
        );

        StageCompleted?.Invoke(this);
        AdvanceSection();
    }

    private void AdvanceSection()
    {
        CurrentSectionIndex++;

        if (CurrentSectionIndex >= roadConfig.sections.Count)
            CurrentSectionIndex = 0;

        ApplyCurrentSection();
    }

    private void ApplyCurrentSection()
    {
        CurrentSection = roadConfig.sections[CurrentSectionIndex];

        CurrentStageTargetDistance = GetCurrentSectionDistance();

        if (CurrentStageTargetDistance <= 0f)
            CurrentStageTargetDistance = fallbackStageDistance;

        // Environment
        EventBus<OnRoadEnvironmentChanged>.Raise(
            new OnRoadEnvironmentChanged
            {
                environmentPreset = CurrentSection.environment
            });

        if (CurrentSection.environment == null)
        {
            Debug.LogWarning(
                $"[SurvivalTrackController] Section '{CurrentSection.stageName}' has no EnvironmentProfile assigned.",
                this);
        }

        // Speed
        if (worldSpeed != null && CurrentSection.worldSpeedData != null)
            worldSpeed.SetSpeedData(CurrentSection.worldSpeedData);

        // Wave
        ApplyWave();

        Debug.Log(
            $"[{gameObject.name}] SECTION: {CurrentSection.stageName} | Distancia stage: {CurrentStageTargetDistance}",
            this
        );
    }

    private float GetCurrentSectionDistance()
    {
        var sections = roadConfig.sections;

        if (sections.Count == 1)
            return fallbackStageDistance;

        float currentStart = CurrentSectionIndex == 0
            ? 0f
            : sections[CurrentSectionIndex].progressionRequired;

        if (CurrentSectionIndex < sections.Count - 1)
        {
            float nextStart = sections[CurrentSectionIndex + 1].progressionRequired;
            float distance = nextStart - currentStart;

            if (distance > 0f)
                return distance;
        }

        if (CurrentSectionIndex > 0)
        {
            float previousStart = CurrentSectionIndex - 1 == 0
                ? 0f
                : sections[CurrentSectionIndex - 1].progressionRequired;

            float previousDistance = currentStart - previousStart;

            if (previousDistance > 0f)
                return previousDistance;
        }

        return fallbackStageDistance;
    }

    private void ApplyWave()
    {
        if (spawnManager == null ||
            CurrentSection.waveConfig == null ||
            CurrentSection.waveConfig.Length == 0)
            return;

        int index = UnityEngine.Random.Range(0, CurrentSection.waveConfig.Length);
        WaveConfig wave = CurrentSection.waveConfig[index];

        if (wave != null)
            spawnManager.SetWaveConfig(wave);
    }

    /// <summary>Applies Overcharge to effective distance, score and stage progression (not physical world speed).</summary>
    public void SetDistanceMultiplier(float multiplier)
    {
        DistanceMultiplier = Mathf.Clamp(multiplier, 1f, 5f);
    }

    public void SetRunning(bool value)
    {
        running = value;

        if (worldSpeed != null)
            worldSpeed.SetFrozen(!value);

        if (scoreSystem != null)
            scoreSystem.SetRunnig(value);
    }
}
