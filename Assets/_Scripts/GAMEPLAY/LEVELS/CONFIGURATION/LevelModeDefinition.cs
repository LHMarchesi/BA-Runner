using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Selects which campaign data set is used for a shared level identity.
/// </summary>
public enum CampaignMode
{
    Story = 0,
    NewGamePlus = 1
}

/// <summary>
/// Campaign-specific configuration for a Level_Scriptable identity.
/// Level identity, route graph and shared artwork remain on Level_Scriptable.
/// Gameplay stages, timing thresholds and cinematics live here.
/// </summary>
[CreateAssetMenu(
    fileName = "LevelModeDefinition",
    menuName = "BA Runner/Levels/Level Mode Definition")]
public class LevelModeDefinition : ScriptableObject
{
    [Header("Identity")]
    public CampaignMode campaignMode = CampaignMode.Story;
    [Tooltip("True when this definition was initially copied from Story as a safe NG+ template. Set false after configuring its own content.")]
    public bool isTemplateCopy;

    [Header("Gameplay")]
    [Min(0f)] public float maxLevelProgression = 100f;
    public AudioClip levelMusic;
    public List<LevelStage> stages = new List<LevelStage>();

    [Header("Star Requirements")]
    public StarRequirement[] starRequirements;

    [Header("Cinematics")]
    public RuntimeDialogueGraph introDialogueGraph;
    public RuntimeDialogueGraph outroDialogueGraph;

    [Header("Cinematic Audio")]
    public AudioClip introMusic;
    public AudioClip outroMusic;

    public int GetStarsForTime(float completionTime)
    {
        if (starRequirements == null || starRequirements.Length == 0)
            return 1;

        int bestStars = 0;
        foreach (StarRequirement requirement in starRequirements)
        {
            if (requirement == null)
                continue;

            if (completionTime <= requirement.maxTime)
                bestStars = Mathf.Max(bestStars, requirement.stars);
        }

        if (bestStars <= 0)
            bestStars = 1;

        return Mathf.Clamp(bestStars, 1, 5);
    }

    public bool TryGetFiveStarCompletionTime(out float completionTime)
    {
        completionTime = 0f;
        if (starRequirements == null)
            return false;

        float fastestFiveStarThreshold = float.PositiveInfinity;
        foreach (StarRequirement requirement in starRequirements)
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

        completionTime = fastestFiveStarThreshold * 0.99f;
        if (completionTime <= 0f)
            completionTime = fastestFiveStarThreshold;

        return GetStarsForTime(completionTime) >= 5;
    }

    /// <summary>
    /// Returns this stage's own environment. NG+ can explicitly inherit the
    /// Story environment at the same stage index when its override is empty.
    /// If Story is also empty, null is returned and LevelManager preserves the
    /// environment currently running, matching the existing behavior.
    /// </summary>
    public EnvironmentProfile ResolveEnvironmentForStage(
        int stageIndex,
        LevelModeDefinition storyFallback)
    {
        if (stages == null || stageIndex < 0 || stageIndex >= stages.Count)
            return null;

        LevelStage stage = stages[stageIndex];
        if (stage != null && stage.environment != null)
            return stage.environment;

        if (campaignMode != CampaignMode.NewGamePlus ||
            storyFallback == null ||
            storyFallback.stages == null ||
            stageIndex >= storyFallback.stages.Count)
            return null;

        LevelStage storyStage = storyFallback.stages[stageIndex];
        return storyStage != null ? storyStage.environment : null;
    }

    /// <summary>
    /// Copies legacy Level_Scriptable gameplay fields into a new mode definition.
    /// Object references (WaveConfig, SpeedData, EnvironmentProfile, audio and
    /// dialogue graphs) are intentionally shared as initial references. NG+
    /// can replace those references independently as its content is authored.
    /// </summary>
    public void CopyFromLegacy(Level_Scriptable source, CampaignMode mode, bool templateCopy)
    {
        if (source == null)
            return;

        campaignMode = mode;
        isTemplateCopy = templateCopy;
        maxLevelProgression = source.maxLevelProgession;
        levelMusic = source.levelMusic;
        introDialogueGraph = source.introDialogueGraph;
        outroDialogueGraph = source.outroDialogueGraph;
        introMusic = source.introMusic;
        outroMusic = source.outroMusic;

        stages = new List<LevelStage>();
        if (source.stages != null)
        {
            foreach (LevelStage stage in source.stages)
                stages.Add(CloneStage(stage));
        }

        starRequirements = CloneStarRequirements(source.starRequirements);
    }

    /// <summary>
    /// Creates an independent stage list while preserving the referenced assets.
    /// </summary>
    public void CopyFromDefinition(LevelModeDefinition source, CampaignMode mode, bool templateCopy)
    {
        if (source == null)
            return;

        campaignMode = mode;
        isTemplateCopy = templateCopy;
        maxLevelProgression = source.maxLevelProgression;
        levelMusic = source.levelMusic;
        introDialogueGraph = source.introDialogueGraph;
        outroDialogueGraph = source.outroDialogueGraph;
        introMusic = source.introMusic;
        outroMusic = source.outroMusic;

        stages = new List<LevelStage>();
        if (source.stages != null)
        {
            foreach (LevelStage stage in source.stages)
                stages.Add(CloneStage(stage));
        }

        starRequirements = CloneStarRequirements(source.starRequirements);
    }

    private static LevelStage CloneStage(LevelStage source)
    {
        if (source == null)
            return null;

        return new LevelStage
        {
            stageName = source.stageName,
            speedData = source.speedData,
            waveConfig = source.waveConfig,
            progressionRequired = source.progressionRequired,
            displayedSpeed = source.displayedSpeed,
            environment = source.environment
        };
    }

    private static StarRequirement[] CloneStarRequirements(StarRequirement[] source)
    {
        if (source == null)
            return null;

        StarRequirement[] copy = new StarRequirement[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            StarRequirement item = source[i];
            copy[i] = item == null
                ? null
                : new StarRequirement { stars = item.stars, maxTime = item.maxTime };
        }

        return copy;
    }
}
