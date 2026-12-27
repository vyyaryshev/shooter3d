using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BossFightMusicController : MonoBehaviour
{
    [SerializeField] private AudioClip music;
    [SerializeField, Range(0f,1f)] private float volume = .65f;
    [SerializeField, Min(0f)] private float fadeInTime = .75f;
    [SerializeField] private bool loop = true;
    [SerializeField] private bool playOnSceneStart = true;
    private AudioSource source;
    private float elapsed;
    public bool StartRequested { get; private set; }
    public bool CutsceneFinished { get; private set; }

    private void Awake() { Initialize(); }
    private void Start() { if (playOnSceneStart) PlayBossMusic(); }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InstallSceneMusic()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneLoaded += SceneLoaded;
        EnsureInScene(SceneManager.GetActiveScene());
    }
    private static void SceneLoaded(Scene scene,LoadSceneMode mode) { EnsureInScene(scene); }
    private static void EnsureInScene(Scene scene)
    {
        if (!Application.isPlaying || scene.path != "Assets/Scenes/bossfight 1.unity") return;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<BossFightMusicController>(true) != null) return;
        var prefab = Resources.Load<GameObject>("BossFightMusic/BossFightMusicController");
        if (prefab == null) { Debug.LogWarning("Missing boss fight music controller prefab."); return; }
        var instance = Instantiate(prefab); instance.name = "Boss Fight Music";
        SceneManager.MoveGameObjectToScene(instance,scene);
    }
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
        if (Application.isPlaying) { source.time = 0f; source.Play(); }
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
