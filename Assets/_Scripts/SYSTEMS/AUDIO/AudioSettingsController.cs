using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

/// <summary>
/// Single source of truth for the player's Music and SFX volume settings.
/// Values are normalized (0..1), persisted with PlayerPrefs and applied to
/// the exposed AudioMixer parameters used by every scene.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class AudioSettingsController : MonoBehaviour
{
    private const string MusicParameter = "VolumenMusica";
    private const string SfxParameter = "VolumenSFX";

    private const string MusicPreferenceKey = "BA_RUNNER_AUDIO_MUSIC_V1";
    private const string SfxPreferenceKey = "BA_RUNNER_AUDIO_SFX_V1";

    // These match the initial values authored in the supplied Menu/Game scenes.
    private const float DefaultMusicVolume = 0.818f;
    private const float DefaultSfxVolume = 0.856f;

    private static AudioSettingsController activeController;
    private static AudioMixer activeMixer;
    private static bool settingsLoaded;
    private static bool mixerReady;
    private static float musicVolume = DefaultMusicVolume;
    private static float sfxVolume = DefaultSfxVolume;
    private static bool musicParameterWarningShown;
    private static bool sfxParameterWarningShown;
    private static bool missingMixerWarningShown;

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer audioMixer;

    private readonly List<Slider> musicSliders = new List<Slider>();
    private readonly List<Slider> sfxSliders = new List<Slider>();

    public static float MusicVolume
    {
        get
        {
            EnsureSettingsLoaded();
            return musicVolume;
        }
    }

    public static float SfxVolume
    {
        get
        {
            EnsureSettingsLoaded();
            return sfxVolume;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        activeController = null;
        activeMixer = null;
        settingsLoaded = false;
        mixerReady = false;
        musicVolume = DefaultMusicVolume;
        sfxVolume = DefaultSfxVolume;
        musicParameterWarningShown = false;
        sfxParameterWarningShown = false;
        missingMixerWarningShown = false;
    }

    private void Awake()
    {
        EnsureSettingsLoaded();

        activeController = this;
        if (audioMixer != null)
            activeMixer = audioMixer;
    }

    private void Start()
    {
        // Unity requires AudioMixer.SetFloat to run from Start or later.
        mixerReady = true;
        ReapplyCurrentSettings(audioMixer);
        CacheAndSynchronizeSliders();
    }

    private void OnDestroy()
    {
        if (activeController != this)
            return;

        SaveSettings();
        activeController = null;
        activeMixer = null;
        mixerReady = false;
    }

    private void OnApplicationPause(bool isPaused)
    {
        if (isPaused)
            SaveSettings();
    }

    private void OnApplicationQuit()
    {
        SaveSettings();
    }

    /// <summary>Unity UI callback for the Music slider.</summary>
    public void SetMusicVolume(float value)
    {
        SetMusicVolumeGlobal(value, audioMixer);
    }

    /// <summary>Unity UI callback for the SFX slider.</summary>
    public void SetSFXVolume(float value)
    {
        SetSfxVolumeGlobal(value, audioMixer);
    }

    /// <summary>
    /// Shared entry point for legacy controls and other systems that need to
    /// change Music volume without creating a second settings implementation.
    /// </summary>
    public static void SetMusicVolumeGlobal(float value, AudioMixer fallbackMixer = null)
    {
        EnsureSettingsLoaded();
        musicVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(MusicPreferenceKey, musicVolume);
        ApplyMusicVolume(fallbackMixer);
        activeController?.SynchronizeMusicSliders();
    }

    /// <summary>Shared entry point for all SFX volume controls.</summary>
    public static void SetSfxVolumeGlobal(float value, AudioMixer fallbackMixer = null)
    {
        EnsureSettingsLoaded();
        sfxVolume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(SfxPreferenceKey, sfxVolume);
        ApplySfxVolume(fallbackMixer);
        activeController?.SynchronizeSfxSliders();
    }

    /// <summary>Re-applies persisted values when a scene's settings controller loads.</summary>
    public static void ReapplyCurrentSettings(AudioMixer fallbackMixer = null)
    {
        EnsureSettingsLoaded();
        ApplyMusicVolume(fallbackMixer);
        ApplySfxVolume(fallbackMixer);
    }

    private static void EnsureSettingsLoaded()
    {
        if (settingsLoaded)
            return;

        musicVolume = Mathf.Clamp01(
            PlayerPrefs.GetFloat(MusicPreferenceKey, DefaultMusicVolume));
        sfxVolume = Mathf.Clamp01(
            PlayerPrefs.GetFloat(SfxPreferenceKey, DefaultSfxVolume));

        settingsLoaded = true;
    }

    private static void ApplyMusicVolume(AudioMixer fallbackMixer)
    {
        if (!mixerReady)
            return;

        AudioMixer mixer = activeMixer != null ? activeMixer : fallbackMixer;
        if (mixer == null)
        {
            WarnMissingMixer();
            return;
        }

        if (!mixer.SetFloat(MusicParameter, ConvertToDecibels(musicVolume)) &&
            !musicParameterWarningShown)
        {
            musicParameterWarningShown = true;
            Debug.LogError(
                $"[AudioSettings] AudioMixer parameter '{MusicParameter}' is missing or not exposed.");
        }
    }

    private static void ApplySfxVolume(AudioMixer fallbackMixer)
    {
        if (!mixerReady)
            return;

        AudioMixer mixer = activeMixer != null ? activeMixer : fallbackMixer;
        if (mixer == null)
        {
            WarnMissingMixer();
            return;
        }

        if (!mixer.SetFloat(SfxParameter, ConvertToDecibels(sfxVolume)) &&
            !sfxParameterWarningShown)
        {
            sfxParameterWarningShown = true;
            Debug.LogError(
                $"[AudioSettings] AudioMixer parameter '{SfxParameter}' is missing or not exposed.");
        }
    }

    private static void WarnMissingMixer()
    {
        if (missingMixerWarningShown)
            return;

        missingMixerWarningShown = true;
        Debug.LogError(
            "[AudioSettings] No AudioMixer is assigned. Volume values are saved, but cannot be applied.");
    }

    private static float ConvertToDecibels(float normalizedValue)
    {
        // A normalized value of zero is an explicit mute, not Log10(0).
        if (normalizedValue <= 0.0001f)
            return -80f;

        return Mathf.Log10(normalizedValue) * 20f;
    }

    private static void SaveSettings()
    {
        if (!settingsLoaded)
            return;

        PlayerPrefs.SetFloat(MusicPreferenceKey, musicVolume);
        PlayerPrefs.SetFloat(SfxPreferenceKey, sfxVolume);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Finds the sliders already wired to this controller through their
    /// persistent UnityEvent listeners. No Inspector re-assignment is needed.
    /// </summary>
    private void CacheAndSynchronizeSliders()
    {
        musicSliders.Clear();
        sfxSliders.Clear();

        Slider[] allSliders = FindObjectsByType<Slider>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (Slider slider in allSliders)
        {
            if (slider == null)
                continue;

            int listenerCount = slider.onValueChanged.GetPersistentEventCount();
            for (int i = 0; i < listenerCount; i++)
            {
                if (slider.onValueChanged.GetPersistentTarget(i) != this)
                    continue;

                string methodName = slider.onValueChanged.GetPersistentMethodName(i);
                if (methodName == nameof(SetMusicVolume))
                {
                    if (!musicSliders.Contains(slider))
                        musicSliders.Add(slider);
                }
                else if (methodName == nameof(SetSFXVolume))
                {
                    if (!sfxSliders.Contains(slider))
                        sfxSliders.Add(slider);
                }
            }
        }

        SynchronizeMusicSliders();
        SynchronizeSfxSliders();

        if (musicSliders.Count == 0 || sfxSliders.Count == 0)
        {
            Debug.LogWarning(
                "[AudioSettings] No se encontraron los dos sliders conectados a este controlador. " +
                "Revisá los eventos On Value Changed del panel de Settings.",
                this);
        }
    }

    private void SynchronizeMusicSliders()
    {
        foreach (Slider slider in musicSliders)
            SynchronizeSlider(slider, musicVolume);
    }

    private void SynchronizeSfxSliders()
    {
        foreach (Slider slider in sfxSliders)
            SynchronizeSlider(slider, sfxVolume);
    }

    private static void SynchronizeSlider(Slider slider, float value)
    {
        if (slider == null)
            return;

        // Audio settings are normalized. Allow a true zero/mute state in all scenes.
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.SetValueWithoutNotify(Mathf.Clamp01(value));
    }
}
