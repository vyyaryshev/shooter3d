using UnityEngine;

[DisallowMultipleComponent]
public sealed class SphereBossMotion : MonoBehaviour
{
    [SerializeField] private Transform body;
    [SerializeField] private Renderer[] eyes = new Renderer[0];
    [SerializeField, Min(0f)] private float breathing = 0.025f;
    [SerializeField, Min(0f)] private float bobHeight = 0.045f;
    [SerializeField, Min(0f)] private float rearBend = 0.24f;
    [SerializeField, Range(0.05f, 0.5f)] private float rearLag = 0.22f;
    private Vector3 position, scale;
    private Quaternion rotation;
    private MaterialPropertyBlock properties;
    private Color[] emission;
    private float elapsed, deathTime;
    private bool dead;
    private const int GrowthCount = 9, GrowthSegments = 20, GrowthSides = 10;
    private MeshFilter growthFilter;
    private Mesh growthSource;
    private OrganicTubeMesh growthMesh;
    private Vector3[] restCenters, worldCenters, growthVelocities, growthCenters;
    private float[] growthRadii, growthTipRadii;

    private void Awake()
    {
        if (body == null) { Debug.LogError("Assign the sphere boss body.", this); enabled = false; return; }
        position = body.localPosition; scale = body.localScale; rotation = body.localRotation;
        properties = new MaterialPropertyBlock(); emission = new Color[eyes.Length];
        for (int i = 0; i < eyes.Length; i++)
            if (eyes[i] != null) emission[i] = eyes[i].sharedMaterial.GetColor("_EmissionColor");
        InitializeGrowths();
    }

    private void InitializeGrowths()
    {
        if (growthMesh != null) return;
        Transform growths = body.Find("Occipital Growths");
        if (growths == null || !growths.TryGetComponent(out growthFilter)) return;
        growthSource = growthFilter.sharedMesh;
        int rings = GrowthSegments + 1, stride = rings * (GrowthSides + 1);
        if (growthSource == null || !growthSource.isReadable || growthSource.vertexCount != GrowthCount * stride) return;
        Vector3[] vertices = growthSource.vertices;
        restCenters = new Vector3[GrowthCount * rings]; worldCenters = new Vector3[restCenters.Length];
        growthVelocities = new Vector3[restCenters.Length]; growthCenters = new Vector3[rings];
        growthRadii = new float[GrowthCount]; growthTipRadii = new float[GrowthCount];
        for (int tube = 0; tube < GrowthCount; tube++)
        {
            for (int ring = 0; ring < rings; ring++)
            {
                int index = tube * rings + ring, vertex = tube * stride + ring * (GrowthSides + 1);
                Vector3 center = Vector3.zero;
                for (int side = 0; side < GrowthSides; side++) center += vertices[vertex + side] / GrowthSides;
                restCenters[index] = center; worldCenters[index] = growths.TransformPoint(center);
            }
            growthRadii[tube] = Vector3.Distance(vertices[tube * stride], restCenters[tube * rings]);
            growthTipRadii[tube] = Vector3.Distance(vertices[tube * stride + GrowthSegments * (GrowthSides + 1)], restCenters[tube * rings + GrowthSegments]);
        }
        growthMesh = new OrganicTubeMesh(GrowthCount, GrowthSegments, GrowthSides, "Living rear tendrils");
        growthFilter.sharedMesh = growthMesh.Mesh;
        StepGrowths(0f);
    }

    private void LateUpdate() { StepGrowths(Time.deltaTime); }

    private void StepGrowths(float deltaTime)
    {
        if (growthMesh == null) return;
        int rings = GrowthSegments + 1;
        float alive = 1f - deathTime;
        float worldScale = Mathf.Max(0.001f, Mathf.Abs(growthFilter.transform.lossyScale.x));
        for (int tube = 0; tube < GrowthCount; tube++)
        {
            float phase = tube * 2.399963f, speed = 1.35f + tube * 0.109f;
            for (int ring = 0; ring < rings; ring++)
            {
                float t = ring / (float)GrowthSegments;
                int index = tube * rings + ring;
                // Different frequencies and bend directions keep the tips from moving as rigid horns.
                Vector3 bend = new Vector3(Mathf.Sin(elapsed * speed + phase + t * 1.7f),
                    Mathf.Sin(elapsed * (speed * 0.81f) + phase * 1.73f - t * 2.1f),
                    Mathf.Cos(elapsed * (speed * 1.13f) + phase * 0.67f + t));
                Vector3 target = growthFilter.transform.TransformPoint(restCenters[index] + bend * (rearBend * t * t * alive));
                if (ring == 0 || Vector3.Distance(worldCenters[index], target) > worldScale * 8f)
                { worldCenters[index] = target; growthVelocities[index] = Vector3.zero; }
                else if (deltaTime > 0f)
                    worldCenters[index] = Vector3.SmoothDamp(worldCenters[index], target, ref growthVelocities[index],
                        0.035f + rearLag * t, Mathf.Infinity, deltaTime);
                growthCenters[ring] = growthFilter.transform.InverseTransformPoint(worldCenters[index]);
            }
            growthMesh.SetTube(tube, growthCenters, growthRadii[tube], growthTipRadii[tube]);
        }
        growthMesh.Commit();
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        if (dead) deathTime = Mathf.Min(1f, deathTime + Time.deltaTime / 1.2f);
        float alive = 1f - deathTime;
        float pulse = Mathf.Sin(elapsed * 1.9f) * breathing * alive;
        body.localScale = Vector3.Scale(scale, new Vector3(1f + pulse, 1f - pulse * 0.5f, 1f + pulse));
        body.localPosition = position + Vector3.up * (Mathf.Sin(elapsed * 1.4f) * bobHeight * alive - deathTime * 0.75f);
        body.localRotation = rotation * Quaternion.Euler(Mathf.Sin(elapsed * 0.8f) * 1.5f * alive, 0f,
            Mathf.Sin(elapsed * 1.2f) * 1.7f * alive + deathTime * 28f);
        for (int i = 0; i < eyes.Length; i++)
        {
            if (eyes[i] == null) continue;
            eyes[i].GetPropertyBlock(properties);
            properties.SetColor("_EmissionColor", emission[i] * alive * (1f + 0.08f * Mathf.Sin(elapsed * 2.3f + i)));
            eyes[i].SetPropertyBlock(properties);
        }
    }

    public void Die() { dead = true; }

    private void OnDestroy()
    {
        if (growthMesh == null) return;
        if (growthFilter != null && growthFilter.sharedMesh == growthMesh.Mesh) growthFilter.sharedMesh = growthSource;
        growthMesh.Dispose(); growthMesh = null;
    }
}
