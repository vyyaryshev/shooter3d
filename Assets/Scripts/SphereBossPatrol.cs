using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
[RequireComponent(typeof(Rigidbody))]
public sealed class SphereBossPatrol : MonoBehaviour
{
    public enum MovementMode { SpatialWaypoints, NavMesh }
    [SerializeField] private MovementMode movementMode = MovementMode.SpatialWaypoints;
    [SerializeField] private Transform[] patrolPoints = new Transform[0];
    [SerializeField] private bool loop = true;
    [SerializeField, Min(0.1f)] private float speed = 1.7f;
    [SerializeField, Min(0.05f)] private float arrivalDistance = 0.45f;
    [SerializeField, Min(0f)] private float waitAtPoint = 0.5f;
    [SerializeField, Min(0.2f)] private float sampleRadius = 3f;
    [SerializeField, Min(0.1f)] private float retryInterval = 1f;

    private NavMeshAgent agent;
    private Rigidbody body;
    private SphereCollider bodyShape;
    private readonly RaycastHit[] obstacles = new RaycastHit[24];
    private Health health;
    private SurfaceClingingTentacles tentacles;
    private SphereBossMotion motion;
    private NavMeshPath path;
    private float waitRemaining, retryRemaining;
    private bool dead, travelling, finished, warned;
    private bool externalControl;
    public int CurrentPoint { get; private set; }
    public bool IsDead => dead;
    public bool RouteBlocked { get; private set; }
    public int RoutePointCount => patrolPoints != null ? patrolPoints.Length : 0;
    public bool TryGetRoutePoint(int index,out Vector3 position)
    {
        position=default;
        if (patrolPoints==null || index<0 || index>=patrolPoints.Length || patrolPoints[index]==null) return false;
        position=patrolPoints[index].position; return true;
    }

    private NavMeshQueryFilter Filter => new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>(); health = GetComponent<Health>();
        body = GetComponent<Rigidbody>(); bodyShape = GetComponent<SphereCollider>();
        body.isKinematic = true; body.useGravity = false;
        if (movementMode == MovementMode.SpatialWaypoints) agent.enabled = false;
        path = new NavMeshPath();
        tentacles = GetComponentInChildren<SurfaceClingingTentacles>(); motion = GetComponent<SphereBossMotion>();
        agent.speed = speed; agent.autoBraking = true; agent.autoRepath = true;
        agent.stoppingDistance = arrivalDistance * 0.5f;
        if (!TryGetComponent<SphereBossSkirmisher>(out _) && !TryGetComponent<SmallBossSpawner>(out _))
            gameObject.AddComponent<SmallBossSpawner>();
        if (!TryGetComponent<SphereBossSkirmisher>(out _) && !TryGetComponent<SphereBossGrabAttack>(out _))
            gameObject.AddComponent<SphereBossGrabAttack>();
        if (!TryGetComponent<SphereBossSkirmisher>(out _) && !TryGetComponent<SphereBossSoundController>(out _))
            gameObject.AddComponent<SphereBossSoundController>();
        if (!TryGetComponent<SphereBossSkirmisher>(out _) && !TryGetComponent<SphereBossAreaAttack>(out _))
            gameObject.AddComponent<SphereBossAreaAttack>();
    }

    private void Start()
    {
        if (!externalControl && movementMode == MovementMode.NavMesh) TryStartLeg();
    }
    private void Update() { if (!externalControl && movementMode == MovementMode.NavMesh) Tick(Time.deltaTime); }
    private void FixedUpdate() { if (!externalControl && movementMode == MovementMode.SpatialWaypoints) TickSpatial(Time.fixedDeltaTime); }

    public void UseSkirmisherControl() { externalControl = true; StopAgent(); }

    private void TickSpatial(float deltaTime)
    {
        if (dead || finished) return;
        if (health.GetHealth() <= 0) { Die(); return; }
        if (patrolPoints == null || patrolPoints.Length == 0) return;
        waitRemaining -= deltaTime;
        if (waitRemaining > 0f) return;
        CurrentPoint = Mathf.Clamp(CurrentPoint, 0, patrolPoints.Length - 1);
        Transform point = patrolPoints[CurrentPoint];
        if (point == null) { RouteBlocked = true; return; }
        Vector3 delta = point.position - body.position;
        if (delta.magnitude <= arrivalDistance)
        {
            CurrentPoint++;
            if (CurrentPoint >= patrolPoints.Length)
            {
                if (loop) CurrentPoint = 0;
                else { finished = true; return; }
            }
            waitRemaining = waitAtPoint; RouteBlocked = false; return;
        }
        Vector3 step = PlanSpatialStep(point.position, deltaTime);
        RouteBlocked = step.sqrMagnitude < 0.0000001f;
        if (RouteBlocked) return;
        body.MovePosition(body.position + step);
        Vector3 heading = Vector3.ProjectOnPlane(delta, Vector3.up);
        if (heading.sqrMagnitude > 0.0001f)
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(heading), 95f * deltaTime));
    }

    private Vector3 PlanSpatialStep(Vector3 target, float deltaTime)
    {
        Vector3 offset = target - body.position;
        float distance = Mathf.Min(speed * deltaTime, offset.magnitude);
        if (distance < 0.00001f) return Vector3.zero;
        Vector3 direction = offset.normalized;
        Vector3 center = bodyShape != null ? transform.TransformPoint(bodyShape.center) : body.position;
        Vector3 scale = transform.lossyScale;
        float radius = bodyShape != null ? bodyShape.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)) : 1f;
        float allowed = ClipSpatialStep(center,radius,direction,distance,out Vector3 normal);
        Vector3 step = direction * allowed;
        if (allowed < distance && normal.sqrMagnitude > 0.01f)
        {
            Vector3 slide = Vector3.ProjectOnPlane(direction * (distance - allowed),normal);
            if(slide.sqrMagnitude>0.000001f)
                step += slide.normalized * ClipSpatialStep(center+step,radius,slide.normalized,slide.magnitude,out _);
        }
        return step;
    }

    private float ClipSpatialStep(Vector3 center,float radius,Vector3 direction,float distance,out Vector3 normal)
    {
        normal=Vector3.zero;
        int count = Physics.SphereCastNonAlloc(center, radius, direction, obstacles, distance + 0.04f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (obstacles[i].transform.IsChildOf(transform)) continue;
            float allowed=Mathf.Max(0f, obstacles[i].distance-0.04f);
            if(allowed<distance){distance=allowed;normal=obstacles[i].normal;}
        }
        return distance;
    }

    private void Tick(float deltaTime)
    {
        if (dead || finished) return;
        if (health.GetHealth() <= 0) { Die(); return; }
        if (travelling && agent.enabled && agent.isOnNavMesh)
        {
            if (agent.pathPending) return;
            if (agent.pathStatus != NavMeshPathStatus.PathComplete)
            {
                travelling = false; RouteBlocked = true; StopAgent(); retryRemaining = retryInterval;
                return;
            }
            if (agent.remainingDistance > arrivalDistance) return;
            travelling = false; StopAgent(); waitRemaining = waitAtPoint;
            CurrentPoint++;
            if (CurrentPoint >= patrolPoints.Length)
            {
                if (loop) CurrentPoint = 0;
                else { finished = true; return; }
            }
        }
        waitRemaining -= deltaTime; retryRemaining -= deltaTime;
        if (!travelling && waitRemaining <= 0f && retryRemaining <= 0f) TryStartLeg();
    }

    private bool BindAgent()
    {
        if (agent.enabled && agent.isOnNavMesh) return true;
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, sampleRadius, Filter))
        {
            // A sphere placed above the floor still needs a ground NavMesh start.
            bool found = false; float nearest = float.PositiveInfinity;
            foreach (RaycastHit floor in Physics.RaycastAll(transform.position + Vector3.up * 2f, Vector3.down, 100f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (floor.transform.IsChildOf(transform) || floor.normal.y < 0.5f || floor.distance >= nearest) continue;
                if (!NavMesh.SamplePosition(floor.point, out NavMeshHit candidate, sampleRadius, Filter)) continue;
                hit = candidate; nearest = floor.distance; found = true;
            }
            if (!found) return false;
        }
        agent.enabled = false; transform.position = hit.position; agent.enabled = true;
        return agent.Warp(hit.position);
    }

    private void TryStartLeg()
    {
        if (dead || patrolPoints == null || patrolPoints.Length == 0) return;
        CurrentPoint = Mathf.Clamp(CurrentPoint, 0, patrolPoints.Length - 1);
        Transform destination = patrolPoints[CurrentPoint];
        bool valid = destination != null && BindAgent()
            && NavMesh.SamplePosition(destination.position, out NavMeshHit goal, sampleRadius, Filter)
            && NavMesh.CalculatePath(transform.position, goal.position, Filter, path)
            && path.status == NavMeshPathStatus.PathComplete;
        if (!valid)
        {
            RouteBlocked = true; travelling = false; StopAgent(); retryRemaining = retryInterval;
            if (!warned) Debug.LogWarning("Sphere boss cannot reach route point " + CurrentPoint + ". Check its NavMesh and marker position.", this);
            warned = true; return;
        }
        warned = RouteBlocked = false;
        agent.isStopped = false; travelling = agent.SetPath(path);
        if (!travelling) retryRemaining = retryInterval;
    }

    public void SetRoute(Transform[] points, bool repeat = true)
    {
        patrolPoints = points ?? new Transform[0]; loop = repeat;
        CurrentPoint = 0; finished = travelling = false; waitRemaining = retryRemaining = 0f;
        if (agent != null) StopAgent();
    }

    public void HealthChanged(HealthChangedMessage message) { if (message.health <= 0) Die(); }
    private void Die()
    {
        if (dead) return;
        dead = true; StopAgent();
        if (agent != null) agent.enabled = false;
        foreach (Collider body in GetComponents<Collider>()) body.enabled = false;
        if (tentacles != null) tentacles.RetractAll();
        if (motion != null) motion.Die();
    }

    private void StopAgent()
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
        agent.isStopped = true; if (agent.hasPath) agent.ResetPath();
    }

    private void OnDisable() { StopAgent(); }
    private void OnDrawGizmosSelected()
    {
        if (patrolPoints == null) return;
        Gizmos.color = new Color(0.7f, 0.1f, 0.15f);
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            if (patrolPoints[i] == null) continue;
            Gizmos.DrawWireSphere(patrolPoints[i].position, arrivalDistance);
            int next = i + 1;
            if (next == patrolPoints.Length) { if (!loop) continue; next = 0; }
            if (patrolPoints[next] != null) Gizmos.DrawLine(patrolPoints[i].position, patrolPoints[next].position);
        }
    }
}
