using System.Collections;
using UnityEngine;

public class SpawnManager : MonoBehaviour
{
    [Header("Spawn Points")]
    [SerializeField] private Transform[] frontLanes;
    [SerializeField] private Transform[] rearLanes;

    [Header("Systems")]
    [SerializeField] private WorldSpeed worldSpeed;

    [Header("Lane GameObject Layer")]
    [SerializeField] private bool inheritLaneLayer = true;
    [SerializeField] private bool applyLayerToObstacleChildren = true;

    private WaveConfig currentWaveConfig;
    private MultiTypePool pool;
    private Coroutine spawnCoroutine;
    private int sequentialPatternIndex;

    private EventBinding<OnLevelStartEvent> onLevelStart;
    private EventBinding<OnLevelCompletedEvent> onLevelCompleted;
    private EventBinding<OnRoadStageChanged> onStageChanged;
    private EventBinding<OnRoadSectionChanged> onSectionChanged;

    [SerializeField] private bool listenToGlobalEvents = true;

    private void Awake()
    {
        pool = GetComponent<MultiTypePool>();

        if (pool == null)
        {
            Debug.LogError("[SpawnManager] MultiTypePool component is missing.", this);
        }
    }

    private void OnEnable()
    {
        if (!listenToGlobalEvents)
            return;

        onLevelStart = new EventBinding<OnLevelStartEvent>(HandleLevelStart);
        onLevelCompleted = new EventBinding<OnLevelCompletedEvent>(HandleLevelCompleted);
        onStageChanged = new EventBinding<OnRoadStageChanged>(HandleStageChanged);
        onSectionChanged = new EventBinding<OnRoadSectionChanged>(HandleRoadSectionChanged);

        EventBus<OnLevelStartEvent>.Register(onLevelStart);
        EventBus<OnLevelCompletedEvent>.Register(onLevelCompleted);
        EventBus<OnRoadSectionChanged>.Register(onSectionChanged);
        EventBus<OnRoadStageChanged>.Register(onStageChanged);
    }

    private void Start()
    {
        StopSpawning();
        sequentialPatternIndex = 0;
        StartSpawning();
    }

    // =========================================================
    // EVENT HANDLERS
    // =========================================================

    private void HandleLevelStart(OnLevelStartEvent e)
    {
        StopSpawning();
        sequentialPatternIndex = 0;
        StartSpawning();
    }

    private void HandleRoadSectionChanged(OnRoadSectionChanged e)
    {
        if (e.roadSection == null || e.roadSection.waveConfig == null || e.roadSection.waveConfig.Length == 0)
        {
            Debug.LogWarning("[SpawnManager] Road section has no wave configuration.", this);
            return;
        }

        sequentialPatternIndex = 0;
        currentWaveConfig = e.roadSection.waveConfig[0];
        Prewarm(currentWaveConfig);
    }

    private void HandleStageChanged(OnRoadStageChanged e)
    {
        sequentialPatternIndex = 0;
        currentWaveConfig = e.stage.waveConfig;
        Prewarm(currentWaveConfig);
    }

    private void HandleLevelCompleted(OnLevelCompletedEvent e)
    {
        StopSpawning();
    }

    // =========================================================
    // PREWARM
    // =========================================================

    private void Prewarm(WaveConfig waveConfig)
    {
        if (waveConfig == null || waveConfig.patterns == null || pool == null)
            return;

        foreach (SpawnPattern pattern in waveConfig.patterns)
        {
            if (pattern == null || pattern.spawns == null)
                continue;

            foreach (SpawnPattern.SpawnEntry entry in pattern.spawns)
            {
                if (entry.obstacleConfig != null)
                    pool.Prewarm(entry.obstacleConfig, worldSpeed);
            }
        }
    }

    // =========================================================
    // SPAWN LOOP
    // =========================================================

    private void StartSpawning()
    {
        if (spawnCoroutine != null)
            return;

        spawnCoroutine = StartCoroutine(SpawnLoop());
    }

    private void StopSpawning()
    {
        if (spawnCoroutine == null)
            return;

        StopCoroutine(spawnCoroutine);
        spawnCoroutine = null;
    }

    private IEnumerator SpawnLoop()
    {
        while (true)
        {
            if (currentWaveConfig == null ||
                currentWaveConfig.patterns == null ||
                currentWaveConfig.patterns.Length == 0)
            {
                yield return null;
                continue;
            }

            SpawnPattern pattern = PickPattern(currentWaveConfig);
            if (pattern == null)
            {
                yield return null;
                continue;
            }

            yield return ExecutePattern(pattern);
            yield return WaitDistance(currentWaveConfig.distanceBetweenWaves);
        }
    }

    private SpawnPattern PickPattern(WaveConfig waveConfig)
    {
        if (waveConfig.randomizeOrder)
            return waveConfig.patterns[Random.Range(0, waveConfig.patterns.Length)];

        SpawnPattern pattern = waveConfig.patterns[sequentialPatternIndex % waveConfig.patterns.Length];
        sequentialPatternIndex++;
        return pattern;
    }

    private IEnumerator ExecutePattern(SpawnPattern pattern)
    {
        if (pattern == null || pattern.spawns == null)
            yield break;

        foreach (SpawnPattern.SpawnEntry entry in pattern.spawns)
        {
            yield return WaitDistance(entry.distanceOffset);
            SpawnObstacle(entry);
        }
    }

    private IEnumerator WaitDistance(float distance)
    {
        float travelled = 0f;

        while (travelled < distance)
        {
            if (worldSpeed != null)
                travelled += worldSpeed.DistanceThisFrame;

            yield return null;
        }
    }

    // =========================================================
    // SPAWN OBSTACLE
    // =========================================================

    private void SpawnObstacle(SpawnPattern.SpawnEntry entry)
    {
        if (pool == null || entry.obstacleConfig == null)
            return;

        Obstacle obstacle = pool.Get(entry.obstacleConfig, worldSpeed);
        if (obstacle == null)
        {
            Debug.LogError("[SpawnManager] Pool returned a null obstacle.", this);
            return;
        }

        Transform[] lanes = entry.obstacleConfig.spawnSide == ObstacleConfig.SpawnSide.Front
            ? frontLanes
            : rearLanes;

        if (lanes == null || entry.laneIndex < 0 || entry.laneIndex >= lanes.Length || lanes[entry.laneIndex] == null)
        {
            Debug.LogError(
                $"LaneIndex inválido.\n" +
                $"Side: {entry.obstacleConfig.spawnSide}\n" +
                $"Index: {entry.laneIndex}\n" +
                $"Lanes disponibles: {(lanes == null ? 0 : lanes.Length)}",
                this);

            pool.Return(entry.obstacleConfig, obstacle);
            return;
        }

        Transform lane = lanes[entry.laneIndex];

        // IMPORTANT:
        // Preserve the obstacle's WORLD SCALE when changing from the pool parent
        // to a lane parent. SetParent(false) reuses the old localScale under the
        // new parent's scale and can make the obstacle grow/shrink (for example 6 -> 8).
        obstacle.transform.SetParent(lane, worldPositionStays: true);

        // Match the lane's world position without overwriting the scale preserved above.
        obstacle.transform.position = lane.position;
        obstacle.transform.rotation = lane.rotation;

        // Set the lane GameObject Layer recursively. GameObject.layer is not inherited by parenting.
        if (inheritLaneLayer)
            ApplyLayerRecursively(obstacle.transform, lane.gameObject.layer, applyLayerToObstacleChildren);

        ObstacleConfig capturedConfig = entry.obstacleConfig;
        obstacle.OnDespawn = () => pool.Return(capturedConfig, obstacle);

        // Activate after parenting and assigning the lane layer so OnEnable sees the correct setup.
        obstacle.gameObject.SetActive(true);

        // OnSpawned resets ChangingLaneBehavior's runtime references; configure them after activation.
        ChangingLaneBehavior changingLane = obstacle.GetComponent<ChangingLaneBehavior>();
        if (changingLane == null)
            changingLane = obstacle.GetComponentInChildren<ChangingLaneBehavior>(true);

        if (changingLane != null)
            changingLane.ConfigureLanes(lanes, entry.laneIndex);
    }

    private static void ApplyLayerRecursively(Transform root, int layer, bool includeChildren)
    {
        if (root == null)
            return;

        root.gameObject.layer = layer;

        if (!includeChildren)
            return;

        for (int i = 0; i < root.childCount; i++)
            ApplyLayerRecursively(root.GetChild(i), layer, true);
    }

    // =========================================================
    // PUBLIC API
    // =========================================================

    public void SetWaveConfig(WaveConfig waveConfig)
    {
        if (waveConfig == null)
            return;

        sequentialPatternIndex = 0;
        currentWaveConfig = waveConfig;
        Prewarm(currentWaveConfig);

        if (spawnCoroutine == null)
            StartSpawning();
    }

    private void OnDisable()
    {
        if (listenToGlobalEvents)
        {
            EventBus<OnLevelStartEvent>.Deregister(onLevelStart);
            EventBus<OnLevelCompletedEvent>.Deregister(onLevelCompleted);
            EventBus<OnRoadSectionChanged>.Deregister(onSectionChanged);
            EventBus<OnRoadStageChanged>.Deregister(onStageChanged);
        }

        StopSpawning();
    }
}
