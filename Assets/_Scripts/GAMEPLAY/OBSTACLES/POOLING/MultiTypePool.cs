using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class MultiTypePool : MonoBehaviour
{

    private readonly Dictionary<ObstacleConfig, Queue<Obstacle>> pools = new();

    public void Prewarm(ObstacleConfig config, WorldSpeed worldSpeed)
    {
        EnsureQueueExists(config, out var queue);

        int toCreate = config.defaultPoolSize - queue.Count;
        for (int i = 0; i < toCreate; i++)
            queue.Enqueue(CreateNew(config, worldSpeed));
    }

    public Obstacle Get(ObstacleConfig config, WorldSpeed worldSpeed)
    {
        if (pools.TryGetValue(config, out var queue) && queue.Count > 0)
            return queue.Dequeue();

        return CreateNew(config, worldSpeed);
    }

    public void Return(ObstacleConfig config, Obstacle obstacle)
    {
        obstacle.gameObject.SetActive(false);
        obstacle.transform.SetParent(transform);

        EnsureQueueExists(config, out var queue);
        queue.Enqueue(obstacle);
    }


    private Obstacle CreateNew(ObstacleConfig config, WorldSpeed worldSpeed)
    {
        Obstacle instance = Instantiate(config.prefab, transform);

        // Ensure pooled obstacle roots are ready to be sorted as one visual unit.
        // SpawnManager assigns the final lane-specific Sorting Layer/order just before activation.
        if (instance.GetComponent<SortingGroup>() == null)
            instance.gameObject.AddComponent<SortingGroup>();

        // Instantiate() preserves the prefab's active state and invokes OnEnable.
        // Disable it before Initialize so prewarming never starts obstacle behaviors.
        // Initialize stores the config/world speed while inactive; the first real
        // SetActive(true) from SpawnManager then triggers OnSpawned exactly at spawn.
        instance.gameObject.SetActive(false);
        instance.Initialize(worldSpeed, config);

        return instance;
    }

    private void EnsureQueueExists(ObstacleConfig config, out Queue<Obstacle> queue)
    {
        if (!pools.TryGetValue(config, out queue))
        {
            queue = new Queue<Obstacle>();
            pools[config] = queue;
        }
    }
}
