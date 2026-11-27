using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Assigns a dedicated Sorting Layer (or a per-lane sorting order fallback) to
/// the front/rear spawn-lane roots and updates the player's SortingGroup whenever
/// PlayerController changes its selected lane.
///
/// Lane depth is derived from world Y, not from array order:
/// highest Y = farthest/back lane; lowest Y = nearest/front lane.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SortingGroup))]
public sealed class LaneSortingController : MonoBehaviour
{
    [Header("Spawn Lane Roots")]
    [Tooltip("Assign the lane parent Transforms used by SpawnManager for front-side obstacles.")]
    [SerializeField] private Transform[] frontLaneRoots;

    [Tooltip("Assign the lane parent Transforms used by SpawnManager for rear-side obstacles.")]
    [SerializeField] private Transform[] rearLaneRoots;

    [Header("Sorting Layers By Depth")]
    [Tooltip("Sorting Layer names ordered from farthest/top lane to nearest/bottom lane. Create these in Project Settings > Tags and Layers > Sorting Layers in the same back-to-front order.")]
    [SerializeField] private string[] sortingLayersTopToBottom =
    {
        "Lane_Back",
        "Lane_MiddleBack",
        "Lane_MiddleFront",
        "Lane_Front"
    };

    [Tooltip("If the custom Sorting Layers are missing, all lanes use this layer and get different Order in Layer values.")]
    [SerializeField] private string fallbackSortingLayer = "Default";

    [Header("Order In Layer")]
    [SerializeField] private int laneBaseOrder = 0;
    [Min(1)] [SerializeField] private int sortingOrderStep = 10;
    [Tooltip("The player is drawn this many orders in front of other objects in the same lane.")]
    [SerializeField] private int playerOrderOffset = 1;

    [Header("Setup")]
    [SerializeField] private bool addMissingLaneSortingGroups = true;
    [SerializeField] private bool logSetup = true;

    private Transform[] playerLaneReferences;
    private SortingGroup playerSortingGroup;
    private readonly List<float> laneHeightsTopToBottom = new List<float>();
    private readonly HashSet<Transform> configuredRoots = new HashSet<Transform>();
    private bool initialized;
    private bool useDedicatedSortingLayers;
    private int lastAppliedLane = -1;

    /// <summary>
    /// Called by PlayerController.Awake using the same lane array that drives movement.
    /// </summary>
    public void Initialize(Transform[] logicalPlayerLanes)
    {
        if (initialized)
            return;

        playerLaneReferences = logicalPlayerLanes;
        playerSortingGroup = GetComponent<SortingGroup>();

        if (playerLaneReferences == null || playerLaneReferences.Length == 0)
        {
            Debug.LogError("[LaneSortingController] Player lane references are empty. Assign lanes in PlayerController.", this);
            return;
        }

        BuildLaneHeightMap();
        if (laneHeightsTopToBottom.Count == 0)
        {
            Debug.LogError("[LaneSortingController] Could not determine lane heights. Check PlayerController lane references.", this);
            return;
        }

        ValidateSortingLayerConfiguration();
        ConfigureLaneRoots(frontLaneRoots, "Front");
        ConfigureLaneRoots(rearLaneRoots, "Rear");

        initialized = true;

        if (logSetup)
        {
            string mode = useDedicatedSortingLayers
                ? "dedicated Sorting Layers"
                : $"'{fallbackSortingLayer}' with per-lane Order in Layer";

            Debug.Log(
                $"[LaneSortingController] Initialized {laneHeightsTopToBottom.Count} logical lanes using {mode}. " +
                $"Configured spawn roots: {configuredRoots.Count}.",
                this);
        }
    }

    /// <summary>
    /// Applies the Sorting Layer and Order in Layer of the selected logical lane to the player.
    /// Call this whenever PlayerController selects a new lane.
    /// </summary>
    public void SetPlayerLane(int laneIndex)
    {
        if (!initialized)
        {
            Debug.LogWarning("[LaneSortingController] SetPlayerLane was called before Initialize completed.", this);
            return;
        }

        if (laneIndex < 0 || laneIndex >= playerLaneReferences.Length || playerLaneReferences[laneIndex] == null)
        {
            Debug.LogError($"[LaneSortingController] Invalid player lane index: {laneIndex}.", this);
            return;
        }

        int depthRank = GetDepthRank(playerLaneReferences[laneIndex].position.y);
        if (depthRank < 0)
            return;

        string layerName = GetSortingLayerName(depthRank);
        int order = GetLaneOrder(depthRank) + playerOrderOffset;

        playerSortingGroup.sortingLayerName = layerName;
        playerSortingGroup.sortingOrder = order;

        if (lastAppliedLane != laneIndex && logSetup)
        {
            Debug.Log(
                $"[LaneSortingController] Player moved to lane index {laneIndex}, world Y={playerLaneReferences[laneIndex].position.y:0.###}, " +
                $"depth rank={depthRank}, Sorting Layer='{layerName}', Order={order}.",
                this);
        }

        lastAppliedLane = laneIndex;
    }

    private void BuildLaneHeightMap()
    {
        laneHeightsTopToBottom.Clear();

        for (int i = 0; i < playerLaneReferences.Length; i++)
        {
            Transform lane = playerLaneReferences[i];
            if (lane == null)
                continue;

            float y = lane.position.y;
            bool alreadyAdded = false;

            for (int h = 0; h < laneHeightsTopToBottom.Count; h++)
            {
                if (Mathf.Abs(laneHeightsTopToBottom[h] - y) <= 0.001f)
                {
                    alreadyAdded = true;
                    break;
                }
            }

            if (!alreadyAdded)
                laneHeightsTopToBottom.Add(y);
        }

        // The highest world Y is the farthest lane; the lowest is the foreground lane.
        laneHeightsTopToBottom.Sort((a, b) => b.CompareTo(a));
    }

    private void ValidateSortingLayerConfiguration()
    {
        if (sortingLayersTopToBottom == null || sortingLayersTopToBottom.Length < laneHeightsTopToBottom.Count)
        {
            useDedicatedSortingLayers = false;
            Debug.LogWarning(
                $"[LaneSortingController] There are {laneHeightsTopToBottom.Count} lanes but only " +
                $"{(sortingLayersTopToBottom == null ? 0 : sortingLayersTopToBottom.Length)} Sorting Layer names. " +
                "Using the fallback layer with per-lane sorting orders.", this);
            return;
        }

        for (int i = 0; i < laneHeightsTopToBottom.Count; i++)
        {
            if (!SortingLayerExists(sortingLayersTopToBottom[i]))
            {
                useDedicatedSortingLayers = false;
                Debug.LogWarning(
                    $"[LaneSortingController] Sorting Layer '{sortingLayersTopToBottom[i]}' does not exist. " +
                    $"Using fallback layer '{fallbackSortingLayer}'. Create the lane Sorting Layers in Project Settings to use dedicated layers.", this);
                return;
            }
        }

        if (!SortingLayerExists(fallbackSortingLayer))
        {
            Debug.LogWarning(
                $"[LaneSortingController] Fallback Sorting Layer '{fallbackSortingLayer}' does not exist. Unity will use Default if fallback is needed.", this);
        }

        useDedicatedSortingLayers = true;
    }

    private static bool SortingLayerExists(string layerName)
    {
        if (string.IsNullOrWhiteSpace(layerName))
            return false;

        SortingLayer[] layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i].name == layerName)
                return true;
        }

        return false;
    }

    private void ConfigureLaneRoots(Transform[] roots, string collectionName)
    {
        if (roots == null || roots.Length == 0)
        {
            Debug.LogWarning($"[LaneSortingController] No {collectionName} lane roots assigned. Obstacles spawned on that side will not receive automatic lane sorting.", this);
            return;
        }

        for (int i = 0; i < roots.Length; i++)
        {
            Transform root = roots[i];
            if (root == null)
            {
                Debug.LogWarning($"[LaneSortingController] {collectionName} lane root element {i} is empty.", this);
                continue;
            }

            int depthRank = GetDepthRank(root.position.y);
            if (depthRank < 0)
            {
                Debug.LogWarning($"[LaneSortingController] Could not map '{root.name}' to a player lane by world Y.", root);
                continue;
            }

            SortingGroup group = root.GetComponent<SortingGroup>();
            if (group == null)
            {
                if (!addMissingLaneSortingGroups)
                {
                    Debug.LogWarning($"[LaneSortingController] '{root.name}' has no SortingGroup and auto-add is disabled.", root);
                    continue;
                }

                group = root.gameObject.AddComponent<SortingGroup>();
            }

            group.sortingLayerName = GetSortingLayerName(depthRank);
            group.sortingOrder = GetLaneOrder(depthRank);
            configuredRoots.Add(root);

            if (logSetup)
            {
                Debug.Log(
                    $"[LaneSortingController] {collectionName} root '{root.name}' -> Y={root.position.y:0.###}, " +
                    $"depth rank={depthRank}, Sorting Layer='{group.sortingLayerName}', Order={group.sortingOrder}.",
                    root);
            }
        }
    }

    private int GetDepthRank(float worldY)
    {
        if (laneHeightsTopToBottom.Count == 0)
            return -1;

        int bestIndex = -1;
        float bestDistance = float.PositiveInfinity;

        for (int i = 0; i < laneHeightsTopToBottom.Count; i++)
        {
            float distance = Mathf.Abs(laneHeightsTopToBottom[i] - worldY);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private string GetSortingLayerName(int depthRank)
    {
        if (useDedicatedSortingLayers)
            return sortingLayersTopToBottom[depthRank];

        return SortingLayerExists(fallbackSortingLayer)
            ? fallbackSortingLayer
            : "Default";
    }

    private int GetLaneOrder(int depthRank)
    {
        if (useDedicatedSortingLayers)
            return laneBaseOrder;

        // If custom layers are unavailable, use one Sorting Layer and increasing
        // sortingOrder values from back to front.
        return laneBaseOrder + depthRank * sortingOrderStep;
    }
}
