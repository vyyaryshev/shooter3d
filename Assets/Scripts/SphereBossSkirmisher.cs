using UnityEngine;
using UnityEngine.AI;

// The NavMeshAgent owns movement; SphereBossPatrol keeps health, death and the shared visuals.
[DisallowMultipleComponent]
[RequireComponent(typeof(SphereBossPatrol))]
public sealed class SphereBossSkirmisher : MonoBehaviour
{
    public enum State { Chasing, Circling, Windup, Lunging, Retreating, Dead, Idle, Emerging }

    [Header("Player")]
    [SerializeField] private Transform target;
    [Header("Spawn health")]
    [SerializeField, Min(1f)] private float startingHealth = 500f;
    [Header("Sight around small obstacles")]
    [SerializeField, Min(1f)] private float sightRange = 45f;
    [SerializeField, Min(1f)] private float occludedSightRange = 12f;
    [SerializeField, Min(0f)] private float smallObstacleDetour = 4f;
    [SerializeField, Min(0.05f)] private float perceptionInterval = 0.2f;
    [SerializeField, Min(0f)] private float memoryDuration = 1.5f;
    [SerializeField] private LayerMask sightMask = ~0;
    [Header("Rock entrance (optional exit override)")]
    [SerializeField] private Transform rockExitPoint;
    [SerializeField, Min(1f)] private float rockDetectionRange = 30f;
    [SerializeField, Min(.1f)] private float rockExitSpeed = 8f;
    [Header("Fast movement")]
    [SerializeField, Min(1f)] private float chaseSpeed = 15f;
    [SerializeField, Min(1f)] private float circleSpeed = 19f;
    [SerializeField, Min(1f)] private float lungeSpeed = 29f;
    [SerializeField, Min(2f)] private float circleRadius = 8f;
    [SerializeField, Min(0.1f)] private float repathInterval = 0.18f;
    [SerializeField, Min(0.5f)] private float navSampleRadius = 3f;
    [Header("Sting and retreat")]
    [SerializeField, Min(1)] private int damage = 12;
    [SerializeField, Min(0.1f)] private float strikeReach = 0.8f;
    [SerializeField, Min(0.05f)] private float windupTime = 0.22f;
    [SerializeField, Min(0.1f)] private float lungeTime = 0.85f;
    [SerializeField, Min(0.1f)] private float retreatTime = 0.85f;
    [SerializeField, Min(0.5f)] private float minimumAttackInterval = 3.5f;
    [SerializeField, Min(0f)] private float attackIntervalVariation = 2f;

    private NavMeshAgent agent;
    private SphereBossPatrol patrol;
    private SphereCollider shape;
    private Health health, targetHealth;
    private Rigidbody body;
    private bool waitingInRock, leavingRock, exitColliderEnabled;
    private Vector3 rockExit;
    private PlayerHealth legacyHealth;
    private Collider targetCollider;
    private NavMeshPath path;
    private NavMeshPath sensePath;
    private readonly Vector3[] senseCorners = new Vector3[32];
    private float senseTimer, memoryRemaining;
    private bool alerted, targetVisible;
    private Vector3 lastKnownPosition;
    private readonly RaycastHit[] hits = new RaycastHit[24];
    private float targetRetry, navRetry, repathTimer, phaseTime, attackTimer, turnTimer;
    private float angle, circleDirection, radiusVariation;
    private Vector3 lockedGoal;
    private bool hitApplied, warned;
    internal sealed class AttackGroup { public SphereBossSkirmisher owner; }
    private static readonly AttackGroup sceneAttackGroup = new AttackGroup();
    private AttackGroup attackGroup = sceneAttackGroup;

    public State CurrentState { get; private set; } = State.Chasing;
    public bool NavigationBlocked { get; private set; }
    public bool IsDead => CurrentState == State.Dead || (patrol != null && patrol.IsDead) || (health != null && health.GetHealth() <= 0);
    private bool AgentReady => agent != null && agent.enabled && agent.isOnNavMesh;
    private bool TargetAlive => target != null && target.gameObject.activeInHierarchy
        && (targetHealth == null || targetHealth.GetHealth() > 0)
        && (legacyHealth == null || legacyHealth.currentHP > 0);
    private Vector3 TargetPoint => targetCollider != null ? targetCollider.bounds.center : target.position;
    private NavMeshQueryFilter Filter => new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };

    private void Awake()
    {
        patrol = GetComponent<SphereBossPatrol>(); agent = GetComponent<NavMeshAgent>();
        health = GetComponent<Health>(); TryGetComponent(out shape);
        health.SetStartingHealth(startingHealth);
        var tentacles = GetComponentInChildren<SurfaceClingingTentacles>();
        if (tentacles != null) tentacles.SetMotionSpeed(lungeSpeed);
        patrol.UseSkirmisherControl(); agent.enabled = false;
        // A separate agent type prevents the older, overlapping humanoid meshes from
        // offering shortcuts through walls or gaps narrower than this creature.
        agent.agentTypeID = SmallBossNavigation.AgentTypeFor(gameObject.scene, agent.agentTypeID, BodyRadius);
        body = GetComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
        path = new NavMeshPath();
        sensePath = new NavMeshPath();
        angle = Random.Range(0f, Mathf.PI * 2f); circleDirection = Random.value < 0.5f ? -1f : 1f;
        radiusVariation = Random.Range(0.85f, 1.15f); turnTimer = Random.Range(0.5f, 1.2f);
        attackTimer = NextAttackInterval(); CacheTarget(target);
        ConfigureRockEntrance();
    }

    private void Update() { Tick(Time.deltaTime); }
    private void FixedUpdate() { if (leavingRock) StepRockExit(Time.fixedDeltaTime); }
    private float BodyRadius => shape != null ? shape.radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y), Mathf.Abs(transform.lossyScale.z)) : .5f;

    private void Tick(float deltaTime)
    {
        if (patrol.IsDead || health.GetHealth() <= 0)
        {
            CurrentState = State.Dead; ReleaseAttack(); StopMoving();
            if (!patrol.IsDead) patrol.HealthChanged(new HealthChangedMessage(0, health.GetMaxHealth(), 0, health.GetMaxHealth()));
            return;
        }
        targetRetry -= deltaTime;
        if (!TargetAlive)
        {
            ReleaseAttack(); CurrentState = State.Chasing; StopMoving();
            if (targetRetry <= 0f)
            {
                targetRetry = 1f;
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                CacheTarget(player != null ? player.transform : null);
            }
            if (!TargetAlive) return;
        }
        if (waitingInRock)
        {
            CurrentState = State.Idle;
            senseTimer -= deltaTime;
            if (senseTimer <= 0f)
            {
                senseTimer = perceptionInterval;
                if (CanSenseFrom(rockExit,rockDetectionRange))
                {
                    waitingInRock = false; leavingRock = true; CurrentState = State.Emerging;
                    exitColliderEnabled = shape != null && shape.enabled;
                    if (shape != null) shape.enabled = false;
                    alerted = true; lastKnownPosition = target.position; memoryRemaining = memoryDuration;
                }
            }
            return;
        }
        if (leavingRock) return;
        navRetry -= deltaTime;
        if (!AgentReady)
        {
            if (attackGroup.owner == this) { ReleaseAttack(); ChangeState(State.Chasing); attackTimer = 1f; }
            if (navRetry > 0f) return;
            navRetry = 1f;
            if (!BindAgent()) return;
        }
        attackTimer -= deltaTime; repathTimer -= deltaTime; phaseTime += deltaTime;
        senseTimer -= deltaTime;
        if (senseTimer <= 0f)
        {
            senseTimer = perceptionInterval;
            targetVisible = CanSenseTarget();
            if (targetVisible) { alerted = true; memoryRemaining = memoryDuration; lastKnownPosition = target.position; }
        }
        if (!targetVisible) memoryRemaining -= deltaTime;
        if (!alerted || (!targetVisible && memoryRemaining <= 0f))
        {
            ReleaseAttack(); CurrentState = State.Idle; StopMoving(); return;
        }
        if (!targetVisible)
        {
            ReleaseAttack(); CurrentState = State.Chasing; agent.speed = chaseSpeed;
            if (repathTimer <= 0f) { repathTimer = repathInterval; SetGoal(lastKnownPosition, true); }
            return;
        }
        Vector3 offset = TargetPoint - transform.position; offset.y = 0f;
        float distance = offset.magnitude;

        switch (CurrentState)
        {
            case State.Windup:
                StopMoving(); FaceTarget(deltaTime);
                if (phaseTime >= windupTime)
                {
                    // Aim once: the player can dodge the rush instead of being homed into forever.
                    lockedGoal = target.position; hitApplied = false;
                    ChangeState(State.Lunging); agent.speed = lungeSpeed;
                    if (!SetGoal(lockedGoal)) BeginRetreat();
                }
                return;
            case State.Lunging:
                if (!hitApplied && CanStrike())
                {
                    hitApplied = true; ApplyDamage(); BeginRetreat(); return;
                }
                if (phaseTime >= lungeTime || (!agent.pathPending && agent.remainingDistance <= 0.15f)) BeginRetreat();
                return;
            case State.Retreating:
                if (phaseTime >= retreatTime)
                {
                    ReleaseAttack(); attackTimer = NextAttackInterval(); ChangeState(State.Circling); repathTimer = 0f;
                }
                return;
        }

        if (distance > circleRadius * 1.6f || Mathf.Abs(TargetPoint.y - transform.position.y) > 4f)
        {
            CurrentState = State.Chasing; agent.speed = chaseSpeed;
            if (repathTimer <= 0f) { repathTimer = repathInterval; SetGoal(target.position, true); }
            return;
        }

        CurrentState = State.Circling;
        if (attackTimer <= 0f && AcquireAttack())
        {
            ChangeState(State.Windup); StopMoving(); return;
        }
        turnTimer -= deltaTime;
        if (turnTimer <= 0f)
        {
            turnTimer = Random.Range(0.5f, 1.3f); radiusVariation = Random.Range(0.8f, 1.2f);
            if (Random.value < 0.55f) circleDirection = -circleDirection;
        }
        Vector3 radial = transform.position - target.position;
        if (radial.sqrMagnitude > 0.01f) angle = Mathf.Atan2(radial.z, radial.x);
        angle += circleDirection * circleSpeed / circleRadius * deltaTime;
        agent.speed = circleSpeed;
        if (repathTimer <= 0f)
        {
            repathTimer = repathInterval;
            bool found = false;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                float candidate = angle + circleDirection * (0.55f + attempt * 0.65f);
                Vector3 goal = target.position + new Vector3(Mathf.Cos(candidate), 0f, Mathf.Sin(candidate)) * (circleRadius * radiusVariation);
                if (SetGoal(goal)) { found = true; break; }
            }
            if (!found) SetGoal(target.position);
        }
    }

    private bool BindAgent()
    {
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit start, navSampleRadius * 2f, Filter))
        {
            NavigationBlocked = true;
            if (!warned) Debug.LogWarning("Small sphere needs a connected ground NavMesh at its spawn point. Bake the Terrain navigation.", this);
            warned = true; return false;
        }
        agent.enabled = false; transform.position = start.position;
        agent.updatePosition = true; agent.updateRotation = true; agent.baseOffset = 0f;
        agent.acceleration = 120f; agent.angularSpeed = 1080f; agent.autoBraking = false;
        agent.stoppingDistance = 0.15f; agent.autoRepath = true;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        agent.avoidancePriority = Random.Range(25, 75);
        if (shape != null)
        {
            float scale = Mathf.Abs(transform.lossyScale.x);
            agent.radius = Mathf.Max(0.15f, BodyRadius);
            agent.height = Mathf.Max(agent.radius * 2f, 2.9f * scale);
        }
        agent.enabled = true;
        bool ready = agent.Warp(start.position) && agent.isOnNavMesh;
        NavigationBlocked = !ready; if (ready) { warned = false; repathTimer = 0f; }
        return ready;
    }

    private bool TryFindPath(Vector3 from, Vector3 desired)
    {
        path.ClearCorners();
        return NavMesh.SamplePosition(from, out NavMeshHit start, navSampleRadius, Filter)
            && NavMesh.SamplePosition(desired, out NavMeshHit goal, navSampleRadius, Filter)
            && NavMesh.CalculatePath(start.position, goal.position, Filter, path)
            && path.status == NavMeshPathStatus.PathComplete;
    }

    private bool CanSenseTarget()
    {
        return CanSenseFrom(transform.position,sightRange);
    }

    private bool CanSenseFrom(Vector3 origin, float range)
    {
        if (!TargetAlive || Vector3.Distance(origin, target.position) > range) return false;
        Vector3 eye = origin + (shape != null ? transform.TransformVector(shape.center) : Vector3.up);
        Vector3 direction = TargetPoint - eye;
        bool blocked = false;
        int count = Physics.RaycastNonAlloc(eye, direction.normalized, hits, direction.magnitude, sightMask, QueryTriggerInteraction.Ignore);
        if (count == hits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            Transform part = hits[i].transform;
            if (part.IsChildOf(transform) || part.IsChildOf(target) || target.IsChildOf(part)) continue;
            blocked = true; break;
        }
        if (!blocked) return true;
        float straight = Vector3.Distance(origin, target.position);
        if (straight > occludedSightRange) return false;
        if (!NavMesh.SamplePosition(origin, out NavMeshHit from, navSampleRadius, Filter)
            || !NavMesh.SamplePosition(target.position, out NavMeshHit to, navSampleRadius, Filter)
            || !NavMesh.CalculatePath(from.position, to.position, Filter, sensePath)
            || sensePath.status != NavMeshPathStatus.PathComplete) return false;
        int corners = sensePath.GetCornersNonAlloc(senseCorners);
        // A short detour can carry awareness around a pillar. A long maze route cannot.
        // A straight NavMesh path through a blocking collider indicates stale navigation, not sight.
        if (corners < 3 || corners >= senseCorners.Length) return false;
        float length = 0f;
        for (int i = 1; i < corners; i++) length += Vector3.Distance(senseCorners[i-1], senseCorners[i]);
        return length - Vector3.Distance(from.position, to.position) <= smallObstacleDetour;
    }

    private bool SetGoal(Vector3 goal, bool approachBlockedGoal = false)
    {
        if (!AgentReady) { NavigationBlocked = true; return false; }
        bool complete = TryFindPath(transform.position, goal);
        // An unreachable target is approached only along the reachable part of the
        // mesh. Never keep running an old route into a wall, or teleport across it.
        bool usefulPartial = approachBlockedGoal && path.status == NavMeshPathStatus.PathPartial
            && path.corners.Length > 1 && Vector3.Distance(transform.position,path.corners[path.corners.Length-1]) > agent.stoppingDistance + .1f;
        if (!complete && !usefulPartial)
        { NavigationBlocked = true; StopMoving(); return false; }
        NavigationBlocked = !complete; agent.updateRotation = true; agent.isStopped = false;
        return agent.SetPath(path);
    }

    private void BeginRetreat()
    {
        ChangeState(State.Retreating); agent.speed = circleSpeed * 1.1f;
        Vector3 away = transform.position - target.position; away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = -transform.forward;
        away = Quaternion.AngleAxis(Random.Range(-65f, 65f), Vector3.up) * away.normalized;
        if (!SetGoal(target.position + away * circleRadius)) SetGoal(transform.position + away * 3f);
    }

    private bool AcquireAttack()
    {
        var owner = attackGroup.owner;
        if (owner != null && owner != this && owner.isActiveAndEnabled && owner.CurrentState != State.Dead) return false;
        attackGroup.owner = this; return true;
    }

    private void ReleaseAttack() { if (attackGroup.owner == this) attackGroup.owner = null; }
    internal void JoinAttackGroup(AttackGroup group)
    {
        ReleaseAttack(); attackGroup = group;
        waitingInRock = false;
        if (leavingRock && shape != null && !IsDead) shape.enabled = exitColliderEnabled;
        leavingRock = false;
    }

    private void ConfigureRockEntrance()
    {
        bool found;
        if (rockExitPoint != null)
        {
            found = NavMesh.SamplePosition(rockExitPoint.position,out NavMeshHit exit,navSampleRadius,Filter);
            rockExit = exit.position;
            if (!found) Debug.LogWarning("Rock Exit Point needs a walkable NavMesh for this creature size.",this);
        }
        else found = SmallBossNavigation.TryGetRockExit(gameObject.scene,transform.position,BodyRadius,out rockExit);
        if (!found) return;
        waitingInRock = true; leavingRock = false; sightRange = rockDetectionRange; CurrentState = State.Idle;
    }

    private void StepRockExit(float deltaTime)
    {
        if (IsDead) { leavingRock = false; return; }
        Vector3 next = Vector3.MoveTowards(body.position,rockExit,rockExitSpeed*deltaTime);
        // This one-time authored emergence can traverse the hiding rock. Normal
        // navigation and world collision take over at the validated exit point.
        if ((next-rockExit).sqrMagnitude > .0001f) { body.MovePosition(next); return; }
        body.position = rockExit; leavingRock = false;
        if (shape != null) shape.enabled = exitColliderEnabled;
        CurrentState = State.Chasing; senseTimer = navRetry = repathTimer = 0f;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 exit;
        if (rockExitPoint != null) exit = rockExitPoint.position;
        else if (!TryGetComponent<SphereCollider>(out var collider)
            || !SmallBossNavigation.TryGetRockExit(gameObject.scene,transform.position,
                collider.radius*Mathf.Abs(transform.lossyScale.x),out exit)) return;
        Gizmos.color = Color.yellow; Gizmos.DrawLine(transform.position,exit); Gizmos.DrawWireSphere(exit,.4f);
    }
    private void ChangeState(State state) { CurrentState = state; phaseTime = 0f; }
    private float NextAttackInterval() => minimumAttackInterval + Random.Range(0f, attackIntervalVariation);

    private bool CanStrike()
    {
        if (!TargetAlive) return false;
        Vector3 center = shape != null ? transform.TransformPoint(shape.center) : transform.position;
        Vector3 contact = targetCollider != null ? targetCollider.ClosestPoint(center) : TargetPoint;
        float radius = shape != null ? shape.radius * Mathf.Abs(transform.lossyScale.x) : 0.5f;
        if (Vector3.Distance(center, contact) > radius + strikeReach) return false;
        Vector3 direction = contact - center;
        int count = Physics.RaycastNonAlloc(center, direction.normalized, hits, direction.magnitude, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform hit = hits[i].transform;
            if (hit.IsChildOf(transform) || hit.IsChildOf(target) || target.IsChildOf(hit)) continue;
            return false;
        }
        return true;
    }

    private void ApplyDamage()
    {
        if (targetHealth != null) targetHealth.Change(-damage);
        else if (legacyHealth != null) legacyHealth.TakeDamage(damage);
    }

    private void FaceTarget(float deltaTime)
    {
        agent.updateRotation = false;
        Vector3 direction = TargetPoint - transform.position; direction.y = 0f;
        if (direction.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 1080f * deltaTime);
    }

    private void StopMoving() { if (AgentReady) { agent.isStopped = true; agent.ResetPath(); } }
    private void CacheTarget(Transform value)
    {
        target = value;
        targetHealth = target != null ? target.GetComponentInParent<Health>() : null;
        legacyHealth = target != null && targetHealth == null ? target.GetComponentInParent<PlayerHealth>() : null;
        targetCollider = target != null ? target.GetComponentInChildren<Collider>() : null;
    }
    public void SetTarget(Transform value)
    {
        ReleaseAttack(); CacheTarget(value); ChangeState(State.Chasing); repathTimer = 0f;
        alerted = targetVisible = false; memoryRemaining = senseTimer = 0f;
    }
    private void OnDisable() { ReleaseAttack(); StopMoving(); }
    private void OnDestroy() { ReleaseAttack(); }
}
