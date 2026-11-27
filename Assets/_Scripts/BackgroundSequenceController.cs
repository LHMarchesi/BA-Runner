using UnityEngine;

/// <summary>
/// Scrolls multiple camera-facing background planes horizontally and recycles
/// the segment that leaves the camera view to the opposite end of the sequence.
///
/// Intended for BA RUNNER's base/background layer. Keep the existing Parallax
/// component on the decorative layers; this controller replaces UV scrolling
/// for the background segments it manages.
///
/// Assumptions:
/// - Each segment is a Unity Plane (10 x 10 units) rotated to face the camera,
///   matching the existing BackgroundFitToCamera setup (typically X=90, Y=180).
/// - The controller object has identity rotation and scale (1,1,1).
/// - All segments belong to the same visual depth/layer and have compatible
///   dimensions. Each can use a different material/texture.
/// </summary>
public class BackgroundSequenceController : MonoBehaviour
{
    public enum ScrollDirection
    {
        Left,
        Right
    }

    [Header("Camera")]
    [SerializeField] private Camera targetCamera;

    [Header("Background Segments")]
    [Tooltip("Assign at least two Plane transforms in the order they should appear.")]
    [SerializeField] private Transform[] segments;

    [Tooltip("Fit each segment to the camera view. Uses the same Plane X/Z scale convention as the previous BackgroundFitToCamera script.")]
    [SerializeField] private bool fitSegmentsToCamera = true;

    [SerializeField, Min(1f)] private float widthPadding = 1.02f;
    [SerializeField, Min(1f)] private float heightPadding = 1.02f;

    [Header("Scrolling")]
    [SerializeField] private bool loop = true;
    [SerializeField] private ScrollDirection direction = ScrollDirection.Left;

    [Tooltip("World units per second along the camera's horizontal axis. Increase this to make the background move faster.")]
    [SerializeField, Min(0f)] private float speed = 2f;

    [Tooltip("Extra world-space distance inserted between segments. Keep at 0 for segments that should touch edge-to-edge.")]
    [SerializeField] private float gapBetweenSegments = 0f;

    [Tooltip("Use unscaled time so the background keeps moving when Time.timeScale is 0.")]
    [SerializeField] private bool useUnscaledTime = false;

    [Header("Camera Adaptation")]
    [Tooltip("Re-fit segment dimensions if the camera aspect or orthographic size changes at runtime.")]
    [SerializeField] private bool refitWhenCameraChanges = true;

    private Vector3 horizontalAxis;
    private float visibleWorldWidth;
    private float visibleWorldHeight;
    private float segmentWorldWidth;
    private float segmentSpacing;

    private float lastAspect;
    private float lastOrthographicSize;
    private float lastFieldOfView;
    private bool initialized;

    private float DirectionSign => direction == ScrollDirection.Left ? -1f : 1f;

    private void Awake()
    {
        ResolveCamera();
    }

    private void Start()
    {
        if (!ValidateSetup())
        {
            enabled = false;
            return;
        }

        horizontalAxis = targetCamera.transform.right.normalized;

        FitSegments();
        ArrangeSegmentsAtStart();
        CacheCameraSettings();

        initialized = true;
    }

    private void LateUpdate()
    {
        if (!initialized || targetCamera == null)
            return;

        horizontalAxis = targetCamera.transform.right.normalized;

        if (refitWhenCameraChanges && CameraSettingsChanged())
        {
            FitSegments();
            ArrangeSegmentsByCurrentPosition();
            CacheCameraSettings();
        }

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (deltaTime <= 0f || speed <= 0f)
            return;

        MoveSegments(deltaTime);

        if (loop)
            RecycleSegmentsOutsideView();
    }

    private void ResolveCamera()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    private bool ValidateSetup()
    {
        ResolveCamera();

        if (targetCamera == null)
        {
            Debug.LogError("[BackgroundSequenceController] No target camera assigned and Camera.main was not found.", this);
            return false;
        }

        if (segments == null || segments.Length < 2)
        {
            Debug.LogError("[BackgroundSequenceController] Assign at least two background segments.", this);
            return false;
        }

        if (Mathf.Abs(transform.lossyScale.x - 1f) > 0.001f ||
            Mathf.Abs(transform.lossyScale.y - 1f) > 0.001f ||
            Mathf.Abs(transform.lossyScale.z - 1f) > 0.001f)
        {
            Debug.LogWarning("[BackgroundSequenceController] The controller parent should have scale (1,1,1). Segment fitting assumes an identity-scale parent.", this);
        }

        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] == null)
            {
                Debug.LogError($"[BackgroundSequenceController] Segment element {i} is not assigned.", this);
                return false;
            }

            if (segments[i].GetComponent<MeshRenderer>() == null)
            {
                Debug.LogError($"[BackgroundSequenceController] '{segments[i].name}' needs a MeshRenderer on the same GameObject.", segments[i]);
                return false;
            }
        }

        if (!targetCamera.orthographic)
        {
            Debug.LogWarning("[BackgroundSequenceController] Perspective camera detected. Segment fitting uses the distance of the first segment from the camera; keep all segments at the same depth.", this);
        }

        return true;
    }

    private void FitSegments()
    {
        if (targetCamera == null || segments == null || segments.Length == 0)
            return;

        float referenceDistance = GetDistanceAlongCameraForward(segments[0].position);
        CalculateVisibleWorldSize(referenceDistance, out visibleWorldWidth, out visibleWorldHeight);

        segmentWorldWidth = visibleWorldWidth * widthPadding;
        segmentSpacing = segmentWorldWidth + gapBetweenSegments;

        if (!fitSegmentsToCamera)
            return;

        for (int i = 0; i < segments.Length; i++)
        {
            Transform segment = segments[i];
            if (segment == null)
                continue;

            float segmentDistance = GetDistanceAlongCameraForward(segment.position);
            float segmentWidth;
            float segmentHeight;
            CalculateVisibleWorldSize(segmentDistance, out segmentWidth, out segmentHeight);

            Vector3 localScale = segment.localScale;
            // Unity Plane is 10 x 10 units in local X/Z. This matches the previous
            // BackgroundFitToCamera component and the user's current Plane setup.
            localScale.x = (segmentWidth * widthPadding) / 10f;
            localScale.z = (segmentHeight * heightPadding) / 10f;
            segment.localScale = localScale;
        }
    }

    private void CalculateVisibleWorldSize(float distance, out float width, out float height)
    {
        if (targetCamera.orthographic)
        {
            height = targetCamera.orthographicSize * 2f;
            width = height * targetCamera.aspect;
            return;
        }

        float safeDistance = Mathf.Max(0.01f, distance);
        float verticalFovRadians = targetCamera.fieldOfView * Mathf.Deg2Rad;
        height = 2f * safeDistance * Mathf.Tan(verticalFovRadians * 0.5f);
        width = height * targetCamera.aspect;
    }

    private float GetDistanceAlongCameraForward(Vector3 worldPosition)
    {
        return Mathf.Abs(Vector3.Dot(worldPosition - targetCamera.transform.position, targetCamera.transform.forward));
    }

    private void ArrangeSegmentsAtStart()
    {
        if (segments == null || segments.Length == 0)
            return;

        Vector3 anchor = segments[0].position;
        Vector3 sequenceAxis = -DirectionSign * horizontalAxis;

        for (int i = 1; i < segments.Length; i++)
        {
            segments[i].position = anchor + sequenceAxis * (segmentSpacing * i);
        }
    }

    private void ArrangeSegmentsByCurrentPosition()
    {
        if (segments == null || segments.Length < 2)
            return;

        // A camera/aspect change can happen while the sequence is already running.
        // Sort by current position first so a recycled segment is not snapped back
        // to its original Inspector index/order.
        Transform[] ordered = new Transform[segments.Length];
        for (int i = 0; i < segments.Length; i++)
            ordered[i] = segments[i];

        for (int i = 0; i < ordered.Length - 1; i++)
        {
            for (int j = i + 1; j < ordered.Length; j++)
            {
                if (ordered[i] == null || ordered[j] == null)
                    continue;

                float coordinateI = Vector3.Dot(ordered[i].position, horizontalAxis);
                float coordinateJ = Vector3.Dot(ordered[j].position, horizontalAxis);

                if (coordinateJ < coordinateI)
                {
                    Transform temporary = ordered[i];
                    ordered[i] = ordered[j];
                    ordered[j] = temporary;
                }
            }
        }

        Vector3 anchor = ordered[0].position;
        for (int i = 1; i < ordered.Length; i++)
        {
            if (ordered[i] != null)
                ordered[i].position = anchor + horizontalAxis * (segmentSpacing * i);
        }
    }

    private void MoveSegments(float deltaTime)
    {
        Vector3 movement = horizontalAxis * (DirectionSign * speed * deltaTime);

        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] != null)
                segments[i].position += movement;
        }
    }

    private void RecycleSegmentsOutsideView()
    {
        float cameraCenter = Vector3.Dot(targetCamera.transform.position, horizontalAxis);
        float cameraHalfWidth = visibleWorldWidth * 0.5f;
        float segmentHalfWidth = segmentWorldWidth * 0.5f;

        int edgeIndex = FindExtremeSegmentIndex(DirectionSign < 0f);
        if (edgeIndex < 0)
            return;

        float edgeCenter = Vector3.Dot(segments[edgeIndex].position, horizontalAxis);

        if (DirectionSign < 0f)
        {
            // Moving left: recycle the leftmost segment after its right edge
            // has completely cleared the camera's left edge.
            if (edgeCenter + segmentHalfWidth >= cameraCenter - cameraHalfWidth)
                return;

            float rightmostCenter = FindExtremeSegmentCoordinate(findMaximum: true);
            MoveSegmentToAxisCoordinate(edgeIndex, rightmostCenter + segmentSpacing);
        }
        else
        {
            // Moving right: recycle the rightmost segment after its left edge
            // has completely cleared the camera's right edge.
            if (edgeCenter - segmentHalfWidth <= cameraCenter + cameraHalfWidth)
                return;

            float leftmostCenter = FindExtremeSegmentCoordinate(findMaximum: false);
            MoveSegmentToAxisCoordinate(edgeIndex, leftmostCenter - segmentSpacing);
        }
    }

    private int FindExtremeSegmentIndex(bool findMinimum)
    {
        int result = -1;
        float extreme = findMinimum ? float.PositiveInfinity : float.NegativeInfinity;

        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] == null)
                continue;

            float coordinate = Vector3.Dot(segments[i].position, horizontalAxis);
            bool isMoreExtreme = findMinimum ? coordinate < extreme : coordinate > extreme;

            if (isMoreExtreme)
            {
                extreme = coordinate;
                result = i;
            }
        }

        return result;
    }

    private float FindExtremeSegmentCoordinate(bool findMaximum)
    {
        float extreme = findMaximum ? float.NegativeInfinity : float.PositiveInfinity;

        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] == null)
                continue;

            float coordinate = Vector3.Dot(segments[i].position, horizontalAxis);
            extreme = findMaximum ? Mathf.Max(extreme, coordinate) : Mathf.Min(extreme, coordinate);
        }

        return extreme;
    }

    private void MoveSegmentToAxisCoordinate(int index, float targetCoordinate)
    {
        Transform segment = segments[index];
        float currentCoordinate = Vector3.Dot(segment.position, horizontalAxis);
        segment.position += horizontalAxis * (targetCoordinate - currentCoordinate);
    }

    private bool CameraSettingsChanged()
    {
        return !Mathf.Approximately(lastAspect, targetCamera.aspect) ||
               !Mathf.Approximately(lastOrthographicSize, targetCamera.orthographicSize) ||
               !Mathf.Approximately(lastFieldOfView, targetCamera.fieldOfView);
    }

    private void CacheCameraSettings()
    {
        lastAspect = targetCamera.aspect;
        lastOrthographicSize = targetCamera.orthographicSize;
        lastFieldOfView = targetCamera.fieldOfView;
    }

    private void OnDrawGizmosSelected()
    {
        if (segments == null || segments.Length == 0 || segments[0] == null)
            return;

        Camera cameraToUse = targetCamera != null ? targetCamera : Camera.main;
        if (cameraToUse == null)
            return;

        Gizmos.color = Color.cyan;
        Vector3 axis = cameraToUse.transform.right.normalized;
        for (int i = 0; i < segments.Length; i++)
        {
            if (segments[i] == null)
                continue;

            Gizmos.DrawWireSphere(segments[i].position, 0.35f);
            Gizmos.DrawLine(segments[i].position, segments[i].position + axis * 2f);
        }
    }
}
