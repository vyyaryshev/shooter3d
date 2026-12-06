using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class SurfaceClingingTentacles : MonoBehaviour
{
    private enum Phase { Seeking, Extending, Holding, Retracting }
    private sealed class Arm
    {
        public Vector3 direction, localPoint, localNormal, lastPoint, normal, tip, tipVelocity, returnRoot;
        public Vector3[] worldPath, returnPath;
        public Collider surface;
        public Phase phase;
        public float wait, hold, occlusionTimer, returnTime, returnDuration, returnProgress;
    }

    private struct RootPose
    {
        public float time;
        public Vector3 position, scale;
        public Quaternion rotation;
    }

    [SerializeField] private Transform emissionRoot;
    [SerializeField] private Transform[] adhesionPads = new Transform[0];
    [SerializeField, Range(4, 48)] private int tentacleCount = 30;
    [SerializeField, Range(10, 40)] private int segments = 24;
    [SerializeField, Range(6, 12)] private int sides = 8;
    [SerializeField, Min(0.1f)] private float rootRadius = 0.9f;
    [SerializeField, Min(0.5f)] private float reach = 8f;
    [SerializeField, Min(0.2f)] private float idleLength = 1.25f;
    [SerializeField, Range(1f, 2f)] private float lengthMultiplier = 1.35f;
    [SerializeField, Range(0f, 1.5f)] private float trailMemory = 0.85f;
    [SerializeField, Min(0.01f)] private float thickness = 0.095f;
    [SerializeField, Min(0.01f)] private float tipThickness = 0.025f;
    [SerializeField, Min(0.1f)] private float extendSpeed = 7f;
    [SerializeField, Min(0.1f)] private float retractSpeed = 6f;
    [SerializeField, Min(0.1f)] private float searchInterval = 0.35f;
    [SerializeField] private LayerMask surfaceMask = ~0;

    private Arm[] arms;
    private OrganicTubeMesh tubes;
    private MeshFilter filter;
    private Mesh sourceMesh;
    private Vector3[] centers;
    private readonly RaycastHit[] hits = new RaycastHit[20];
    private bool retracting;
    private float elapsed;
    private float motionSpeed;
    private Transform owner;
    private readonly RootPose[] history = new RootPose[64];
    private int historyHead, historyCount;
    // A larger body should not leave its upper roots unable to reach the ground beside it.
    private float Reach => reach * lengthMultiplier + rootRadius * 2f * Mathf.Max(0f, Mathf.Abs(emissionRoot.lossyScale.x) - 1f);
    private float ExtendRate => Mathf.Max(extendSpeed, motionSpeed * 1.3f);
    private float RetractRate => Mathf.Max(retractSpeed, motionSpeed * 1.6f);
    public int AttachedCount { get; private set; }

    public void SetMotionSpeed(float worldSpeed) { motionSpeed = Mathf.Max(0f, worldSpeed); }

    private void Awake() { Initialize(); }
    private void Initialize()
    {
        if (tubes != null) return;
        if (emissionRoot == null) emissionRoot = transform.parent != null ? transform.parent : transform;
        var patrol = GetComponentInParent<SphereBossPatrol>();
        owner = patrol != null ? patrol.transform : emissionRoot;
        filter = GetComponent<MeshFilter>(); sourceMesh = filter.sharedMesh;
        tubes = new OrganicTubeMesh(tentacleCount, segments, sides, "Surface-attached black tendrils");
        filter.sharedMesh = tubes.Mesh;
        centers = new Vector3[segments + 1]; arms = new Arm[tentacleCount];
        for (int i = 0; i < arms.Length; i++)
        {
            float y = 0.85f * (1f - 2f * (i + 0.5f) / arms.Length);
            float angle = i * 2.39996323f, ring = Mathf.Sqrt(1f - y * y);
            var direction = new Vector3(Mathf.Cos(angle) * ring, y, Mathf.Sin(angle) * ring);
            if (direction.z > 0.3f) direction.z = -direction.z * 0.5f;
            arms[i] = new Arm { direction = direction.normalized, wait = i * 0.065f, phase = Phase.Seeking,
                worldPath = new Vector3[segments + 1], returnPath = new Vector3[segments + 1] };
            arms[i].tip = Root(arms[i]);
            for (int ringIndex = 0; ringIndex <= segments; ringIndex++) arms[i].worldPath[ringIndex] = arms[i].tip;
        }
        historyCount = 0; RecordPose();
    }

    private void LateUpdate() { Step(Time.deltaTime); }
    private void Step(float deltaTime)
    {
        Initialize(); elapsed += deltaTime; AttachedCount = 0;
        RecordPose();
        for (int i = 0; i < arms.Length; i++)
        {
            Arm arm = arms[i]; Vector3 root = Root(arm);
            bool finishedReturn = false;
            Vector3 outward = emissionRoot.TransformDirection(arm.direction);
            float scale = emissionRoot.lossyScale.x;
            Vector3 freeTip = root + outward * idleLength * lengthMultiplier * Mathf.Abs(scale)
                + new Vector3(Mathf.Sin(elapsed * 1.1f + i), Mathf.Cos(elapsed * 0.9f + i * 1.7f), Mathf.Sin(elapsed * 0.7f + i * 2.3f)) * (0.14f*Mathf.Abs(scale));
            if (arm.phase == Phase.Seeking && Vector3.Distance(root, arm.tip) > Mathf.Max(Reach * 2f, idleLength * lengthMultiplier * Mathf.Abs(scale) * 2f))
            { arm.tip = root; arm.tipVelocity = Vector3.zero; }
            arm.wait -= deltaTime;
            if (arm.phase == Phase.Seeking && !retracting && arm.wait <= 0f)
            {
                arm.wait = searchInterval;
                if (FindSurface(i, root, arm)) arm.phase = Phase.Extending;
            }
            if (arm.phase == Phase.Extending || arm.phase == Phase.Holding)
            {
                if (arm.surface == null || !arm.surface.enabled || !arm.surface.gameObject.activeInHierarchy)
                    BeginReturn(arm, root);
                else
                {
                    arm.normal = arm.surface.transform.TransformDirection(arm.localNormal).normalized;
                    arm.lastPoint = arm.surface.transform.TransformPoint(arm.localPoint) + arm.normal * 0.018f;
                    float distance = Vector3.Distance(root, arm.lastPoint);
                    arm.occlusionTimer -= deltaTime;
                    bool blocked = false;
                    if (arm.occlusionTimer <= 0f)
                    {
                        arm.occlusionTimer = 0.2f;
                        blocked = RaySurface(root, arm.lastPoint - root, distance + 0.04f, out RaycastHit first)
                            && first.distance < distance - 0.08f;
                    }
                    if (distance > Reach || blocked || retracting) BeginReturn(arm, root);
                    else if (arm.phase == Phase.Extending)
                    {
                        if (deltaTime > 0f) arm.tip = Vector3.SmoothDamp(arm.tip, arm.lastPoint, ref arm.tipVelocity, 0.13f, ExtendRate, deltaTime);
                        if (Vector3.Distance(arm.tip, arm.lastPoint) < 0.025f)
                        {
                            arm.phase = Phase.Holding; arm.tip = arm.lastPoint; arm.tipVelocity = Vector3.zero;
                            arm.hold = 1.8f + Mathf.Repeat(i * 0.618034f, 1f) * 2.5f;
                            // Long arms should spend time gripping, rather than mostly travelling out and back.
                            float travelTime = distance / ExtendRate + distance * 1.5f / RetractRate;
                            arm.hold = Mathf.Max(arm.hold, 1f + travelTime * 1.5f) + Mathf.Repeat(i * 0.381966f, 1f) * 1.5f;
                        }
                    }
                    else
                    {
                        arm.tip = arm.lastPoint; AttachedCount++; arm.hold -= deltaTime;
                        if (arm.hold <= 0f) BeginReturn(arm, root);
                    }
                }
            }
            if (arm.phase == Phase.Retracting)
            {
                arm.returnTime += deltaTime;
                arm.returnProgress = 1f - Mathf.SmoothStep(0f, 1f, arm.returnTime / arm.returnDuration);
                arm.tip = ReturnPoint(arm, root, arm.returnProgress);
                if (arm.returnProgress <= 0f)
                { arm.phase = Phase.Seeking; arm.surface = null; arm.wait = 0.3f + i * 0.011f; arm.tipVelocity = Vector3.zero; finishedReturn = true; }
            }
            if (arm.phase == Phase.Seeking && !finishedReturn)
            {
                if (deltaTime > 0f) arm.tip = Vector3.SmoothDamp(arm.tip, retracting ? root : freeTip, ref arm.tipVelocity, 0.2f, ExtendRate, deltaTime);
                arm.normal = outward;
            }
            RenderArm(i, root, arm);
        }
        tubes.Commit();
    }

    private Vector3 Root(Arm arm) => emissionRoot.TransformPoint(arm.direction * rootRadius);

    private void RecordPose()
    {
        var pose = new RootPose { time = elapsed, position = emissionRoot.position,
            rotation = emissionRoot.rotation, scale = emissionRoot.lossyScale };
        if (historyCount > 0 && elapsed - history[historyHead].time < 0.025f) return;
        historyHead = (historyHead + 1) % history.Length;
        history[historyHead] = pose; historyCount = Mathf.Min(historyCount + 1, history.Length);
    }

    private Vector3 PastRoot(Arm arm, float delay)
    {
        float time = elapsed - delay;
        RootPose newer = new RootPose { time = elapsed, position = emissionRoot.position,
            rotation = emissionRoot.rotation, scale = emissionRoot.lossyScale };
        for (int i = 0; i < historyCount; i++)
        {
            RootPose older = history[(historyHead - i + history.Length) % history.Length];
            if (older.time <= time)
            {
                float t = Mathf.InverseLerp(older.time, newer.time, time);
                return Vector3.Lerp(older.position, newer.position, t) + Quaternion.Slerp(older.rotation, newer.rotation, t)
                    * Vector3.Scale(arm.direction * rootRadius, Vector3.Lerp(older.scale, newer.scale, t));
            }
            newer = older;
        }
        return newer.position + newer.rotation * Vector3.Scale(arm.direction * rootRadius, newer.scale);
    }

    private void BeginReturn(Arm arm, Vector3 root)
    {
        if (arm.phase == Phase.Retracting) return;
        arm.phase = Phase.Retracting; arm.returnRoot = root; arm.returnTime = 0f; arm.returnProgress = 1f;
        System.Array.Copy(arm.worldPath, arm.returnPath, arm.worldPath.Length);
        arm.returnPath[0] = root;
        // Include the latest moving-surface position without jumping the end of the curve.
        arm.returnPath[segments] = arm.tip;
        float length = 0f;
        for (int i = 1; i <= segments; i++) length += Vector3.Distance(arm.returnPath[i - 1], arm.returnPath[i]);
        arm.returnDuration = Mathf.Max(0.3f, length * 1.5f / RetractRate);
    }

    private Vector3 ReturnPoint(Arm arm, Vector3 root, float t)
    {
        float ring = Mathf.Clamp01(t) * segments; int first = Mathf.Min(segments - 1, Mathf.FloorToInt(ring));
        return Vector3.Lerp(arm.returnPath[first], arm.returnPath[first + 1], ring - first)
            + (root - arm.returnRoot) * (1f - t);
    }

    private bool FindSurface(int index, Vector3 root, Arm arm)
    {
        float angle = index * 2.39996323f;
        Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        int preferredKind = index % 3;
        // Keep a mix in enclosed spaces, but let every arm use the terrain in open areas.
        for (int pass = 0; pass < 3; pass++)
        {
            int kind = preferredKind;
            if (pass == 1) kind = preferredKind == 0 ? 1 : 0;
            if (pass == 2) kind = preferredKind == 2 ? 1 : 2;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector3 direction = kind == 0 ? Vector3.down + side * (attempt * 0.25f)
                    : kind == 2 ? Vector3.up + side * attempt * 0.25f
                    : Quaternion.AngleAxis(attempt * 90f, Vector3.up) * side + Vector3.up * 0.45f;
                if (!RaySurface(root, direction, Reach, out RaycastHit hit) || hit.distance < 0.25f) continue;
                if (kind == 0 && hit.normal.y < 0.5f || kind == 2 && hit.normal.y > -0.5f || kind == 1 && Mathf.Abs(hit.normal.y) > 0.5f) continue;
                arm.surface = hit.collider;
                arm.localPoint = hit.collider.transform.InverseTransformPoint(hit.point);
                arm.localNormal = hit.collider.transform.InverseTransformDirection(hit.normal).normalized;
                arm.normal = hit.normal; arm.lastPoint = hit.point + hit.normal * 0.018f;
                return true;
            }
        }
        return false;
    }

    private bool RaySurface(Vector3 origin, Vector3 direction, float distance, out RaycastHit nearest)
    {
        nearest = default;
        if (direction.sqrMagnitude < 0.000001f) return false;
        int count = Physics.RaycastNonAlloc(origin, direction.normalized, hits, distance, surfaceMask, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            Collider surface = hits[i].collider;
            if (surface.transform.IsChildOf(owner) || (surface.attachedRigidbody != null && !surface.attachedRigidbody.isKinematic)
                || surface.GetComponentInParent<Health>() != null || hits[i].distance >= best) continue;
            best = hits[i].distance; nearest = hits[i];
        }
        return best < float.PositiveInfinity;
    }

    private void RenderArm(int index, Vector3 root, Arm arm)
    {
        float actualDistance = Vector3.Distance(root, arm.tip);
        float distance = Mathf.Max(0.1f, actualDistance);
        Vector3 control1 = root + emissionRoot.TransformDirection(arm.direction) * Mathf.Min(0.8f, distance * 0.3f);
        Vector3 control2 = arm.tip + arm.normal * Mathf.Min(0.8f, distance * 0.25f);
        Vector3 sideways = Vector3.Cross((arm.tip - root).normalized, Vector3.up);
        if (sideways.sqrMagnitude < 0.01f) sideways = transform.right;
        sideways.Normalize();
        for (int ring = 0; ring <= segments; ring++)
        {
            float t = ring / (float)segments, s = 1f - t;
            Vector3 point = s * s * s * root + 3f * s * s * t * control1 + 3f * s * t * t * control2 + t * t * t * arm.tip;
            float envelope = Mathf.Sin(Mathf.PI * t) * Mathf.Clamp01(actualDistance / 0.3f);
            // Endpoints stay fixed; the middle remembers the body's recent positions and turns.
            point += Vector3.ClampMagnitude(PastRoot(arm, trailMemory * t) - root, Reach * 0.35f) * envelope * 0.75f;
            point += envelope * 0.045f * (sideways * Mathf.Sin(elapsed * (0.9f + index * 0.037f) + index * 2.4f)
                + arm.normal * Mathf.Sin(elapsed * 1.17f + index * 1.3f));
            if (arm.phase == Phase.Retracting) point = ReturnPoint(arm, root, t * arm.returnProgress);
            arm.worldPath[ring] = point;
            centers[ring] = transform.InverseTransformPoint(point);
        }
        tubes.SetTube(index, centers, thickness, tipThickness, Mathf.Clamp01(actualDistance / 0.25f));
        if (index < adhesionPads.Length && adhesionPads[index] != null)
        {
            Transform pad = adhesionPads[index];
            bool stuck = arm.phase == Phase.Holding;
            if (pad.gameObject.activeSelf != stuck) pad.gameObject.SetActive(stuck);
            if (stuck)
            {
                pad.SetPositionAndRotation(arm.lastPoint, Quaternion.FromToRotation(Vector3.up, arm.normal));
                pad.localScale = new Vector3(0.18f, 0.025f, 0.16f);
            }
        }
    }

    public void RetractAll()
    {
        retracting = true;
        if (arms == null) return;
        foreach (Arm arm in arms) BeginReturn(arm, Root(arm));
    }

    // Bake a visible rest pose for the prefab/scene, without running the game.
    public Mesh BakePreview(bool attachToNearbySurfaces = true)
    {
        Initialize();
        for (int i = 0; i < arms.Length; i++)
        {
            arms[i].tip = Root(arms[i]) + emissionRoot.TransformDirection(arms[i].direction) * idleLength * lengthMultiplier * Mathf.Abs(emissionRoot.lossyScale.x);
            if (attachToNearbySurfaces && FindSurface(i, Root(arms[i]), arms[i])) { arms[i].phase = Phase.Holding; arms[i].tip = arms[i].lastPoint; arms[i].hold = 10f; }
            else arms[i].wait = float.PositiveInfinity;
        }
        Step(0f);
        Mesh mesh = Instantiate(tubes.Mesh); mesh.name = "Sphere boss resting surface tendrils";
        ReleaseMesh(); return mesh;
    }

    private void ReleaseMesh()
    {
        if (tubes == null) return;
        if (filter != null && filter.sharedMesh == tubes.Mesh) filter.sharedMesh = sourceMesh;
        tubes.Dispose(); tubes = null; arms = null;
    }
    private void OnDestroy() { ReleaseMesh(); }
}
