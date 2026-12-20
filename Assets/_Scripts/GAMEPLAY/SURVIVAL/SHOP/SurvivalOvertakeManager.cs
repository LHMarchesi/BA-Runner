using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Data sent to the temporary overtake feedback HUD.</summary>
public struct SurvivalOvertakeReward
{
    public bool IsNearMiss;
    public int Streak;
    public float ComboMultiplier;
    public int RawOvertakePoints;
    public int RawNearMissPoints;
    public int RawTotalPoints;
    public int DisplayedPoints;
}

/// <summary>
/// Detects clean vehicle passes for one Survival player rig.
/// Rewards are only issued while that rig's Nitro Reserve is active.
/// Each pooled obstacle spawn is tracked independently through SpawnVersion.
/// </summary>
[DisallowMultipleComponent]
public sealed class SurvivalOvertakeManager : MonoBehaviour
{
    private sealed class TargetState
    {
        public int SpawnVersion;
        public bool TrackingForCurrentNitro;
        public bool HasEncountered;
        public float PreviousRelativeX;
        public float MinimumSideGap = float.PositiveInfinity;
    }

    public event Action<SurvivalOvertakeReward, Vector3> RewardAwarded;

    private readonly Dictionary<Obstacle, TargetState> targets = new Dictionary<Obstacle, TargetState>();
    private readonly List<Obstacle> completedTargets = new List<Obstacle>();
    private readonly List<Collider2D> playerColliders = new List<Collider2D>();
    private readonly HashSet<int> loggedConfigIds = new HashSet<int>();

    private PlayerController player;
    private SurvivalEquipmentRuntime equipment;
    private ScoreSystem scoreSystem;
    private SurvivalOvertakeDefinition definition;

    private bool initialized;
    private bool wasNitroActive;
    private float lastAwardTime = float.NegativeInfinity;
    private int currentStreak;
    private bool warnedNoPlayerCollider;

    public int CurrentStreak => currentStreak;
    public float ComboWindowSeconds => definition != null ? Mathf.Max(0.1f, definition.comboWindowSeconds) : 3f;
    public int TrackedVehicleCount => targets.Count;

    public void Initialize(
        PlayerController playerController,
        SurvivalEquipmentRuntime equipmentRuntime,
        ScoreSystem scoringSystem)
    {
        UnsubscribeFromObstacles();
        targets.Clear();
        completedTargets.Clear();

        player = playerController;
        equipment = equipmentRuntime;
        scoreSystem = scoringSystem;
        definition = Resources.Load<SurvivalOvertakeDefinition>("SurvivalOvertakeDefinition");

        currentStreak = 0;
        lastAwardTime = float.NegativeInfinity;
        wasNitroActive = false;
        warnedNoPlayerCollider = false;
        loggedConfigIds.Clear();

        CachePlayerColliders();

        if (player == null || equipment == null || scoreSystem == null)
        {
            Debug.LogError("[Survival Overtake] Initialization failed: Player, Equipment or ScoreSystem is missing.", this);
            initialized = false;
            return;
        }

        if (definition == null)
        {
            Debug.LogWarning(
                "[Survival Overtake] Resources/SurvivalOvertakeDefinition.asset not found. Nitro overtake rewards are disabled.",
                this);
            initialized = false;
            return;
        }

        Obstacle.Spawned += HandleObstacleSpawned;
        Obstacle.Despawned += HandleObstacleDespawned;
        initialized = true;

        // Catch vehicles that were already active before this manager subscribed.
        Obstacle[] activeObstacles = Obstacle.GetActiveInstancesSnapshot();
        for (int i = 0; i < activeObstacles.Length; i++)
            RegisterTarget(activeObstacles[i]);

        Debug.Log(
            "[Survival Overtake] Initialized. Eligible active vehicle targets: " + targets.Count +
            ". Rewards require Nitro Reserve.",
            this);
    }

    private void Update()
    {
        if (!initialized || player == null || !player.IsAlive)
            return;

        bool nitroActive = equipment != null && equipment.IsNitroActive;
        bool observationAllowed = !definition.requireNitro || nitroActive;
        if (!observationAllowed)
        {
            if (wasNitroActive)
                EndNitroObservation();
            wasNitroActive = false;
            return;
        }

        if (!wasNitroActive)
        {
            wasNitroActive = BeginNitroObservation();
            if (!wasNitroActive)
                return;
        }

        if (!TryGetCombinedBounds(playerColliders, out Bounds playerBounds))
        {
            // Some player prefabs enable their gameplay collider after run setup.
            // Retry once the Nitro observation begins rather than permanently
            // disabling overtake detection because Initialize ran too early.
            CachePlayerColliders();
            if (!TryGetCombinedBounds(playerColliders, out playerBounds))
            {
                if (!warnedNoPlayerCollider)
                {
                    Debug.LogWarning("[Survival Overtake] Player has no active Collider2D; vehicle passes cannot be detected.", player);
                    warnedNoPlayerCollider = true;
                }
                return;
            }
        }

        completedTargets.Clear();

        foreach (KeyValuePair<Obstacle, TargetState> pair in targets)
        {
            Obstacle obstacle = pair.Key;
            TargetState state = pair.Value;

            if (obstacle == null || !obstacle.gameObject.activeInHierarchy ||
                obstacle.SpawnVersion != state.SpawnVersion)
            {
                completedTargets.Add(obstacle);
                continue;
            }

            if (!state.TrackingForCurrentNitro)
                continue;

            if (!obstacle.TryGetWorldBounds(out Bounds obstacleBounds))
                continue;

            float relativeX = obstacleBounds.center.x - playerBounds.center.x;
            float combinedHalfWidth = obstacleBounds.extents.x + playerBounds.extents.x;
            float longitudinalGap = Mathf.Abs(relativeX) - combinedHalfWidth;

            // Only the two lanes immediately adjacent to the player's current
            // lane are eligible. Lane identity is resolved by world-space Y,
            // so the order of the lane array is irrelevant.
            bool isAdjacentLane = player.IsLaneAdjacentToWorldY(obstacleBounds.center.y);

            if (isAdjacentLane)
            {
                // Track the closest side-to-side gap only while the vehicles are
                // longitudinally alongside one another.
                if (longitudinalGap <= 0.08f)
                {
                    state.HasEncountered = true;
                    TrackSideGap(state, playerBounds, obstacleBounds);
                }

                // Swept-crossing fallback prevents a fast Nitro frame from skipping
                // the narrow overlap window entirely.
                bool crossedCenter = state.PreviousRelativeX > 0f && relativeX <= 0f;
                if (crossedCenter && !state.HasEncountered)
                {
                    state.HasEncountered = true;
                    TrackSideGap(state, playerBounds, obstacleBounds);
                }
            }

            // Complete the pass only once the obstacle's entire collider is behind
            // the player's collider. A collision despawns the target before this point.
            bool fullyPassed = obstacleBounds.max.x <= playerBounds.min.x;
            if (fullyPassed)
            {
                // HasEncountered can only become true while the target occupied
                // an adjacent lane during the actual passing window.
                if (state.HasEncountered)
                    AwardOvertake(state, obstacle);

                completedTargets.Add(obstacle);
                continue;
            }

            state.PreviousRelativeX = relativeX;
        }

        for (int i = 0; i < completedTargets.Count; i++)
            targets.Remove(completedTargets[i]);
    }

    private void CachePlayerColliders()
    {
        playerColliders.Clear();
        if (player == null)
            return;

        Collider2D[] colliders = player.GetComponentsInChildren<Collider2D>(false);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D collider = colliders[i];
            if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
                playerColliders.Add(collider);
        }
    }

    private bool BeginNitroObservation()
    {
        if (!TryGetCombinedBounds(playerColliders, out Bounds playerBounds))
        {
            CachePlayerColliders();
            if (!TryGetCombinedBounds(playerColliders, out playerBounds))
                return false;
        }

        foreach (KeyValuePair<Obstacle, TargetState> pair in targets)
        {
            Obstacle obstacle = pair.Key;
            TargetState state = pair.Value;
            state.TrackingForCurrentNitro = false;
            state.HasEncountered = false;
            state.MinimumSideGap = float.PositiveInfinity;

            if (obstacle == null || !obstacle.gameObject.activeInHierarchy ||
                !obstacle.TryGetWorldBounds(out Bounds obstacleBounds))
                continue;

            float relativeX = obstacleBounds.center.x - playerBounds.center.x;
            if (relativeX <= 0f)
                continue; // It was already alongside/behind the player when Nitro began.

            state.SpawnVersion = obstacle.SpawnVersion;
            state.PreviousRelativeX = relativeX;
            state.TrackingForCurrentNitro = true;
        }

        return true;
    }

    private void EndNitroObservation()
    {
        foreach (TargetState state in targets.Values)
        {
            state.TrackingForCurrentNitro = false;
            state.HasEncountered = false;
            state.MinimumSideGap = float.PositiveInfinity;
        }
    }

    private void TrackSideGap(TargetState state, Bounds playerBounds, Bounds obstacleBounds)
    {
        float sideGap;
        if (playerBounds.max.y < obstacleBounds.min.y)
            sideGap = obstacleBounds.min.y - playerBounds.max.y;
        else if (obstacleBounds.max.y < playerBounds.min.y)
            sideGap = playerBounds.min.y - obstacleBounds.max.y;
        else
            sideGap = 0f; // Same-lane/overlapping vertical bounds; not a near miss.

        if (sideGap > 0f)
            state.MinimumSideGap = Mathf.Min(state.MinimumSideGap, sideGap);
    }

    private void AwardOvertake(TargetState state, Obstacle obstacle)
    {
        if (player == null || !player.IsAlive || scoreSystem == null)
            return;

        // Only Nitro can produce a reward in this first iteration.
        if (definition.requireNitro && (equipment == null || !equipment.IsNitroActive))
            return;

        float now = Time.time;
        if (currentStreak <= 0 || now - lastAwardTime > definition.comboWindowSeconds)
            currentStreak = 1;
        else
            currentStreak++;

        lastAwardTime = now;

        float comboMultiplier = definition.GetComboMultiplier(currentStreak);
        int rawOvertakePoints = Mathf.RoundToInt(Mathf.Max(0, definition.overtakeBaseScore) * comboMultiplier);
        bool isNearMiss = !float.IsInfinity(state.MinimumSideGap) &&
                          definition.IsNearMissGap(state.MinimumSideGap);
        int rawNearMissPoints = isNearMiss
            ? Mathf.RoundToInt(Mathf.Max(0, definition.nearMissBonus) * comboMultiplier)
            : 0;
        int rawTotal = rawOvertakePoints + rawNearMissPoints;

        if (rawTotal <= 0)
            return;

        scoreSystem.AddBonusScore(rawTotal);
        int displayedPoints = Mathf.FloorToInt(rawTotal * scoreSystem.ScoreMultiplier);

        SurvivalOvertakeReward reward = new SurvivalOvertakeReward
        {
            IsNearMiss = isNearMiss,
            Streak = currentStreak,
            ComboMultiplier = comboMultiplier,
            RawOvertakePoints = rawOvertakePoints,
            RawNearMissPoints = rawNearMissPoints,
            RawTotalPoints = rawTotal,
            DisplayedPoints = displayedPoints
        };

        Vector3 popupWorldPosition = obstacle != null
            ? obstacle.transform.position + Vector3.up * 0.8f
            : player.transform.position + Vector3.up * 0.8f;

        if (obstacle != null && obstacle.TryGetWorldBounds(out Bounds obstacleBounds))
        {
            popupWorldPosition = new Vector3(
                obstacleBounds.center.x,
                obstacleBounds.max.y + 0.3f,
                obstacle.transform.position.z);
        }

        RewardAwarded?.Invoke(reward, popupWorldPosition);

        AudioClip clip = isNearMiss ? definition.nearMissSound : definition.overtakeSound;
        if (clip != null && AudioManager.Instance != null)
            AudioManager.Instance.PlaySFX(clip);

        Debug.Log(
            $"[Survival Overtake] {(isNearMiss ? "NEAR MISS" : "OVERTAKE")} | " +
            $"Streak: {currentStreak} | Combo: x{comboMultiplier:0.##} | +{displayedPoints} displayed score.",
            this);
    }

    private void HandleObstacleSpawned(Obstacle obstacle)
    {
        RegisterTarget(obstacle);
    }

    private void HandleObstacleDespawned(Obstacle obstacle)
    {
        if (obstacle != null)
            targets.Remove(obstacle);
    }

    private void RegisterTarget(Obstacle obstacle)
    {
        if (!initialized || obstacle == null || obstacle.Config == null ||
            !obstacle.Config.CanBeOvertaken)
            return;

        int configId = obstacle.Config.GetInstanceID();
        if (loggedConfigIds.Add(configId))
        {
            Debug.Log(
                "[Survival Overtake] Vehicle target enabled by ObstacleConfig: " + obstacle.Config.name,
                obstacle.Config);
        }

        TargetState state = new TargetState
        {
            SpawnVersion = obstacle.SpawnVersion
        };

        bool observationAllowed = !definition.requireNitro ||
                                  (equipment != null && equipment.IsNitroActive);
        if (observationAllowed &&
            TryGetCombinedBounds(playerColliders, out Bounds playerBounds) &&
            obstacle.TryGetWorldBounds(out Bounds obstacleBounds))
        {
            float relativeX = obstacleBounds.center.x - playerBounds.center.x;
            if (relativeX > 0f)
            {
                state.TrackingForCurrentNitro = true;
                state.PreviousRelativeX = relativeX;
            }
        }

        targets[obstacle] = state;
    }

    private static bool TryGetCombinedBounds(List<Collider2D> colliders, out Bounds bounds)
    {
        bounds = default;
        bool found = false;

        if (colliders == null)
            return false;

        for (int i = colliders.Count - 1; i >= 0; i--)
        {
            Collider2D collider = colliders[i];
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
            {
                colliders.RemoveAt(i);
                continue;
            }

            if (!found)
            {
                bounds = collider.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(collider.bounds);
            }
        }

        return found;
    }

    private void UnsubscribeFromObstacles()
    {
        Obstacle.Spawned -= HandleObstacleSpawned;
        Obstacle.Despawned -= HandleObstacleDespawned;
    }

    private void OnDisable()
    {
        UnsubscribeFromObstacles();
        targets.Clear();
        initialized = false;
    }

    private void OnDestroy()
    {
        UnsubscribeFromObstacles();
    }
}
