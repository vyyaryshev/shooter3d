using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(SphereBossPatrol))]
public sealed class SphereBossSoundController : MonoBehaviour
{
    [SerializeField] private SphereBossSoundProfile profile;
    [SerializeField, Min(.01f)] private float movingSpeedThreshold = .1f;
    [SerializeField, Min(.02f)] private float movementFadeTime = .15f;
    [SerializeField, Min(.05f)] private float damageInterval = .3f;
    [Header("Random roars after the intro")]
    [SerializeField, Min(0f)] private float minimumRoarInterval = 0f;
    [SerializeField, Min(0f)] private float maximumRoarInterval = 30f;
    private SphereBossPatrol boss;
    private SphereBossGrabAttack grab;
    private AudioSource movementSource, actionSource;
    private Vector3 previousPosition;
    private float movementHold, damageRemaining;
    private bool dead, connected;
    private bool randomRoarsStarted;
    private float roarDelayRemaining, roarPlaybackRemaining;

    private void Awake()
    {
        boss = GetComponent<SphereBossPatrol>();
        if (TryGetComponent<SphereBossSkirmisher>(out _)) { enabled = false; return; }
        if (profile == null) profile = Resources.Load<SphereBossSoundProfile>("SphereBossSounds/DefaultProfile");
        if (profile == null) { Debug.LogWarning("Assign a boss sound profile or build Resources/SphereBossSounds/DefaultProfile.",this); enabled=false; return; }
        movementSource = CreateSource("Boss movement audio",true);
        actionSource = CreateSource("Boss action audio",false);
        movementSource.clip = profile.Movement.clip; movementSource.pitch = profile.MovementPitch;
        movementSource.volume = 0f; actionSource.volume = 1f;
        previousPosition = transform.position;
    }
    private AudioSource CreateSource(string name,bool loop)
    {
        var root = new GameObject(name); root.transform.SetParent(transform,false);
        if (TryGetComponent<SphereCollider>(out var shape)) root.transform.localPosition = shape.center;
        var source = root.AddComponent<AudioSource>();
        source.playOnAwake=false; source.loop=loop; source.spatialBlend=1f; source.dopplerLevel=0f;
        source.minDistance=profile.NearDistance; source.maxDistance=profile.FarDistance;
        source.rolloffMode=AudioRolloffMode.Logarithmic;
        return source;
    }
    private void OnEnable() { ConnectGrab(); previousPosition=transform.position; }
    private void Start()
    {
        ConnectGrab();
        // A boss enabled after the intro still receives the scene's completion state.
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var music in root.GetComponentsInChildren<BossFightMusicController>(true))
                if (music.CutsceneFinished) { OnCutsceneFinished(); return; }
    }
    private void ConnectGrab()
    {
        if (connected || !enabled || profile == null) return;
        if (!TryGetComponent(out grab)) return;
        grab.GrabStarted += PlayGrab; grab.PullStarted += PlayPull; connected=true;
    }
    private void Update() { Tick(Time.deltaTime); }
    private void Tick(float deltaTime)
    {
        if (profile == null || movementSource == null || actionSource == null) return;
        damageRemaining = Mathf.Max(0f,damageRemaining-deltaTime);
        if (boss.IsDead) { PlayDeath(); return; }
        if (dead) return;
        TickRandomRoars(deltaTime);
        float speed=Vector3.Distance(transform.position,previousPosition)/Mathf.Max(.0001f,deltaTime);
        previousPosition=transform.position;
        if (speed>=movingSpeedThreshold) movementHold=.2f; else movementHold=Mathf.Max(0f,movementHold-deltaTime);
        float target=movementHold>0f ? profile.Movement.volume : 0f;
        movementSource.volume=Mathf.MoveTowards(movementSource.volume,target,deltaTime/movementFadeTime);
        if (movementSource.clip == null) return;
        if (movementSource.volume>.001f)
        { if (Application.isPlaying && !movementSource.isPlaying) movementSource.Play(); }
        else if (movementSource.isPlaying) movementSource.Stop();
    }
    public void PlayGrab() { if (!dead && profile != null) PlayCue(profile.Grab); }
    public void PlayPull() { if (!dead && profile != null) PlayCue(profile.Pull); }
    public void OnCutsceneFinished()
    {
        if (dead || randomRoarsStarted) return;
        randomRoarsStarted=true;
        roarDelayRemaining=NextRoarInterval();
    }
    private float NextRoarInterval()
    {
        float minimum=Mathf.Max(0f,Mathf.Min(minimumRoarInterval,maximumRoarInterval));
        float maximum=Mathf.Max(minimum,Mathf.Max(minimumRoarInterval,maximumRoarInterval));
        return Random.Range(minimum,maximum);
    }
    private void TickRandomRoars(float deltaTime)
    {
        if (deltaTime<=0f) return;
        if (roarPlaybackRemaining>0f)
        { roarPlaybackRemaining=Mathf.Max(0f,roarPlaybackRemaining-deltaTime); return; }
        if (!randomRoarsStarted || profile.Roar.clip==null) return;
        roarDelayRemaining-=deltaTime;
        if (roarDelayRemaining>0f) return;
        PlayRoar();
        roarDelayRemaining=NextRoarInterval();
    }
    public void PlayRoar()
    {
        if (dead || profile==null || profile.Roar.clip==null || roarPlaybackRemaining>0f) return;
        roarPlaybackRemaining=profile.Roar.clip.length;
        PlayCue(profile.Roar);
    }
    public void PlayDamage()
    {
        if (dead || profile == null || damageRemaining>0f) return;
        damageRemaining=damageInterval; PlayCue(profile.Damage);
    }
    public void PlayDeath()
    {
        if (dead || profile == null) return;
        dead=true; movementHold=0f; randomRoarsStarted=false;
        roarDelayRemaining=roarPlaybackRemaining=0f;
        if (movementSource != null) { movementSource.Stop(); movementSource.volume=0f; }
        if (actionSource != null) actionSource.Stop();
        PlayCue(profile.Death);
    }
    private void PlayCue(SphereBossSoundProfile.Cue cue)
    {
        if (cue.clip != null && actionSource != null && Application.isPlaying)
            actionSource.PlayOneShot(cue.clip,cue.volume);
    }
    public void HealthChanged(HealthChangedMessage message)
    {
        if (message.health<=0d) PlayDeath(); else if (message.healthChange<0d) PlayDamage();
    }
    private void OnDisable()
    {
        if (connected && grab != null) { grab.GrabStarted-=PlayGrab; grab.PullStarted-=PlayPull; }
        connected=false;
        if (movementSource != null) { movementSource.Stop(); movementSource.volume=0f; }
        if (actionSource != null) actionSource.Stop();
    }
    private void OnDestroy()
    {
        OnDisable();
        DestroySource(movementSource); DestroySource(actionSource);
    }
    private static void DestroySource(AudioSource source)
    {
        if (source == null) return;
        if (Application.isPlaying) Destroy(source.gameObject); else DestroyImmediate(source.gameObject);
    }
}
