using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(ParticleSystem), typeof(BoxCollider))]
public sealed class SphereBossRearCloud : MonoBehaviour
{
    [SerializeField] private Vector3 halfSizeInBodyRadii = new Vector3(2.6f, 2.6f, 2f);
    [SerializeField, Min(1f)] private float particlesPerSecond = 180f;
    private SphereBossPatrol owner;
    private BoxCollider hazard;
    private ParticleSystem smoke;
    private Material material;
    private readonly Collider[] overlaps = new Collider[64];
    private readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[1000];
    private Vector3 emissionHalfSize;
    private float frontLimit;

    private void OnEnable()
    {
        // Restore runtime references after a script reload while the user's game is running.
        owner = GetComponentInParent<SphereBossPatrol>();
        hazard = GetComponent<BoxCollider>(); smoke = GetComponent<ParticleSystem>();
        var shared = GetComponent<ParticleSystemRenderer>().sharedMaterial;
        if (shared != null && shared.name == "Black rear cloud (runtime)") material = shared;
        if (owner != null) SetGeometry();
    }

    private void SetGeometry()
    {
        float radius = 1f; Vector3 center = Vector3.up * 1.4f;
        if (owner.TryGetComponent<SphereCollider>(out var body)) { radius = body.radius; center = body.center; }
        emissionHalfSize = halfSizeInBodyRadii * radius;
        frontLimit = emissionHalfSize.z + radius * 0.4f;
        transform.localPosition = center + Vector3.back * (radius * 0.5f + emissionHalfSize.z);
        // BoxCollider auto-fits a ParticleSystem's default bounds on creation in Play Mode.
        // Its generated center can be 12.5 local units away from the actual emitter.
        hazard.center = Vector3.zero; hazard.size = emissionHalfSize * 2f;
    }

    public static SphereBossRearCloud Create(SphereBossPatrol boss)
    {
        if (boss == null) throw new System.ArgumentNullException(nameof(boss));
        var cloud = new GameObject("Lethal Black Rear Cloud");
        cloud.transform.SetParent(boss.transform, false);
        var effect = cloud.AddComponent<SphereBossRearCloud>();
        effect.Initialize(boss);
        return effect;
    }

    private void Initialize(SphereBossPatrol boss)
    {
        owner = boss;
        hazard = GetComponent<BoxCollider>(); smoke = GetComponent<ParticleSystem>();
        SetGeometry();
        float radius = boss.TryGetComponent<SphereCollider>(out var body) ? body.radius : 1f;
        hazard.isTrigger = true;

        Shader shader = Resources.Load<Shader>("SphereBoss/BlackCloud");
        if (shader == null)
        {
            Debug.LogError("Missing Resources/SphereBoss/BlackCloud shader.", this);
            hazard.enabled = false; enabled = false; return;
        }
        material = new Material(shader) { name = "Black rear cloud (runtime)", hideFlags = HideFlags.DontSave };
        smoke = GetComponent<ParticleSystem>(); smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = smoke.main;
        main.loop = true; main.duration = 2f; main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.15f);
        main.startSize = new ParticleSystem.MinMaxCurve(radius * 1.2f, radius * 2.2f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new Color(0f, 0f, 0f, 0.88f); main.maxParticles = 1000;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = smoke.emission; emission.enabled = true; emission.rateOverTime = particlesPerSecond;
        var shape = smoke.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = emissionHalfSize * 2f;
        var noise = smoke.noise; noise.enabled = true; noise.strength = radius * 0.25f; noise.frequency = 0.4f; noise.scrollSpeed = 0.3f;
        var color = smoke.colorOverLifetime; color.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.black, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;
        var renderer = smoke.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard; renderer.maxParticleSize = 1f;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        // Fill the cloud before enabling contact damage, rather than leaving an invisible lethal box.
        smoke.Simulate(2f, false, true, true); smoke.Play(false);
        UpdateDangerVolume();
    }

    private void UpdateDangerVolume()
    {
        var bounds = new Bounds(Vector3.zero, emissionHalfSize * 2f);
        int count = smoke.GetParticles(particles);
        for (int i = 0; i < count; i++)
        {
            if (particles[i].GetCurrentColor(smoke).a <= 5) continue;
            Vector3 puff = Vector3.one * (particles[i].GetCurrentSize(smoke) * 0.5f);
            bounds.Encapsulate(particles[i].position - puff);
            bounds.Encapsulate(particles[i].position + puff);
        }
        // Include visible puffs and their drift, but keep the player's approach in front safe.
        Vector3 maximum = bounds.max; maximum.z = Mathf.Min(maximum.z, frontLimit);
        bounds.SetMinMax(bounds.min, maximum);
        hazard.center = bounds.center; hazard.size = bounds.size;
    }

    private void FixedUpdate()
    {
        if (!IsLethal) return;
        UpdateDangerVolume();
        // Query as well as triggers: layer collision rules must not leave a safe hole in the smoke.
        Vector3 size = Vector3.Scale(hazard.size * 0.5f, Abs(transform.lossyScale));
        int count = Physics.OverlapBoxNonAlloc(transform.TransformPoint(hazard.center), size, overlaps,
            transform.rotation, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++) KillPlayer(overlaps[i]);
    }

    private bool IsLethal => owner != null && !owner.IsDead && hazard != null && hazard.enabled && isActiveAndEnabled;
    private void OnTriggerEnter(Collider other) { if (IsLethal) KillPlayer(other); }
    private void OnTriggerStay(Collider other) { if (IsLethal) KillPlayer(other); }

    private void KillPlayer(Collider other)
    {
        if (other == null || other.transform.IsChildOf(owner.transform)) return;
        bool player = false;
        for (Transform part = other.transform; part != null; part = part.parent)
            if (part.CompareTag("Player")) { player = true; break; }
        if (!player) return;
        var health = other.GetComponentInParent<Health>();
        if (health != null)
        {
            if (health.GetHealth() > 0) health.Change(0, false);
            return;
        }
        var legacy = other.GetComponentInParent<PlayerHealth>();
        if (legacy != null && legacy.currentHP > 0) legacy.TakeDamage(legacy.currentHP);
    }

    public void Shutdown()
    {
        if (hazard != null) hazard.enabled = false;
        if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        gameObject.SetActive(false);
    }

    private static Vector3 Abs(Vector3 value) => new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
    private void OnDestroy()
    {
        if (material == null) return;
        if (Application.isPlaying) Destroy(material); else DestroyImmediate(material);
    }
}
