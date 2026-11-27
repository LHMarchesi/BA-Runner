using UnityEngine;

public class ChangingLaneBehavior : MonoBehaviour, IObstacleBehavior
{
    private ChangingLaneObstacleConfig config;
    private Transform[] availableLanes;

    private int currentLaneIndex = -1;
    private int targetLaneIndex = -1;

    private bool isChangingLane;
    private bool hasChangedLane;

    private float distanceTravelled;
    private float targetWorldY;
    private bool lanesConfigured;

    public void OnSpawned(ObstacleConfig obstacleConfig)
    {
        config = obstacleConfig as ChangingLaneObstacleConfig;

        distanceTravelled = 0f;
        isChangingLane = false;
        hasChangedLane = false;
        targetLaneIndex = -1;
        targetWorldY = 0f;
        availableLanes = null;
        currentLaneIndex = -1;
        lanesConfigured = false;
    }

    /// <summary>
    /// Called by SpawnManager after the obstacle has been parented and activated.
    /// </summary>
    public void ConfigureLanes(Transform[] lanes, int spawnLaneIndex)
    {
        if (lanes == null || lanes.Length == 0)
        {
            lanesConfigured = false;
            return;
        }

        if (spawnLaneIndex < 0 || spawnLaneIndex >= lanes.Length || lanes[spawnLaneIndex] == null)
        {
            lanesConfigured = false;
            return;
        }

        availableLanes = lanes;
        currentLaneIndex = spawnLaneIndex;
        lanesConfigured = true;

        // Ensure the pooled obstacle hierarchy matches its current lane's GameObject Layer.
        ApplyGameObjectLayerRecursively(transform, lanes[spawnLaneIndex].gameObject.layer);
    }

    public void Tick(float worldSpeed)
    {
        if (config == null || !lanesConfigured)
            return;

        float frameDistance = Mathf.Abs(worldSpeed) * Time.deltaTime;

        MoveHorizontally(frameDistance);

        if (!isChangingLane && !hasChangedLane)
        {
            distanceTravelled += frameDistance;

            if (distanceTravelled >= config.changeDistance)
                BeginLaneChange();
        }

        if (isChangingLane)
            UpdateLaneChange();
    }

    private void MoveHorizontally(float frameDistance)
    {
        Vector3 localPosition = transform.localPosition;
        localPosition.x -= frameDistance;
        transform.localPosition = localPosition;
    }

    private void BeginLaneChange()
    {
        targetLaneIndex = FindTargetLaneIndex();

        if (targetLaneIndex < 0)
        {
            // No valid lane exists in the requested direction. Do not retry every frame.
            hasChangedLane = true;
            return;
        }

        hasChangedLane = true;

        Transform targetLane = availableLanes[targetLaneIndex];
        Vector3 worldPosition = transform.position;
        targetWorldY = targetLane.position.y;

        transform.SetParent(targetLane, worldPositionStays: true);
        transform.position = worldPosition;
        transform.SetAsLastSibling();

        // SetParent does not inherit GameObject.layer. Copy the destination lane Layer explicitly.
        ApplyGameObjectLayerRecursively(transform, targetLane.gameObject.layer);

        isChangingLane = true;
    }

    private void UpdateLaneChange()
    {
        Vector3 worldPosition = transform.position;
        worldPosition.y = Mathf.MoveTowards(
            worldPosition.y,
            targetWorldY,
            config.laneChangeSpeed * Time.deltaTime
        );

        transform.position = worldPosition;

        if (Mathf.Abs(transform.position.y - targetWorldY) <= 0.01f)
            FinishLaneChange();
    }

    private void FinishLaneChange()
    {
        Vector3 worldPosition = transform.position;
        worldPosition.y = targetWorldY;
        transform.position = worldPosition;

        Vector3 localPosition = transform.localPosition;
        localPosition.y = 0f;
        transform.localPosition = localPosition;

        currentLaneIndex = targetLaneIndex;
        targetLaneIndex = -1;
        isChangingLane = false;
    }

    private int FindTargetLaneIndex()
    {
        if (availableLanes == null ||
            currentLaneIndex < 0 ||
            currentLaneIndex >= availableLanes.Length ||
            availableLanes[currentLaneIndex] == null)
        {
            return -1;
        }

        float currentY = availableLanes[currentLaneIndex].position.y;
        int bestIndex = -1;
        float closestDistance = Mathf.Infinity;

        for (int i = 0; i < availableLanes.Length; i++)
        {
            if (i == currentLaneIndex || availableLanes[i] == null)
                continue;

            float difference = availableLanes[i].position.y - currentY;

            bool isValidDirection =
                config.changeDirection == ChangingLaneObstacleConfig.LaneChangeDirection.Up
                    ? difference > 0f
                    : difference < 0f;

            if (!isValidDirection)
                continue;

            float distance = Mathf.Abs(difference);

            if (distance >= closestDistance)
                continue;

            closestDistance = distance;
            bestIndex = i;
        }

        return bestIndex;
    }

    private static void ApplyGameObjectLayerRecursively(Transform root, int layer)
    {
        if (root == null)
            return;

        root.gameObject.layer = layer;

        for (int i = 0; i < root.childCount; i++)
            ApplyGameObjectLayerRecursively(root.GetChild(i), layer);
    }

    public bool ShouldDespawn(float despawnXThreshold)
    {
        return transform.localPosition.x < despawnXThreshold;
    }
}
