using System;
using UnityEngine;

/// <summary>
/// Runtime controller for a pooled obstacle.
/// Handles behavior initialization, world-speed ticking, despawning,
/// and random sprite variation without changing the obstacle's scale.
/// </summary>
public class Obstacle : MonoBehaviour
{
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
        worldSpeed = assignedWorldSpeed;
        config = obstacleConfig;
        CacheBehaviors();

        // Supports pools that return an already-active instance.
        if (isActiveAndEnabled && gameObject.activeInHierarchy)
            NotifyBehaviorsSpawned();
    }

    private void OnEnable()
    {
        ResolveSpriteRenderer();

        if (randomizeOnEachSpawn)
            ApplyRandomSprite();

        CacheBehaviors();
        NotifyBehaviorsSpawned();
    }

    private void OnDisable()
    {
        // SpawnManager assigns a fresh callback for every new spawn.
        onDespawn = null;
    }

    private void Update()
    {
        if (worldSpeed == null || behaviors == null || behaviors.Length == 0)
            return;

        float currentWorldSpeed = worldSpeed.CurrentWorldSpeed;

        for (int i = 0; i < behaviors.Length; i++)
        {
            IObstacleBehavior behavior = behaviors[i];
            if (behavior != null)
                behavior.Tick(speed * currentWorldSpeed);
        }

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

    private void NotifyBehaviorsSpawned()
    {
        if (behaviors == null)
            return;

        for (int i = 0; i < behaviors.Length; i++)
        {
            if (behaviors[i] != null)
                behaviors[i].OnSpawned(config);
        }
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

    private void Despawn()
    {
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
