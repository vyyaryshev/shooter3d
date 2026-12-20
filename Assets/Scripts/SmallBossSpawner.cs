using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(SphereBossPatrol))]
public sealed class SmallBossSpawner : MonoBehaviour
{
    [SerializeField] private SmallBossRoster roster;
    [SerializeField, Range(1, 12)] private int population = 5;
    [SerializeField, Min(1f)] private float spawnDelay = 60f;
    [SerializeField, Min(0.5f)] private float spawnRadius = 3f;
    private sealed class Slot { public SphereBossSkirmisher member; public float remaining; public bool occupied; }
    private Slot[] slots;
    private SphereBossPatrol boss;
    private Vector3 origin;
    private readonly SphereBossSkirmisher.AttackGroup attackGroup = new SphereBossSkirmisher.AttackGroup();
    public int AliveCount { get; private set; }
    public Vector3 SpawnOrigin => origin;

    private void Awake()
    {
        boss = GetComponent<SphereBossPatrol>(); origin = transform.position;
        if (roster == null) roster = Resources.Load<SmallBossRoster>("SphereBoss/SmallBossRoster");
        slots = new Slot[population];
        for (int i = 0; i < slots.Length; i++) slots[i] = new Slot { remaining = spawnDelay };
    }

    private void Start()
    {
        if (roster == null || roster.Count == 0)
        { Debug.LogError("Small boss roster is missing or empty.", this); enabled = false; return; }
    }

    private void Update() { Tick(Time.deltaTime); }
    private void Tick(float deltaTime)
    {
        if (boss == null || boss.IsDead || roster == null || roster.Count == 0) return;
        AliveCount = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            Slot slot = slots[i];
            if (slot.member != null)
            {
                if (!slot.member.IsDead) { AliveCount++; continue; }
                if (Application.isPlaying) Destroy(slot.member.gameObject, 3f);
                slot.member = null; slot.occupied = false; slot.remaining = spawnDelay; continue;
            }
            if (slot.occupied) { slot.occupied = false; slot.remaining = spawnDelay; continue; }
            slot.remaining -= deltaTime;
            if (slot.remaining > 0f) continue;
            var prefab = roster.GetPrefab(i);
            if (prefab == null) { slot.remaining = 1f; continue; }
            float angle = i * Mathf.PI * 2f / slots.Length;
            Vector3 candidate = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * spawnRadius;
            var agent = prefab.GetComponent<NavMeshAgent>();
            var filter = new NavMeshQueryFilter
            {
                agentTypeID = SmallBossNavigation.AgentTypeFor(gameObject.scene, agent.agentTypeID,
                    prefab.GetComponent<SphereCollider>().radius * Mathf.Abs(prefab.transform.lossyScale.x)),
                areaMask = agent.areaMask
            };
            if (!TryFindSpawnPosition(candidate, filter, out Vector3 ground)) { slot.remaining = 1f; continue; }
            slot.member = Instantiate(prefab, ground, Quaternion.identity);
            slot.member.JoinAttackGroup(attackGroup);
            slot.member.name = "Small Boss " + (i + 1);
            slot.occupied = true;
            AliveCount++;
        }
    }

    private static bool TryFindSpawnPosition(Vector3 candidate, NavMeshQueryFilter filter, out Vector3 position)
    {
        // The main boss can patrol in the air: spawn on a walkable surface below
        // its original point, rather than looking for a floor at the boss's height.
        float nearest = float.PositiveInfinity;
        position = default;
        foreach (var hit in Physics.RaycastAll(candidate + Vector3.up * 2f, Vector3.down, 2000f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= nearest || hit.normal.y < .65f
                || hit.collider.GetComponentInParent<SphereBossPatrol>() != null
                || (hit.rigidbody != null && !hit.rigidbody.isKinematic)) continue;
            if (!NavMesh.SamplePosition(hit.point, out NavMeshHit floor, 3f, filter)) continue;
            nearest = hit.distance;
            position = floor.position;
        }
        return !float.IsPositiveInfinity(nearest);
    }
}
