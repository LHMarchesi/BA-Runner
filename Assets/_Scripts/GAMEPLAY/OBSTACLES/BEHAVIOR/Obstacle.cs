using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime controller for a pooled obstacle.
/// Handles behavior initialization, world-speed ticking, despawning,
/// and random sprite variation without changing the obstacle's scale.
/// </summary>
public class Obstacle : MonoBehaviour
{
    private static readonly HashSet<Obstacle> ActiveInstances = new HashSet<Obstacle>();

    /// <summary>Raised once for every activation/spawn of a pooled obstacle.</summary>
    public static event Action<Obstacle> Spawned;
    /// <summary>Raised when an obstacle leaves the active world or returns to its pool.</summary>
    public static event Action<Obstacle> Despawned;
    [Header("Movement")]
    [SerializeField] private float speed = 1f;
    [SerializeField] private WorldSpeed worldSpeed;

    [Header("Sprite Variation")]
    [Tooltip("SpriteRenderer used to display this obstacle. If empty, this object and its children are searched.")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Tooltip("Sprites eligible for random selection. A new sprite is selected each time the pooled obstacle is enabled.")]
    [SerializeField] private Sprite[] sprites;

    [SerializeField] private bool randomizeOnEachSpawn = true;

    [Tooltip("When enabled, avoids selecting the same valid array entry on two consecutive spawns, if possible.")]
    [SerializeField] private bool avoidImmediateRepeat = true;

    [Header("Debug")]
    [SerializeField] private bool logSpriteSelection;

    private ObstacleConfig config;
    private IObstacleBehavior[] behaviors;
    private Action onDespawn;
    private int lastSpriteIndex = -1;
    private bool spawnNotificationPending;
    private bool isDespawning;
    private bool registeredAsActiveSpawn;

    /// <summary>The configuration assigned by SpawnManager / MultiTypePool.</summary>
    public ObstacleConfig Config => config;

    /// <summary>Increments each time this pooled instance is spawned again.</summary>
    public int SpawnVersion { get; private set; }

    public static Obstacle[] GetActiveInstancesSnapshot()
    {
        List<Obstacle> snapshot = new List<Obstacle>(ActiveInstances.Count);
        foreach (Obstacle obstacle in ActiveInstances)
        {
            if (obstacle != null && obstacle.gameObject.activeInHierarchy)
                snapshot.Add(obstacle);
        }
        return snapshot.ToArray();
    }

    /// <summary>
    /// Callback assigned by SpawnManager to return this instance to its pool.
    /// </summary>
    public Action OnDespawn
    {
        get => onDespawn;
        set => onDespawn = value;
    }

    private void Awake()
    {
        ResolveSpriteRenderer();
        CacheBehaviors();
    }

    /// <summary>
    /// Called by the pool when the obstacle is retrieved.
    /// Safe to call repeatedly for pooled instances.
    /// </summary>
    public void Initialize(WorldSpeed assignedWorldSpeed, ObstacleConfig obstacleConfig = null)
    {
        UnregisterActiveSpawn();
        worldSpeed = assignedWorldSpeed;
        config = obstacleConfig;
        CacheBehaviors();

        // Do not notify obstacle behaviors from OnEnable before the pool has
        // assigned its ObstacleConfig. This pending flag supports both pool orders:
        // Initialize -> SetActive(true), and SetActive(true) -> Initialize.
        spawnNotificationPending = true;
        TryNotifyBehaviorsSpawned();
    }

    private void OnEnable()
    {
        isDespawning = false;
        ResolveSpriteRenderer();

        if (randomizeOnEachSpawn)
            ApplyRandomSprite();

        CacheBehaviors();

        // MultiTypePool creates an obstacle, initializes it, disables it for the
        // prewarm queue, and later enables it again when Get() dequeues it.
        // Re-arm the callback every time an already-configured pooled obstacle
        // becomes active. Without this, OnDisable clears the pending flag and
        // SportCarBehavior.OnSpawned is never called on real reuse.
        if (config != null)
            spawnNotificationPending = true;

        TryNotifyBehaviorsSpawned();
    }

    private void OnDisable()
    {
        UnregisterActiveSpawn();

        // The next OnEnable will re-arm notification when config is already set.
        // Keep the assigned ObstacleConfig and WorldSpeed so a pooled instance can
        // be activated directly by MultiTypePool.Get() without another Initialize().
        spawnNotificationPending = false;

        // SpawnManager assigns a fresh callback for every new spawn.
        onDespawn = null;
    }

    private void Update()
    {
        if (behaviors == null || behaviors.Length == 0)
            return;

        // Behavior logic (warning countdown, charge movement, etc.) must still tick
        // even when a scene has not assigned WorldSpeed. Use neutral speed as a
        // safe fallback instead of silently skipping every behavior.
        float currentWorldSpeed = worldSpeed != null
            ? worldSpeed.CurrentWorldSpeed
            : 1f;

        for (int i = 0; i < behaviors.Length; i++)
        {
            IObstacleBehavior behavior = behaviors[i];
            if (behavior != null)
                behavior.Tick(speed * currentWorldSpeed);
        }

        if (config != null)
            CheckDespawn();
    }

    /// <summary>
    /// Selects and assigns a random sprite variation.
    /// This method never modifies Transform scale, position, rotation or collider size.
    /// </summary>
    public void ApplyRandomSprite()
    {
        ResolveSpriteRenderer();

        if (spriteRenderer == null)
        {
            Debug.LogWarning(
                $"[{nameof(Obstacle)}] No SpriteRenderer found on '{name}' or its children.",
                this);
            return;
        }

        if (sprites == null || sprites.Length == 0)
            return;

        int selectedIndex = GetRandomValidSpriteIndex();
        if (selectedIndex < 0)
            return;

        Sprite selectedSprite = sprites[selectedIndex];
        if (selectedSprite == null)
            return;

        // Deliberately do not adjust scale. All variants keep the prefab's
        // authored Transform scale and the collider remains unchanged.
        spriteRenderer.sprite = selectedSprite;
        lastSpriteIndex = selectedIndex;

        if (logSpriteSelection)
        {
            Debug.Log(
                $"[{nameof(Obstacle)}] '{name}' selected sprite '{selectedSprite.name}' (index {selectedIndex}); " +
                $"visual localScale remains {spriteRenderer.transform.localScale}.",
                this);
        }
    }

    private int GetRandomValidSpriteIndex()
    {
        int validCount = 0;
        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] != null)
                validCount++;
        }

        if (validCount == 0)
        {
            Debug.LogWarning(
                $"[{nameof(Obstacle)}] Sprite list on '{name}' contains no valid sprites.",
                this);
            return -1;
        }

        if (!avoidImmediateRepeat || validCount == 1 || lastSpriteIndex < 0)
            return GetRandomValidIndex();

        int selected = GetRandomValidIndex();
        int attempts = 0;

        while (selected == lastSpriteIndex && attempts < 20)
        {
            selected = GetRandomValidIndex();
            attempts++;
        }

        // Deterministic fallback if random selection repeatedly picks the same entry.
        if (selected == lastSpriteIndex)
        {
            for (int i = 0; i < sprites.Length; i++)
            {
                if (i != lastSpriteIndex && sprites[i] != null)
                    return i;
            }
        }

        return selected;
    }

    private int GetRandomValidIndex()
    {
        int validCount = 0;
        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] != null)
                validCount++;
        }

        if (validCount == 0)
            return -1;

        int pick = UnityEngine.Random.Range(0, validCount);
        for (int i = 0; i < sprites.Length; i++)
        {
            if (sprites[i] == null)
                continue;

            if (pick == 0)
                return i;

            pick--;
        }

        return -1;
    }

    private void ResolveSpriteRenderer()
    {
        if (spriteRenderer != null)
            return;

        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
    }

    private void CacheBehaviors()
    {
        behaviors = GetComponents<IObstacleBehavior>();
    }

    private void TryNotifyBehaviorsSpawned()
    {
        if (!spawnNotificationPending ||
            config == null ||
            behaviors == null ||
            !isActiveAndEnabled ||
            !gameObject.activeInHierarchy)
        {
            return;
        }

        // Consume the notification before invoking callbacks to prevent accidental
        // duplicate OnSpawned calls if a behavior causes another lifecycle operation.
        spawnNotificationPending = false;
        RegisterActiveSpawn();

        for (int i = 0; i < behaviors.Length; i++)
        {
            if (behaviors[i] != null)
                behaviors[i].OnSpawned(config);
        }
    }


    private void RegisterActiveSpawn()
    {
        if (registeredAsActiveSpawn)
            return;

        registeredAsActiveSpawn = true;
        SpawnVersion++;
        ActiveInstances.Add(this);
        Spawned?.Invoke(this);
    }

    private void UnregisterActiveSpawn()
    {
        if (!registeredAsActiveSpawn)
            return;

        registeredAsActiveSpawn = false;
        ActiveInstances.Remove(this);
        Despawned?.Invoke(this);
    }

    /// <summary>
    /// Returns the combined world bounds of this obstacle's enabled colliders.
    /// Used by Nitro Overtake detection; it does not alter colliders or transforms.
    /// </summary>
    public bool TryGetWorldBounds(out Bounds bounds)
    {
        bounds = default;
        Collider2D[] colliders = GetComponentsInChildren<Collider2D>(false);
        bool found = false;

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D collider = colliders[i];
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy)
                continue;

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

    // =========================================================
    // DESPAWN
    // =========================================================

    private void CheckDespawn()
    {
        float threshold = config != null ? config.despawnXThreshold : -15f;

        for (int i = 0; i < behaviors.Length; i++)
        {
            IObstacleBehavior behavior = behaviors[i];
            if (behavior != null && behavior.ShouldDespawn(threshold))
            {
                Despawn();
                return;
            }
        }
    }

    /// <summary>
    /// Allows a gameplay ability (Reinforced Bumper) to consume this obstacle
    /// through the same pool callback used by normal despawning.
    /// </summary>
    public bool DespawnFromPlayerImpact()
    {
        if (!gameObject.activeInHierarchy || isDespawning)
            return false;

        Despawn();
        return true;
    }

    private void Despawn()
    {
        if (isDespawning)
            return;

        isDespawning = true;
        Action callback = onDespawn;
        onDespawn = null;

        if (callback != null)
        {
            // Pooled obstacle: return it to the pool (the pool disables it).
            callback.Invoke();
        }
        else
        {
            // Non-pooled obstacle (for example, a speed indicator): auto-destroy.
            Destroy(gameObject);
        }
    }
}
