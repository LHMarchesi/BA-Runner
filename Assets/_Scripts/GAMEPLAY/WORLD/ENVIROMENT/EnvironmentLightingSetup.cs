using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Per-environment lighting preset for BA Runner.
/// Keep one asset per EnvironmentProfile (or reuse an asset when two levels share the same look).
/// Light types, sorting-layer masks, blend styles and freeform polygon shapes remain authored on scene lights.
/// </summary>
[CreateAssetMenu(
    fileName = "EnvironmentLightingSetup",
    menuName = "BA Runner/Environment/Lighting Setup")]
public sealed class EnvironmentLightingSetup : ScriptableObject
{
    [Header("Global Ambient Light — Global Light 2D")]
    public EnvironmentGlobalLightSettings globalAmbient = new EnvironmentGlobalLightSettings();

    [Header("Sun Rays — Spot Light 2D")]
    public EnvironmentLight2DSettings mainSunRay = new EnvironmentLight2DSettings();
    public EnvironmentLight2DSettings auxiliarSunRay01 = new EnvironmentLight2DSettings();
    public EnvironmentLight2DSettings auxiliarSunRay02 = new EnvironmentLight2DSettings();

    [Header("Parallax Layers — Freeform Light 2D")]
    public EnvironmentLight2DSettings backgroundParallaxLayer = new EnvironmentLight2DSettings();
    public EnvironmentLight2DSettings nearParallaxLayer = new EnvironmentLight2DSettings();
    public EnvironmentLight2DSettings frontParallaxLayer = new EnvironmentLight2DSettings();

    [Header("Road Fill — Freeform Light 2D")]
    public EnvironmentLight2DSettings roadLight = new EnvironmentLight2DSettings();

    [Header("Post Processing — Global Volume")]
    [Tooltip("When enabled, the scene Global Volume receives the Volume Profile below. The profile asset itself is not modified at runtime.")]
    public bool overrideGlobalVolumeProfile;
    public VolumeProfile globalVolumeProfile;
    [Range(0f, 1f)] public float globalVolumeWeight = 1f;
}

[System.Serializable]
public sealed class EnvironmentGlobalLightSettings
{
    public bool enabled = true;
    [ColorUsage(true, false)] public Color color = Color.white;
    [Min(0f)] public float intensity = 0.25f;
}

[System.Serializable]
public sealed class EnvironmentLight2DSettings
{
    [Header("General")]
    public bool enabled = true;
    [ColorUsage(true, false)] public Color color = Color.white;
    [Min(0f)] public float intensity = 0.6f;
    [Range(0f, 1f)] public float falloffIntensity = 0.5f;

    [Header("Shadows")]
    public bool shadowsEnabled = true;
    [Range(0f, 1f)] public float shadowIntensity = 0.8f;
    [Range(0f, 1f)] public float shadowSoftness = 0.25f;
    [Range(0f, 1f)] public float shadowSoftnessFalloffIntensity = 0.5f;

    [Header("Volumetrics")]
    public bool volumetricEnabled = false;
    [Range(0f, 1f)] public float volumeIntensity = 0.25f;
    public bool volumetricShadowsEnabled = true;
    [Range(0f, 1f)] public float shadowVolumeIntensity = 0.75f;

    [Header("Spot Light Settings")]
    [Min(0f)] public float spotInnerRadius = 430f;
    [Min(0f)] public float spotOuterRadius = 1671f;
    [Range(0f, 360f)] public float spotInnerAngle = 35f;
    [Range(0f, 360f)] public float spotOuterAngle = 65f;

    [Header("Freeform Light Settings")]
    [Min(0f)] public float freeformFalloffSize = 0.5f;

    [Header("Optional Transform Override")]
    [Tooltip("Leave disabled to keep the position, rotation and scale authored on the scene light. Enable only when a level needs a different ray placement.")]
    public bool overrideLocalTransform;
    public Vector3 localPosition;
    public Vector3 localEulerAngles;
    public Vector3 localScale = Vector3.one;
}
