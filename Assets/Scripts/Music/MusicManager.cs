using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
 
/// <summary>
/// Persistent audio singleton managing crossfaded background music, one-shot and throttled sound effects,
/// <see cref="PlayerPrefs"/> volume persistence, and automatic binding to main-menu volume sliders.
/// </summary>
public class MusicManager : MonoBehaviour
{
    public static MusicManager Instance;
 
    private const string MusicVolumeKey = "MusicVolume";
    private const string SoundVolumeKey = "SoundVolume";

    [SerializeField]
    private MusicLibrary musicLibrary;
    [SerializeField]
    private AudioSource musicSource;
    [SerializeField]
    private AudioSource soundSource;

    [Header("UI Slidery pre hlasitosť (voliteľné - nájdu sa aj automaticky)")]
    [SerializeField]
    private Slider musicSlider;
    [SerializeField]
    private Slider soundSlider;

    // Underlying music AudioSource exposed so PauseMenu can temporarily duck music volume while paused.
    public AudioSource MusicSource => musicSource;

    private float musicVolume = 1f;
    private float soundVolume = 1f;
    private Coroutine crossfadeCoroutine;
    private AudioClip currentTrack; // Currently playing (or actively crossfading-in) music clip.
 
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        musicVolume = PlayerPrefs.GetFloat(MusicVolumeKey, 1f);
        soundVolume = PlayerPrefs.GetFloat(SoundVolumeKey, 1f);

        if (musicSource != null)
        {
            musicSource.volume = musicVolume;
        }

        // Create a dedicated sound-effects AudioSource automatically if none was assigned in the Inspector.
        if (soundSource == null)
        {
            soundSource = gameObject.AddComponent<AudioSource>();
            soundSource.playOnAwake = false;
            soundSource.loop = false;
        }

        ApplySoundVolume();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        BindVolumeSliders();
        ApplySoundVolume();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        BindVolumeSliders();
        ApplySoundVolume();
    }

    private void BindVolumeSliders()
    {
        Slider[] allSliders = FindObjectsByType<Slider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Slider slider in allSliders)
        {
            if (slider == null) continue;

            if (slider.gameObject.name == "MusicSlider")
            {
                musicSlider = slider;
            }
            else if (slider.gameObject.name == "SoundSlider")
            {
                soundSlider = slider;
            }
        }

        if (musicSlider != null)
        {
            musicSlider.SetValueWithoutNotify(musicVolume);
            musicSlider.onValueChanged.RemoveListener(SetMusicVolume);
            musicSlider.onValueChanged.AddListener(SetMusicVolume);
        }

        if (soundSlider != null)
        {
            soundSlider.SetValueWithoutNotify(soundVolume);
            soundSlider.onValueChanged.RemoveListener(SetSoundVolume);
            soundSlider.onValueChanged.AddListener(SetSoundVolume);
        }
    }

    public void SetMusicVolume(float volume)
    {
        musicVolume = Mathf.Clamp01(volume);
        if (musicSource != null)
        {
            musicSource.volume = musicVolume;
        }
        PlayerPrefs.SetFloat(MusicVolumeKey, musicVolume);
        PlayerPrefs.Save();
    }

    public void SetSoundVolume(float volume)
    {
        soundVolume = Mathf.Clamp01(volume);
        ApplySoundVolume();
        PlayerPrefs.SetFloat(SoundVolumeKey, soundVolume);
        PlayerPrefs.Save();
    }

    private void ApplySoundVolume()
    {
        if (soundSource != null)
        {
            soundSource.volume = soundVolume;
        }

        AudioSource[] allSources = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AudioSource source in allSources)
        {
            if (source != null && source != musicSource)
            {
                source.volume = soundVolume;
            }
        }
    }
 
    /// <summary>
    /// Plays a one-shot sound effect by name from <see cref="MusicLibrary"/> without interrupting music or other clips.
    /// </summary>
    public void PlaySound(string soundName)
    {
        if (musicLibrary == null || soundSource == null) return;

        AudioClip clip = musicLibrary.GetClipFromName(soundName);
        if (clip == null) return;

        soundSource.PlayOneShot(clip);
    }

    // Tracks the last unscaled timestamp each sound clip was played for PlaySoundThrottled.
    private readonly System.Collections.Generic.Dictionary<string, float> lastSoundTime =
        new System.Collections.Generic.Dictionary<string, float>();

    /// <summary>
    /// Plays <paramref name="soundName"/> only if it has not already played within the last <paramref name="minInterval"/> seconds,
    /// preventing volume spikes when multi-cell attacks break several blocks simultaneously.
    /// </summary>
    public void PlaySoundThrottled(string soundName, float minInterval = 0.08f)
    {
        float now = Time.unscaledTime;
        if (lastSoundTime.TryGetValue(soundName, out float last) && now - last < minInterval) return;

        lastSoundTime[soundName] = now;
        PlaySound(soundName);
    }

    /// <summary>
    /// Plays one of the three impact sound effects (<c>Hit1</c>, <c>Hit2</c>, or <c>Hit3</c>) at random.
    /// </summary>
    public void PlayHitSound()
    {
        PlaySound("Hit" + Random.Range(1, 4));
    }

    /// <summary>
    /// Crossfades background music to <paramref name="trackName"/>, continuing seamlessly if the same clip is already playing.
    /// </summary>
    public void PlayMusic(string trackName, float fadeDuration = 0.5f)
    {
        if (musicLibrary == null || musicSource == null) return;

        AudioClip nextTrack = musicLibrary.GetClipFromName(trackName);
        if (nextTrack == null) return;

        // Do not restart the clip if it is already playing so music flows uninterrupted across scene loads.
        if (nextTrack == currentTrack && musicSource.isPlaying) return;
        currentTrack = nextTrack;

        if (crossfadeCoroutine != null)
        {
            StopCoroutine(crossfadeCoroutine);
        }
        crossfadeCoroutine = StartCoroutine(AnimateMusicCrossfade(nextTrack, fadeDuration));
    }

    /// <summary>
    /// Fades out and stops the active background music track (e.g., on player defeat).
    /// </summary>
    public void StopMusic(float fadeDuration = 0.5f)
    {
        if (musicSource == null) return;

        currentTrack = null;
        if (crossfadeCoroutine != null)
        {
            StopCoroutine(crossfadeCoroutine);
        }
        crossfadeCoroutine = StartCoroutine(AnimateMusicFadeOut(fadeDuration));
    }

    IEnumerator AnimateMusicFadeOut(float fadeDuration)
    {
        float startVolume = musicSource.volume;
        float percent = 0;

        while (percent < 1 && fadeDuration > 0f)
        {
            percent += Time.deltaTime * 1f / fadeDuration;
            musicSource.volume = Mathf.Lerp(startVolume, 0f, percent);
            yield return null;
        }

        musicSource.Stop();
        musicSource.clip = null;
        musicSource.volume = musicVolume;
        crossfadeCoroutine = null;
    }
 
    IEnumerator AnimateMusicCrossfade(AudioClip nextTrack, float fadeDuration = 0.5f)
    {
        float startVolume = musicSource.volume;
        float percent = 0;

        if (musicSource.isPlaying && musicSource.clip != null && fadeDuration > 0f)
        {
            while (percent < 1)
            {
                percent += Time.deltaTime * 1f / fadeDuration;
                musicSource.volume = Mathf.Lerp(startVolume, 0f, percent);
                yield return null;
            }
        }
 
        musicSource.clip = nextTrack;
        musicSource.Play();
 
        percent = 0;
        if (fadeDuration > 0f)
        {
            while (percent < 1)
            {
                percent += Time.deltaTime * 1f / fadeDuration;
                musicSource.volume = Mathf.Lerp(0f, musicVolume, percent);
                yield return null;
            }
        }

        musicSource.volume = musicVolume;
        crossfadeCoroutine = null;
    }
}
