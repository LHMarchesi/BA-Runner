using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Compatibility bridge for any legacy UnityEvent still targeting this class.
/// All values are redirected to the shared AudioSettingsController store.
/// </summary>
public sealed class ControlMusica : MonoBehaviour
{
    [SerializeField] private AudioMixer audioMixer;

    public void ControldeMusica(float sliderValue)
    {
        AudioSettingsController.SetMusicVolumeGlobal(sliderValue, audioMixer);
    }
}
