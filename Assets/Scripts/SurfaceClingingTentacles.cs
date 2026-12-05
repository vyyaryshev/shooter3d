using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class SurfaceClingingTentacles : MonoBehaviour
{
    private enum Phase { Seeking, Extending, Holding, Retracting }
    private sealed class Arm
    {
        public Vector3 direction, localPoint, localNormal, lastPoint, normal, tip;
        public Collider surface;
        public Phase phase;
        public float wait, hold, occlusionTimer;
    }

    [SerializeField] private Transform emissionRoot;
    [SerializeField] private Transform[] adhesionPads = new Transform[0];
    [SerializeField, Range(4, 48)] private int tentacleCount = 30;
    [SerializeField, Range(10, 40)] private int segments = 24;
    [SerializeField, Range(6, 12)] private int sides = 8;
    [SerializeField, Min(0.1f)] private float rootRadius = 0.9f;
    [SerializeField, Min(0.5f)] private float reach = 8f;
    [SerializeField, Min(0.2f)] private float idleLength = 1.25f;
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
    private Transform owner;
    public int AttachedCount { get; private set; }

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
            arms[i] = new Arm { direction = direction.normalized, wait = i * 0.065f, phase = Phase.Seeking };
            arms[i].tip = Root(arms[i]);
        }
    }

    private void LateUpdate() { Step(Time.deltaTime); }
    private void Step(float deltaTime)
    {
        Initialize(); elapsed += deltaTime; AttachedCount = 0;
        for (int i = 0; i < arms.Length; i++)
        {
            Arm arm = arms[i]; Vector3 root = Root(arm);
            Vector3 outward = emissionRoot.TransformDirection(arm.direction);
            float scale = emissionRoot.lossyScale.x;
            Vector3 freeTip = root + outward * idleLength * Mathf.Abs(scale)
                + new Vector3(Mathf.Sin(elapsed * 1.1f + i), Mathf.Cos(elapsed * 0.9f + i * 1.7f), Mathf.Sin(elapsed * 0.7f + i * 2.3f)) * (0.14f*Mathf.Abs(scale));
            if (arm.phase == Phase.Seeking && Vector3.Distance(root, arm.tip) > reach * 2f) arm.tip = root;
            arm.wait -= deltaTime;
            if (arm.phase == Phase.Seeking && !retracting && arm.wait <= 0f)
            {
                arm.wait = searchInterval;
                if (FindSurface(i, root, arm)) arm.phase = Phase.Extending;
            }
            if (arm.phase == Phase.Extending || arm.phase == Phase.Holding)
            {
                if (arm.surface == null || !arm.surface.enabled || !arm.surface.gameObject.activeInHierarchy)
                    arm.phase = Phase.Retracting;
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
                    if (distance > reach || blocked || retracting) arm.phase = Phase.Retracting;
                    else if (arm.phase == Phase.Extending)
                    {
                        arm.tip = Vector3.MoveTowards(arm.tip, arm.lastPoint, extendSpeed * deltaTime);
                        if (Vector3.Distance(arm.tip, arm.lastPoint) < 0.025f)
                        {
                            arm.phase = Phase.Holding; arm.tip = arm.lastPoint;
                            arm.hold = 1.8f + Mathf.Repeat(i * 0.618034f, 1f) * 2.5f;
                        }
                    }
                    else
                    {
                        arm.tip = arm.lastPoint; AttachedCount++; arm.hold -= deltaTime;
                        if (arm.hold <= 0f) arm.phase = Phase.Retracting;
                    }
                }
            }
            if (arm.phase == Phase.Retracting)
            {
                Vector3 home = retracting ? root : freeTip;
                arm.tip = Vector3.MoveTowards(arm.tip, home, retractSpeed * deltaTime);
                if (Vector3.Distance(arm.tip, home) < 0.025f) { arm.phase = Phase.Seeking; arm.surface = null; arm.wait = 0.12f + i * 0.011f; }
            }
            if (arm.phase == Phase.Seeking)
            {
                arm.tip = Vector3.MoveTowards(arm.tip, retracting ? root : freeTip, extendSpeed * deltaTime);
                arm.normal = outward;
            }
            RenderArm(i, root, arm);
        }
        tubes.Commit();
    }

    private Vector3 Root(Arm arm) => emissionRoot.TransformPoint(arm.direction * rootRadius);

    private bool FindSurface(int index, Vector3 root, Arm arm)
    {
        float angle = index * 2.39996323f;
        Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        int kind = index % 3; // Floor, wall, ceiling: do not let the nearest floor win every search.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Vector3 direction = kind == 0 ? Vector3.down + side * (0.2f + attempt * 0.25f)
                : kind == 2 ? Vector3.up + side * attempt * 0.25f
                : Quaternion.AngleAxis(attempt * 90f, Vector3.up) * side + Vector3.up * 0.45f;
            if (!RaySurface(root, direction, reach, out RaycastHit hit) || hit.distance < 0.25f) continue;
            if (kind == 0 && hit.normal.y < 0.5f || kind == 2 && hit.normal.y > -0.5f || kind == 1 && Mathf.Abs(hit.normal.y) > 0.5f) continue;
            arm.surface = hit.collider;
            arm.localPoint = hit.collider.transform.InverseTransformPoint(hit.point);
            arm.localNormal = hit.collider.transform.InverseTransformDirection(hit.normal).normalized;
            arm.normal = hit.normal; arm.lastPoint = hit.point + hit.normal * 0.018f;
            return true;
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
            point += envelope * 0.045f * (sideways * Mathf.Sin(elapsed * (0.9f + index * 0.037f) + index * 2.4f)
                + arm.normal * Mathf.Sin(elapsed * 1.17f + index * 1.3f));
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
        foreach (Arm arm in arms) arm.phase = Phase.Retracting;
    }

    // Bake a visible rest pose for the prefab/scene, without running the game.
    public Mesh BakePreview(bool attachToNearbySurfaces = true)
    {
        Initialize();
        for (int i = 0; i < arms.Length; i++)
        {
            arms[i].tip = Root(arms[i]) + emissionRoot.TransformDirection(arms[i].direction) * idleLength;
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
