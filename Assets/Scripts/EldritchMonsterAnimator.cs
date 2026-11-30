using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class EldritchMonsterAnimator : MonoBehaviour
{
    public enum Motion { Idle, Walk, Attack, Death, Spawn }

    [SerializeField] private Transform movementRoot;
    [SerializeField] private bool detectMovement = true;
    [SerializeField] private bool spawnOnStart = true;
    [SerializeField] private bool showcase;
    [SerializeField] private Motion showcaseMotion;
    [SerializeField, Min(0.01f)] private float movementThreshold = 0.05f;
    [SerializeField, HideInInspector] private float tendrilPose0, tendrilPose1, tendrilPose2, tendrilPose3, tendrilPose4;
    [SerializeField, HideInInspector] private float tendrilPose5, tendrilPose6, tendrilPose7, tendrilPose8, tendrilPose9;
    private readonly float[] tendrilPoses = new float[10];

    private Animator animator;
    private Health health;
    private Vector3 lastPosition;
    private Motion current;
    private float elapsed;
    private bool initialized;
    private EldritchTendrilDeformation tendrilDeformation;
    private Camera viewCamera;

    public Motion CurrentMotion => current;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        viewCamera = Camera.main;
        if (movementRoot == null) movementRoot = transform.parent != null ? transform.parent : transform;
        health = GetComponentInParent<Health>();
        lastPosition = movementRoot.position;
        if (animator.runtimeAnimatorController == null)
        {
            Debug.LogError("Assign the Eldritch Monster animation controller.", this);
            enabled = false;
        }
        if (!TryGetComponent(out SkinnedMeshRenderer renderer) || renderer.sharedMesh == null || renderer.bones.Length == 0)
        {
            Debug.LogError("Eldritch Monster needs a rigged SkinnedMeshRenderer.", this);
            enabled = false;
        }
    }

    private void Start()
    {
        Play(showcase ? showcaseMotion : spawnOnStart ? Motion.Spawn : Motion.Idle);
    }

    private void LateUpdate() { ApplyTendrilPose(); }

    public void ApplyTendrilPose(Camera previewCamera = null)
    {
        if (tendrilDeformation == null)
        {
            if (!TryGetComponent(out SkinnedMeshRenderer renderer) || renderer.sharedMesh == null) return;
            tendrilDeformation = new EldritchTendrilDeformation(renderer);
        }
        tendrilPoses[0] = tendrilPose0; tendrilPoses[1] = tendrilPose1; tendrilPoses[2] = tendrilPose2;
        tendrilPoses[3] = tendrilPose3; tendrilPoses[4] = tendrilPose4; tendrilPoses[5] = tendrilPose5;
        tendrilPoses[6] = tendrilPose6; tendrilPoses[7] = tendrilPose7; tendrilPoses[8] = tendrilPose8; tendrilPoses[9] = tendrilPose9;
        tendrilDeformation.Apply(tendrilPoses, previewCamera != null ? previewCamera : viewCamera);
    }

    public void ReleaseTendrilMesh()
    {
        tendrilDeformation?.Dispose();
        tendrilDeformation = null;
    }

    private void OnDestroy() { ReleaseTendrilMesh(); }

    private void Update()
    {
        elapsed += Time.deltaTime;
        Vector3 displacement = movementRoot.position - lastPosition;
        lastPosition = movementRoot.position;
        if (showcase)
        {
            if (current != Motion.Idle && current != Motion.Walk && elapsed > Duration(current) + 0.8f)
                Play(showcaseMotion, true);
            return;
        }
        if (health != null && health.GetHealth() <= 0) { Die(); return; }
        if (current == Motion.Death) return;
        if (current == Motion.Attack || current == Motion.Spawn)
        {
            if (elapsed < Duration(current)) return;
            Play(Motion.Idle);
        }
        if (detectMovement && Time.deltaTime > 0f)
            Play(displacement.magnitude / Time.deltaTime > movementThreshold ? Motion.Walk : Motion.Idle);
    }

    public void Play(Motion motion, bool restart = false)
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (animator.runtimeAnimatorController == null || (!restart && initialized && current == motion)) return;
        current = motion;
        elapsed = 0f;
        if (!initialized || restart) animator.Play(motion.ToString(), 0, 0f);
        else animator.CrossFadeInFixedTime(motion.ToString(), motion == Motion.Death ? 0.12f : 0.18f, 0, 0f);
        initialized = true;
    }

    [ContextMenu("Animations/Attack")]
    public void Attack() { if (current != Motion.Death) Play(Motion.Attack, true); }
    [ContextMenu("Animations/Death")]
    public void Die() { Play(Motion.Death); }
    [ContextMenu("Animations/Spawn")]
    public void Spawn() { Play(Motion.Spawn, true); }
    public void Walk() { if (current != Motion.Death) Play(Motion.Walk); }
    public void Idle() { if (current != Motion.Death) Play(Motion.Idle); }

    public static float Duration(Motion motion)
    {
        switch (motion)
        {
            case Motion.Idle: return 3.75f;
            case Motion.Walk: return 3.3f;
            case Motion.Attack: return 2.1f;
            case Motion.Death: return 4.3f;
            case Motion.Spawn: return 3.3f;
            default: return 1f;
        }
    }
}
