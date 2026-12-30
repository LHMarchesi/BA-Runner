#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Captures the current scene Light2D/Global Light/Volume values into an
/// EnvironmentLightingSetup asset. Can be used while playing to tune the
/// lighting live, then persist the result with one button.
/// Menu: Tools / BA Runner / Environment Lighting / Capture Runtime Lighting.
/// </summary>
public sealed class BAEnvironmentLightingCaptureWindow : EditorWindow
{
    private EnvironmentLightingController controller;
    private EnvironmentLightingSetup setup;

    private bool captureGlobalAmbient = true;
    private bool captureSunRays = true;
    private bool captureParallaxFill = true;
    private bool captureRoadFill = true;
    private bool capturePostProcessing = true;
    private bool captureTransformOverrides;

    private string status = "Asigná el EnvironmentLightingController y el Lighting Setup que querés actualizar.";
    private MessageType statusType = MessageType.Info;
    private Vector2 scroll;

    [MenuItem("Tools/BA Runner/Environment Lighting/Capture Runtime Lighting")]
    public static void Open()
    {
        BAEnvironmentLightingCaptureWindow window = GetWindow<BAEnvironmentLightingCaptureWindow>("BA Lighting Capture");
        window.minSize = new Vector2(390f, 440f);
        window.Show();
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("BA Environment Lighting Capture", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Ajustá las luces en Play Mode y capturá sus valores al ScriptableObject. " +
            "El guardado modifica el asset seleccionado, no los objetos de escena.",
            MessageType.Info);

        EditorGUILayout.Space(6f);
        controller = (EnvironmentLightingController)EditorGUILayout.ObjectField(
            "Lighting Controller", controller, typeof(EnvironmentLightingController), true);

        EditorGUILayout.BeginHorizontal();
        setup = (EnvironmentLightingSetup)EditorGUILayout.ObjectField(
            "Lighting Setup Asset", setup, typeof(EnvironmentLightingSetup), false);
        using (new EditorGUI.DisabledScope(controller == null || controller.CurrentSetup == null))
        {
            if (GUILayout.Button("Use Current", GUILayout.Width(92f)))
                setup = controller.CurrentSetup;
        }
        EditorGUILayout.EndHorizontal();

        if (controller != null && controller.CurrentSetup != null && setup != controller.CurrentSetup)
        {
            EditorGUILayout.HelpBox(
                "El asset elegido no coincide con el setup aplicado actualmente por el Controller. " +
                "Podés continuar si querés copiar la iluminación a otro preset.",
                MessageType.Warning);
        }

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("Capture Groups", EditorStyles.boldLabel);
        captureGlobalAmbient = EditorGUILayout.ToggleLeft("Global Ambient", captureGlobalAmbient);
        captureSunRays = EditorGUILayout.ToggleLeft("Sun Rays (3 Spot Lights)", captureSunRays);
        captureParallaxFill = EditorGUILayout.ToggleLeft("Parallax Fill (2 Freeform Lights)", captureParallaxFill);
        captureRoadFill = EditorGUILayout.ToggleLeft("Road Fill (2 Freeform Lights)", captureRoadFill);
        capturePostProcessing = EditorGUILayout.ToggleLeft("Global Volume Profile + Weight", capturePostProcessing);

        EditorGUILayout.Space(4f);
        captureTransformOverrides = EditorGUILayout.ToggleLeft(
            "Capture local transforms (position / rotation / scale)", captureTransformOverrides);
        EditorGUILayout.HelpBox(
            "Activá esta opción si también moviste, rotaste o escalaste los rayos durante Play Mode. " +
            "Si queda desactivada, se conservan los overrides de transform que ya tenía el setup.",
            MessageType.None);

        EditorGUILayout.Space(10f);
        bool canCapture = controller != null && setup != null && AssetDatabase.Contains(setup);
        using (new EditorGUI.DisabledScope(!canCapture))
        {
            if (GUILayout.Button("CAPTURE SELECTED GROUPS → SCRIPTABLE OBJECT", GUILayout.Height(34f)))
                CaptureSelectedGroups();

            if (GUILayout.Button("Capture ALL Assigned Lights", GUILayout.Height(26f)))
            {
                captureGlobalAmbient = true;
                captureSunRays = true;
                captureParallaxFill = true;
                captureRoadFill = true;
                capturePostProcessing = true;
                CaptureSelectedGroups();
            }
        }

        if (controller == null)
            EditorGUILayout.HelpBox("Asigná el objeto de escena que contiene EnvironmentLightingController.", MessageType.Warning);
        else if (setup == null)
            EditorGUILayout.HelpBox("Asigná un EnvironmentLightingSetup asset o usá 'Use Current'.", MessageType.Warning);
        else if (!AssetDatabase.Contains(setup))
            EditorGUILayout.HelpBox("El Lighting Setup debe ser un asset persistente dentro de Assets, no una instancia temporal.", MessageType.Error);

        EditorGUILayout.Space(8f);
        EditorGUILayout.HelpBox(
            "Importante: este botón escribe los valores actuales en el asset. El cambio persiste al salir de Play Mode. " +
            "Guardá una copia del preset antes de experimentar si querés conservar el original.",
            MessageType.Warning);

        EditorGUILayout.Space(6f);
        EditorGUILayout.HelpBox(status, statusType);
        EditorGUILayout.EndScrollView();
    }

    private void CaptureSelectedGroups()
    {
        if (controller == null || setup == null)
            return;

        if (!AssetDatabase.Contains(setup))
        {
            SetStatus("El Lighting Setup seleccionado no es un asset guardable.", MessageType.Error);
            return;
        }

        SerializedObject serializedController = new SerializedObject(controller);
        serializedController.Update();

        Undo.RecordObject(setup, "Capture BA Environment Lighting");

        int capturedLights = 0;
        int missingLights = 0;
        try
        {
            if (captureGlobalAmbient)
            {
                Light2D global = GetLight(serializedController, "globalAmbient");
                if (global != null)
                {
                    setup.globalAmbient.enabled = global.enabled;
                    setup.globalAmbient.color = global.color;
                    setup.globalAmbient.intensity = global.intensity;
                    capturedLights++;
                }
                else missingLights++;
            }

            if (captureSunRays)
            {
                CaptureLight(serializedController, "sunRay01", ref setup.mainSunRay, ref capturedLights, ref missingLights);
                CaptureLight(serializedController, "sunRay02", ref setup.auxiliarSunRay01, ref capturedLights, ref missingLights);
                CaptureLight(serializedController, "sunRay03", ref setup.auxiliarSunRay02, ref capturedLights, ref missingLights);
            }

            if (captureParallaxFill)
            {
                CaptureLight(serializedController, "parallaxFill01", ref setup.backgroundParallaxLayer, ref capturedLights, ref missingLights);
                CaptureLight(serializedController, "parallaxFill02", ref setup.frontParallaxLayer, ref capturedLights, ref missingLights);
                CaptureLight(serializedController, "roadFill01", ref setup.nearParallaxLayer, ref capturedLights, ref missingLights);
            }

            if (captureRoadFill)
            {
                CaptureLight(serializedController, "roadFill02", ref setup.roadLight, ref capturedLights, ref missingLights);
            }

            if (capturePostProcessing)
            {
                Volume volume = GetVolume(serializedController, "globalVolume");
                if (volume != null)
                {
                    setup.overrideGlobalVolumeProfile = true;
                    setup.globalVolumeProfile = volume.sharedProfile;
                    setup.globalVolumeWeight = volume.weight;
                }
                else missingLights++;
            }

            EditorUtility.SetDirty(setup);
            AssetDatabase.SaveAssets();

            string path = AssetDatabase.GetAssetPath(setup);
            SetStatus(
                $"Captura guardada en '{setup.name}'. Luces capturadas: {capturedLights}. " +
                $"Referencias sin asignar: {missingLights}.\nAsset: {path}",
                missingLights > 0 ? MessageType.Warning : MessageType.Info);
        }
        catch (Exception exception)
        {
            SetStatus("No se pudo guardar la captura: " + exception.Message, MessageType.Error);
            Debug.LogException(exception, controller);
        }
    }

    private void CaptureLight(
        SerializedObject serializedController,
        string fieldName,
        ref EnvironmentLight2DSettings settings,
        ref int capturedLights,
        ref int missingLights)
    {
        Light2D light = GetLight(serializedController, fieldName);
        if (light == null)
        {
            missingLights++;
            return;
        }

        if (settings == null)
            settings = new EnvironmentLight2DSettings();

        settings.enabled = light.enabled;
        settings.color = light.color;
        settings.intensity = light.intensity;
        settings.falloffIntensity = light.falloffIntensity;

        if (light.lightType != Light2D.LightType.Global)
        {
            settings.shadowsEnabled = light.shadowsEnabled;
            settings.shadowIntensity = light.shadowIntensity;
            settings.shadowSoftness = light.shadowSoftness;
            settings.shadowSoftnessFalloffIntensity = light.shadowSoftnessFalloffIntensity;

            settings.volumetricEnabled = light.volumetricEnabled;
            settings.volumeIntensity = light.volumeIntensity;
            settings.volumetricShadowsEnabled = light.volumetricShadowsEnabled;
            settings.shadowVolumeIntensity = light.shadowVolumeIntensity;

            // URP 17 exposes the Inspector's Spot light as LightType.Point.
            if (light.lightType == Light2D.LightType.Point)
            {
                settings.spotInnerRadius = light.pointLightInnerRadius;
                settings.spotOuterRadius = light.pointLightOuterRadius;
                settings.spotInnerAngle = light.pointLightInnerAngle;
                settings.spotOuterAngle = light.pointLightOuterAngle;
            }
            else if (light.lightType == Light2D.LightType.Freeform)
            {
                settings.freeformFalloffSize = light.shapeLightFalloffSize;
            }
        }

        if (captureTransformOverrides)
        {
            settings.overrideLocalTransform = true;
            settings.localPosition = light.transform.localPosition;
            settings.localEulerAngles = light.transform.localEulerAngles;
            settings.localScale = light.transform.localScale;
        }

        capturedLights++;
    }

    private static Light2D GetLight(SerializedObject serializedController, string fieldName)
    {
        SerializedProperty property = serializedController.FindProperty(fieldName);
        return property != null ? property.objectReferenceValue as Light2D : null;
    }

    private static Volume GetVolume(SerializedObject serializedController, string fieldName)
    {
        SerializedProperty property = serializedController.FindProperty(fieldName);
        return property != null ? property.objectReferenceValue as Volume : null;
    }

    private void SetStatus(string message, MessageType type)
    {
        status = message;
        statusType = type;
        Repaint();
    }
}
#endif
