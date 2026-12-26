using System.Collections.Generic;
using UnityEngine;

// The large boss catches nearby players; minions keep their ordinary melee attack.
[DisallowMultipleComponent]
[RequireComponent(typeof(SphereBossPatrol), typeof(SphereCollider))]
public sealed class SphereBossGrabAttack : MonoBehaviour
{
    public enum Phase { Ready, Reaching, Pulling }
    [SerializeField, Min(.1f)] private float grabDistance = 4f;
    [SerializeField, Min(.05f)] private float reachTime = .22f;
    [SerializeField, Min(.5f)] private float pullSpeed = 9f;
    [SerializeField, Min(.2f)] private float maximumPullTime = 2f;
    [SerializeField, Min(.01f)] private float killDistance = .12f;
    [SerializeField, Min(.1f)] private float cooldown = 2f;
    private SphereBossPatrol boss;
    private SphereCollider shape;
    private Transform player;
    private Rigidbody playerBody;
    private Collider playerShape;
    private Health playerHealth;
    private bool wasKinematic, usedGravity, captured;
    private RigidbodyConstraints oldConstraints;
    private readonly List<KeyValuePair<Behaviour,bool>> controls = new List<KeyValuePair<Behaviour,bool>>();
    private readonly RaycastHit[] sightHits = new RaycastHit[32];
    private float retry, remaining, phaseTime;
    private OrganicTubeMesh tube;
    private MeshRenderer tubeRenderer;
    private GameObject visualRoot;
    private Material fallbackMaterial;
    private readonly Vector3[] centers = new Vector3[25];
    public Phase CurrentPhase { get; private set; }
    public bool IsGrabbing => captured;
    public event System.Action GrabStarted;
    public event System.Action PullStarted;

    private void Awake()
    {
        boss = GetComponent<SphereBossPatrol>(); shape = GetComponent<SphereCollider>();
        if (TryGetComponent<SphereBossSkirmisher>(out _)) { enabled = false; return; }
    }
    private bool PlayerAlive => player != null && player.gameObject.activeInHierarchy
        && playerBody != null && playerShape != null && playerHealth != null && playerHealth.GetHealth() > 0;
    private Vector3 BossCenter => shape.bounds.center;
    private Vector3 PlayerCenter => playerShape.bounds.center;
    private float SurfaceGap()
    {
        Vector3 contact = playerShape.ClosestPoint(BossCenter);
        return Vector3.Distance(contact,shape.ClosestPoint(contact));
    }

    private void FixedUpdate() { Tick(Time.fixedDeltaTime); }
    private void Tick(float deltaTime)
    {
        if (boss == null || boss.IsDead || !shape.enabled) { Release(); return; }
        if (!PlayerAlive)
        {
            Release(); retry -= deltaTime;
            if (retry <= 0f)
            {
                retry = 1f;
                var found = GameObject.FindGameObjectWithTag("Player");
                SetPlayer(found != null ? found.transform : null);
            }
            if (!PlayerAlive) return;
        }
        remaining -= deltaTime;
        if (!captured)
        {
            if (remaining <= 0f && CanGrab()) BeginGrab();
            return;
        }
        phaseTime += deltaTime;
        if (!HasClearLine() || phaseTime > reachTime + maximumPullTime) { Release(); return; }
        if (CurrentPhase == Phase.Reaching)
        {
            if (phaseTime >= reachTime) { CurrentPhase = Phase.Pulling; PullStarted?.Invoke(); }
            return;
        }
        if (SurfaceGap() <= killDistance)
        {
            // Use the existing HealthChanged / PlayerVitals death and HUD pipeline.
            playerHealth.Change(0d,false); Release(); return;
        }
        Vector3 step = PlanPullStep(deltaTime);
        if (step.sqrMagnitude > .000001f) playerBody.MovePosition(playerBody.position + step);
    }

    private bool CanGrab() => PlayerAlive && SurfaceGap() <= grabDistance && HasClearLine();
    private bool HasClearLine()
    {
        Vector3 direction = PlayerCenter - BossCenter;
        int count = Physics.RaycastNonAlloc(BossCenter,direction.normalized,sightHits,direction.magnitude,~0,QueryTriggerInteraction.Ignore);
        // A full buffer cannot prove visibility; retry instead of grabbing through geometry.
        if (count == sightHits.Length) return false;
        for (int i=0;i<count;i++)
        {
            Transform part = sightHits[i].transform;
            if (part.IsChildOf(transform) || part.IsChildOf(player) || player.IsChildOf(part)) continue;
            return false;
        }
        return true;
    }

    private void BeginGrab()
    {
        captured = true; phaseTime = 0f; CurrentPhase = Phase.Reaching;
        wasKinematic = playerBody.isKinematic; usedGravity = playerBody.useGravity; oldConstraints = playerBody.constraints;
        controls.Clear();
        foreach (var control in player.GetComponentsInChildren<MonoBehaviour>(true))
            if (control is FirstPersonMovement || control is Jump)
            { controls.Add(new KeyValuePair<Behaviour,bool>(control,control.enabled)); control.enabled = false; }
        if (!playerBody.isKinematic) { playerBody.linearVelocity = Vector3.zero; playerBody.angularVelocity = Vector3.zero; }
        playerBody.isKinematic = true; playerBody.useGravity = false;
        playerBody.constraints = RigidbodyConstraints.FreezeRotation;
        EnsureVisual(); tubeRenderer.enabled = true;
        GrabStarted?.Invoke();
    }

    private Vector3 PlanPullStep(float deltaTime)
    {
        Vector3 direction = (BossCenter - PlayerCenter).normalized;
        float distance = Mathf.Min(pullSpeed * deltaTime,Mathf.Max(0f,SurfaceGap() - killDistance * .6f));
        foreach (var hit in playerBody.SweepTestAll(direction,distance + .03f,QueryTriggerInteraction.Ignore))
        {
            Transform part = hit.transform;
            if (part.IsChildOf(player) || player.IsChildOf(part) || part.IsChildOf(transform)) continue;
            if (Vector3.Dot(direction,hit.normal) >= -.001f) continue;
            distance = Mathf.Min(distance,Mathf.Max(0f,hit.distance - .03f));
        }
        return direction * distance;
    }

    private void Release()
    {
        if (!captured) return;
        captured = false; remaining = cooldown; CurrentPhase = Phase.Ready;
        // Death already disabled movement and froze the body: never undo that state.
        if (playerBody != null && playerHealth != null && playerHealth.GetHealth() > 0)
        {
            playerBody.constraints = oldConstraints; playerBody.useGravity = usedGravity; playerBody.isKinematic = wasKinematic;
            if (!wasKinematic) { playerBody.linearVelocity = Vector3.zero; playerBody.angularVelocity = Vector3.zero; }
            foreach (var control in controls) if (control.Key != null) control.Key.enabled = control.Value;
        }
        controls.Clear();
        if (tubeRenderer != null) tubeRenderer.enabled = false;
    }

    private void SetPlayer(Transform value)
    {
        if (captured) Release();
        player = value; playerBody = null; playerShape = null; playerHealth = null;
        if (player == null) return;
        player.TryGetComponent(out playerBody); player.TryGetComponent(out playerHealth);
        if (!player.TryGetComponent(out playerShape)) playerShape = player.GetComponentInChildren<Collider>();
    }

    private void EnsureVisual()
    {
        if (tube != null) return;
        var root = new GameObject("Grabbing tendril"); visualRoot = root; root.transform.SetParent(transform,false);
        tube = new OrganicTubeMesh(1,24,8,"Boss grabbing tendril");
        root.AddComponent<MeshFilter>().sharedMesh = tube.Mesh;
        tubeRenderer = root.AddComponent<MeshRenderer>();
        var source = GetComponentInChildren<SurfaceClingingTentacles>();
        if (source != null) tubeRenderer.sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
        if (tubeRenderer.sharedMaterial == null)
        {
            fallbackMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            fallbackMaterial.SetColor("_BaseColor",new Color(.012f,.008f,.015f));
            tubeRenderer.sharedMaterial = fallbackMaterial;
        }
    }

    private void LateUpdate()
    {
        if (!captured || !PlayerAlive || tube == null) return;
        Vector3 end = PlayerCenter, start = shape.ClosestPoint(end);
        float extension = CurrentPhase == Phase.Reaching ? Mathf.Clamp01(phaseTime / reachTime) : 1f;
        Vector3 direction = (end-start).normalized;
        Vector3 side = Vector3.Cross(direction,Vector3.up).normalized;
        if (side.sqrMagnitude < .01f) side = Vector3.right;
        float wrapRadius = Mathf.Max(playerShape.bounds.extents.x,playerShape.bounds.extents.z) + .12f;
        for (int i=0;i<centers.Length;i++)
        {
            float t = i/24f;
            Vector3 point = Vector3.Lerp(start,end,t*extension) + side * (Mathf.Sin(t*Mathf.PI)*.35f);
            float wrap = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.65f,1f,t))*extension;
            point += (side*Mathf.Cos(t*Mathf.PI*6f)+Vector3.up*Mathf.Sin(t*Mathf.PI*6f)) * (wrap*wrapRadius);
            centers[i] = transform.InverseTransformPoint(point);
        }
        float scale = Mathf.Max(.01f,Mathf.Abs(transform.lossyScale.x));
        tube.SetTube(0,centers,.16f/scale,.09f/scale); tube.Commit();
    }

    private void OnDisable() { Release(); }
    private void OnDestroy()
    {
        Release(); if (tube != null) tube.Dispose();
        if (visualRoot != null)
        { if (Application.isPlaying) Destroy(visualRoot); else DestroyImmediate(visualRoot); }
        if (fallbackMaterial != null)
        { if (Application.isPlaying) Destroy(fallbackMaterial); else DestroyImmediate(fallbackMaterial); }
    }
}
