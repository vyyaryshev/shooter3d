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
        // Replace manually placed hunters with the timed group, without modifying saved scene objects.
        foreach (var existing in Object.FindObjectsByType<SphereBossSkirmisher>(FindObjectsSortMode.None))
            if (existing.gameObject.scene == gameObject.scene) existing.gameObject.SetActive(false);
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
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit ground, 5f, filter)) { slot.remaining = 1f; continue; }
            slot.member = Instantiate(prefab, ground.position, Quaternion.identity);
            slot.member.name = "Small Boss " + (i + 1);
            slot.occupied = true;
            AliveCount++;
        }
    }
}
