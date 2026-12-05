using UnityEngine;

[DisallowMultipleComponent]
public sealed class SphereBossMotion : MonoBehaviour
{
    [SerializeField] private Transform body;
    [SerializeField] private Renderer[] eyes = new Renderer[0];
    [SerializeField, Min(0f)] private float breathing = 0.025f;
    [SerializeField, Min(0f)] private float bobHeight = 0.045f;
    private Vector3 position, scale;
    private Quaternion rotation;
    private MaterialPropertyBlock properties;
    private Color[] emission;
    private float elapsed, deathTime;
    private bool dead;

    private void Awake()
    {
        if (body == null) { Debug.LogError("Assign the sphere boss body.", this); enabled = false; return; }
        position = body.localPosition; scale = body.localScale; rotation = body.localRotation;
        properties = new MaterialPropertyBlock(); emission = new Color[eyes.Length];
        for (int i = 0; i < eyes.Length; i++)
            if (eyes[i] != null) emission[i] = eyes[i].sharedMaterial.GetColor("_EmissionColor");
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
}
