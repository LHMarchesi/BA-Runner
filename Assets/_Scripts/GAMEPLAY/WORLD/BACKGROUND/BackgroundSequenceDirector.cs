using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies EnvironmentProfile data to the existing background material sequences.
/// After each sequence is configured, this component upgrades its runtime
/// MeshRenderer materials to BA_NightParallax_Lit and assigns per-layer shadow profiles.
/// Sorting Groups remain authored per parallax layer in the Inspector and are not overwritten here.
///
/// BackgroundMaterialSequence remains responsible for creating/recycling the
/// segments. This director does not replace that sequence implementation.
/// </summary>
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public class BackgroundSequenceDirector : MonoBehaviour
{
    [Header("Background Sequences")]
    [SerializeField] private BackgroundMaterialSequence background;
    [SerializeField] private BackgroundMaterialSequence layer1;
    [SerializeField] private BackgroundMaterialSequence layer2;
    [SerializeField] private BackgroundMaterialSequence layer3;

    [Header("Initial Profile Fallback")]
    [Tooltip("Optional profile used only if no OnRoadEnvironmentChanged event was received before Start.")]
    [SerializeField] private EnvironmentProfile initialProfile;

    [Header("Environment Lighting") ]
    [Tooltip("Scene lighting rig. If left empty, the Director tries to find one active EnvironmentLightingController.")]
    [SerializeField] private EnvironmentLightingController environmentLightingController;

    [Header("Runtime Lit Shader")]
    [Tooltip("Assign BA_NightParallax_Lit.shader here. If empty, the director tries Shader.Find.")]
    [SerializeField] private Shader litShaderOverride;
    [SerializeField] private bool forceLitShaderOnRuntimeMaterials = true;
    [Tooltip("Re-check runtime materials periodically in case BackgroundMaterialSequence swaps a material after configuration.")]
    [SerializeField, Min(0.1f)] private float materialRefreshInterval = 0.5f;

    private EventBinding<OnRoadEnvironmentChanged> environmentBinding;
    private bool receivedEnvironmentEvent;
    private bool warnedMissingShader;
    private float nextMaterialRefreshTime;

    // Reused list: Renderer.GetMaterials fills this with the renderer's
    // instantiated materials, so changing a shader does not edit the source
    // Material assets stored in EnvironmentProfile.
    private readonly List<Material> materialBuffer = new List<Material>(4);

    private Shader ResolvedLitShader
    {
        get
        {
            if (litShaderOverride != null)
                return litShaderOverride;

            return Shader.Find("BA/BA_NightParallax_Lit");
        }
    }

    private void OnEnable()
    {
        environmentBinding =
            new EventBinding<OnRoadEnvironmentChanged>(HandleEnvironmentChanged);

        EventBus<OnRoadEnvironmentChanged>.Register(environmentBinding);
    }

    private void Start()
    {
        // RoadManager raises its first environment event from Awake. The early
        // execution order above normally lets this director subscribe first.
        // This fallback covers scenes where the event was not received.
        if (!receivedEnvironmentEvent && initialProfile != null)
        {
            Debug.Log(
                $"[BackgroundSequenceDirector] No environment event was received before Start. Applying fallback profile '{initialProfile.name}'.",
                this);
            ApplyProfile(initialProfile);
        }
    }

    private void OnDisable()
    {
        if (environmentBinding != null)
        {
            EventBus<OnRoadEnvironmentChanged>.Deregister(environmentBinding);
            environmentBinding = null;
        }
    }

    private void LateUpdate()
    {
        if (!forceLitShaderOnRuntimeMaterials || ResolvedLitShader == null)
            return;

        if (Time.unscaledTime < nextMaterialRefreshTime)
            return;

        nextMaterialRefreshTime = Time.unscaledTime + materialRefreshInterval;

        // Some sequence implementations rotate material assignments after
        // ConfigureSequence. Re-applying only when a material has a different
        // shader keeps those runtime materials on the lit shader.
        RefreshSequenceMaterials(background, "Background");
        RefreshSequenceMaterials(layer1, "Layer 1");
        RefreshSequenceMaterials(layer2, "Layer 2");
        RefreshSequenceMaterials(layer3, "Layer 3");
    }

    private void HandleEnvironmentChanged(OnRoadEnvironmentChanged e)
    {
        receivedEnvironmentEvent = true;
        ApplyProfile(e.environmentPreset);
    }

    public void ApplyProfile(EnvironmentProfile profile)
    {
        if (profile == null)
        {
            Debug.LogWarning(
                "[BackgroundSequenceDirector] Received a null EnvironmentProfile. Current environment was kept.",
                this);
            return;
        }

        ApplyEnvironmentLighting(profile);

        bool success = true;
        success &= ApplyLayer(background, profile.background, "Background");
        success &= ApplyLayer(layer1, profile.layer1, "Layer 1");
        success &= ApplyLayer(layer2, profile.layer2, "Layer 2");
        success &= ApplyLayer(layer3, profile.layer3, "Layer 3");

        if (success)
        {
            Debug.Log(
                $"[BackgroundSequenceDirector] Applied environment profile '{profile.name}' and refreshed runtime rendering settings.",
                this);
        }
    }

    private void ApplyEnvironmentLighting(EnvironmentProfile profile)
    {
        if (profile == null)
            return;

        if (environmentLightingController == null)
            environmentLightingController = FindFirstObjectByType<EnvironmentLightingController>();

        if (environmentLightingController == null)
        {
            if (profile.lightingSetup != null)
            {
                Debug.LogWarning(
                    $"[BackgroundSequenceDirector] EnvironmentProfile '{profile.name}' has a Lighting Setup, but no EnvironmentLightingController is present in the active scene.",
                    this);
            }
            return;
        }

        if (profile.lightingSetup == null)
        {
            Debug.LogWarning(
                $"[BackgroundSequenceDirector] EnvironmentProfile '{profile.name}' has no Lighting Setup assigned. The previous scene lighting values remain active.",
                this);
            return;
        }

        environmentLightingController.ApplySetup(profile.lightingSetup);
    }

    private bool ApplyLayer(
        BackgroundMaterialSequence sequence,
        EnvironmentLayerConfig config,
        string layerName)
    {
        if (sequence == null)
        {
            Debug.LogWarning(
                $"[BackgroundSequenceDirector] No BackgroundMaterialSequence assigned for {layerName}.",
                this);
            return false;
        }

        if (config == null)
        {
            Debug.LogWarning(
                $"[BackgroundSequenceDirector] No configuration assigned for {layerName}. Its current sequence was kept.",
                this);
            return false;
        }

        // Configure the existing material sequence first. The shadow profile is
        // a level/layer asset and is applied independently to generated segments.
        bool configured = sequence.ConfigureSequence(config);
        if (!configured)
        {
            Debug.LogWarning(
                $"[BackgroundSequenceDirector] ConfigureSequence failed for {layerName}.",
                this);
            return false;
        }

        // BackgroundMaterialSequence v0.5 already copies config.shadowProfile
        // inside ConfigureSequence(config), before rebuilding its generated segments.
        // Do not call a separate ConfigureShadowProfile API here: that method is not
        // part of the v0.5 sequence contract.

        Component sequenceComponent = ((object)sequence) as Component;
        if (sequenceComponent == null)
        {
            Debug.LogWarning(
                $"[BackgroundSequenceDirector] '{layerName}' was configured, but BackgroundMaterialSequence is not a Component. Runtime child MeshRenderers could not be scanned for the lit shader override.",
                this);
            return true;
        }

        if (forceLitShaderOnRuntimeMaterials)
            ApplyShaderToSequence(sequenceComponent, layerName, logIfNoRenderers: true);

        return true;
    }

    private void RefreshSequenceMaterials(BackgroundMaterialSequence sequence, string layerName)
    {
        if (sequence == null)
            return;

        Component sequenceComponent = ((object)sequence) as Component;
        if (sequenceComponent == null)
            return;

        ApplyShaderToSequence(sequenceComponent, layerName, logIfNoRenderers: false);
    }

    private void ApplyShaderToSequence(
        Component sequenceComponent,
        string layerName,
        bool logIfNoRenderers)
    {
        Shader targetShader = ResolvedLitShader;
        if (targetShader == null)
        {
            if (!warnedMissingShader)
            {
                Debug.LogWarning(
                    "[BackgroundSequenceDirector] BA/BA_NightParallax_Lit was not found. Assign the shader in the Lit Shader Override field or make sure the shader asset is in the project.",
                    this);
                warnedMissingShader = true;
            }
            return;
        }

        MeshRenderer[] renderers = sequenceComponent.GetComponentsInChildren<MeshRenderer>(true);
        if (renderers.Length == 0)
        {
            if (logIfNoRenderers)
            {
                Debug.LogWarning(
                    $"[BackgroundSequenceDirector] No child MeshRenderer found under {layerName} sequence '{sequenceComponent.name}'. The sequence was configured, but no materials were upgraded.",
                    sequenceComponent);
            }
            return;
        }

        int upgradedMaterials = 0;

        for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
        {
            MeshRenderer meshRenderer = renderers[rendererIndex];
            if (meshRenderer == null)
                continue;

            materialBuffer.Clear();
            meshRenderer.GetMaterials(materialBuffer);

            for (int materialIndex = 0; materialIndex < materialBuffer.Count; materialIndex++)
            {
                Material material = materialBuffer[materialIndex];
                if (material == null || material.shader == targetShader)
                    continue;

                UpgradeMaterialPreservingCommonProperties(material, targetShader);
                upgradedMaterials++;
            }
        }

        if (upgradedMaterials > 0 && logIfNoRenderers)
        {
            Debug.Log(
                $"[BackgroundSequenceDirector] {layerName}: upgraded {upgradedMaterials} runtime material(s) to '{targetShader.name}'.",
                sequenceComponent);
        }
    }

    private static void UpgradeMaterialPreservingCommonProperties(Material material, Shader targetShader)
    {
        // Capture values before changing the shader. The source materials shown
        // in the project use a background texture/tint/edge fade setup; support
        // common property-name variants so their runtime appearance survives.
        TextureSnapshot mainTexture = CaptureFirstTexture(
            material,
            "_MainTex",
            "_BackgroundTexture",
            "_BackgroundTex",
            "_BaseMap");

        TextureSnapshot maskTexture = CaptureTexture(material, "_MaskTex");
        TextureSnapshot normalTexture = CaptureTexture(material, "_NormalMap");
        TextureSnapshot windowTexture = CaptureTexture(material, "_WindowMask");

        bool hasTint = TryGetColor(material, "_Tint", out Color tint);
        if (!hasTint)
            hasTint = TryGetColor(material, "_Color", out tint);

        bool hasBaseColor = TryGetColor(material, "_BaseColor", out Color baseColor);
        bool hasAmbientTint = TryGetColor(material, "_AmbientTint", out Color ambientTint);
        bool hasEmissionColor = TryGetColor(material, "_EmissionColor", out Color emissionColor);
        bool hasWindowColor = TryGetColor(material, "_WindowColor", out Color windowColor);

        Dictionary<string, float> floatValues = CaptureFloatProperties(
            material,
            "_EntryFadeFraction",
            "_FadeFromRightEdge",
            "_Brightness",
            "_Saturation",
            "_Contrast",
            "_EmissionStrength",
            "_EmissionThreshold",
            "_AlphaClip",
            "_Cutoff",
            "_WindowEmission",
            "_WindowDensity",
            "_WindowAnimationSpeed",
            "_WindowTransition",
            "_WindowFlicker");

        bool hadWindowGrid = material.HasProperty("_WindowGrid");
        Vector4 windowGrid = hadWindowGrid ? material.GetVector("_WindowGrid") : Vector4.zero;
        int previousRenderQueue = material.renderQueue;

        material.shader = targetShader;

        ApplyTexture(material, "_MainTex", mainTexture);
        ApplyTexture(material, "_MaskTex", maskTexture);
        ApplyTexture(material, "_NormalMap", normalTexture);
        ApplyTexture(material, "_WindowMask", windowTexture);

        if (hasTint && material.HasProperty("_Tint"))
            material.SetColor("_Tint", tint);
        if (hasBaseColor && material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", baseColor);
        if (hasAmbientTint && material.HasProperty("_AmbientTint"))
            material.SetColor("_AmbientTint", ambientTint);
        if (hasEmissionColor && material.HasProperty("_EmissionColor"))
            material.SetColor("_EmissionColor", emissionColor);
        if (hasWindowColor && material.HasProperty("_WindowColor"))
            material.SetColor("_WindowColor", windowColor);

        foreach (KeyValuePair<string, float> pair in floatValues)
        {
            if (material.HasProperty(pair.Key))
                material.SetFloat(pair.Key, pair.Value);
        }

        if (hadWindowGrid && material.HasProperty("_WindowGrid"))
            material.SetVector("_WindowGrid", windowGrid);

        // Keep the profile material's explicit transparent queue (often 3000).
        if (previousRenderQueue >= 0)
            material.renderQueue = previousRenderQueue;
    }

    private struct TextureSnapshot
    {
        public bool hasTexture;
        public Texture texture;
        public Vector2 scale;
        public Vector2 offset;
    }

    private static TextureSnapshot CaptureFirstTexture(Material material, params string[] propertyNames)
    {
        for (int i = 0; i < propertyNames.Length; i++)
        {
            TextureSnapshot snapshot = CaptureTexture(material, propertyNames[i]);
            if (snapshot.hasTexture)
                return snapshot;
        }

        return default;
    }

    private static TextureSnapshot CaptureTexture(Material material, string propertyName)
    {
        TextureSnapshot snapshot = default;
        if (!material.HasProperty(propertyName))
            return snapshot;

        Texture texture = material.GetTexture(propertyName);
        if (texture == null)
            return snapshot;

        snapshot.hasTexture = true;
        snapshot.texture = texture;
        snapshot.scale = material.GetTextureScale(propertyName);
        snapshot.offset = material.GetTextureOffset(propertyName);
        return snapshot;
    }

    private static void ApplyTexture(Material material, string propertyName, TextureSnapshot snapshot)
    {
        if (!snapshot.hasTexture || !material.HasProperty(propertyName))
            return;

        material.SetTexture(propertyName, snapshot.texture);
        material.SetTextureScale(propertyName, snapshot.scale);
        material.SetTextureOffset(propertyName, snapshot.offset);
    }

    private static bool TryGetColor(Material material, string propertyName, out Color value)
    {
        if (material.HasProperty(propertyName))
        {
            value = material.GetColor(propertyName);
            return true;
        }

        value = Color.white;
        return false;
    }

    private static Dictionary<string, float> CaptureFloatProperties(Material material, params string[] propertyNames)
    {
        Dictionary<string, float> values = new Dictionary<string, float>();
        for (int i = 0; i < propertyNames.Length; i++)
        {
            string propertyName = propertyNames[i];
            if (material.HasProperty(propertyName))
                values[propertyName] = material.GetFloat(propertyName);
        }

        return values;
    }
}
