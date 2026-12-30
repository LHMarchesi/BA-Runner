using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Scene-side lighting rig. Assign the existing Light2D and Global Volume objects here once.
/// EnvironmentProfile selects an EnvironmentLightingSetup; this component applies it to the rig.
/// Sorting-layer masks, Light2D blend styles and Freeform shape paths are deliberately not changed.
/// </summary>
[DisallowMultipleComponent]
public sealed class EnvironmentLightingController : MonoBehaviour
{
    [Header("Global Ambient")]
    [SerializeField] private Light2D globalAmbient;

    [Header("Sun Rays Spot lights")]
    [SerializeField] private Light2D sunRay01;
    [SerializeField] private Light2D sunRay02;
    [SerializeField] private Light2D sunRay03;

    [Header("Parallax Freeform lights")]
    [SerializeField] private Light2D parallaxFill01;
    [SerializeField] private Light2D parallaxFill02;
    [SerializeField] private Light2D parallaxFill03;

    [Header("Road lights")]
    [SerializeField] private Light2D roadFill02;

    [Header("Post Processing")]
    [SerializeField] private Volume globalVolume;

    [Header("Diagnostics")]
    [SerializeField] private bool logAppliedSetup;
    [SerializeField] private bool warnForMissingLightReferences = true;

    private EnvironmentLightingSetup currentSetup;

    public EnvironmentLightingSetup CurrentSetup => currentSetup;

    public void ApplySetup(EnvironmentLightingSetup setup)
    {
        if (setup == null)
        {
            Debug.LogWarning(
                "[EnvironmentLightingController] EnvironmentLightingSetup is null. Existing scene lighting was left unchanged.",
                this);
            return;
        }

        currentSetup = setup;

        ApplyGlobalLight(globalAmbient, setup.globalAmbient, "Global Ambient");
        ApplyLight(sunRay01, setup.mainSunRay, "SunRay_01");
        ApplyLight(sunRay02, setup.auxiliarSunRay01, "SunRay_02");
        ApplyLight(sunRay03, setup.auxiliarSunRay02, "SunRay_03");
        ApplyLight(parallaxFill01, setup.backgroundParallaxLayer, "ParallaxFill_01");
        ApplyLight(parallaxFill02, setup.nearParallaxLayer, "ParallaxFill_02");
        ApplyLight(parallaxFill03, setup.frontParallaxLayer, "RoadFill_01");
        ApplyLight(roadFill02, setup.roadLight, "RoadFill_02");
        ApplyVolume(setup);

        if (logAppliedSetup)
            Debug.Log($"[EnvironmentLightingController] Applied lighting setup '{setup.name}'.", this);
    }

    private void ApplyGlobalLight(Light2D target, EnvironmentGlobalLightSettings settings, string label)
    {
        if (target == null || settings == null)
        {
            WarnMissing(target, label);
            return;
        }

        target.enabled = settings.enabled;
        target.color = settings.color;
        target.intensity = Mathf.Max(0f, settings.intensity);
    }

    private void ApplyLight(Light2D target, EnvironmentLight2DSettings settings, string label)
    {
        if (target == null || settings == null)
        {
            WarnMissing(target, label);
            return;
        }

        if (settings.overrideLocalTransform)
        {
            target.transform.localPosition = settings.localPosition;
            target.transform.localEulerAngles = settings.localEulerAngles;
            target.transform.localScale = settings.localScale;
        }

        target.enabled = settings.enabled;
        target.color = settings.color;
        target.intensity = Mathf.Max(0f, settings.intensity);
        target.falloffIntensity = Mathf.Clamp01(settings.falloffIntensity);

        // Global Light 2D does not support shadow or volumetric settings.
        if (target.lightType == Light2D.LightType.Global)
            return;

        target.shadowsEnabled = settings.shadowsEnabled;
        target.shadowIntensity = Mathf.Clamp01(settings.shadowIntensity);
        target.shadowSoftness = Mathf.Clamp01(settings.shadowSoftness);
        target.shadowSoftnessFalloffIntensity = Mathf.Clamp01(settings.shadowSoftnessFalloffIntensity);

        target.volumetricEnabled = settings.volumetricEnabled;
        target.volumeIntensity = Mathf.Clamp01(settings.volumeIntensity);
        target.volumetricShadowsEnabled = settings.volumetricShadowsEnabled;
        target.shadowVolumeIntensity = Mathf.Clamp01(settings.shadowVolumeIntensity);

        // The Inspector's Spot type maps to Light2D.LightType.Point in URP 17.
        if (target.lightType == Light2D.LightType.Point)
        {
            float innerRadius = Mathf.Max(0f, settings.spotInnerRadius);
            float outerRadius = Mathf.Max(innerRadius, settings.spotOuterRadius);
            float innerAngle = Mathf.Clamp(settings.spotInnerAngle, 0f, 360f);
            float outerAngle = Mathf.Clamp(settings.spotOuterAngle, innerAngle, 360f);

            target.pointLightInnerRadius = innerRadius;
            target.pointLightOuterRadius = outerRadius;
            target.pointLightInnerAngle = innerAngle;
            target.pointLightOuterAngle = outerAngle;
        }
        else if (target.lightType == Light2D.LightType.Freeform)
        {
            target.shapeLightFalloffSize = Mathf.Max(0f, settings.freeformFalloffSize);
        }
    }

    private void ApplyVolume(EnvironmentLightingSetup setup)
    {
        if (!setup.overrideGlobalVolumeProfile)
            return;

        if (globalVolume == null)
        {
            Debug.LogWarning(
                "[EnvironmentLightingController] Setup requests a Global Volume profile, but no Volume is assigned in the controller.",
                this);
            return;
        }

        // Assign the shared asset; do not mutate the profile asset at runtime.
        globalVolume.sharedProfile = setup.globalVolumeProfile;
        globalVolume.weight = Mathf.Clamp01(setup.globalVolumeWeight);
    }

    private void WarnMissing(Light2D target, string label)
    {
        if (target == null && warnForMissingLightReferences)
            Debug.LogWarning($"[EnvironmentLightingController] No Light2D assigned for '{label}'.", this);
    }

    [ContextMenu("Apply Current Setup Again")]
    private void ReapplyCurrentSetup()
    {
        if (currentSetup != null)
            ApplySetup(currentSetup);
    }
}
