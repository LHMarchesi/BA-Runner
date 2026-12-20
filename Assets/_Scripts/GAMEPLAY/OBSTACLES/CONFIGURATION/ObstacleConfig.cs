using UnityEngine;

[CreateAssetMenu(fileName = "ObstacleConfig", menuName = "Obstacles/Obstacle Config")]
public class ObstacleConfig : ScriptableObject
{
    public Obstacle prefab;
    public int defaultPoolSize;
    public float despawnXThreshold;
    public enum SpawnSide
    {
        Front,
        Rear
    }

    public SpawnSide spawnSide;

    [Header("Survival Overtake")]
    [Tooltip("Enable only for traffic vehicles that can be safely passed. Hazards, road props and non-vehicle obstacles must remain disabled.")]
    public bool canBeOvertaken;

    public virtual bool CanBeOvertaken => canBeOvertaken;
}
