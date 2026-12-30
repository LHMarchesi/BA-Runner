using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// BA RUNNER - Independent parallax material sequence made from world-space segments (v0.6).
/// Attach one independent instance to each parallax plane (Background, Layer 1,
/// Layer 2, Layer 3). Every instance owns its own material list, speed, sorting
/// band and generated segments. Source renderers are templates only; generated
/// child renderers display each material segment and are recycled at the far edge.
///
/// PositiveX keeps the original Parallax convention: the image travels left.
/// NegativeX makes the image travel right.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(SortingGroup))]
public sealed class BackgroundMaterialSequence : MonoBehaviour
{
    public enum ScrollDirection
    {
        PositiveX,
        NegativeX
    }

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int FadeFractionId = Shader.PropertyToID("_FadeFraction");
    private static readonly int FadeFromRightId = Shader.PropertyToID("_FadeFromRight");

    private const string GeneratedSegmentPrefix = "__BA_BackgroundSegment_";
    private const string DefaultShaderName = "BA Runner/Background Segment Fade";

    [Header("Camera / Segment Fit")]
    [SerializeField] private Camera targetCamera;
    [Tooltip("Fits each background segment to the camera view at this plane's depth. This replaces BackgroundFitToCamera on this object.")]
    [SerializeField] private bool fitSegmentsToCamera = true;
    [SerializeField, Min(1f)] private float widthPadding = 1.02f;
    [SerializeField, Min(1f)] private float heightPadding = 1.02f;
    [Tooltip("Optional offset from the camera's visible center, measured in the background plane's local X and Z axes. Use this to raise/lower or shift the panorama without breaking camera centering.")]
    [SerializeField] private Vector2 cameraPlaneCenterOffset = Vector2.zero;
    [Tooltip("Recalculates the fit if the camera aspect, FOV, orthographic size or transform changes.")]
    [SerializeField] private bool refitWhenCameraChanges = true;

    [Header("Background Sequence")]
    [Tooltip("Materials are placed in this order. Repeating a material in the list repeats that scenery segment.")]
    [SerializeField] private Material[] backgroundMaterials;
    [SerializeField, Min(0)] private int startingMaterialIndex;
    [Tooltip("Number of adjacent background segments generated at runtime. Use 3 or more; an odd number keeps one segment centered at the start.")]
    [SerializeField, Min(3)] private int segmentCount = 3;
    [SerializeField] private bool loopMaterials = true;

    [Header("Movement")]
    [Tooltip("Keeps the original Parallax timing convention: (Speed / 10) segment intervals per second. 0.4 = about 25 seconds per segment step.")]
    [SerializeField, Min(0f)] private float speed = 0.4f;
    [SerializeField] private ScrollDirection direction = ScrollDirection.PositiveX;
    [Tooltip("How much adjacent segments overlap. The incoming segment fades in over the outgoing one only at the join.")]
    [SerializeField, Range(0f, 0.3f)] private float overlapFraction = 0.12f;
    [SerializeField] private bool useUnscaledTime;

    [Header("Segment Rendering")]
    [Tooltip("Assign BackgroundSegmentFade.shader. If empty, the script tries Shader.Find.")]
    [SerializeField] private Shader segmentShader;
    [SerializeField] private string sourceTextureProperty = "_MainTex";
    [Tooltip("Copy the source material's _Color tint when available.")]
    [SerializeField] private bool copySourceTint = true;

    [Header("Depth and Sorting")]
    [Tooltip("Moves generated segments away from the camera along the background plane normal. Increase this if the sequence overlaps foreground parallax layers. Set to 0 to disable.")]
    [SerializeField, Min(0f)] private float depthOffsetAwayFromCamera = 0f;
    [Tooltip("Optional Sorting Layer name for generated segments. Leave empty to inherit the BackgroundParallax MeshRenderer layer. Create a layer below the foreground parallax layers if needed.")]
    [SerializeField] private string sortingLayerOverride = "";
    [Tooltip("Added to the source renderer's Sorting Order. Use a negative value to draw this background behind parallax layers on the same Sorting Layer.")]
    [SerializeField] private int sortingOrderOffset = 0;
    [Tooltip("Sorting order increment between generated segments. Keep at 1 and separate each independent layer by at least Segment Count + 2.")]
    [SerializeField, Min(1)] private int sortingOrderStep = 1;

    [Header("Debug")]
    [SerializeField] private bool logMaterialChanges;
    [SerializeField] private bool logSetup;

    private sealed class Segment
    {
        public GameObject gameObject;
        public Transform transform;
        public MeshRenderer renderer;
        public Material runtimeMaterial;
        public BackgroundShadowSegmentRuntime shadowRuntime;
        public int materialIndex;
    }

    private readonly List<Segment> segments = new List<Segment>();
    private readonly List<Material> runtimeSequence = new List<Material>();

    private MeshFilter sourceMeshFilter;
    private MeshRenderer sourceRenderer;
    private SortingGroup sequenceSortingGroup;
    private bool sortingGroupCreatedAtRuntime;
    private Mesh sourceMesh;
    private bool originalRendererEnabled;
    private bool initialized;
    private bool isScrolling;
    private bool runtimeSequenceInitialized;
    private bool hasPendingExternalConfiguration;

    // Each EnvironmentLayerConfig owns its own profile. The sequence applies
    // that profile to every generated segment and refreshes it on material recycle.
    private BackgroundShadowProfile shadowProfile;

    private Vector3 localRightDirection;
    private Vector3 segmentDepthOffsetLocal;
    private Vector3 authoredWorldPosition;
    private Vector3 authoredLocalScale;
    private Quaternion authoredWorldRotation;
    private bool authoredTransformCaptured;
    private float segmentWorldWidth;
    private float viewWorldWidth;
    private Vector3 cameraViewCenterOnPlane;
    private int baseSortingOrder;
    private int baseSortingLayerId;

    private float lastAspect = -1f;
    private float lastOrthographicSize = -1f;
    private float lastFieldOfView = -1f;
    private Vector3 lastCameraPosition;
    private Quaternion lastCameraRotation;

    public int CurrentSegmentCount => segments.Count;
    public int MaterialCount => runtimeSequence.Count;
    public bool IsInitialized => initialized;
    public int BaseSortingOrder => baseSortingOrder;
    public string EffectiveSortingLayerName => SortingLayer.IDToName(baseSortingLayerId);
    public BackgroundShadowProfile ActiveShadowProfile => shadowProfile;

    private bool MovesLeft => direction == ScrollDirection.PositiveX;

    private void Awake()
    {
        sourceMeshFilter = GetComponent<MeshFilter>();
        sourceRenderer = GetComponent<MeshRenderer>();
        sequenceSortingGroup = GetComponent<SortingGroup>();
        if (sequenceSortingGroup == null)
        {
            // RequireComponent adds this in normal editor workflows. Keep a runtime
            // fallback for existing scene objects that already had this script.
            sequenceSortingGroup = gameObject.AddComponent<SortingGroup>();
            sortingGroupCreatedAtRuntime = true;
            Debug.LogWarning(
                "[BackgroundMaterialSequence] A SortingGroup was added at runtime. " +
                "For Mesh + Sprite sorting, add it in Edit Mode to this sequence root " +
                "and set Sorting Type to 'Sort 3D As 2D'.",
                this);
        }

        // Preserve the scene-authored anchor and scale. Camera fitting must be
        // calculated from this baseline, never compounded from a previously fitted scale.
        authoredWorldPosition = transform.position;
        authoredWorldRotation = transform.rotation;
        authoredLocalScale = transform.localScale;
        authoredTransformCaptured = true;

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (sourceRenderer != null)
            originalRendererEnabled = sourceRenderer.enabled;

        EnsureRuntimeSequenceInitialized();
    }

    private void Start()
    {
        if (!InitializeSequence())
        {
            enabled = false;
            return;
        }
    }

    private void LateUpdate()
    {
        if (!initialized)
            return;

        if (fitSegmentsToCamera && refitWhenCameraChanges && CameraSettingsChanged())
        {
            if (!FitRootToCamera())
                return;

            if (!UpdateSegmentMetrics())
                return;

            // When aspect ratio changes, segment world width changes too.
            // Re-space all existing children around the new camera center to
            // prevent gaps, overlaps or exposed mesh edges on another device.
            RepositionSegmentsForCurrentCamera();
            CaptureCameraSettings();
        }

        if (!isScrolling || speed <= 0f || targetCamera == null)
            return;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        if (!TryGetCameraPlaneMetrics(out cameraViewCenterOnPlane, out viewWorldWidth, out _))
            return;

        float normalizedSpeed = speed / 10f;
        float localDistance = sourceMesh.bounds.size.x * (1f - overlapFraction) * normalizedSpeed * deltaTime;
        Vector3 localMovement = localRightDirection * (MovesLeft ? -localDistance : localDistance);

        for (int i = 0; i < segments.Count; i++)
            segments[i].transform.localPosition += localMovement;

        RecycleSegmentsOutsideView();
    }

    private void EnsureRuntimeSequenceInitialized()
    {
        if (runtimeSequenceInitialized)
            return;

        runtimeSequence.Clear();
        if (backgroundMaterials != null)
        {
            for (int i = 0; i < backgroundMaterials.Length; i++)
            {
                if (backgroundMaterials[i] != null)
                    runtimeSequence.Add(backgroundMaterials[i]);
            }
        }

        runtimeSequenceInitialized = true;
    }


    /// <summary>
    /// Applies a layer configuration supplied by an EnvironmentProfile.
    /// Can be called before Start (the configuration is then used by initialization)
    /// or at runtime (the current generated segments are rebuilt).
    /// </summary>
    public bool ConfigureSequence(EnvironmentLayerConfig config)
    {
        if (config == null)
        {
            Debug.LogWarning(
                "[BackgroundMaterialSequence] ConfigureSequence received a null configuration.",
                this);
            return false;
        }

        if (config.materials == null || config.materials.Length == 0)
        {
            Debug.LogWarning(
                $"[BackgroundMaterialSequence] No materials configured for '{name}'. Existing sequence was left unchanged.",
                this);
            return false;
        }

        List<Material> validatedMaterials = new List<Material>();

        for (int i = 0; i < config.materials.Length; i++)
        {
            Material material = config.materials[i];
            if (material == null)
            {
                Debug.LogWarning(
                    $"[BackgroundMaterialSequence] Null material at index {i} in '{name}'. It will be skipped.",
                    this);
                continue;
            }

            if (!material.HasProperty(sourceTextureProperty) ||
                material.GetTexture(sourceTextureProperty) == null)
            {
                Debug.LogWarning(
                    $"[BackgroundMaterialSequence] Material '{material.name}' does not have a valid '{sourceTextureProperty}' texture. It will be skipped.",
                    this);
                continue;
            }

            validatedMaterials.Add(material);
        }

        if (validatedMaterials.Count == 0)
        {
            Debug.LogWarning(
                $"[BackgroundMaterialSequence] No valid materials were found for '{name}'. Existing sequence was left unchanged.",
                this);
            return false;
        }

        runtimeSequence.Clear();
        runtimeSequence.AddRange(validatedMaterials);

        // IMPORTANT: shadow profiles are per EnvironmentProfile layer.
        // Assign the profile before RestartSequence so newly created segments
        // immediately receive the correct profile (including Layer 2/3).
        shadowProfile = config.shadowProfile;

        backgroundMaterials = config.materials;
        startingMaterialIndex = Mathf.Clamp(
            config.startingMaterialIndex,
            0,
            runtimeSequence.Count - 1);
        loopMaterials = config.loopMaterials;
        speed = Mathf.Max(0f, config.speed);

        direction = config.direction == EnvironmentScrollDirection.PositiveX
            ? ScrollDirection.PositiveX
            : ScrollDirection.NegativeX;

        runtimeSequenceInitialized = true;
        hasPendingExternalConfiguration = true;

        if (initialized)
        {
            RestartSequence();
            return true;
        }

        return true;
    }

    private bool InitializeSequence()
    {
        EnsureRuntimeSequenceInitialized();
        if (sourceMeshFilter == null || sourceRenderer == null)
        {
            Debug.LogError("[BackgroundMaterialSequence] MeshFilter or MeshRenderer is missing.", this);
            return false;
        }

        sourceMesh = sourceMeshFilter.sharedMesh;
        if (sourceMesh == null)
        {
            Debug.LogError("[BackgroundMaterialSequence] The background MeshFilter has no mesh assigned.", this);
            return false;
        }

        if (sourceMesh.bounds.size.x <= 0.001f || sourceMesh.bounds.size.z <= 0.001f)
        {
            Debug.LogError(
                "[BackgroundMaterialSequence] The mesh must have horizontal size on local X and vertical size on local Z (Unity Plane orientation).",
                this);
            return false;
        }

        if (runtimeSequence.Count == 0)
        {
            Debug.LogError("[BackgroundMaterialSequence] Assign at least one background material.", this);
            return false;
        }

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (targetCamera == null)
        {
            Debug.LogError("[BackgroundMaterialSequence] Target Camera is missing and Camera.main was not found.", this);
            return false;
        }

        if (segmentShader == null)
            segmentShader = Shader.Find(DefaultShaderName);

        if (segmentShader == null || !segmentShader.isSupported)
        {
            Debug.LogError(
                "[BackgroundMaterialSequence] Background Segment Fade shader was not found or is unsupported. Assign BackgroundSegmentFade.shader in the Inspector.",
                this);
            return false;
        }

        if (!ValidateSourceMaterials())
            return false;

        segmentCount = Mathf.Max(3, segmentCount);
        if (segmentCount % 2 == 0)
            segmentCount++;

        ResolveSortingSettings();

        if (fitSegmentsToCamera && !FitRootToCamera())
            return false;

        if (!UpdateSegmentMetrics())
            return false;

        segmentDepthOffsetLocal = CalculateDepthOffsetLocal();

        // The controller's renderer is only a template. Runtime child renderers draw the segments.
        sourceRenderer.enabled = false;

        CreateInitialSegments();
        isScrolling = true;
        initialized = true;
        CaptureCameraSettings();

        if (logSetup)
        {
            Debug.Log(
                $"[BackgroundMaterialSequence] Initialized {segments.Count} world segments using {runtimeSequence.Count} material(s). " +
                $"Shadow Profile: {(shadowProfile != null ? shadowProfile.name : "<None>")}. " +
                $"Sorting Layer: {SortingLayer.IDToName(baseSortingLayerId)}, base order: {baseSortingOrder}, step: {sortingOrderStep}. Segment width: {segmentWorldWidth:F2} world units.",
                this);
        }

        return true;
    }

    private bool ValidateSourceMaterials()
    {
        for (int i = 0; i < runtimeSequence.Count; i++)
        {
            Material source = runtimeSequence[i];
            if (source == null)
            {
                Debug.LogError($"[BackgroundMaterialSequence] Material {i} is null.", this);
                return false;
            }

            if (!source.HasProperty(sourceTextureProperty))
            {
                Debug.LogError(
                    $"[BackgroundMaterialSequence] Material '{source.name}' does not expose texture property '{sourceTextureProperty}'.",
                    this);
                return false;
            }

            if (source.GetTexture(sourceTextureProperty) == null)
            {
                Debug.LogError(
                    $"[BackgroundMaterialSequence] Material '{source.name}' has no texture assigned to '{sourceTextureProperty}'.",
                    this);
                return false;
            }
        }

        return true;
    }

    private void ResolveSortingSettings()
    {
        // IMPORTANT:
        // A SortingGroup manually configured on the sequence host is the source
        // of truth. The source MeshRenderer is only a disabled template and may
        // still be on Default, so reading it unconditionally would overwrite the
        // BG_FAR / BG_MID / BG_NEAR / BG_FRONT layer chosen in the Inspector.
        bool hasAuthoredSortingGroup =
            sequenceSortingGroup != null && !sortingGroupCreatedAtRuntime;

        if (hasAuthoredSortingGroup)
        {
            baseSortingLayerId = sequenceSortingGroup.sortingLayerID;
            baseSortingOrder = sequenceSortingGroup.sortingOrder;
        }
        else
        {
            // Fallback for legacy scene objects whose SortingGroup is only added
            // during Play Mode, or before the Editor setup utility is run.
            baseSortingLayerId = sourceRenderer.sortingLayerID;
            baseSortingOrder = sourceRenderer.sortingOrder;
        }

        baseSortingOrder += sortingOrderOffset;

        // An explicit override takes precedence over both the authored group and
        // the source renderer. This is useful when EnvironmentProfile sequences
        // need a stable sorting layer independent of the template renderer.
        if (!string.IsNullOrWhiteSpace(sortingLayerOverride))
        {
            SortingLayer[] availableLayers = SortingLayer.layers;
            bool found = false;

            for (int i = 0; i < availableLayers.Length; i++)
            {
                if (availableLayers[i].name != sortingLayerOverride)
                    continue;

                baseSortingLayerId = availableLayers[i].id;
                found = true;
                break;
            }

            if (!found)
            {
                Debug.LogWarning(
                    $"[BackgroundMaterialSequence] Sorting Layer '{sortingLayerOverride}' was not found. " +
                    $"Using '{SortingLayer.IDToName(baseSortingLayerId)}'.",
                    this);
            }
        }

        if (sequenceSortingGroup != null)
        {
            sequenceSortingGroup.sortingLayerID = baseSortingLayerId;
            sequenceSortingGroup.sortingOrder = baseSortingOrder;
            // Sorting Type (especially 'Sort 3D As 2D') is intentionally left
            // untouched. Configure it in Edit Mode on the sequence host.
        }
    }

    /// <summary>
    /// Calculates a local-space offset that moves generated background segments
    /// away from the camera, along the background plane normal. This keeps their
    /// plane parallel to the original background and prevents them from sitting
    /// directly on top of the foreground parallax layers.
    /// </summary>
    private Vector3 CalculateDepthOffsetLocal()
    {
        if (targetCamera == null || depthOffsetAwayFromCamera <= 0f)
            return Vector3.zero;

        Vector3 planeNormal = transform.up.normalized;
        Vector3 directionToCamera = targetCamera.transform.position - transform.position;

        // transform.up should point away from the camera. Flip it when it points
        // toward the camera so positive depthOffset always means farther away.
        if (Vector3.Dot(planeNormal, directionToCamera) > 0f)
            planeNormal = -planeNormal;

        Vector3 worldOffset = planeNormal * depthOffsetAwayFromCamera;
        return transform.InverseTransformVector(worldOffset);
    }

    private bool FitRootToCamera()
    {
        if (!authoredTransformCaptured)
        {
            authoredWorldPosition = transform.position;
            authoredWorldRotation = transform.rotation;
            authoredLocalScale = transform.localScale;
            authoredTransformCaptured = true;
        }

        // IMPORTANT:
        // Keep the authored world-space anchor. The previous ScreenFraming
        // revision moved this root to the camera-plane center, which displaced
        // the panorama away from its authored composition in this scene.
        // Only the size changes to cover the current viewport.
        transform.rotation = authoredWorldRotation;
        transform.position = authoredWorldPosition
            + transform.right * cameraPlaneCenterOffset.x
            + transform.forward * cameraPlaneCenterOffset.y;

        // Always reset to the original authored scale before measuring. This
        // prevents repeated refits (aspect/device changes) from multiplying
        // the scale over and over.
        transform.localScale = authoredLocalScale;

        if (!TryGetCameraPlaneMetrics(out _, out float viewWidth, out float viewHeight))
        {
            Debug.LogError(
                "[BackgroundMaterialSequence] Could not intersect the camera viewport with the background plane. Check the camera direction and background rotation.",
                this);
            return false;
        }

        Bounds bounds = sourceMesh.bounds;
        Vector3 worldWidthAxis = transform.TransformVector(Vector3.right * bounds.size.x);
        Vector3 worldHeightAxis = transform.TransformVector(Vector3.forward * bounds.size.z);

        float baseWidth = Mathf.Abs(Vector3.Dot(worldWidthAxis, targetCamera.transform.right.normalized));
        float baseHeight = Mathf.Abs(Vector3.Dot(worldHeightAxis, targetCamera.transform.up.normalized));

        if (baseWidth <= 0.0001f || baseHeight <= 0.0001f)
        {
            Debug.LogError(
                "[BackgroundMaterialSequence] Background plane axes are not aligned with the camera viewport.",
                this);
            return false;
        }

        // Compute an absolute scale from the authored baseline. Do not multiply
        // the current fitted scale, otherwise every refit causes scale drift.
        Vector3 fittedScale = authoredLocalScale;
        fittedScale.x *= (viewWidth * widthPadding) / baseWidth;
        fittedScale.z *= (viewHeight * heightPadding) / baseHeight;
        transform.localScale = fittedScale;

        return true;
    }

    private bool UpdateSegmentMetrics()
    {
        Vector3 cameraRight = targetCamera.transform.right.normalized;
        Vector3 meshWidthAxis = transform.TransformVector(Vector3.right * sourceMesh.bounds.size.x);

        float alignment = Mathf.Abs(Vector3.Dot(meshWidthAxis.normalized, cameraRight));
        if (alignment < 0.95f)
        {
            Debug.LogError(
                $"[BackgroundMaterialSequence] The background mesh horizontal axis is not parallel to Camera Right (alignment {alignment:F2}). Rotate the background plane so its local X axis matches the camera's horizontal axis.",
                this);
            return false;
        }

        segmentWorldWidth = Mathf.Abs(Vector3.Dot(meshWidthAxis, cameraRight));
        if (segmentWorldWidth <= 0.001f)
        {
            Debug.LogError("[BackgroundMaterialSequence] Calculated segment width is zero.", this);
            return false;
        }

        float localDirectionSign = Vector3.Dot(meshWidthAxis, cameraRight) >= 0f ? 1f : -1f;
        localRightDirection = Vector3.right * localDirectionSign;

        if (!TryGetCameraPlaneMetrics(out cameraViewCenterOnPlane, out viewWorldWidth, out _))
        {
            Debug.LogError("[BackgroundMaterialSequence] Could not calculate the camera view bounds on the background plane.", this);
            return false;
        }

        return true;
    }

    private bool TryGetCameraPlaneMetrics(out Vector3 center, out float width, out float height)
    {
        center = transform.position;
        width = 0f;
        height = 0f;

        if (targetCamera == null)
            return false;

        Plane backgroundPlane = new Plane(transform.up, transform.position);

        if (!TryGetViewportPointOnPlane(backgroundPlane, 0.5f, 0.5f, out center) ||
            !TryGetViewportPointOnPlane(backgroundPlane, 0f, 0.5f, out Vector3 left) ||
            !TryGetViewportPointOnPlane(backgroundPlane, 1f, 0.5f, out Vector3 right) ||
            !TryGetViewportPointOnPlane(backgroundPlane, 0.5f, 0f, out Vector3 bottom) ||
            !TryGetViewportPointOnPlane(backgroundPlane, 0.5f, 1f, out Vector3 top))
        {
            return false;
        }

        width = Vector3.Distance(left, right);
        height = Vector3.Distance(bottom, top);
        return width > 0.001f && height > 0.001f;
    }

    private bool TryGetViewportPointOnPlane(Plane plane, float x, float y, out Vector3 point)
    {
        Ray ray = targetCamera.ViewportPointToRay(new Vector3(x, y, 0f));
        if (plane.Raycast(ray, out float enter) && enter >= 0f)
        {
            point = ray.GetPoint(enter);
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    private void CreateInitialSegments()
    {
        segments.Clear();
        int centerPosition = segmentCount / 2;
        float spacingFraction = 1f - overlapFraction;
        Vector3 localStep = localRightDirection * (sourceMesh.bounds.size.x * spacingFraction);

        int startIndex = Mathf.Clamp(startingMaterialIndex, 0, runtimeSequence.Count - 1);

        for (int i = 0; i < segmentCount; i++)
        {
            int spatialOffset = i - centerPosition;
            int materialOffset;

            if (MovesLeft)
            {
                // First frame starts with the selected material; the left-side filler
                // repeats it so a previous location does not appear before the run begins.
                materialOffset = spatialOffset > 0 ? spatialOffset : 0;
            }
            else
            {
                materialOffset = spatialOffset < 0 ? -spatialOffset : 0;
            }

            int materialIndex = ResolveMaterialIndex(startIndex + materialOffset);
            Vector3 localPosition = localStep * spatialOffset;

            Segment segment = CreateSegment(i, materialIndex, localPosition);
            segments.Add(segment);
        }

        UpdateSortingOrders();
    }

    private Segment CreateSegment(int segmentNumber, int materialIndex, Vector3 localPosition)
    {
        GameObject child = new GameObject(GeneratedSegmentPrefix + segmentNumber.ToString("00"));
        child.layer = gameObject.layer;
        child.transform.SetParent(transform, false);
        child.transform.localPosition = localPosition + segmentDepthOffsetLocal;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;

        MeshFilter childFilter = child.AddComponent<MeshFilter>();
        childFilter.sharedMesh = sourceMesh;

        MeshRenderer childRenderer = child.AddComponent<MeshRenderer>();
        CopyRendererSettings(sourceRenderer, childRenderer);

        // One shadow runtime per generated segment. It owns/reuses the caster
        // prefabs belonging to the material currently displayed by this segment.
        BackgroundShadowSegmentRuntime shadowRuntime =
            child.AddComponent<BackgroundShadowSegmentRuntime>();
        shadowRuntime.Initialize(sourceMesh);

        Material runtimeMaterial = new Material(segmentShader)
        {
            name = $"{child.name}_RuntimeMaterial"
        };
        childRenderer.sharedMaterial = runtimeMaterial;

        Segment segment = new Segment
        {
            gameObject = child,
            transform = child.transform,
            renderer = childRenderer,
            runtimeMaterial = runtimeMaterial,
            shadowRuntime = shadowRuntime,
            materialIndex = materialIndex
        };

        ApplyMaterialToSegment(segment, materialIndex);
        return segment;
    }

    private void CopyRendererSettings(MeshRenderer source, MeshRenderer destination)
    {
        destination.sortingLayerID = baseSortingLayerId;
        destination.sortingOrder = baseSortingOrder;
        destination.shadowCastingMode = ShadowCastingMode.Off;
        destination.receiveShadows = false;
        destination.lightProbeUsage = LightProbeUsage.Off;
        destination.reflectionProbeUsage = ReflectionProbeUsage.Off;
        destination.allowOcclusionWhenDynamic = false;
        destination.motionVectorGenerationMode = source.motionVectorGenerationMode;
        destination.renderingLayerMask = source.renderingLayerMask;
    }

    private void ApplyMaterialToSegment(Segment segment, int materialIndex)
    {
        if (segment == null || segment.runtimeMaterial == null)
            return;

        if (materialIndex < 0 || materialIndex >= runtimeSequence.Count)
            return;

        Material source = runtimeSequence[materialIndex];
        Texture texture = source.GetTexture(sourceTextureProperty);

        segment.runtimeMaterial.SetTexture(MainTexId, texture);
        segment.runtimeMaterial.SetTextureScale(MainTexId, source.GetTextureScale(sourceTextureProperty));
        segment.runtimeMaterial.SetTextureOffset(MainTexId, source.GetTextureOffset(sourceTextureProperty));

        Color tint = Color.white;
        if (copySourceTint && source.HasProperty("_Color"))
            tint = source.GetColor("_Color");

        segment.runtimeMaterial.SetColor(ColorId, tint);
        segment.runtimeMaterial.SetFloat(FadeFractionId, overlapFraction);
        segment.runtimeMaterial.SetFloat(FadeFromRightId, MovesLeft ? 0f : 1f);

        // The profile lookup uses the original source material/texture, not the
        // generated Lit runtime material. The same method runs when a segment
        // is recycled to a different material, keeping its shadows in sync.
        if (segment.shadowRuntime != null)
        {
            segment.shadowRuntime.Apply(
                shadowProfile,
                source,
                texture,
                sourceMesh,
                source.GetTextureScale(sourceTextureProperty),
                source.GetTextureOffset(sourceTextureProperty));
        }

        segment.materialIndex = materialIndex;

        if (logMaterialChanges)
        {
            Debug.Log(
                $"[BackgroundMaterialSequence] Segment '{segment.gameObject.name}' now uses {materialIndex + 1}/{runtimeSequence.Count}: {source.name}",
                this);
        }
    }

    private void RepositionSegmentsForCurrentCamera()
    {
        if (segments.Count == 0 || sourceMesh == null)
            return;

        Vector3 localStep = GetLocalSegmentStep();
        Vector3 centerOffset = segmentDepthOffsetLocal;
        int centerIndex = segments.Count / 2;

        for (int i = 0; i < segments.Count; i++)
        {
            int spatialOffset = i - centerIndex;
            segments[i].transform.localPosition =
                localStep * spatialOffset + centerOffset;
        }

        UpdateSortingOrders();
    }

    private void RecycleSegmentsOutsideView()
    {
        if (segments.Count < 2)
            return;

        float halfView = viewWorldWidth * 0.5f;
        float halfSegment = segmentWorldWidth * 0.5f;
        Vector3 cameraRight = targetCamera.transform.right.normalized;
        int safety = 0;

        while (safety++ < segments.Count * 2)
        {
            if (MovesLeft)
            {
                Segment leftmost = segments[0];
                float coordinate = Vector3.Dot(
                    GetSegmentWorldCenter(leftmost) - cameraViewCenterOnPlane,
                    cameraRight);

                if (coordinate + halfSegment >= -halfView - 0.001f)
                    break;

                Segment rightmost = segments[segments.Count - 1];
                if (!TryGetNextMaterialIndex(rightmost.materialIndex, out int nextIndex))
                {
                    StopAtEndOfSequence();
                    break;
                }

                segments.RemoveAt(0);
                leftmost.transform.localPosition = rightmost.transform.localPosition + GetLocalSegmentStep();
                ApplyMaterialToSegment(leftmost, nextIndex);
                segments.Add(leftmost);
                UpdateSortingOrders();
            }
            else
            {
                Segment rightmost = segments[segments.Count - 1];
                float coordinate = Vector3.Dot(
                    GetSegmentWorldCenter(rightmost) - cameraViewCenterOnPlane,
                    cameraRight);

                if (coordinate - halfSegment <= halfView + 0.001f)
                    break;

                Segment leftmost = segments[0];
                if (!TryGetNextMaterialIndex(leftmost.materialIndex, out int nextIndex))
                {
                    StopAtEndOfSequence();
                    break;
                }

                segments.RemoveAt(segments.Count - 1);
                rightmost.transform.localPosition = leftmost.transform.localPosition - GetLocalSegmentStep();
                ApplyMaterialToSegment(rightmost, nextIndex);
                segments.Insert(0, rightmost);
                UpdateSortingOrders();
            }
        }
    }

    private Vector3 GetSegmentWorldCenter(Segment segment)
    {
        return segment.transform.TransformPoint(sourceMesh.bounds.center);
    }

    private Vector3 GetLocalSegmentStep()
    {
        return localRightDirection * (sourceMesh.bounds.size.x * (1f - overlapFraction));
    }

    private bool TryGetNextMaterialIndex(int currentIndex, out int nextIndex)
    {
        int candidate = currentIndex + 1;
        if (candidate < runtimeSequence.Count)
        {
            nextIndex = candidate;
            return true;
        }

        if (loopMaterials && runtimeSequence.Count > 0)
        {
            nextIndex = 0;
            return true;
        }

        nextIndex = currentIndex;
        return false;
    }

    private int ResolveMaterialIndex(int requestedIndex)
    {
        if (runtimeSequence.Count == 0)
            return -1;

        if (loopMaterials)
        {
            int count = runtimeSequence.Count;
            return ((requestedIndex % count) + count) % count;
        }

        return Mathf.Clamp(requestedIndex, 0, runtimeSequence.Count - 1);
    }

    private void UpdateSortingOrders()
    {
        for (int i = 0; i < segments.Count; i++)
        {
            int orderOffset = MovesLeft ? i : (segments.Count - 1 - i);
            segments[i].renderer.sortingLayerID = baseSortingLayerId;
            segments[i].renderer.sortingOrder = baseSortingOrder + (orderOffset * sortingOrderStep);
        }
    }

    private void StopAtEndOfSequence()
    {
        isScrolling = false;

        // Remove the entry fade so the final visible segment remains fully opaque.
        for (int i = 0; i < segments.Count; i++)
        {
            if (segments[i].runtimeMaterial != null)
                segments[i].runtimeMaterial.SetFloat(FadeFractionId, 0f);
        }

        if (logMaterialChanges)
            Debug.Log("[BackgroundMaterialSequence] Sequence reached its final material and Loop Materials is disabled.", this);
    }

    private bool CameraSettingsChanged()
    {
        if (targetCamera == null)
            return false;

        return Mathf.Abs(targetCamera.aspect - lastAspect) > 0.0001f ||
               Mathf.Abs(targetCamera.orthographicSize - lastOrthographicSize) > 0.0001f ||
               Mathf.Abs(targetCamera.fieldOfView - lastFieldOfView) > 0.0001f ||
               (targetCamera.transform.position - lastCameraPosition).sqrMagnitude > 0.000001f ||
               Quaternion.Angle(targetCamera.transform.rotation, lastCameraRotation) > 0.01f;
    }

    private void CaptureCameraSettings()
    {
        if (targetCamera == null)
            return;

        lastAspect = targetCamera.aspect;
        lastOrthographicSize = targetCamera.orthographicSize;
        lastFieldOfView = targetCamera.fieldOfView;
        lastCameraPosition = targetCamera.transform.position;
        lastCameraRotation = targetCamera.transform.rotation;
    }

    /// <summary>
    /// Appends a material to the sequence at runtime. It will be used when the
    /// scrolling strip reaches that position in the sequence.
    /// Useful after loading a material through Addressables or another loader.
    /// </summary>
    public bool AddMaterial(Material material)
    {
        EnsureRuntimeSequenceInitialized();
        if (material == null)
        {
            Debug.LogWarning("[BackgroundMaterialSequence] AddMaterial received a null material.", this);
            return false;
        }

        if (!material.HasProperty(sourceTextureProperty) || material.GetTexture(sourceTextureProperty) == null)
        {
            Debug.LogWarning(
                $"[BackgroundMaterialSequence] Material '{material.name}' does not have a texture in '{sourceTextureProperty}'.",
                this);
            return false;
        }

        runtimeSequence.Add(material);

        if (logMaterialChanges)
            Debug.Log($"[BackgroundMaterialSequence] Added runtime material '{material.name}'. Total: {runtimeSequence.Count}.", this);

        if (initialized && !isScrolling)
            isScrolling = true;

        return true;
    }

    /// <summary>Appends several already-loaded materials to the sequence.</summary>
    public int AddMaterials(IEnumerable<Material> materials)
    {
        if (materials == null)
            return 0;

        int added = 0;
        foreach (Material material in materials)
        {
            if (AddMaterial(material))
                added++;
        }

        return added;
    }

    /// <summary>Restarts the movement from the configured starting material.</summary>
    public void RestartSequence()
    {
        if (!initialized)
            return;

        DestroyGeneratedSegments();
        if (fitSegmentsToCamera)
            FitRootToCamera();
        if (!UpdateSegmentMetrics())
            return;

        ResolveSortingSettings();
        segmentDepthOffsetLocal = CalculateDepthOffsetLocal();

        CreateInitialSegments();
        isScrolling = true;
    }

    private void DestroyGeneratedSegments()
    {
        for (int i = 0; i < segments.Count; i++)
        {
            Segment segment = segments[i];
            if (segment.runtimeMaterial != null)
                DestroyRuntimeObject(segment.runtimeMaterial);
            if (segment.gameObject != null)
                DestroyRuntimeObject(segment.gameObject);
        }

        segments.Clear();
    }

    private void DestroyRuntimeObject(Object runtimeObject)
    {
        if (runtimeObject == null)
            return;

        if (Application.isPlaying)
            Destroy(runtimeObject);
        else
            DestroyImmediate(runtimeObject);
    }

    private void OnDestroy()
    {
        DestroyGeneratedSegments();

        if (sourceRenderer != null)
            sourceRenderer.enabled = originalRendererEnabled;
    }
}
