using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BossFightMusicController : MonoBehaviour
{
    [SerializeField] private AudioClip music;
    [SerializeField, Range(0f,1f)] private float volume = .65f;
    [SerializeField, Min(0f)] private float fadeInTime = .75f;
    [SerializeField] private bool loop = true;
    private AudioSource source;
    private float elapsed;
    public bool StartRequested { get; private set; }
    public bool CutsceneFinished { get; private set; }

    private void Awake() { Initialize(); }
    private void Initialize()
    {
        if (source != null) return;
        source = GetComponent<AudioSource>();
        source.playOnAwake = false; source.spatialBlend = 0f;
        source.loop = loop; source.clip = music; source.volume = 0f;
    }

    // Connect the future cutscene's completion UnityEvent / Timeline Signal here.
    public void OnCutsceneFinished()
    {
        PlayBossMusic();
        if (CutsceneFinished) return;
        CutsceneFinished=true;
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var sound in root.GetComponentsInChildren<SphereBossSoundController>(true)) sound.OnCutsceneFinished();
    }

    [ContextMenu("Play boss music (Play Mode)")]
    public void PlayBossMusic()
    {
        Initialize();
        if (StartRequested) return;
        if (music == null) { Debug.LogError("Assign the boss fight music clip.",this); return; }
        StartRequested = true; elapsed = 0f;
        source.volume = fadeInTime <= 0f ? volume : 0f;
        if (Application.isPlaying) source.Play();
    }

    private void Update()
    {
        if (!StartRequested || fadeInTime <= 0f) return;
        elapsed += Time.unscaledDeltaTime;
        source.volume = volume * Mathf.Clamp01(elapsed / fadeInTime);
    }

    [ContextMenu("Stop boss music")]
    public void StopBossMusic()
    {
        StartRequested = false;
        if (source == null) return;
        source.Stop(); source.volume = 0f;
    }
    private void OnDisable() { StopBossMusic(); }
}
