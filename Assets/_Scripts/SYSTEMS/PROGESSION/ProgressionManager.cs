using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum StoryCheckpointStage
{
    None = 0,
    Intro = 1,
    Gameplay = 2,
    Outro = 3
}

public class ProgressionManager : MonoBehaviour
{
    public static ProgressionManager Instance;

    [Header("Levels")]
    [SerializeField] private Level_Scriptable startingLevel;
    [SerializeField] private GameData GameData;

    [Header("Scenes")]
    [SerializeField] private string cinematicsSceneName = "CinematicsScene";
    [SerializeField] private string creditsSceneName = "Credits";

    public Level_Scriptable CurrentLevel
    {
        get => ActiveProgress.currentLevel;
        private set => ActiveProgress.currentLevel = value;
    }

    /// <summary>True after the player has explicitly started the NG+ campaign.</summary>
    public bool IsNewGamePlusStarted => newGamePlusProgress.isStarted;

    /// <summary>True after the NG+ route graph reaches its final Credits transition.</summary>
    public bool IsNewGamePlusCampaignCompleted => newGamePlusProgress.isCampaignCompleted;

    /// <summary>Returns whether the requested campaign has a valid narrative checkpoint.</summary>
    public bool HasCheckpointForCampaign(CampaignMode mode)
    {
        CampaignProgressState campaign = GetProgress(mode);
        return campaign != null &&
               campaign.checkpointStage != StoryCheckpointStage.None &&
               campaign.currentLevel != null &&
               !string.IsNullOrWhiteSpace(campaign.checkpointLevelID);
    }

    /// <summary>Returns the checkpoint stage without changing the active campaign.</summary>
    public StoryCheckpointStage GetCheckpointStageForCampaign(CampaignMode mode)
    {
        return GetProgress(mode).checkpointStage;
    }

    public CampaignMode ActiveCampaignMode =>
        IsNewGamePlusActive ? CampaignMode.NewGamePlus : CampaignMode.Story;

    private sealed class CampaignProgressState
    {
        public Level_Scriptable currentLevel;
        public readonly HashSet<string> activeFlags = new HashSet<string>();
        public int activeFlagsRevision;
        public readonly HashSet<string> discoveredLevelIDs = new HashSet<string>();
        public readonly HashSet<string> completedLevelIDs = new HashSet<string>();
        public StoryCheckpointStage checkpointStage = StoryCheckpointStage.None;
        public string checkpointLevelID = string.Empty;
        public string checkpointNodeID = string.Empty;
        public float checkpointRemainingDelay;
        public bool checkpointDialogueEnded;
        public float pendingCompletionTime = -1f;
        public bool isStarted;
        public bool isCampaignCompleted;
    }

    private readonly CampaignProgressState storyProgress = new CampaignProgressState();
    private readonly CampaignProgressState newGamePlusProgress = new CampaignProgressState();

    private CampaignProgressState ActiveProgress =>
        IsNewGamePlusActive ? newGamePlusProgress : storyProgress;

    private CampaignProgressState GetProgress(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? newGamePlusProgress : storyProgress;

    // Compatibility aliases: existing gameplay/dialogue callers always operate on the active campaign.
    private HashSet<string> _activeFlags => ActiveProgress.activeFlags;
    private int _activeFlagsRevision
    {
        get => ActiveProgress.activeFlagsRevision;
        set => ActiveProgress.activeFlagsRevision = value;
    }
    private HashSet<string> _discoveredLevelIDs => ActiveProgress.discoveredLevelIDs;
    private HashSet<string> _completedLevelIDs => ActiveProgress.completedLevelIDs;
    private StoryCheckpointStage storyCheckpointStage
    {
        get => ActiveProgress.checkpointStage;
        set => ActiveProgress.checkpointStage = value;
    }
    private string storyCheckpointLevelID
    {
        get => ActiveProgress.checkpointLevelID;
        set => ActiveProgress.checkpointLevelID = value;
    }
    private string storyCheckpointNodeID
    {
        get => ActiveProgress.checkpointNodeID;
        set => ActiveProgress.checkpointNodeID = value;
    }
    private float storyCheckpointRemainingDelay
    {
        get => ActiveProgress.checkpointRemainingDelay;
        set => ActiveProgress.checkpointRemainingDelay = value;
    }
    private bool storyCheckpointDialogueEnded
    {
        get => ActiveProgress.checkpointDialogueEnded;
        set => ActiveProgress.checkpointDialogueEnded = value;
    }

    /// <summary>
    /// Campaign-specific gameplay configuration for the active level.
    /// Null means the level is still using its legacy fields as a compatibility fallback.
    /// </summary>
    public LevelModeDefinition CurrentModeDefinition =>
        GetModeDefinition(CurrentLevel, IsNewGamePlusActive ? CampaignMode.NewGamePlus : CampaignMode.Story);

    public LevelModeDefinition GetModeDefinition(Level_Scriptable level, CampaignMode mode)
    {
        return level != null ? level.GetModeDefinition(mode) : null;
    }

    public int GetStarsForTimeInActiveMode(Level_Scriptable level, float completionTime)
    {
        if (level == null)
            return 0;

        LevelModeDefinition definition = GetModeDefinition(
            level,
            IsNewGamePlusActive ? CampaignMode.NewGamePlus : CampaignMode.Story);

        return definition != null
            ? definition.GetStarsForTime(completionTime)
            : level.GetStarsForTime(completionTime);
    }

    [Header("Active Campaign Checkpoint (Runtime)")]
    public bool HasStoryCheckpoint => storyCheckpointStage != StoryCheckpointStage.None;
    public StoryCheckpointStage StoryStage => storyCheckpointStage;
    public string StoryCheckpointLevelID => storyCheckpointLevelID;
    public string StoryCheckpointNodeID => storyCheckpointNodeID;
    public float StoryCheckpointRemainingDelay => storyCheckpointRemainingDelay;
    public bool StoryCheckpointDialogueEnded => storyCheckpointDialogueEnded;

    private readonly Dictionary<string, int> _bestStarsByLevelID = new Dictionary<string, int>();
    private readonly Dictionary<string, float> _bestTimeByLevelID = new Dictionary<string, float>();

    // New Game Plus records are kept separately so violet stars never overwrite
    // the player's normal Story Mode records.
    private readonly Dictionary<string, int> _newGamePlusBestStarsByLevelID = new Dictionary<string, int>();
    private readonly Dictionary<string, float> _newGamePlusBestTimeByLevelID = new Dictionary<string, float>();
    public bool IsNewGamePlusActive { get; private set; }

    private float _pendingCompletionTime
    {
        get => ActiveProgress.pendingCompletionTime;
        set => ActiveProgress.pendingCompletionTime = value;
    }

    private const string CurrentLevelKey = "CurrentLevel";
    private const string ActiveFlagsKey = "ActiveFlags";
    private const string ActiveFlagsRevisionKey = "ActiveFlagsRevision";
    private const string DiscoveredLevelsKey = "DiscoveredLevels";
    private const string CompletedLevelsKey = "CompletedLevels";
    private const string BestStarsKey = "BestStars";
    private const string BestTimesKey = "BestTimes";
    private const string NewGamePlusBestStarsKey = "NewGamePlusBestStars";
    private const string NewGamePlusBestTimesKey = "NewGamePlusBestTimes";
    private const string NewGamePlusActiveKey = "NewGamePlusActive";
    private const string NewGamePlusStartedKey = "NewGamePlus_Started";
    private const string NewGamePlusCampaignCompletedKey = "NewGamePlus_CampaignCompleted";
    private const string NewGamePlusCurrentLevelKey = "NewGamePlus_CurrentLevel";
    private const string NewGamePlusActiveFlagsKey = "NewGamePlus_ActiveFlags";
    private const string NewGamePlusActiveFlagsRevisionKey = "NewGamePlus_ActiveFlagsRevision";
    private const string NewGamePlusDiscoveredLevelsKey = "NewGamePlus_DiscoveredLevels";
    private const string NewGamePlusCompletedLevelsKey = "NewGamePlus_CompletedLevels";
    private const string NewGamePlusCheckpointPrefix = "NewGamePlus_Checkpoint_";
    private const string NewGamePlusAutoSavePrefix = "NewGamePlus_AutoSave_";
    private const string NewGamePlusQuickSavePrefix = "NewGamePlus_QuickSave_";

    // Independent narrative save slots.
    private const string AutoSavePrefix = "StoryAutoSave_";
    private const string QuickSavePrefix = "StoryQuickSave_";

    private string GetCurrentLevelKey(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusCurrentLevelKey : CurrentLevelKey;

    private string GetActiveFlagsKey(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusActiveFlagsKey : ActiveFlagsKey;

    private string GetActiveFlagsRevisionKey(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusActiveFlagsRevisionKey : ActiveFlagsRevisionKey;

    private string GetDiscoveredLevelsKey(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusDiscoveredLevelsKey : DiscoveredLevelsKey;

    private string GetCompletedLevelsKey(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusCompletedLevelsKey : CompletedLevelsKey;

    private string GetCheckpointPrefix(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusCheckpointPrefix : "StoryCheckpoint";

    private string GetAutoSavePrefix(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusAutoSavePrefix : AutoSavePrefix;

    private string GetQuickSavePrefix(CampaignMode mode) =>
        mode == CampaignMode.NewGamePlus ? NewGamePlusQuickSavePrefix : QuickSavePrefix;

    private string GetCheckpointKey(CampaignMode mode, string suffix) =>
        GetCheckpointPrefix(mode) + suffix;


    public bool RegisterLevelCompletionTime(
        Level_Scriptable level,
        float completionTime)
    {
        if (level == null ||
            completionTime <= 0f ||
            float.IsNaN(completionTime) ||
            float.IsInfinity(completionTime))
        {
            Debug.LogWarning("[Progression] Resultado descartado: nivel o tiempo inválido.");
            return false;
        }

        string levelID = level.LevelID;
        if (string.IsNullOrWhiteSpace(levelID))
        {
            Debug.LogError("[Progression] No se puede guardar un resultado sin LevelID.");
            return false;
        }

        _pendingCompletionTime = completionTime;
        bool hadNormalCompletionRecord =
            _completedLevelIDs.Contains(levelID) ||
            (_bestStarsByLevelID.TryGetValue(levelID, out int existingStars) && existingStars > 0);

        int newTimeMilliseconds = Mathf.Max(1, Mathf.RoundToInt(completionTime * 1000f));
        bool isNewRecord;
        float bestTime;
        int bestStars;

        if (IsNewGamePlusActive)
        {
            bool hasPreviousTime =
                _newGamePlusBestTimeByLevelID.TryGetValue(levelID, out float previousTime) &&
                previousTime > 0f && !float.IsNaN(previousTime) && !float.IsInfinity(previousTime);

            isNewRecord = !hasPreviousTime || completionTime < previousTime;
            bestTime = hasPreviousTime ? Mathf.Min(previousTime, completionTime) : completionTime;
            _newGamePlusBestTimeByLevelID[levelID] = bestTime;

            int starsFromBestTime = GetStarsForTimeInActiveMode(level, bestTime);
            if (!_newGamePlusBestStarsByLevelID.TryGetValue(levelID, out bestStars) ||
                starsFromBestTime > bestStars)
            {
                _newGamePlusBestStarsByLevelID[levelID] = starsFromBestTime;
            }
            else
            {
                _newGamePlusBestStarsByLevelID.TryGetValue(levelID, out bestStars);
            }
        }
        else
        {
            // Only trust legacy per-level time keys when this level already has
            // an authoritative completion/best-star record. This prevents stale
            // PlayerPrefs values from making unplayed nodes look completed or
            // blocking the first genuine score from becoming the new record.
            bool hasPreviousTime = false;
            int previousTimeMilliseconds = 0;

            if (hadNormalCompletionRecord)
            {
                string key = GetBestTimeKey(level);
                if (PlayerPrefs.HasKey(key))
                {
                    previousTimeMilliseconds = PlayerPrefs.GetInt(key, 0);
                    hasPreviousTime = previousTimeMilliseconds > 0;
                }

                if (_bestTimeByLevelID.TryGetValue(levelID, out float savedDictionaryTime) &&
                    savedDictionaryTime > 0f &&
                    !float.IsNaN(savedDictionaryTime) &&
                    !float.IsInfinity(savedDictionaryTime))
                {
                    int dictionaryMilliseconds = Mathf.Max(1, Mathf.RoundToInt(savedDictionaryTime * 1000f));
                    if (!hasPreviousTime || dictionaryMilliseconds < previousTimeMilliseconds)
                        previousTimeMilliseconds = dictionaryMilliseconds;
                    hasPreviousTime = true;
                }
            }

            isNewRecord = !hasPreviousTime || newTimeMilliseconds < previousTimeMilliseconds;
            int bestTimeMilliseconds = hasPreviousTime
                ? Mathf.Min(previousTimeMilliseconds, newTimeMilliseconds)
                : newTimeMilliseconds;

            bestTime = bestTimeMilliseconds / 1000f;
            _bestTimeByLevelID[levelID] = bestTime;
            PlayerPrefs.SetInt(GetBestTimeKey(level), bestTimeMilliseconds);

            int starsFromBestTime = GetStarsForTimeInActiveMode(level, bestTime);
            if (!_bestStarsByLevelID.TryGetValue(levelID, out bestStars) ||
                starsFromBestTime > bestStars)
            {
                _bestStarsByLevelID[levelID] = starsFromBestTime;
            }
            else
            {
                _bestStarsByLevelID.TryGetValue(levelID, out bestStars);
            }
        }

        _completedLevelIDs.Add(levelID);
        _discoveredLevelIDs.Add(levelID);
        DiscoverNextLevelIfUnambiguous(level);
        SaveProgress();

        int recordedStars = IsNewGamePlusActive
            ? GetNewGamePlusStarsForLevel(level)
            : GetStarsForLevel(level);

        Debug.Log(
            $"[Progression] Resultado guardado: {level.name} | " +
            $"Modo: {(IsNewGamePlusActive ? "NEW GAME PLUS" : "STORY")} | " +
            $"Mejor tiempo: {bestTime:F2}s | " +
            $"Mejores estrellas: {recordedStars} | Nuevo récord: {isNewRecord}"
        );

        return isNewRecord;
    }

    /// <summary>
    /// Discovers the next level only when the route is unambiguous before the
    /// outro dialogue. Conditional variants remain controlled by story choices.
    /// </summary>
    private void DiscoverNextLevelIfUnambiguous(Level_Scriptable completedLevel)
    {
        DiscoverNextLevelIfUnambiguous(completedLevel, ActiveProgress);
    }

    private void DiscoverNextLevelIfUnambiguous(
        Level_Scriptable completedLevel,
        CampaignProgressState campaign)
    {
        if (completedLevel == null || campaign == null)
            return;

        bool hasConditionalVariants = false;
        if (completedLevel.Variants != null)
        {
            foreach (LevelVariant variant in completedLevel.Variants)
            {
                if (variant == null || variant.NextLevel == null ||
                    variant.RequiredFlags == null || variant.RequiredFlags.Count == 0)
                    continue;

                hasConditionalVariants = true;
                if (AllFlagsActive(variant.RequiredFlags, campaign))
                {
                    campaign.discoveredLevelIDs.Add(variant.NextLevel.LevelID);
                    return;
                }
            }
        }

        if (!hasConditionalVariants && completedLevel.DefaultNextLevel != null)
            campaign.discoveredLevelIDs.Add(completedLevel.DefaultNextLevel.LevelID);
    }

    public bool TryGetBestLevelTime(Level_Scriptable level, out float bestTime)
    {
        return TryGetBestTimeForCampaign(level, CampaignMode.Story, out bestTime);
    }

    public bool TryGetBestNewGamePlusLevelTime(Level_Scriptable level, out float bestTime)
    {
        return TryGetBestTimeForCampaign(level, CampaignMode.NewGamePlus, out bestTime);
    }

    public bool TryGetBestTimeForCampaign(Level_Scriptable level, CampaignMode mode, out float bestTime)
    {
        bestTime = 0f;
        if (level == null)
            return false;

        CampaignProgressState campaign = GetProgress(mode);
        if (!campaign.completedLevelIDs.Contains(level.LevelID))
            return false;

        float candidate = float.PositiveInfinity;
        Dictionary<string, float> times = mode == CampaignMode.NewGamePlus
            ? _newGamePlusBestTimeByLevelID
            : _bestTimeByLevelID;

        if (times.TryGetValue(level.LevelID, out float savedTime) &&
            savedTime > 0f && !float.IsNaN(savedTime) && !float.IsInfinity(savedTime))
        {
            candidate = savedTime;
        }

        if (mode == CampaignMode.Story)
        {
            string key = GetBestTimeKey(level);
            if (PlayerPrefs.HasKey(key))
            {
                int milliseconds = PlayerPrefs.GetInt(key, 0);
                if (milliseconds > 0)
                    candidate = Mathf.Min(candidate, milliseconds / 1000f);
            }
        }

        if (float.IsInfinity(candidate))
            return false;

        bestTime = candidate;
        return true;
    }

    public int GetStarsForCampaign(Level_Scriptable level, CampaignMode mode)
    {
        if (level == null)
            return 0;

        Dictionary<string, int> stars = mode == CampaignMode.NewGamePlus
            ? _newGamePlusBestStarsByLevelID
            : _bestStarsByLevelID;

        return stars.TryGetValue(level.LevelID, out int value)
            ? Mathf.Clamp(value, 0, 5)
            : 0;
    }

    public float GetBestTimeForCampaign(Level_Scriptable level, CampaignMode mode)
    {
        return TryGetBestTimeForCampaign(level, mode, out float bestTime)
            ? bestTime
            : Mathf.Infinity;
    }

    public Level_Scriptable GetCurrentLevelForCampaign(CampaignMode mode)
    {
        return GetProgress(mode).currentLevel;
    }

    public bool IsCampaignStarted(CampaignMode mode)
    {
        return GetProgress(mode).isStarted;
    }

    public bool IsCampaignCompleted(CampaignMode mode)
    {
        return GetProgress(mode).isCampaignCompleted;
    }

    private string GetBestTimeKey(
        Level_Scriptable level
    )
    {
        return BestTimesKey + level.LevelID;
    }

    public int GetCurrentLevelResultStars()
    {
        if (CurrentLevel == null)
            return 0;

        if (_pendingCompletionTime >= 0f)
        {
            return GetStarsForTimeInActiveMode(
                CurrentLevel,
                _pendingCompletionTime
            );
        }

        return GetStarsForCampaign(CurrentLevel, ActiveCampaignMode);
    }
    // ── Unity ────────────────────────────────────────────────────────────────

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LoadProgress();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // ── Flags ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Increments the revision whenever the persistent narrative flag set changes.
    /// Narrative slots store this revision so an older slot cannot overwrite newer
    /// global choices during startup recovery.
    /// </summary>
    private void MarkActiveFlagsChanged()
    {
        if (_activeFlagsRevision == int.MaxValue)
            _activeFlagsRevision = 1;
        else
            _activeFlagsRevision = Mathf.Max(0, _activeFlagsRevision) + 1;
    }

    public void SetFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        if (_activeFlags.Add(flag))
            MarkActiveFlagsChanged();

        SaveProgress();
    }

    public void ClearFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return;

        if (_activeFlags.Remove(flag))
            MarkActiveFlagsChanged();

        SaveProgress();
    }

    public bool HasFlag(string flag)
    {
        if (string.IsNullOrEmpty(flag))
            return false;

        return _activeFlags.Contains(flag);
    }

    public void ClearAllFlags()
    {
        if (_activeFlags.Count > 0)
        {
            _activeFlags.Clear();
            MarkActiveFlagsChanged();
        }

        SaveProgress();
    }

    public void ApplyChoice(
     ChoiceData selectedChoice,
     IReadOnlyList<ChoiceData> siblingChoices = null,
     bool choicesAreExclusive = false
 )
    {
        if (selectedChoice == null)
            return;

        HashSet<string> flagsBeforeChoice = new HashSet<string>(_activeFlags);

        /*
         * Primero eliminamos las flags que pertenecen a las demás
         * opciones de esta misma decisión.
         */
        if (choicesAreExclusive && siblingChoices != null)
        {
            foreach (ChoiceData siblingChoice in siblingChoices)
            {
                if (siblingChoice == null || siblingChoice.FlagsToSet == null)
                    continue;

                foreach (string rawFlag in siblingChoice.FlagsToSet)
                {
                    string flag = NormalizeFlag(rawFlag);

                    if (string.IsNullOrEmpty(flag))
                        continue;

                    bool removed = _activeFlags.Remove(flag);

                    if (removed)
                    {
                        Debug.Log(
                            $"[Flags] Eliminada por elección exclusiva: {flag}"
                        );
                    }
                }
            }
        }

        /*
         * Después aplicamos las eliminaciones específicas configuradas
         * manualmente en FlagsToClear.
         */
        if (selectedChoice.FlagsToClear != null)
        {
            foreach (string rawFlag in selectedChoice.FlagsToClear)
            {
                string flag = NormalizeFlag(rawFlag);

                if (string.IsNullOrEmpty(flag))
                    continue;

                _activeFlags.Remove(flag);
            }
        }

        /*
         * Finalmente activamos las flags de la opción seleccionada.
         * Se hace al final para garantizar que la elección actual gane.
         */
        if (selectedChoice.FlagsToSet != null)
        {
            foreach (string rawFlag in selectedChoice.FlagsToSet)
            {
                string flag = NormalizeFlag(rawFlag);

                if (string.IsNullOrEmpty(flag))
                    continue;

                _activeFlags.Add(flag);

                Debug.Log($"[Flags] Activada: {flag}");
            }
        }

        if (!flagsBeforeChoice.SetEquals(_activeFlags))
            MarkActiveFlagsChanged();

        DiscoverSelectedVariant();
        SaveProgress();

        Debug.Log(
            $"[Flags] Flags activas después de elegir " +
            $"'{selectedChoice.ChoiceText}': " +
            $"{(_activeFlags.Count > 0 ? string.Join(", ", _activeFlags) : "(ninguna)")}"
        );
    }

    private string NormalizeFlag(string flag)
    {
        return string.IsNullOrWhiteSpace(flag)
            ? string.Empty
            : flag.Trim();
    }

    private void DiscoverSelectedVariant()
    {
        if (CurrentLevel == null || CurrentLevel.Variants == null)
            return;

        foreach (LevelVariant variant in CurrentLevel.Variants)
        {
            if (variant == null || variant.NextLevel == null)
                continue;

            // No descubrimos variantes sin requisitos desde una elección.
            // Esto evita desbloquear accidentalmente una transición genérica.
            if (variant.RequiredFlags == null ||
                variant.RequiredFlags.Count == 0)
            {
                continue;
            }

            if (!AllFlagsActive(variant.RequiredFlags))
                continue;

            DiscoverLevel(variant.NextLevel);

            return;
        }
    }
    // ── Descubrimiento ───────────────────────────────────────────────────────

    public bool IsLevelDiscovered(Level_Scriptable level)
    {
        return IsLevelDiscovered(level, ActiveCampaignMode);
    }

    public bool IsLevelDiscovered(Level_Scriptable level, CampaignMode mode)
    {
        return level != null && GetProgress(mode).discoveredLevelIDs.Contains(level.LevelID);
    }

    public void DiscoverLevel(Level_Scriptable level)
    {
        if (level == null || string.IsNullOrEmpty(level.LevelID))
            return;

        bool wasAdded = _discoveredLevelIDs.Add(level.LevelID);

        if (!wasAdded)
            return;
        SaveProgress();
    }

    private void DiscoverStartingLevelIfNeeded(CampaignProgressState campaign)
    {
        if (startingLevel == null || campaign == null)
            return;

        campaign.discoveredLevelIDs.Add(startingLevel.LevelID);
    }

    private void DiscoverStartingLevelIfNeeded()
    {
        DiscoverStartingLevelIfNeeded(ActiveProgress);
    }

    // ── Developer tools ──────────────────────────────────────────────────────

    /// <summary>
    /// Unlocks every level reachable from the configured starting level.
    /// It does not mark levels as completed and does not grant currency.
    /// </summary>
    public int DeveloperUnlockAllLevels()
    {
        List<Level_Scriptable> levels = CollectReachableLevelsForDeveloper();
        if (levels.Count == 0)
        {
            Debug.LogWarning("[DeveloperConsole] No se encontraron niveles desde startingLevel.", this);
            return 0;
        }

        int newlyUnlocked = 0;
        foreach (Level_Scriptable level in levels)
        {
            if (level != null && _discoveredLevelIDs.Add(level.LevelID))
                newlyUnlocked++;
        }

        SaveProgress();
        Debug.Log($"[DeveloperConsole] Desbloqueados {levels.Count} niveles ({newlyUnlocked} nuevos).", this);
        return levels.Count;
    }

    /// <summary>
    /// Sets every reachable level to five best stars and completed. Missing
    /// star currency is awarded through the normal idempotent wallet API.
    /// Existing claimed stars are not paid again.
    /// </summary>
    public int DeveloperMaxStarsAllLevels()
    {
        List<Level_Scriptable> levels = CollectReachableLevelsForDeveloper();
        if (levels.Count == 0)
        {
            Debug.LogWarning("[DeveloperConsole] No se encontraron niveles desde startingLevel.", this);
            return 0;
        }

        CampaignProgressState campaign = ActiveProgress;
        Dictionary<string, int> bestStars = IsNewGamePlusActive
            ? _newGamePlusBestStarsByLevelID
            : _bestStarsByLevelID;
        StarCurrencyManager currency = IsNewGamePlusActive ? null : StarCurrencyManager.Instance;
        int newlyCompleted = 0;

        foreach (Level_Scriptable level in levels)
        {
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID))
                continue;

            if (campaign.completedLevelIDs.Add(level.LevelID))
                newlyCompleted++;

            campaign.discoveredLevelIDs.Add(level.LevelID);
            bestStars[level.LevelID] = 5;

            if (currency != null)
                currency.TryClaimLevelStars(level.LevelID, 5);
        }

        SaveProgress();
        Debug.Log(
            $"[DeveloperConsole] {levels.Count} niveles establecidos en 5 estrellas para " +
            $"{(IsNewGamePlusActive ? "NG+" : "Story Mode")}. Nuevos completados: {newlyCompleted}.", this);
        return levels.Count;
    }

    private List<Level_Scriptable> CollectReachableLevelsForDeveloper()
    {
        List<Level_Scriptable> result = new List<Level_Scriptable>();
        Level_Scriptable root = startingLevel != null ? startingLevel : CurrentLevel;
        if (root == null)
            return result;

        HashSet<string> visited = new HashSet<string>();
        Queue<Level_Scriptable> queue = new Queue<Level_Scriptable>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            Level_Scriptable level = queue.Dequeue();
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID))
                continue;

            if (!visited.Add(level.LevelID))
                continue;

            result.Add(level);

            if (level.Variants != null)
            {
                foreach (LevelVariant variant in level.Variants)
                {
                    if (variant != null && variant.NextLevel != null)
                        queue.Enqueue(variant.NextLevel);
                }
            }

            if (level.DefaultNextLevel != null)
                queue.Enqueue(level.DefaultNextLevel);
        }

        return result;
    }

    // ── Completado y estrellas ───────────────────────────────────────────────

    public bool IsLevelCompleted(Level_Scriptable level)
    {
        return IsLevelCompleted(level, ActiveCampaignMode);
    }

    public bool IsLevelCompleted(Level_Scriptable level, CampaignMode mode)
    {
        return level != null && GetProgress(mode).completedLevelIDs.Contains(level.LevelID);
    }

    public int GetStarsForLevel(Level_Scriptable level)
    {
        return GetStarsForCampaign(level, CampaignMode.Story);
    }

    public int GetNewGamePlusStarsForLevel(Level_Scriptable level)
    {
        return GetStarsForCampaign(level, CampaignMode.NewGamePlus);
    }

    /// <summary>
    /// New Game Plus unlocks only after every reachable Story level (including
    /// alternative branches) has been completed with five normal-mode stars.
    /// </summary>
    public bool CanUnlockNewGamePlus()
    {
        List<Level_Scriptable> allLevels = CollectReachableLevelsForDeveloper();
        if (allLevels.Count == 0)
            return false;

        foreach (Level_Scriptable level in allLevels)
        {
            if (level == null ||
                !IsLevelCompleted(level, CampaignMode.Story) ||
                GetStarsForCampaign(level, CampaignMode.Story) < 5)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Selects which campaign's independent progress is exposed through the legacy active-campaign API.
    /// This does not start a new campaign; it only changes the active context.
    /// </summary>
    public bool TrySetNewGamePlusActive(bool active)
    {
        if (active && !CanUnlockNewGamePlus())
        {
            Debug.LogWarning(
                "[Progression] New Game Plus no puede activarse: todavía faltan niveles " +
                "completados con cinco estrellas normales.", this);
            return false;
        }

        IsNewGamePlusActive = active;
        if (CurrentLevel == null)
            CurrentLevel = startingLevel;

        // Keep the NG+ starting node selectable as soon as the player enters
        // the NG+ campaign selector, even before the first run is committed.
        if (active && startingLevel != null && !newGamePlusProgress.isStarted)
            newGamePlusProgress.discoveredLevelIDs.Add(startingLevel.LevelID);

        SaveProgress();
        Debug.Log($"[Progression] Campaña activa: {(active ? "NEW GAME PLUS" : "STORY") }.", this);
        return true;
    }

    /// <summary>
    /// Creates the first NG+ run. Previous NG+ best stars/times are deliberately preserved.
    /// </summary>
    public bool StartNewGamePlus()
    {
        if (!CanUnlockNewGamePlus())
        {
            Debug.LogWarning("[Progression] No se puede iniciar NG+: faltan cinco estrellas de Story Mode en todos los niveles.", this);
            return false;
        }

        if (newGamePlusProgress.isStarted && !newGamePlusProgress.isCampaignCompleted)
        {
            Debug.LogWarning("[Progression] NG+ ya está iniciado. Continuá desde el último guardado.", this);
            return false;
        }

        newGamePlusProgress.activeFlags.Clear();
        newGamePlusProgress.activeFlagsRevision = 0;
        newGamePlusProgress.discoveredLevelIDs.Clear();
        newGamePlusProgress.completedLevelIDs.Clear();
        newGamePlusProgress.currentLevel = startingLevel;
        newGamePlusProgress.pendingCompletionTime = -1f;
        newGamePlusProgress.isStarted = true;
        newGamePlusProgress.isCampaignCompleted = false;
        ClearCampaignCheckpoint(CampaignMode.NewGamePlus, false);
        ClearNarrativeSaves(CampaignMode.NewGamePlus);
        if (startingLevel != null)
            newGamePlusProgress.discoveredLevelIDs.Add(startingLevel.LevelID);

        IsNewGamePlusActive = true;
        SaveProgress();
        Debug.Log("[Progression] Campaña NG+ iniciada/reiniciada desde el nivel inicial. Récords violetas preservados.", this);
        return true;
    }

    /// <summary>Replays a completed NG+ campaign while preserving its best stars and times.</summary>
    public bool RestartNewGamePlusCampaign()
    {
        if (!CanUnlockNewGamePlus() || !newGamePlusProgress.isStarted || !newGamePlusProgress.isCampaignCompleted)
            return false;

        newGamePlusProgress.activeFlags.Clear();
        newGamePlusProgress.activeFlagsRevision = 0;
        newGamePlusProgress.discoveredLevelIDs.Clear();
        newGamePlusProgress.completedLevelIDs.Clear();
        newGamePlusProgress.currentLevel = startingLevel;
        newGamePlusProgress.pendingCompletionTime = -1f;
        newGamePlusProgress.isCampaignCompleted = false;
        ClearCampaignCheckpoint(CampaignMode.NewGamePlus, false);
        ClearNarrativeSaves(CampaignMode.NewGamePlus);
        if (startingLevel != null)
            newGamePlusProgress.discoveredLevelIDs.Add(startingLevel.LevelID);

        IsNewGamePlusActive = true;
        SaveProgress();
        Debug.Log("[Progression] NG+ reiniciado; los récords violetas se conservaron.", this);
        return true;
    }

    public bool TryContinueNewGamePlus()
    {
        if (!newGamePlusProgress.isStarted || newGamePlusProgress.isCampaignCompleted)
            return false;

        IsNewGamePlusActive = true;
        SaveProgress();
        return true;
    }

    public float GetBestTimeForLevel(Level_Scriptable level)
    {
        return GetBestTimeForCampaign(level, CampaignMode.Story);
    }

    public float GetBestTimeForActiveCampaign(Level_Scriptable level)
    {
        return GetBestTimeForCampaign(level, ActiveCampaignMode);
    }

    public void CompleteLevel(Level_Scriptable level, float completionTime)
    {
        if (level == null || string.IsNullOrWhiteSpace(level.LevelID))
        {
            Debug.LogError("[Progression] No se puede completar un nivel null o sin LevelID.");
            return;
        }

        string levelID = level.LevelID;
        _completedLevelIDs.Add(levelID);
        _discoveredLevelIDs.Add(levelID);

        bool hasValidCompletionTime =
            completionTime > 0f && !float.IsNaN(completionTime) && !float.IsInfinity(completionTime);

        if (!hasValidCompletionTime)
        {
            Debug.Log(
                $"[Progression] {level.name} se está avanzando sin registrar un tiempo nuevo. " +
                "Se conservarán los récords anteriores.");
            SaveProgress();
            return;
        }

        int earnedStars = GetStarsForTimeInActiveMode(level, completionTime);
        if (IsNewGamePlusActive)
        {
            if (!_newGamePlusBestStarsByLevelID.TryGetValue(levelID, out int previousNgStars) ||
                earnedStars > previousNgStars)
                _newGamePlusBestStarsByLevelID[levelID] = earnedStars;

            if (!_newGamePlusBestTimeByLevelID.TryGetValue(levelID, out float previousNgTime) ||
                previousNgTime <= 0f || completionTime < previousNgTime)
                _newGamePlusBestTimeByLevelID[levelID] = completionTime;
        }
        else
        {
            if (!_bestStarsByLevelID.TryGetValue(levelID, out int previousStars) ||
                earnedStars > previousStars)
                _bestStarsByLevelID[levelID] = earnedStars;

            if (!_bestTimeByLevelID.TryGetValue(levelID, out float previousTime) ||
                previousTime <= 0f || completionTime < previousTime)
            {
                _bestTimeByLevelID[levelID] = completionTime;
                PlayerPrefs.SetInt(GetBestTimeKey(level), Mathf.Max(1, Mathf.RoundToInt(completionTime * 1000f)));
            }
        }

        SaveProgress();
        Debug.Log(
            $"[Progression] Nivel completado: {level.name} | " +
            $"Modo: {(IsNewGamePlusActive ? "NEW GAME PLUS" : "STORY")} | " +
            $"Tiempo: {completionTime:F2} | Estrellas: {earnedStars}");
    }

    // ── Progresión ───────────────────────────────────────────────────────────

    /// <summary>
    /// Starts a fresh narrative playthrough while preserving permanent records:
    /// discovered/completed levels, best stars and best times.
    /// </summary>
    public void StartNewStory()
    {
        IsNewGamePlusActive = false;
        storyProgress.activeFlags.Clear();
        storyProgress.activeFlagsRevision = 0;
        storyProgress.pendingCompletionTime = -1f;
        storyProgress.currentLevel = startingLevel;
        storyProgress.isCampaignCompleted = false;
        ClearCampaignCheckpoint(CampaignMode.Story, false);
        ClearNarrativeSaves(CampaignMode.Story);
        if (startingLevel != null)
            storyProgress.discoveredLevelIDs.Add(startingLevel.LevelID);

        SaveProgress();
        Debug.Log("[Progression] Nueva historia iniciada. Récords y desbloqueos de Story se conservaron.");
    }

    public void ResetProgress()
    {
        ResetCampaignState(storyProgress);
        ResetCampaignState(newGamePlusProgress);
        _bestStarsByLevelID.Clear();
        _bestTimeByLevelID.Clear();
        _newGamePlusBestStarsByLevelID.Clear();
        _newGamePlusBestTimeByLevelID.Clear();
        IsNewGamePlusActive = false;

        PlayerPrefs.DeleteKey(CurrentLevelKey);
        PlayerPrefs.DeleteKey(ActiveFlagsKey);
        PlayerPrefs.DeleteKey(ActiveFlagsRevisionKey);
        PlayerPrefs.DeleteKey(DiscoveredLevelsKey);
        PlayerPrefs.DeleteKey(CompletedLevelsKey);
        PlayerPrefs.DeleteKey(BestStarsKey);
        PlayerPrefs.DeleteKey(BestTimesKey);
        PlayerPrefs.DeleteKey(NewGamePlusBestStarsKey);
        PlayerPrefs.DeleteKey(NewGamePlusBestTimesKey);
        PlayerPrefs.DeleteKey(NewGamePlusActiveKey);
        PlayerPrefs.DeleteKey(NewGamePlusStartedKey);
        PlayerPrefs.DeleteKey(NewGamePlusCampaignCompletedKey);
        DeleteAllCampaignKeys(CampaignMode.Story);
        DeleteAllCampaignKeys(CampaignMode.NewGamePlus);
        DeletePerLevelBestTimeKeys();

        if (startingLevel != null)
        {
            storyProgress.currentLevel = startingLevel;
            storyProgress.discoveredLevelIDs.Add(startingLevel.LevelID);
        }

        SaveProgress();
        Debug.Log("[Progression] Progreso completo reiniciado en ambos modos.", this);
    }

    private void ResetCampaignState(CampaignProgressState campaign)
    {
        campaign.currentLevel = startingLevel;
        campaign.activeFlags.Clear();
        campaign.activeFlagsRevision = 0;
        campaign.discoveredLevelIDs.Clear();
        campaign.completedLevelIDs.Clear();
        campaign.checkpointStage = StoryCheckpointStage.None;
        campaign.checkpointLevelID = string.Empty;
        campaign.checkpointNodeID = string.Empty;
        campaign.checkpointRemainingDelay = 0f;
        campaign.checkpointDialogueEnded = false;
        campaign.pendingCompletionTime = -1f;
        campaign.isStarted = false;
        campaign.isCampaignCompleted = false;
    }

    public void AdvanceLevel()
    {
        Debug.Log(
            $"[Progression] AdvanceLevel iniciado | " +
            $"CurrentLevel: {CurrentLevel?.name ?? "NULL"} | " +
            $"PendingTime: {_pendingCompletionTime}"
        );

        if (CurrentLevel == null)
        {
            CurrentLevel = startingLevel;
            DiscoverStartingLevelIfNeeded();
        }

        if (CurrentLevel == null)
        {
            Debug.LogError(
                "[Progression] No existe CurrentLevel ni startingLevel."
            );

            return;
        }

        Level_Scriptable completedLevel = CurrentLevel;

        /*
         * En un replay puede no existir un tiempo pendiente.
         * Eso no debe impedir evaluar la elección y avanzar.
         */
        float completionTime = _pendingCompletionTime;
        _pendingCompletionTime = -1f;

        CompleteLevel(
            completedLevel,
            completionTime
        );

        Debug.Log(
            $"[Progression] Evaluando el siguiente nivel desde " +
            $"{completedLevel.name}."
        );

        Level_Scriptable next =
            EvaluateNextLevel();

        Debug.Log(
            $"[Progression] Resultado de EvaluateNextLevel: " +
            $"{next?.name ?? "NULL"}"
        );

        if (next == null)
        {
            ActiveProgress.isCampaignCompleted = true;
            ClearStoryCheckpoint(false);
            ClearNarrativeSaves();
            SaveProgress();

            if (GameManager.Instance != null)
            {
                GameManager.Instance.ChangeState(
                    GameState.Credits
                );
            }

            if (string.IsNullOrWhiteSpace(creditsSceneName))
            {
                Debug.LogError(
                    "[Progression] creditsSceneName está vacío."
                );

                return;
            }

            SceneManager.LoadScene(
                creditsSceneName
            );

            return;
        }

        DiscoverLevel(next);

        CurrentLevel = next;
        SaveStoryCheckpoint(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveAutoSave(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveProgress();

        Debug.Log(
            $"[Progression] CurrentLevel actualizado a: " +
            $"{CurrentLevel.name}"
        );

        if (GameManager.Instance != null)
        {
            GameManager.Instance.IsOutro = false;

            GameManager.Instance.ChangeState(
                GameState.Cinematic
            );
        }

        if (string.IsNullOrWhiteSpace(cinematicsSceneName))
        {
            Debug.LogError(
                "[Progression] cinematicsSceneName está vacío."
            );

            return;
        }

        Debug.Log(
            $"[Progression] Cargando escena: " +
            $"{cinematicsSceneName}"
        );

        SceneManager.LoadScene(
            cinematicsSceneName
        );
    }

    private Level_Scriptable EvaluateNextLevel()
    {
        if (CurrentLevel == null)
            return null;

        Debug.Log($"[Progression] Evaluando desde: {CurrentLevel.name}");

        if (CurrentLevel.Variants != null)
        {
            foreach (LevelVariant transition in CurrentLevel.Variants)
            {
                if (transition == null)
                    continue;

                bool match = AllFlagsActive(transition.RequiredFlags);

                Debug.Log($"  Transition flags: [{string.Join(", ", transition.RequiredFlags)}] → match: {match}");

                if (match)
                {
                    Debug.Log($"  → Eligiendo variante: {transition.NextLevel?.name ?? "NULL"}");
                    return transition.NextLevel;
                }
            }
        }

        Debug.Log($"  → Sin match, usando default: {CurrentLevel.DefaultNextLevel?.name ?? "NULL (Credits)"}");

        return CurrentLevel.DefaultNextLevel;
    }

    public void LoadLevel(string levelIDOrName)
    {
        Level_Scriptable level = FindLevelByIDOrName(levelIDOrName);

        if (level == null)
        {
            Debug.LogError($"Nivel '{levelIDOrName}' no encontrado.");
            return;
        }

        LoadLevel(level);
    }

    /// <summary>
    /// Selects a discovered level in the active campaign and writes a fresh Intro checkpoint,
    /// without loading a scene. MainMenu can use this before running its normal fade transition.
    /// </summary>
    public bool PrepareLevelForLaunch(Level_Scriptable level)
    {
        if (level == null)
        {
            Debug.LogError("[Progression] No se puede preparar un nivel null.", this);
            return false;
        }

        if (!IsLevelDiscovered(level))
        {
            Debug.LogWarning($"Intentaste cargar un nivel no descubierto en {ActiveCampaignMode}: {level.name}", this);
            return false;
        }

        CurrentLevel = level;
        if (IsNewGamePlusActive)
            newGamePlusProgress.isStarted = true;

        SaveStoryCheckpoint(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveAutoSave(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveProgress();

        Debug.Log(
            $"[Progression] Level prepared | Campaign={ActiveCampaignMode} | Level={level.LevelID} | Checkpoint=Intro",
            this);
        return true;
    }

    public void LoadLevel(Level_Scriptable level)
    {
        if (!PrepareLevelForLaunch(level))
            return;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.IsOutro = false;
            GameManager.Instance.ChangeState(GameState.Cinematic);
        }

        SceneManager.LoadScene(cinematicsSceneName);
    }

    private bool AllFlagsActive(List<string> flags)
    {
        return AllFlagsActive(flags, ActiveProgress);
    }

    private bool AllFlagsActive(List<string> flags, CampaignProgressState campaign)
    {
        if (flags == null || flags.Count == 0 || campaign == null)
            return false;

        foreach (string rawFlag in flags)
        {
            string flag = NormalizeFlag(rawFlag);
            if (string.IsNullOrEmpty(flag))
            {
                Debug.LogWarning("[Progression] Se encontró una RequiredFlag vacía.");
                return false;
            }

            if (!campaign.activeFlags.Contains(flag))
                return false;
        }

        return true;
    }

    // ── Persistencia ─────────────────────────────────────────────────────────

    // ── Story checkpoint ────────────────────────────────────────────────────

    public bool HasQuickSave => PlayerPrefs.GetInt(GetQuickSavePrefix(ActiveCampaignMode) + "Exists", 0) == 1;
    public bool HasAutoSave => PlayerPrefs.GetInt(GetAutoSavePrefix(ActiveCampaignMode) + "Exists", 0) == 1;

    public void SaveAutoSave(StoryCheckpointStage stage, string nodeID, float remainingDelay, bool dialogueEnded = false)
    {
        SaveNarrativeSlot(GetAutoSavePrefix(ActiveCampaignMode), stage, nodeID, remainingDelay, dialogueEnded, "AutoSave");
    }

    public void SaveQuickSave(StoryCheckpointStage stage, string nodeID, float remainingDelay, bool dialogueEnded = false)
    {
        SaveNarrativeSlot(GetQuickSavePrefix(ActiveCampaignMode), stage, nodeID, remainingDelay, dialogueEnded, "QuickSave");
    }

    /// <summary>
    /// Writes a narrative save slot and synchronizes the active in-memory campaign
    /// checkpoint. Keeping both representations in sync is essential when the player
    /// returns to Cinematics in the same app session (without re-running LoadProgress).
    /// </summary>
    private void SaveNarrativeSlot(
        string prefix,
        StoryCheckpointStage stage,
        string nodeID,
        float remainingDelay,
        bool dialogueEnded,
        string saveKind)
    {
        if (CurrentLevel == null || string.IsNullOrWhiteSpace(CurrentLevel.LevelID) || stage == StoryCheckpointStage.None)
        {
            Debug.LogWarning($"[Progression] {saveKind} rejected: invalid level or checkpoint stage. " +
                             $"Campaign={ActiveCampaignMode}, Level={CurrentLevel?.LevelID ?? "NULL"}, Stage={stage}");
            return;
        }

        string normalizedNodeID = string.IsNullOrWhiteSpace(nodeID) ? string.Empty : nodeID.Trim();
        float normalizedDelay = Mathf.Max(0f, remainingDelay);
        CampaignProgressState campaign = ActiveProgress;
        CampaignMode mode = ActiveCampaignMode;

        // Save the selected slot (AutoSave or QuickSave).
        PlayerPrefs.SetInt(prefix + "Exists", 1);
        PlayerPrefs.SetInt(prefix + "Stage", (int)stage);
        PlayerPrefs.SetString(prefix + "Level", CurrentLevel.LevelID);
        PlayerPrefs.SetString(prefix + "Node", normalizedNodeID);
        PlayerPrefs.SetFloat(prefix + "Delay", normalizedDelay);
        PlayerPrefs.SetInt(prefix + "Ended", dialogueEnded ? 1 : 0);
        PlayerPrefs.SetString(prefix + "Flags", SerializeHashSet(campaign.activeFlags));
        PlayerPrefs.SetInt(prefix + "FlagsRevision", campaign.activeFlagsRevision);
        PlayerPrefs.SetString(prefix + "Timestamp", System.DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));

        // Keep the in-memory checkpoint and its PlayerPrefs mirror in sync too.
        // Previously QuickSave only wrote its slot. The running ProgressionManager
        // could therefore still hold the empty entry-node checkpoint and resume the
        // first slide when Cinematics was loaded again in the same session.
        campaign.checkpointStage = stage;
        campaign.checkpointLevelID = CurrentLevel.LevelID;
        campaign.checkpointNodeID = normalizedNodeID;
        campaign.checkpointRemainingDelay = normalizedDelay;
        campaign.checkpointDialogueEnded = dialogueEnded;
        WriteCheckpointPrefs(mode, campaign);

        PlayerPrefs.Save();
        Debug.Log(
            $"[Progression] {saveKind} synchronized | Campaign={mode} | Level={CurrentLevel.LevelID} | " +
            $"Stage={stage} | Node={(string.IsNullOrEmpty(normalizedNodeID) ? "<ENTRY>" : normalizedNodeID)} | " +
            $"Delay={normalizedDelay:F2}s | Ended={dialogueEnded}");
    }

    private void LoadMostRecentNarrativeSlot(CampaignMode mode)
    {
        string autoPrefix = GetAutoSavePrefix(mode);
        string quickPrefix = GetQuickSavePrefix(mode);
        bool hasAuto = PlayerPrefs.GetInt(autoPrefix + "Exists", 0) == 1;
        bool hasQuick = PlayerPrefs.GetInt(quickPrefix + "Exists", 0) == 1;
        if (!hasAuto && !hasQuick)
            return;

        long autoTime = hasAuto ? ParseSaveTimestamp(autoPrefix) : long.MinValue;
        long quickTime = hasQuick ? ParseSaveTimestamp(quickPrefix) : long.MinValue;
        // Prefer an explicit manual QuickSave when both slots share the same timestamp.
        string prefix = hasQuick && (!hasAuto || quickTime >= autoTime) ? quickPrefix : autoPrefix;
        CampaignProgressState campaign = GetProgress(mode);

        string levelID = PlayerPrefs.GetString(prefix + "Level", string.Empty);
        Level_Scriptable savedLevel = FindLevelByIDOrName(levelID);
        if (savedLevel == null)
        {
            Debug.LogWarning($"[Progression] El guardado narrativo {mode} apunta a un nivel inexistente: {levelID}");
            return;
        }

        campaign.currentLevel = savedLevel;
        string slotFlags = PlayerPrefs.GetString(prefix + "Flags", string.Empty);
        int slotFlagsRevision = PlayerPrefs.GetInt(prefix + "FlagsRevision", -1);
        string globalRevisionKey = GetActiveFlagsRevisionKey(mode);
        string globalFlagsKey = GetActiveFlagsKey(mode);
        bool hasGlobalFlagsRevision = PlayerPrefs.HasKey(globalRevisionKey);
        bool hasLegacyGlobalFlags = PlayerPrefs.HasKey(globalFlagsKey);

        if (hasGlobalFlagsRevision)
        {
            if (slotFlagsRevision > campaign.activeFlagsRevision)
            {
                campaign.activeFlags.Clear();
                DeserializeHashSet(slotFlags, campaign.activeFlags);
                campaign.activeFlagsRevision = slotFlagsRevision;
            }
        }
        else if (!hasLegacyGlobalFlags)
        {
            campaign.activeFlags.Clear();
            DeserializeHashSet(slotFlags, campaign.activeFlags);
            campaign.activeFlagsRevision = Mathf.Max(0, slotFlagsRevision);
        }

        campaign.checkpointStage = (StoryCheckpointStage)PlayerPrefs.GetInt(prefix + "Stage", 0);
        campaign.checkpointLevelID = savedLevel.LevelID;
        campaign.checkpointNodeID = PlayerPrefs.GetString(prefix + "Node", string.Empty);
        campaign.checkpointRemainingDelay = Mathf.Max(0f, PlayerPrefs.GetFloat(prefix + "Delay", 0f));
        campaign.checkpointDialogueEnded = PlayerPrefs.GetInt(prefix + "Ended", 0) == 1;
        WriteCheckpointPrefs(mode, campaign);
        SaveProgress();

        Debug.Log($"[Progression] Continue {mode} cargará {(prefix == quickPrefix ? "Quick Save" : "Auto Save")}.");
    }

    private long ParseSaveTimestamp(string prefix)
    {
        long.TryParse(PlayerPrefs.GetString(prefix + "Timestamp", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value);
        return value;
    }

    public void ClearNarrativeSaves()
    {
        ClearNarrativeSaves(ActiveCampaignMode);
    }

    public void ClearNarrativeSaves(CampaignMode mode)
    {
        foreach (string prefix in new[] { GetAutoSavePrefix(mode), GetQuickSavePrefix(mode) })
        {
            foreach (string suffix in new[] { "Exists", "Stage", "Level", "Node", "Delay", "Ended", "Flags", "FlagsRevision", "Timestamp" })
                PlayerPrefs.DeleteKey(prefix + suffix);
        }
        PlayerPrefs.Save();
    }

    public void SaveStoryCheckpoint(
        StoryCheckpointStage stage,
        string nodeID,
        float remainingDelay,
        bool dialogueEnded = false)
    {
        if (stage == StoryCheckpointStage.None)
        {
            ClearStoryCheckpoint();
            return;
        }

        if (CurrentLevel == null || string.IsNullOrWhiteSpace(CurrentLevel.LevelID))
        {
            Debug.LogWarning("[Progression] No se pudo guardar el checkpoint: CurrentLevel no es válido.");
            return;
        }

        storyCheckpointStage = stage;
        storyCheckpointLevelID = CurrentLevel.LevelID;
        storyCheckpointNodeID = string.IsNullOrWhiteSpace(nodeID) ? string.Empty : nodeID.Trim();
        storyCheckpointRemainingDelay = Mathf.Max(0f, remainingDelay);
        storyCheckpointDialogueEnded = dialogueEnded;
        WriteStoryCheckpointPrefs();
    }

    public void SaveStoryCheckpointRemainingDelay(float remainingDelay)
    {
        if (!HasStoryCheckpoint || storyCheckpointStage == StoryCheckpointStage.Gameplay)
            return;

        storyCheckpointRemainingDelay = Mathf.Max(0f, remainingDelay);
        PlayerPrefs.SetFloat(GetCheckpointKey(ActiveCampaignMode, "Delay"), storyCheckpointRemainingDelay);
        PlayerPrefs.Save();
    }

    public void ClearStoryCheckpoint(bool saveImmediately = true)
    {
        ClearCampaignCheckpoint(ActiveCampaignMode, saveImmediately);
    }

    private void ClearCampaignCheckpoint(CampaignMode mode, bool saveImmediately = true)
    {
        CampaignProgressState campaign = GetProgress(mode);
        campaign.checkpointStage = StoryCheckpointStage.None;
        campaign.checkpointLevelID = string.Empty;
        campaign.checkpointNodeID = string.Empty;
        campaign.checkpointRemainingDelay = 0f;
        campaign.checkpointDialogueEnded = false;

        foreach (string suffix in new[] { "Stage", "Level", "Node", "Delay", "DialogueEnded" })
            PlayerPrefs.DeleteKey(GetCheckpointKey(mode, suffix));

        if (saveImmediately)
            SaveProgress();
    }

    public bool HasCheckpointForStage(StoryCheckpointStage expectedStage)
    {
        return HasStoryCheckpoint && storyCheckpointStage == expectedStage &&
               CurrentLevel != null && storyCheckpointLevelID == CurrentLevel.LevelID;
    }

    private void WriteStoryCheckpointPrefs()
    {
        WriteCheckpointPrefs(ActiveCampaignMode, ActiveProgress);
    }

    private void WriteCheckpointPrefs(CampaignMode mode, CampaignProgressState campaign)
    {
        PlayerPrefs.SetInt(GetCheckpointKey(mode, "Stage"), (int)campaign.checkpointStage);
        PlayerPrefs.SetString(GetCheckpointKey(mode, "Level"), campaign.checkpointLevelID ?? string.Empty);
        PlayerPrefs.SetString(GetCheckpointKey(mode, "Node"), campaign.checkpointNodeID ?? string.Empty);
        PlayerPrefs.SetFloat(GetCheckpointKey(mode, "Delay"), campaign.checkpointRemainingDelay);
        PlayerPrefs.SetInt(GetCheckpointKey(mode, "DialogueEnded"), campaign.checkpointDialogueEnded ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void LoadStoryCheckpoint(CampaignMode mode)
    {
        CampaignProgressState campaign = GetProgress(mode);
        campaign.checkpointStage = StoryCheckpointStage.None;
        campaign.checkpointLevelID = string.Empty;
        campaign.checkpointNodeID = string.Empty;
        campaign.checkpointRemainingDelay = 0f;
        campaign.checkpointDialogueEnded = false;

        int savedStage = PlayerPrefs.GetInt(GetCheckpointKey(mode, "Stage"), 0);
        if (!System.Enum.IsDefined(typeof(StoryCheckpointStage), savedStage) ||
            savedStage == (int)StoryCheckpointStage.None)
            return;

        string savedLevelID = PlayerPrefs.GetString(GetCheckpointKey(mode, "Level"), string.Empty);
        Level_Scriptable checkpointLevel = FindLevelByIDOrName(savedLevelID);
        if (checkpointLevel == null)
        {
            Debug.LogWarning($"[Progression] Checkpoint {mode} descartado: no se encontró el nivel '{savedLevelID}'.");
            ClearCampaignCheckpoint(mode);
            return;
        }

        campaign.checkpointStage = (StoryCheckpointStage)savedStage;
        campaign.checkpointLevelID = checkpointLevel.LevelID;
        campaign.checkpointNodeID = PlayerPrefs.GetString(GetCheckpointKey(mode, "Node"), string.Empty);
        campaign.checkpointRemainingDelay = Mathf.Max(0f, PlayerPrefs.GetFloat(GetCheckpointKey(mode, "Delay"), 0f));
        campaign.checkpointDialogueEnded = PlayerPrefs.GetInt(GetCheckpointKey(mode, "DialogueEnded"), 0) == 1;
        campaign.currentLevel = checkpointLevel;
    }

    public void SaveProgress()
    {
        SaveCampaignProgress(CampaignMode.Story, storyProgress);
        SaveCampaignProgress(CampaignMode.NewGamePlus, newGamePlusProgress);

        PlayerPrefs.SetString(BestStarsKey, SerializeIntDictionary(_bestStarsByLevelID));
        PlayerPrefs.SetString(BestTimesKey, SerializeFloatDictionary(_bestTimeByLevelID));
        PlayerPrefs.SetString(NewGamePlusBestStarsKey, SerializeIntDictionary(_newGamePlusBestStarsByLevelID));
        PlayerPrefs.SetString(NewGamePlusBestTimesKey, SerializeFloatDictionary(_newGamePlusBestTimeByLevelID));
        PlayerPrefs.SetInt(NewGamePlusActiveKey, IsNewGamePlusActive ? 1 : 0);
        PlayerPrefs.SetInt(NewGamePlusStartedKey, newGamePlusProgress.isStarted ? 1 : 0);
        PlayerPrefs.SetInt(NewGamePlusCampaignCompletedKey, newGamePlusProgress.isCampaignCompleted ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void SaveCampaignProgress(CampaignMode mode, CampaignProgressState campaign)
    {
        if (campaign.currentLevel != null)
            PlayerPrefs.SetString(GetCurrentLevelKey(mode), campaign.currentLevel.LevelID);

        PlayerPrefs.SetString(GetActiveFlagsKey(mode), SerializeHashSet(campaign.activeFlags));
        PlayerPrefs.SetInt(GetActiveFlagsRevisionKey(mode), campaign.activeFlagsRevision);
        PlayerPrefs.SetString(GetDiscoveredLevelsKey(mode), SerializeHashSet(campaign.discoveredLevelIDs));
        PlayerPrefs.SetString(GetCompletedLevelsKey(mode), SerializeHashSet(campaign.completedLevelIDs));
        WriteCheckpointPrefs(mode, campaign);
    }

    private void LoadCampaignProgress(CampaignMode mode, CampaignProgressState campaign)
    {
        campaign.activeFlags.Clear();
        campaign.discoveredLevelIDs.Clear();
        campaign.completedLevelIDs.Clear();
        campaign.activeFlagsRevision = Mathf.Max(0, PlayerPrefs.GetInt(GetActiveFlagsRevisionKey(mode), 0));

        DeserializeHashSet(PlayerPrefs.GetString(GetActiveFlagsKey(mode), string.Empty), campaign.activeFlags);
        DeserializeHashSet(PlayerPrefs.GetString(GetDiscoveredLevelsKey(mode), string.Empty), campaign.discoveredLevelIDs);
        DeserializeHashSet(PlayerPrefs.GetString(GetCompletedLevelsKey(mode), string.Empty), campaign.completedLevelIDs);

        string savedLevelID = PlayerPrefs.GetString(GetCurrentLevelKey(mode), string.Empty);
        campaign.currentLevel = FindLevelByIDOrName(savedLevelID);
        if (campaign.currentLevel == null)
            campaign.currentLevel = startingLevel;
    }

    public void LoadProgress()
    {
        ResetCampaignState(storyProgress);
        ResetCampaignState(newGamePlusProgress);
        _bestStarsByLevelID.Clear();
        _bestTimeByLevelID.Clear();
        _newGamePlusBestStarsByLevelID.Clear();
        _newGamePlusBestTimeByLevelID.Clear();

        LoadCampaignProgress(CampaignMode.Story, storyProgress);
        LoadCampaignProgress(CampaignMode.NewGamePlus, newGamePlusProgress);

        DeserializeIntDictionary(PlayerPrefs.GetString(BestStarsKey, string.Empty), _bestStarsByLevelID);
        DeserializeFloatDictionary(PlayerPrefs.GetString(BestTimesKey, string.Empty), _bestTimeByLevelID);
        DeserializeIntDictionary(PlayerPrefs.GetString(NewGamePlusBestStarsKey, string.Empty), _newGamePlusBestStarsByLevelID);
        DeserializeFloatDictionary(PlayerPrefs.GetString(NewGamePlusBestTimesKey, string.Empty), _newGamePlusBestTimeByLevelID);

        newGamePlusProgress.isStarted = PlayerPrefs.GetInt(NewGamePlusStartedKey, 0) == 1;
        newGamePlusProgress.isCampaignCompleted = PlayerPrefs.GetInt(NewGamePlusCampaignCompletedKey, 0) == 1;

        // Legacy combined progression keys are the authoritative Story save. NG+ is selected
        // on startup only when a campaign was explicitly started by the new isolated system.
        bool legacyModeFlag = PlayerPrefs.GetInt(NewGamePlusActiveKey, 0) == 1;
        IsNewGamePlusActive = newGamePlusProgress.isStarted && legacyModeFlag;
        if (legacyModeFlag && !newGamePlusProgress.isStarted)
        {
            Debug.LogWarning(
                "[Progression] Se encontró el antiguo flag NG+ sin una campaña NG+ aislada. " +
                "Se conserva el progreso compartido como Story para proteger el guardado existente.", this);
        }

        if (storyProgress.currentLevel == null)
            storyProgress.currentLevel = startingLevel;
        if (newGamePlusProgress.currentLevel == null)
            newGamePlusProgress.currentLevel = startingLevel;

        DiscoverStartingLevelIfNeeded(storyProgress);
        if (newGamePlusProgress.isStarted)
            DiscoverStartingLevelIfNeeded(newGamePlusProgress);

        LoadStoryCheckpoint(CampaignMode.Story);
        LoadStoryCheckpoint(CampaignMode.NewGamePlus);
        LoadMostRecentNarrativeSlot(CampaignMode.Story);
        if (newGamePlusProgress.isStarted)
            LoadMostRecentNarrativeSlot(CampaignMode.NewGamePlus);

        // Existing per-level best-time keys remain Story-only and are reconciled without
        // treating an orphan time as evidence that a level was completed.
        ReconcileSavedLevelResults();
        StarCurrencyManager.MigrateLegacyBestStars(_bestStarsByLevelID);

        SaveProgress();
    }

    /// <summary>
    /// Reconciles legacy Story records only. New Game+ records are never inferred from
    /// legacy per-level time PlayerPrefs because those keys predate campaign separation.
    /// </summary>
    private void ReconcileSavedLevelResults()
    {
        if (startingLevel == null)
            return;

        HashSet<string> visited = new HashSet<string>();
        Queue<Level_Scriptable> queue = new Queue<Level_Scriptable>();
        queue.Enqueue(startingLevel);
        int recoveredCount = 0;

        while (queue.Count > 0)
        {
            Level_Scriptable level = queue.Dequeue();
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID) || !visited.Add(level.LevelID))
                continue;

            string levelID = level.LevelID;
            float bestTime = float.PositiveInfinity;
            string perLevelTimeKey = GetBestTimeKey(level);
            if (PlayerPrefs.HasKey(perLevelTimeKey))
            {
                int milliseconds = PlayerPrefs.GetInt(perLevelTimeKey, 0);
                if (milliseconds > 0)
                    bestTime = milliseconds / 1000f;
            }

            if (_bestTimeByLevelID.TryGetValue(levelID, out float dictionaryTime) &&
                dictionaryTime > 0f && !float.IsNaN(dictionaryTime) && !float.IsInfinity(dictionaryTime))
                bestTime = Mathf.Min(bestTime, dictionaryTime);

            bool hasBestStars = _bestStarsByLevelID.TryGetValue(levelID, out int savedStars) && savedStars > 0;
            bool hasCompletionRecord = storyProgress.completedLevelIDs.Contains(levelID) || hasBestStars;

            if (hasCompletionRecord)
            {
                storyProgress.discoveredLevelIDs.Add(levelID);
                storyProgress.completedLevelIDs.Add(levelID);
                if (!float.IsInfinity(bestTime))
                {
                    _bestTimeByLevelID[levelID] = bestTime;
                    int starsFromTime = level.GetStarsForTime(bestTime);
                    if (!hasBestStars || starsFromTime > savedStars)
                        _bestStarsByLevelID[levelID] = starsFromTime;
                }

                DiscoverNextLevelIfUnambiguous(level, storyProgress);
                recoveredCount++;
            }
            else
            {
                _bestTimeByLevelID.Remove(levelID);
            }

            if (level.Variants != null)
                foreach (LevelVariant variant in level.Variants)
                    if (variant != null && variant.NextLevel != null)
                        queue.Enqueue(variant.NextLevel);

            if (level.DefaultNextLevel != null)
                queue.Enqueue(level.DefaultNextLevel);
        }

        if (recoveredCount > 0)
            Debug.Log($"[Progression] Recuperados {recoveredCount} resultado(s) Story desde los guardados anteriores.");
    }

    /// <summary>
    /// Clears the legacy standalone BestTimes<LevelID> preferences on a full
    /// progression reset. These keys are separate from the BestTimes dictionary.
    /// </summary>
    private void DeleteAllCampaignKeys(CampaignMode mode)
    {
        string[] directKeys =
        {
            GetCurrentLevelKey(mode), GetActiveFlagsKey(mode), GetActiveFlagsRevisionKey(mode),
            GetDiscoveredLevelsKey(mode), GetCompletedLevelsKey(mode)
        };
        foreach (string key in directKeys)
            PlayerPrefs.DeleteKey(key);

        foreach (string suffix in new[] { "Stage", "Level", "Node", "Delay", "DialogueEnded" })
            PlayerPrefs.DeleteKey(GetCheckpointKey(mode, suffix));

        foreach (string prefix in new[] { GetAutoSavePrefix(mode), GetQuickSavePrefix(mode) })
            foreach (string suffix in new[] { "Exists", "Stage", "Level", "Node", "Delay", "Ended", "Flags", "FlagsRevision", "Timestamp" })
                PlayerPrefs.DeleteKey(prefix + suffix);
    }

    private void DeletePerLevelBestTimeKeys()
    {
        if (startingLevel == null)
            return;

        HashSet<string> visited = new HashSet<string>();
        Queue<Level_Scriptable> queue = new Queue<Level_Scriptable>();
        queue.Enqueue(startingLevel);

        while (queue.Count > 0)
        {
            Level_Scriptable level = queue.Dequeue();
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID) ||
                !visited.Add(level.LevelID))
                continue;

            PlayerPrefs.DeleteKey(GetBestTimeKey(level));

            if (level.Variants != null)
            {
                foreach (LevelVariant variant in level.Variants)
                    if (variant != null && variant.NextLevel != null)
                        queue.Enqueue(variant.NextLevel);
            }

            if (level.DefaultNextLevel != null)
                queue.Enqueue(level.DefaultNextLevel);
        }
    }

    private string SerializeHashSet(HashSet<string> set)
    {
        return string.Join(",", set);
    }

    private void DeserializeHashSet(string data, HashSet<string> target)
    {
        if (string.IsNullOrEmpty(data))
            return;

        string[] values = data.Split(',');

        foreach (string value in values)
        {
            if (!string.IsNullOrEmpty(value))
                target.Add(value);
        }
    }

    private string SerializeIntDictionary(Dictionary<string, int> dictionary)
    {
        List<string> entries = new List<string>();

        foreach (KeyValuePair<string, int> pair in dictionary)
        {
            entries.Add(pair.Key + "=" + pair.Value);
        }

        return string.Join(",", entries);
    }

    private void DeserializeIntDictionary(string data, Dictionary<string, int> target)
    {
        if (string.IsNullOrEmpty(data))
            return;

        string[] entries = data.Split(',');

        foreach (string entry in entries)
        {
            string[] parts = entry.Split('=');

            if (parts.Length != 2)
                continue;

            if (int.TryParse(parts[1], out int value))
            {
                target[parts[0]] = value;
            }
        }
    }

    private string SerializeFloatDictionary(Dictionary<string, float> dictionary)
    {
        List<string> entries = new List<string>();

        foreach (KeyValuePair<string, float> pair in dictionary)
        {
            string value = pair.Value.ToString(CultureInfo.InvariantCulture);
            entries.Add(pair.Key + "=" + value);
        }

        return string.Join(",", entries);
    }

    private void DeserializeFloatDictionary(string data, Dictionary<string, float> target)
    {
        if (string.IsNullOrEmpty(data))
            return;

        string[] entries = data.Split(',');

        foreach (string entry in entries)
        {
            string[] parts = entry.Split('=');

            if (parts.Length != 2)
                continue;

            if (float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                target[parts[0]] = value;
            }
        }
    }

    // ── Buscar niveles en el grafo ───────────────────────────────────────────

    private Level_Scriptable FindLevelByIDOrName(string levelIDOrName)
    {
        if (string.IsNullOrEmpty(levelIDOrName))
            return null;

        HashSet<string> visited = new HashSet<string>();
        Queue<Level_Scriptable> queue = new Queue<Level_Scriptable>();

        if (startingLevel != null)
            queue.Enqueue(startingLevel);

        while (queue.Count > 0)
        {
            Level_Scriptable level = queue.Dequeue();

            if (level == null)
                continue;

            if (visited.Contains(level.LevelID))
                continue;

            visited.Add(level.LevelID);

            if (level.LevelID == levelIDOrName || level.name == levelIDOrName)
                return level;

            if (level.Variants != null)
            {
                foreach (LevelVariant transition in level.Variants)
                {
                    if (transition != null && transition.NextLevel != null)
                        queue.Enqueue(transition.NextLevel);
                }
            }

            if (level.DefaultNextLevel != null)
                queue.Enqueue(level.DefaultNextLevel);
        }

        return null;
    }
}


