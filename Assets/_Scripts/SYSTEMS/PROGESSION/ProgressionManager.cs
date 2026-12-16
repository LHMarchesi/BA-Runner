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

    public Level_Scriptable CurrentLevel { get; private set; }

    [Header("Story Checkpoint (Runtime)")]
    public bool HasStoryCheckpoint => storyCheckpointStage != StoryCheckpointStage.None;
    public StoryCheckpointStage StoryStage => storyCheckpointStage;
    public string StoryCheckpointLevelID => storyCheckpointLevelID;
    public string StoryCheckpointNodeID => storyCheckpointNodeID;
    public float StoryCheckpointRemainingDelay => storyCheckpointRemainingDelay;
    public bool StoryCheckpointDialogueEnded => storyCheckpointDialogueEnded;

    private StoryCheckpointStage storyCheckpointStage = StoryCheckpointStage.None;
    private string storyCheckpointLevelID = string.Empty;
    private string storyCheckpointNodeID = string.Empty;
    private float storyCheckpointRemainingDelay;
    private bool storyCheckpointDialogueEnded;

    private readonly HashSet<string> _activeFlags = new HashSet<string>();
    private int _activeFlagsRevision;
    private readonly HashSet<string> _discoveredLevelIDs = new HashSet<string>();
    private readonly HashSet<string> _completedLevelIDs = new HashSet<string>();

    private readonly Dictionary<string, int> _bestStarsByLevelID = new Dictionary<string, int>();
    private readonly Dictionary<string, float> _bestTimeByLevelID = new Dictionary<string, float>();

    private float _pendingCompletionTime = -1f;

    private const string CurrentLevelKey = "CurrentLevel";
    private const string ActiveFlagsKey = "ActiveFlags";
    private const string ActiveFlagsRevisionKey = "ActiveFlagsRevision";
    private const string DiscoveredLevelsKey = "DiscoveredLevels";
    private const string CompletedLevelsKey = "CompletedLevels";
    private const string BestStarsKey = "BestStars";
    private const string BestTimesKey = "BestTimes";
    private const string StoryCheckpointStageKey = "StoryCheckpointStage";
    private const string StoryCheckpointLevelKey = "StoryCheckpointLevel";
    private const string StoryCheckpointNodeKey = "StoryCheckpointNode";
    private const string StoryCheckpointDelayKey = "StoryCheckpointDelay";
    private const string StoryCheckpointDialogueEndedKey = "StoryCheckpointDialogueEnded";

    // Independent narrative save slots.
    private const string AutoSavePrefix = "StoryAutoSave_";
    private const string QuickSavePrefix = "StoryQuickSave_";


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

        // Keep the runtime value for the later narrative AdvanceLevel() call,
        // but commit the permanent result immediately so a quit/relaunch cannot
        // lose the stars earned during this gameplay session.
        _pendingCompletionTime = completionTime;

        string levelID = level.LevelID;
        if (string.IsNullOrWhiteSpace(levelID))
        {
            Debug.LogError("[Progression] No se puede guardar un resultado sin LevelID.");
            return false;
        }

        string key = GetBestTimeKey(level);
        int newTimeMilliseconds = Mathf.Max(1, Mathf.RoundToInt(completionTime * 1000f));
        bool hasPreviousTime = PlayerPrefs.HasKey(key);
        int previousTimeMilliseconds = hasPreviousTime
            ? PlayerPrefs.GetInt(key, 0)
            : 0;
        hasPreviousTime = hasPreviousTime && previousTimeMilliseconds > 0;

        bool isNewRecord =
            !hasPreviousTime ||
            newTimeMilliseconds < previousTimeMilliseconds;

        int bestTimeMilliseconds = hasPreviousTime
            ? Mathf.Min(previousTimeMilliseconds, newTimeMilliseconds)
            : newTimeMilliseconds;

        if (isNewRecord)
            PlayerPrefs.SetInt(key, newTimeMilliseconds);

        float bestTime = bestTimeMilliseconds / 1000f;

        // Reconcile with the serialized dictionary too. The per-level PlayerPrefs
        // key is retained for backwards compatibility with existing saves.
        if (_bestTimeByLevelID.TryGetValue(levelID, out float savedDictionaryTime) &&
            savedDictionaryTime > 0f &&
            !float.IsNaN(savedDictionaryTime) &&
            !float.IsInfinity(savedDictionaryTime))
        {
            bestTime = Mathf.Min(bestTime, savedDictionaryTime);
        }

        _bestTimeByLevelID[levelID] = bestTime;
        _completedLevelIDs.Add(levelID);
        _discoveredLevelIDs.Add(levelID);

        // The level selector reads best stars from this dictionary. Previously
        // it was only populated later by AdvanceLevel(), which could happen
        // after the player had already closed the game.
        int starsFromBestTime = level.GetStarsForTime(bestTime);
        if (!_bestStarsByLevelID.TryGetValue(levelID, out int previousStars) ||
            starsFromBestTime > previousStars)
        {
            _bestStarsByLevelID[levelID] = starsFromBestTime;
        }

        // In a linear level chain, make the next level selectable immediately.
        // If the level has conditional variants, defer that choice to the
        // established dialogue/AdvanceLevel flow so we do not bypass story flags.
        DiscoverNextLevelIfUnambiguous(level);

        // Persist progression in one save operation. The currency manager has
        // its own idempotent claim record and continues to handle its wallet.
        SaveProgress();

        Debug.Log(
            $"[Progression] Resultado guardado: {level.name} | " +
            $"Mejor tiempo: {bestTime:F2}s | " +
            $"Mejores estrellas: {_bestStarsByLevelID[levelID]} | " +
            $"Nuevo récord: {isNewRecord}"
        );

        return isNewRecord;
    }

    /// <summary>
    /// Discovers the next level only when the route is unambiguous before the
    /// outro dialogue. Conditional variants remain controlled by story choices.
    /// </summary>
    private void DiscoverNextLevelIfUnambiguous(Level_Scriptable completedLevel)
    {
        if (completedLevel == null)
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

                if (AllFlagsActive(variant.RequiredFlags))
                {
                    _discoveredLevelIDs.Add(variant.NextLevel.LevelID);
                    return;
                }
            }
        }

        if (!hasConditionalVariants && completedLevel.DefaultNextLevel != null)
            _discoveredLevelIDs.Add(completedLevel.DefaultNextLevel.LevelID);
    }

    public bool TryGetBestLevelTime(
    Level_Scriptable level,
    out float bestTime
)
    {
        bestTime = 0f;

        if (level == null)
            return false;

        string key = GetBestTimeKey(level);

        if (!PlayerPrefs.HasKey(key))
            return false;

        int milliseconds =
            PlayerPrefs.GetInt(key);

        bestTime =
            milliseconds / 1000f;

        return true;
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
            return CurrentLevel.GetStarsForTime(
                _pendingCompletionTime
            );
        }

        return GetStarsForLevel(CurrentLevel);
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
        if (level == null)
            return false;

        return _discoveredLevelIDs.Contains(level.LevelID);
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

    private void DiscoverStartingLevelIfNeeded()
    {
        if (startingLevel == null)
            return;

        _discoveredLevelIDs.Add(startingLevel.LevelID);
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

        StarCurrencyManager currency = StarCurrencyManager.Instance;
        int newlyCompleted = 0;

        foreach (Level_Scriptable level in levels)
        {
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID))
                continue;

            if (_completedLevelIDs.Add(level.LevelID))
                newlyCompleted++;

            _discoveredLevelIDs.Add(level.LevelID);
            _bestStarsByLevelID[level.LevelID] = 5;

            if (currency != null)
                currency.TryClaimLevelStars(level.LevelID, 5);
        }

        SaveProgress();

        Debug.Log(
            $"[DeveloperConsole] {levels.Count} niveles establecidos en 5 estrellas. " +
            $"Nuevos completados: {newlyCompleted}.",
            this
        );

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
        if (level == null)
            return false;

        return _completedLevelIDs.Contains(level.LevelID);
    }

    public int GetStarsForLevel(Level_Scriptable level)
    {
        if (level == null)
            return 0;

        if (_bestStarsByLevelID.TryGetValue(level.LevelID, out int stars))
            return stars;

        return 0;
    }

    public float GetBestTimeForLevel(Level_Scriptable level)
    {
        if (level == null)
            return Mathf.Infinity;

        if (_bestTimeByLevelID.TryGetValue(level.LevelID, out float time))
            return time;

        return Mathf.Infinity;
    }

    public void CompleteLevel(
       Level_Scriptable level,
       float completionTime
   )
    {
        if (level == null)
        {
            Debug.LogError(
                "[Progression] No se puede completar un nivel null."
            );

            return;
        }

        if (string.IsNullOrWhiteSpace(level.LevelID))
        {
            Debug.LogError(
                $"[Progression] El nivel {level.name} no tiene LevelID."
            );

            return;
        }

        string levelID = level.LevelID;

        /*
         * Aunque sea un replay sin tiempo, conservamos el nivel
         * como completado y descubierto.
         */
        _completedLevelIDs.Add(levelID);
        _discoveredLevelIDs.Add(levelID);

        bool hasValidCompletionTime =
            completionTime > 0f &&
            !float.IsNaN(completionTime) &&
            !float.IsInfinity(completionTime);

        if (!hasValidCompletionTime)
        {
            Debug.Log(
                $"[Progression] {level.name} se está avanzando sin " +
                $"registrar un tiempo nuevo. Valor: {completionTime}. " +
                "Se conservarán el tiempo y las estrellas anteriores."
            );

            SaveProgress();
            return;
        }

        int earnedStars =
            level.GetStarsForTime(completionTime);

        if (!_bestStarsByLevelID.TryGetValue(
                levelID,
                out int previousStars
            ) ||
            earnedStars > previousStars)
        {
            _bestStarsByLevelID[levelID] =
                earnedStars;
        }

        if (!_bestTimeByLevelID.TryGetValue(
                levelID,
                out float previousTime
            ) ||
            completionTime < previousTime)
        {
            _bestTimeByLevelID[levelID] =
                completionTime;
        }

        SaveProgress();

        Debug.Log(
            $"[Progression] Nivel completado: {level.name} | " +
            $"Tiempo: {completionTime:F2} | " +
            $"Estrellas: {earnedStars}"
        );
    }

    // ── Progresión ───────────────────────────────────────────────────────────

    /// <summary>
    /// Starts a fresh narrative playthrough while preserving permanent records:
    /// discovered/completed levels, best stars and best times.
    /// </summary>
    public void StartNewStory()
    {
        if (_activeFlags.Count > 0)
        {
            _activeFlags.Clear();
            MarkActiveFlagsChanged();
        }
        _pendingCompletionTime = -1f;
        CurrentLevel = startingLevel;
        ClearStoryCheckpoint(false);
        ClearNarrativeSaves();
        DiscoverStartingLevelIfNeeded();
        SaveProgress();

        Debug.Log("[Progression] Nueva historia iniciada. Se conservaron estadísticas y desbloqueos.");
    }

    public void ResetProgress()
    {
        if (_activeFlags.Count > 0)
        {
            _activeFlags.Clear();
            MarkActiveFlagsChanged();
        }
        _discoveredLevelIDs.Clear();
        _completedLevelIDs.Clear();
        _bestStarsByLevelID.Clear();
        _bestTimeByLevelID.Clear();

        _pendingCompletionTime = -1f;
        ClearStoryCheckpoint(false);
        ClearNarrativeSaves();

        CurrentLevel = startingLevel;

        DiscoverStartingLevelIfNeeded();

        PlayerPrefs.DeleteKey(CurrentLevelKey);
        PlayerPrefs.DeleteKey(ActiveFlagsKey);
        PlayerPrefs.DeleteKey(DiscoveredLevelsKey);
        PlayerPrefs.DeleteKey(CompletedLevelsKey);
        PlayerPrefs.DeleteKey(BestStarsKey);
        PlayerPrefs.DeleteKey(BestTimesKey);
        DeletePerLevelBestTimeKeys();
        _pendingCompletionTime = -1f;

        SaveProgress();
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

    public void LoadLevel(Level_Scriptable level)
    {
        if (level == null)
            return;

        if (!IsLevelDiscovered(level))
        {
            Debug.LogWarning($"Intentaste cargar un nivel no descubierto: {level.name}");
            return;
        }

        CurrentLevel = level;
        SaveStoryCheckpoint(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveAutoSave(StoryCheckpointStage.Intro, string.Empty, 0f, false);
        SaveProgress();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.IsOutro = false;
            GameManager.Instance.ChangeState(GameState.Cinematic);
        }

        SceneManager.LoadScene(cinematicsSceneName);
    }

    private bool AllFlagsActive(List<string> flags)
    {
        /*
         * Una variante sin requisitos no debe considerarse una coincidencia.
         * Para una ruta sin condiciones se debe usar DefaultNextLevel.
         */
        if (flags == null || flags.Count == 0)
            return false;

        foreach (string rawFlag in flags)
        {
            /*
             * NormalizeFlag elimina espacios al principio y al final.
             * Por ejemplo:
             * " NuncaMeDetuveAPensarlo "
             * pasa a:
             * "NuncaMeDetuveAPensarlo"
             */
            string flag = NormalizeFlag(rawFlag);

            /*
             * Una entrada vacía dentro de RequiredFlags indica
             * una configuración inválida.
             */
            if (string.IsNullOrEmpty(flag))
            {
                Debug.LogWarning(
                    "[Progression] Se encontró una RequiredFlag vacía."
                );

                return false;
            }

            if (!_activeFlags.Contains(flag))
            {
                return false;
            }
        }

        return true;
    }
    // ── Persistencia ─────────────────────────────────────────────────────────

    // ── Story checkpoint ────────────────────────────────────────────────────

    public bool HasQuickSave => PlayerPrefs.GetInt(QuickSavePrefix + "Exists", 0) == 1;
    public bool HasAutoSave => PlayerPrefs.GetInt(AutoSavePrefix + "Exists", 0) == 1;

    public void SaveAutoSave(StoryCheckpointStage stage, string nodeID, float remainingDelay, bool dialogueEnded = false)
    {
        SaveNarrativeSlot(AutoSavePrefix, stage, nodeID, remainingDelay, dialogueEnded);
    }

    public void SaveQuickSave(StoryCheckpointStage stage, string nodeID, float remainingDelay, bool dialogueEnded = false)
    {
        SaveNarrativeSlot(QuickSavePrefix, stage, nodeID, remainingDelay, dialogueEnded);
        Debug.Log("[Progression] Quick Save guardado.");
    }

    private void SaveNarrativeSlot(string prefix, StoryCheckpointStage stage, string nodeID, float remainingDelay, bool dialogueEnded)
    {
        if (CurrentLevel == null || string.IsNullOrWhiteSpace(CurrentLevel.LevelID) || stage == StoryCheckpointStage.None)
        {
            Debug.LogWarning("[Progression] No se pudo guardar: nivel o etapa inválidos.");
            return;
        }

        PlayerPrefs.SetInt(prefix + "Exists", 1);
        PlayerPrefs.SetInt(prefix + "Stage", (int)stage);
        PlayerPrefs.SetString(prefix + "Level", CurrentLevel.LevelID);
        PlayerPrefs.SetString(prefix + "Node", nodeID ?? string.Empty);
        PlayerPrefs.SetFloat(prefix + "Delay", Mathf.Max(0f, remainingDelay));
        PlayerPrefs.SetInt(prefix + "Ended", dialogueEnded ? 1 : 0);
        PlayerPrefs.SetString(prefix + "Flags", SerializeHashSet(_activeFlags));
        PlayerPrefs.SetInt(prefix + "FlagsRevision", _activeFlagsRevision);
        PlayerPrefs.SetString(prefix + "Timestamp", System.DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
    }

    private void LoadMostRecentNarrativeSlot()
    {
        bool hasAuto = PlayerPrefs.GetInt(AutoSavePrefix + "Exists", 0) == 1;
        bool hasQuick = PlayerPrefs.GetInt(QuickSavePrefix + "Exists", 0) == 1;
        if (!hasAuto && !hasQuick) return;

        long autoTime = hasAuto ? ParseSaveTimestamp(AutoSavePrefix) : long.MinValue;
        long quickTime = hasQuick ? ParseSaveTimestamp(QuickSavePrefix) : long.MinValue;
        string prefix = quickTime > autoTime ? QuickSavePrefix : AutoSavePrefix;

        string levelID = PlayerPrefs.GetString(prefix + "Level", string.Empty);
        Level_Scriptable savedLevel = FindLevelByIDOrName(levelID);
        if (savedLevel == null)
        {
            Debug.LogWarning("[Progression] El guardado narrativo apunta a un nivel inexistente: " + levelID);
            return;
        }

        CurrentLevel = savedLevel;

        string slotFlags = PlayerPrefs.GetString(prefix + "Flags", string.Empty);
        int slotFlagsRevision = PlayerPrefs.GetInt(prefix + "FlagsRevision", -1);
        bool hasGlobalFlagsRevision = PlayerPrefs.HasKey(ActiveFlagsRevisionKey);
        bool hasLegacyGlobalFlags = PlayerPrefs.HasKey(ActiveFlagsKey);

        if (hasGlobalFlagsRevision)
        {
            // The slot is authoritative only when it contains a newer flag set.
            // Equal or older revisions keep the global flags already loaded.
            if (slotFlagsRevision > _activeFlagsRevision)
            {
                _activeFlags.Clear();
                DeserializeHashSet(slotFlags, _activeFlags);
                _activeFlagsRevision = slotFlagsRevision;

                Debug.Log(
                    $"[Progression] Flags restauradas desde {prefix} " +
                    $"(revisión {slotFlagsRevision})."
                );
            }
            else
            {
                Debug.Log(
                    $"[Progression] Flags globales conservadas " +
                    $"(revisión {_activeFlagsRevision}); snapshot {prefix} " +
                    $"(revisión {slotFlagsRevision}) no es más reciente."
                );
            }
        }
        else if (!hasLegacyGlobalFlags)
        {
            // Very old saves may contain only the slot snapshot and no global key.
            _activeFlags.Clear();
            DeserializeHashSet(slotFlags, _activeFlags);
            _activeFlagsRevision = Mathf.Max(0, slotFlagsRevision);
        }
        else
        {
            // Legacy compatibility: ActiveFlags was saved by ApplyChoice before
            // this revision system existed. Prefer it over a possibly stale slot.
            Debug.Log(
                "[Progression] Save narrativo antiguo detectado. " +
                "Se preservan las flags globales para evitar sobrescrituras."
            );
        }

        storyCheckpointStage = (StoryCheckpointStage)PlayerPrefs.GetInt(prefix + "Stage", 0);
        storyCheckpointLevelID = savedLevel.LevelID;
        storyCheckpointNodeID = PlayerPrefs.GetString(prefix + "Node", string.Empty);
        storyCheckpointRemainingDelay = Mathf.Max(0f, PlayerPrefs.GetFloat(prefix + "Delay", 0f));
        storyCheckpointDialogueEnded = PlayerPrefs.GetInt(prefix + "Ended", 0) == 1;
        WriteStoryCheckpointPrefs();
        SaveProgress();

        Debug.Log("[Progression] Continue cargará " + (prefix == QuickSavePrefix ? "Quick Save" : "Auto Save") + ".");
    }

    private long ParseSaveTimestamp(string prefix)
    {
        long.TryParse(PlayerPrefs.GetString(prefix + "Timestamp", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value);
        return value;
    }

    public void ClearNarrativeSaves()
    {
        foreach (string prefix in new[] { AutoSavePrefix, QuickSavePrefix })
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
        bool dialogueEnded = false
    )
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
        PlayerPrefs.SetFloat(StoryCheckpointDelayKey, storyCheckpointRemainingDelay);
        PlayerPrefs.Save();
    }

    public void ClearStoryCheckpoint(bool saveImmediately = true)
    {
        storyCheckpointStage = StoryCheckpointStage.None;
        storyCheckpointLevelID = string.Empty;
        storyCheckpointNodeID = string.Empty;
        storyCheckpointRemainingDelay = 0f;
        storyCheckpointDialogueEnded = false;

        PlayerPrefs.DeleteKey(StoryCheckpointStageKey);
        PlayerPrefs.DeleteKey(StoryCheckpointLevelKey);
        PlayerPrefs.DeleteKey(StoryCheckpointNodeKey);
        PlayerPrefs.DeleteKey(StoryCheckpointDelayKey);
        PlayerPrefs.DeleteKey(StoryCheckpointDialogueEndedKey);

        if (saveImmediately)
            PlayerPrefs.Save();
    }

    public bool HasCheckpointForStage(StoryCheckpointStage expectedStage)
    {
        return HasStoryCheckpoint && storyCheckpointStage == expectedStage &&
               CurrentLevel != null && storyCheckpointLevelID == CurrentLevel.LevelID;
    }

    private void WriteStoryCheckpointPrefs()
    {
        PlayerPrefs.SetInt(StoryCheckpointStageKey, (int)storyCheckpointStage);
        PlayerPrefs.SetString(StoryCheckpointLevelKey, storyCheckpointLevelID ?? string.Empty);
        PlayerPrefs.SetString(StoryCheckpointNodeKey, storyCheckpointNodeID ?? string.Empty);
        PlayerPrefs.SetFloat(StoryCheckpointDelayKey, storyCheckpointRemainingDelay);
        PlayerPrefs.SetInt(StoryCheckpointDialogueEndedKey, storyCheckpointDialogueEnded ? 1 : 0);
        PlayerPrefs.Save();
    }

    private void LoadStoryCheckpoint()
    {
        storyCheckpointStage = StoryCheckpointStage.None;
        storyCheckpointLevelID = string.Empty;
        storyCheckpointNodeID = string.Empty;
        storyCheckpointRemainingDelay = 0f;
        storyCheckpointDialogueEnded = false;

        int savedStage = PlayerPrefs.GetInt(StoryCheckpointStageKey, 0);
        if (!System.Enum.IsDefined(typeof(StoryCheckpointStage), savedStage) ||
            savedStage == (int)StoryCheckpointStage.None)
            return;

        string savedLevelID = PlayerPrefs.GetString(StoryCheckpointLevelKey, string.Empty);
        Level_Scriptable checkpointLevel = FindLevelByIDOrName(savedLevelID);
        if (checkpointLevel == null)
        {
            Debug.LogWarning($"[Progression] Checkpoint descartado: no se encontró el nivel '{savedLevelID}'.");
            ClearStoryCheckpoint();
            return;
        }

        storyCheckpointStage = (StoryCheckpointStage)savedStage;
        storyCheckpointLevelID = checkpointLevel.LevelID;
        storyCheckpointNodeID = PlayerPrefs.GetString(StoryCheckpointNodeKey, string.Empty);
        storyCheckpointRemainingDelay = Mathf.Max(0f, PlayerPrefs.GetFloat(StoryCheckpointDelayKey, 0f));
        storyCheckpointDialogueEnded = PlayerPrefs.GetInt(StoryCheckpointDialogueEndedKey, 0) == 1;
        CurrentLevel = checkpointLevel;
    }

    public void SaveProgress()
    {
        if (CurrentLevel != null)
            PlayerPrefs.SetString(CurrentLevelKey, CurrentLevel.LevelID);

        PlayerPrefs.SetString(ActiveFlagsKey, SerializeHashSet(_activeFlags));
        PlayerPrefs.SetInt(ActiveFlagsRevisionKey, _activeFlagsRevision);
        PlayerPrefs.SetString(DiscoveredLevelsKey, SerializeHashSet(_discoveredLevelIDs));
        PlayerPrefs.SetString(CompletedLevelsKey, SerializeHashSet(_completedLevelIDs));
        PlayerPrefs.SetString(BestStarsKey, SerializeIntDictionary(_bestStarsByLevelID));
        PlayerPrefs.SetString(BestTimesKey, SerializeFloatDictionary(_bestTimeByLevelID));

        PlayerPrefs.Save();
    }

    public void LoadProgress()
    {
        _activeFlags.Clear();
        _discoveredLevelIDs.Clear();
        _completedLevelIDs.Clear();
        _bestStarsByLevelID.Clear();
        _bestTimeByLevelID.Clear();

        DeserializeHashSet(PlayerPrefs.GetString(ActiveFlagsKey, ""), _activeFlags);
        _activeFlagsRevision = Mathf.Max(0, PlayerPrefs.GetInt(ActiveFlagsRevisionKey, 0));
        DeserializeHashSet(PlayerPrefs.GetString(DiscoveredLevelsKey, ""), _discoveredLevelIDs);
        DeserializeHashSet(PlayerPrefs.GetString(CompletedLevelsKey, ""), _completedLevelIDs);
        DeserializeIntDictionary(PlayerPrefs.GetString(BestStarsKey, ""), _bestStarsByLevelID);
        DeserializeFloatDictionary(PlayerPrefs.GetString(BestTimesKey, ""), _bestTimeByLevelID);

        if (PlayerPrefs.HasKey(CurrentLevelKey))
        {
            string savedLevelID = PlayerPrefs.GetString(CurrentLevelKey);
            CurrentLevel = FindLevelByIDOrName(savedLevelID);
        }

        if (CurrentLevel == null)
            CurrentLevel = startingLevel;

        LoadStoryCheckpoint();
        LoadMostRecentNarrativeSlot();

        DiscoverStartingLevelIfNeeded();

        if (CurrentLevel != null)
            _discoveredLevelIDs.Add(CurrentLevel.LevelID);

        // Recover results written by the previous implementation, which saved
        // only the per-level BestTimes<LevelID> key before AdvanceLevel().
        ReconcileSavedLevelResults();

        // Run migration only after reconciliation so legacy per-level time saves
        // are converted into their corresponding best-star records first.
        StarCurrencyManager.MigrateLegacyBestStars(_bestStarsByLevelID);

        SaveProgress();
    }

    /// <summary>
    /// Rebuilds progression from already-saved per-level best-time keys. This
    /// repairs saves created by versions that persisted the record time but did
    /// not commit stars/completion until the outro cinematic was advanced.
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
            if (level == null || string.IsNullOrWhiteSpace(level.LevelID) ||
                !visited.Add(level.LevelID))
                continue;

            string levelID = level.LevelID;
            float bestTime = Mathf.Infinity;

            string perLevelTimeKey = GetBestTimeKey(level);
            if (PlayerPrefs.HasKey(perLevelTimeKey))
            {
                int milliseconds = PlayerPrefs.GetInt(perLevelTimeKey, 0);
                if (milliseconds > 0)
                    bestTime = milliseconds / 1000f;
            }

            if (_bestTimeByLevelID.TryGetValue(levelID, out float dictionaryTime) &&
                dictionaryTime > 0f &&
                !float.IsNaN(dictionaryTime) &&
                !float.IsInfinity(dictionaryTime))
            {
                bestTime = Mathf.Min(bestTime, dictionaryTime);
            }

            bool hasBestStars =
                _bestStarsByLevelID.TryGetValue(levelID, out int savedStars) &&
                savedStars > 0;

            bool hasCompletionRecord =
                _completedLevelIDs.Contains(levelID) ||
                hasBestStars ||
                !float.IsInfinity(bestTime);

            if (hasCompletionRecord)
            {
                _discoveredLevelIDs.Add(levelID);
                _completedLevelIDs.Add(levelID);

                if (!float.IsInfinity(bestTime))
                {
                    _bestTimeByLevelID[levelID] = bestTime;
                    int starsFromTime = level.GetStarsForTime(bestTime);
                    if (!hasBestStars || starsFromTime > savedStars)
                        _bestStarsByLevelID[levelID] = starsFromTime;
                }

                DiscoverNextLevelIfUnambiguous(level);
                recoveredCount++;
            }

            if (level.Variants != null)
            {
                foreach (LevelVariant variant in level.Variants)
                    if (variant != null && variant.NextLevel != null)
                        queue.Enqueue(variant.NextLevel);
            }

            if (level.DefaultNextLevel != null)
                queue.Enqueue(level.DefaultNextLevel);
        }

        if (recoveredCount > 0)
        {
            Debug.Log(
                $"[Progression] Recuperados {recoveredCount} resultado(s) de nivel " +
                "desde los guardados de mejor tiempo anteriores."
            );
        }
    }

    /// <summary>
    /// Clears the legacy standalone BestTimes<LevelID> preferences on a full
    /// progression reset. These keys are separate from the BestTimes dictionary.
    /// </summary>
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


