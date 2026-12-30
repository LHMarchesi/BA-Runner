using UnityEngine;

public enum EnvironmentScrollDirection
{
    PositiveX,
    NegativeX
}

[System.Serializable]
public class EnvironmentLayerConfig
{
    [Header("Material Sequence")]
    [Tooltip("Materials are played in array order.")]
    public Material[] materials;

    [Min(0)]
    public int startingMaterialIndex;

    public bool loopMaterials = true;

    [Header("Movement")]
    [Min(0f)]
    public float speed = 0.4f;

    public EnvironmentScrollDirection direction = EnvironmentScrollDirection.PositiveX;

    [Header("2D Lighting / Shadows")]
    [Tooltip("One profile for this level and this parallax layer. It contains a contour entry for each material in the sequence.")]
    public BackgroundShadowProfile shadowProfile;
}

[CreateAssetMenu(
    fileName = "EnvironmentProfile",
    menuName = "BA Runner/Environment Profile")]
public class EnvironmentProfile : ScriptableObject
{
    [Header("Background")]
    public EnvironmentLayerConfig background = new EnvironmentLayerConfig();

    [Header("Parallax Layers")]
    public EnvironmentLayerConfig layer1 = new EnvironmentLayerConfig();
    public EnvironmentLayerConfig layer2 = new EnvironmentLayerConfig();
    public EnvironmentLayerConfig layer3 = new EnvironmentLayerConfig();

    [Header("Environment Lighting")]
    [Tooltip("Separate lighting preset for this level. Keeps light settings out of the layer configuration.")]
    public EnvironmentLightingSetup lightingSetup;
}
