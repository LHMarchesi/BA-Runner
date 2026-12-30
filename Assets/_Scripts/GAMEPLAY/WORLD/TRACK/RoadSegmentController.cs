using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

/// <summary>
/// Moves and recycles visual road segments in World Space.
///
/// The scroll rate is expressed in UV-widths per second, matching the old
/// BasicLateralMovement behaviour. It is converted to world units using the
/// measured width of the road segments.
///
/// Keep gameplay objects (player, lanes, spawn points and obstacles) outside
/// these segment roots. Each root should contain only the visual renderers
/// that form one complete repeatable piece of road.
/// </summary>
[DefaultExecutionOrder(100)]
public class RoadSegmentController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WorldSpeed worldSpeed;
    [SerializeField] private Camera targetCamera;

    [Tooltip("Each Transform must represent one complete visual road segment.")]
    [SerializeField] private Transform[] segments;

    [Header("Movement")]
    [Tooltip("World-space direction in which the road moves. Usually (-1, 0, 0).")]
    [SerializeField] private Vector3 movementDirection = Vector3.left;

    [FormerlySerializedAs("worldSpeedMultiplier")]
    [Tooltip("UV widths scrolled per unit of WorldSpeed. 0.5 matches the old BasicLateralMovement formula: CurrentWorldSpeed / 2.")]
    [SerializeField, Min(0f)] private float uvScrollRate = 0.5f;

    [Header("Sorting Groups")]
    [Tooltip("Adds one SortingGroup to each visual road segment root so its child SpriteRenderers stay together when compared with parallax meshes and traffic.")]
    [SerializeField] private bool ensureSortingGroupOnSegments = true;
    [Tooltip("Optional Sorting Layer override for road segment groups. Leave empty to inherit the existing group or first child Renderer layer.")]
    [SerializeField] private string roadSortingLayerOverride = "Road";
    [Tooltip("Offset added to the existing root/first-renderer sorting order.")]
    [SerializeField] private int roadSortingOrderOffset = 0;
    [Tooltip("Makes each road segment group sort independently of parent SortingGroups.")]
    [SerializeField] private bool sortRoadSegmentsAtRoot = true;

    [Header("Segment Layout")]
    [SerializeField] private bool arrangeSegmentsOnStart = true;
    [SerializeField] private bool recycleSegments = true;
    [SerializeField] private float gapBetweenSegments = 0f;

    [Tooltip("Extra distance beyond the camera's left edge before a segment is recycled. World units.")]
    [SerializeField, Min(0f)] private float recyclePadding = 0f;

    [Header("Debug")]
    [SerializeField] private bool logSetup = false;
    [SerializeField] private bool logMovementDiagnostics = false;
    [SerializeField] private bool drawGizmos = false;

    private readonly List<SegmentState> validSegments = new List<SegmentState>();
    private Vector3 moveDirection;
    private Vector3 horizontalAxis;
    private float referenceSegmentWidth;
    private bool initialized;
    private bool hasLoggedMoving;
    private string lastBlockedState;

    private sealed class SegmentState
    {
        public Transform root;
        public Renderer[] renderers;
        public float width;
    }

    private void Awake()
    {
        Initialize();
    }

    private void Update()
    {
        if (!initialized)
        {
            ReportBlockedState("Controller is not initialized.");
            return;
        }

        if (worldSpeed == null)
        {
            ReportBlockedState("WorldSpeed reference is missing.");
            return;
        }

        if (worldSpeed.IsFrozen)
        {
            ReportBlockedState("Assigned WorldSpeed.IsFrozen is TRUE.");
            return;
        }

        float currentSpeed = worldSpeed.CurrentWorldSpeed;
        float distanceThisFrame = worldSpeed.DistanceThisFrame;

        if (currentSpeed <= 0.00001f || distanceThisFrame <= 0f)
        {
            ReportBlockedState(
                $"No distance available. CurrentWorldSpeed={currentSpeed:0.#####}, " +
                $"DistanceThisFrame={distanceThisFrame:0.#####}, " +
                $"HasSpeedData={worldSpeed.HasSpeedData}, BaseWorldSpeed={worldSpeed.BaseWorldSpeed:0.#####}, " +
                $"ProgressionMultiplier={worldSpeed.ProgressionMultiplier:0.#####}, " +
                $"PlayerBoostMultiplier={worldSpeed.PlayerBoostMultiplier:0.#####}, " +
                $"SurvivalMultiplier={worldSpeed.SurvivalMultiplier:0.#####}, " +
                $"AbilitySpeedMultiplier={worldSpeed.AbilitySpeedMultiplier:0.#####}, " +
                $"Time.deltaTime={Time.deltaTime:0.#####}, Time.timeScale={Time.timeScale:0.#####}.");
            return;
        }

        // DistanceThisFrame * uvScrollRate is the UV offset delta used by the old
        // BasicLateralMovement. Multiplying by the segment width converts that
        // normalized UV movement into physical world-space movement.
        float uvDelta = distanceThisFrame * uvScrollRate;
        float worldDistance = uvDelta * referenceSegmentWidth;

        if (worldDistance <= 0.000001f)
            return;

        Vector3 displacement = moveDirection * worldDistance;

        for (int i = 0; i < validSegments.Count; i++)
        {
            Transform segment = validSegments[i].root;
            if (segment != null)
                segment.position += displacement;
        }

        if (recycleSegments && targetCamera != null && validSegments.Count > 1)
            RecycleSegmentsThatLeftView();

        if (logMovementDiagnostics && !hasLoggedMoving)
        {
            hasLoggedMoving = true;
        }

        lastBlockedState = null;
    }

    private void Initialize()
    {
        initialized = false;
        validSegments.Clear();
        referenceSegmentWidth = 0f;
        hasLoggedMoving = false;

        if (worldSpeed == null)
            worldSpeed = GetComponent<WorldSpeed>();

        if (targetCamera == null)
            targetCamera = Camera.main;

        moveDirection = movementDirection.sqrMagnitude > 0.0001f
            ? movementDirection.normalized
            : Vector3.left;

        // Positive horizontal axis points toward the side from which new road enters.
        horizontalAxis = -moveDirection;

        if (worldSpeed == null)
        {
            Debug.LogError("[RoadSegmentController] WorldSpeed is not assigned.", this);
            return;
        }

        if (segments == null || segments.Length < 2)
        {
            Debug.LogError("[RoadSegmentController] Assign at least two road segment roots.", this);
            return;
        }

        for (int i = 0; i < segments.Length; i++)
        {
            Transform segment = segments[i];
            if (segment == null)
            {
                Debug.LogWarning($"[RoadSegmentController] Segment slot {i} is empty.", this);
                continue;
            }

            Renderer[] renderers = segment.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                Debug.LogWarning($"[RoadSegmentController] '{segment.name}' has no Renderer children.", segment);
                continue;
            }

            SegmentState state = new SegmentState
            {
                root = segment,
                renderers = renderers
            };

            if (ensureSortingGroupOnSegments)
                ConfigureSegmentSortingGroup(segment, renderers);

            GetProjectedBounds(state, horizontalAxis, out float min, out float max);
            state.width = max - min;

            if (state.width <= 0.0001f)
            {
                Debug.LogWarning(
                    $"[RoadSegmentController] '{segment.name}' has an invalid projected width ({state.width:0.#####}). " +
                    "Check that its child renderers are assigned beneath this segment root.", segment);
                continue;
            }

            validSegments.Add(state);
        }

        if (validSegments.Count < 2)
        {
            Debug.LogError("[RoadSegmentController] At least two valid segments with Renderer components are required.", this);
            return;
        }

        // Use the average width as the world-space equivalent of one UV repeat.
        float widthSum = 0f;
        float minWidth = float.PositiveInfinity;
        float maxWidth = 0f;

        for (int i = 0; i < validSegments.Count; i++)
        {
            float width = validSegments[i].width;
            widthSum += width;
            minWidth = Mathf.Min(minWidth, width);
            maxWidth = Mathf.Max(maxWidth, width);
        }

        referenceSegmentWidth = widthSum / validSegments.Count;

        if (maxWidth - minWidth > referenceSegmentWidth * 0.05f)
        {
            Debug.LogWarning(
                $"[RoadSegmentController] Segment widths differ by more than 5%. " +
                $"Min={minWidth:0.###}, Max={maxWidth:0.###}, Average={referenceSegmentWidth:0.###}. " +
                "For seamless recycling, make the visual segment roots the same width.", this);
        }

        if (arrangeSegmentsOnStart)
            ArrangeSegmentsFromCurrentLeftmost();

        initialized = true;

        if (logSetup)
        {
            Debug.Log(
                $"[RoadSegmentController] Initialized {validSegments.Count} segments. " +
                $"Reference width={referenceSegmentWidth:0.###} world units. " +
                $"Direction={moveDirection}. UV scroll rate={uvScrollRate:0.###}. " +
                $"Expected world speed at current WorldSpeed={worldSpeed.CurrentWorldSpeed * uvScrollRate * referenceSegmentWidth:0.###} units/sec.",
                this);
        }
    }


    private void ConfigureSegmentSortingGroup(Transform segmentRoot, Renderer[] childRenderers)
    {
        if (segmentRoot == null || childRenderers == null || childRenderers.Length == 0)
            return;

        SortingGroup sortingGroup = segmentRoot.GetComponent<SortingGroup>();
        bool hadSortingGroup = sortingGroup != null;
        if (sortingGroup == null)
            sortingGroup = segmentRoot.gameObject.AddComponent<SortingGroup>();

        int sortingLayerId = hadSortingGroup
            ? sortingGroup.sortingLayerID
            : childRenderers[0].sortingLayerID;
        int sortingOrder = hadSortingGroup
            ? sortingGroup.sortingOrder
            : childRenderers[0].sortingOrder;

        if (!string.IsNullOrWhiteSpace(roadSortingLayerOverride))
        {
            if (TryGetSortingLayerId(roadSortingLayerOverride, out int overrideId))
                sortingLayerId = overrideId;
            else
                Debug.LogWarning(
                    $"[RoadSegmentController] Sorting Layer '{roadSortingLayerOverride}' was not found. " +
                    $"'{segmentRoot.name}' keeps its existing sorting layer.", segmentRoot);
        }

        sortingGroup.sortingLayerID = sortingLayerId;
        sortingGroup.sortingOrder = sortingOrder + roadSortingOrderOffset;
        sortingGroup.sortAtRoot = sortRoadSegmentsAtRoot;
    }

    private static bool TryGetSortingLayerId(string layerName, out int layerId)
    {
        SortingLayer[] layers = SortingLayer.layers;
        for (int i = 0; i < layers.Length; i++)
        {
            if (layers[i].name == layerName)
            {
                layerId = layers[i].id;
                return true;
            }
        }

        layerId = 0;
        return false;
    }

    private void ArrangeSegmentsFromCurrentLeftmost()
    {
        validSegments.Sort((a, b) =>
        {
            GetProjectedBounds(a, horizontalAxis, out float aMin, out _);
            GetProjectedBounds(b, horizontalAxis, out float bMin, out _);
            return aMin.CompareTo(bMin);
        });

        GetProjectedBounds(validSegments[0], horizontalAxis, out _, out float previousMax);

        for (int i = 1; i < validSegments.Count; i++)
        {
            SegmentState segment = validSegments[i];
            GetProjectedBounds(segment, horizontalAxis, out float currentMin, out _);

            float desiredMin = previousMax + gapBetweenSegments;
            segment.root.position += horizontalAxis * (desiredMin - currentMin);

            GetProjectedBounds(segment, horizontalAxis, out _, out previousMax);
        }
    }

    private void RecycleSegmentsThatLeftView()
    {
        for (int i = 0; i < validSegments.Count; i++)
        {
            SegmentState segment = validSegments[i];
            GetProjectedBounds(segment, horizontalAxis, out _, out float segmentMax);

            float cameraLeft = GetCameraLeftProjection(segment.root.position);
            if (segmentMax >= cameraLeft - recyclePadding)
                continue;

            float rightmostMax = float.NegativeInfinity;
            for (int j = 0; j < validSegments.Count; j++)
            {
                if (j == i)
                    continue;

                GetProjectedBounds(validSegments[j], horizontalAxis, out _, out float otherMax);
                rightmostMax = Mathf.Max(rightmostMax, otherMax);
            }

            if (float.IsNegativeInfinity(rightmostMax))
                continue;

            GetProjectedBounds(segment, horizontalAxis, out float currentMin, out _);
            float desiredMin = rightmostMax + gapBetweenSegments;
            segment.root.position += horizontalAxis * (desiredMin - currentMin);
        }
    }

    private float GetCameraLeftProjection(Vector3 segmentWorldPosition)
    {
        if (targetCamera == null)
            return float.NegativeInfinity;

        float depth = Vector3.Dot(
            segmentWorldPosition - targetCamera.transform.position,
            targetCamera.transform.forward);

        depth = Mathf.Max(0.01f, depth);
        Vector3 leftMiddle = targetCamera.ViewportToWorldPoint(new Vector3(0f, 0.5f, depth));
        return Vector3.Dot(leftMiddle, horizontalAxis);
    }

    private static void GetProjectedBounds(SegmentState segment, Vector3 axis, out float min, out float max)
    {
        min = float.PositiveInfinity;
        max = float.NegativeInfinity;

        for (int i = 0; i < segment.renderers.Length; i++)
        {
            Renderer renderer = segment.renderers[i];
            if (renderer == null || !renderer.enabled)
                continue;

            Bounds bounds = renderer.bounds;
            Vector3 extents = bounds.extents;
            float projectedRadius =
                Mathf.Abs(axis.x) * extents.x +
                Mathf.Abs(axis.y) * extents.y +
                Mathf.Abs(axis.z) * extents.z;

            float center = Vector3.Dot(bounds.center, axis);
            min = Mathf.Min(min, center - projectedRadius);
            max = Mathf.Max(max, center + projectedRadius);
        }

        if (float.IsPositiveInfinity(min) || float.IsNegativeInfinity(max))
        {
            float center = Vector3.Dot(segment.root.position, axis);
            min = center;
            max = center;
        }
    }

    private void ReportBlockedState(string message)
    {
        if (message == lastBlockedState)
            return;

        lastBlockedState = message;
        Debug.LogWarning($"[RoadSegmentController] NOT MOVING: {message}", this);
    }

    private void OnValidate()
    {
        if (movementDirection.sqrMagnitude < 0.0001f)
            movementDirection = Vector3.left;

        uvScrollRate = Mathf.Max(0f, uvScrollRate);
        recyclePadding = Mathf.Max(0f, recyclePadding);
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || segments == null)
            return;

        Gizmos.color = Color.cyan;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] == null)
                continue;

            Renderer[] renderers = segments[i].GetComponentsInChildren<Renderer>(true);
            for (int j = 0; j < renderers.Length; j++)
            {
                if (renderers[j] != null)
                    Gizmos.DrawWireCube(renderers[j].bounds.center, renderers[j].bounds.size);
            }
        }
    }

    public void SetControllerEnabled(bool value)
    {
        enabled = value;
    }
}
