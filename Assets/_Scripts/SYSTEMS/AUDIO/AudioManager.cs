using UnityEngine;
using UnityEngine.Audio;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }
    public bool HasSFXSource => sfxSource != null;

    [Header("Audio Sources")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource dialogueSFXSource;

    [Header("Mixer")]
    [SerializeField] private AudioMixerGroup controlSFX;
    [SerializeField] private AudioMixerGroup controlMusic;

    [Header("Default Music")]
    [SerializeField] public AudioClip menuMusicClip;
    [SerializeField] public AudioClip survivalSong;
    [SerializeField] public AudioClip creditsMusicClip;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        ConfigureAudioSources();
    }

    private void ConfigureAudioSources()
    {
        ConfigureMusicSource();
        ConfigureSfxSource(sfxSource, controlSFX);
        ConfigureSfxSource(dialogueSFXSource, controlSFX);
    }

    private void ConfigureMusicSource()
    {
        if (musicSource == null)
        {
            Debug.LogError("[AudioManager] Music Source no está asignado.", this);
            return;
        }

        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.mute = false;

        if (controlMusic != null)
            musicSource.outputAudioMixerGroup = controlMusic;
    }

    private void ConfigureSfxSource(AudioSource source, AudioMixerGroup mixerGroup)
    {
        if (source == null)
            return;

        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.mute = false;

        if (mixerGroup != null)
            source.outputAudioMixerGroup = mixerGroup;
    }

    public void PlayDialogueSFX(AudioClip clip, float volume = 1f)
    {
        if (clip == null || dialogueSFXSource == null)
            return;

        dialogueSFXSource.Stop();
        dialogueSFXSource.pitch = Random.Range(0.95f, 1.05f);
        dialogueSFXSource.PlayOneShot(clip, Mathf.Clamp01(volume));
    }

    public void StopDialogueSFX()
    {
        if (dialogueSFXSource != null)
            dialogueSFXSource.Stop();
    }

    public void PlaySFX(AudioClip clip)
    {
        if (clip == null || sfxSource == null)
            return;

        sfxSource.pitch = Random.Range(0.95f, 1.05f);
        sfxSource.PlayOneShot(clip);
    }

    public void PlayMusic(AudioClip clip)
    {
        if (clip == null || musicSource == null)
            return;

        if (musicSource.clip == clip && musicSource.isPlaying)
            return;

        musicSource.Stop();
        musicSource.clip = clip;
        musicSource.time = 0f;
        musicSource.loop = true;
        musicSource.pitch = 1f;
        musicSource.Play();
    }

    public void StopMusic()
    {
        if (musicSource == null)
            return;

        musicSource.Stop();
        musicSource.clip = null;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
