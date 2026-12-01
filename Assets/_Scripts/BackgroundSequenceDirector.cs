using UnityEngine;

/// <summary>
/// Receives environment-change events and distributes the selected profile
/// to the four independent world-space material sequences.
/// It has no dependency on Story or Survival progression systems.
/// </summary>
[DisallowMultipleComponent]
public class BackgroundSequenceDirector : MonoBehaviour
{
    [Header("Background Sequences")]
    [SerializeField] private BackgroundMaterialSequence background;
    [SerializeField] private BackgroundMaterialSequence layer1;
    [SerializeField] private BackgroundMaterialSequence layer2;
    [SerializeField] private BackgroundMaterialSequence layer3;

    private EventBinding<OnRoadEnvironmentChanged> environmentBinding;

    private void OnEnable()
    {
        environmentBinding =
            new EventBinding<OnRoadEnvironmentChanged>(HandleEnvironmentChanged);

        EventBus<OnRoadEnvironmentChanged>.Register(environmentBinding);
    }

    private void OnDisable()
    {
        if (environmentBinding != null)
            EventBus<OnRoadEnvironmentChanged>.Deregister(environmentBinding);
    }

    private void HandleEnvironmentChanged(OnRoadEnvironmentChanged e)
    {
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

        bool success = true;
        success &= ApplyLayer(background, profile.background, "Background");
        success &= ApplyLayer(layer1, profile.layer1, "Layer 1");
        success &= ApplyLayer(layer2, profile.layer2, "Layer 2");
        success &= ApplyLayer(layer3, profile.layer3, "Layer 3");

        if (success)
        {
            Debug.Log(
                $"[BackgroundSequenceDirector] Applied environment profile '{profile.name}'.",
                this);
        }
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

        return sequence.ConfigureSequence(config);
    }
}
