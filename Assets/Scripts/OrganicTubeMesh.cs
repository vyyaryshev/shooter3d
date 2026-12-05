using UnityEngine;
using UnityEngine.Rendering;

// Each ring is a circle in a transported frame: bending never scales its thickness.
public sealed class OrganicTubeMesh
{
    public Mesh Mesh { get; private set; }
    private readonly int segments, sides, stride;
    private readonly Vector3[] vertices, normals;

    public OrganicTubeMesh(int count, int segments, int sides, string name)
    {
        this.segments = segments; this.sides = sides; stride = (segments + 1) * (sides + 1);
        vertices = new Vector3[count * stride]; normals = new Vector3[vertices.Length];
        var uv = new Vector2[vertices.Length]; var indices = new int[count * segments * sides * 6];
        int index = 0;
        for (int tube = 0; tube < count; tube++)
            for (int ring = 0; ring <= segments; ring++)
                for (int side = 0; side <= sides; side++)
                {
                    int v = tube * stride + ring * (sides + 1) + side;
                    uv[v] = new Vector2(side / (float)sides, ring / (float)segments);
                    if (ring == segments || side == sides) continue;
                    int next = v + sides + 1;
                    indices[index++] = v; indices[index++] = v + 1; indices[index++] = next;
                    indices[index++] = v + 1; indices[index++] = next + 1; indices[index++] = next;
                }
        Mesh = new Mesh { name = name, indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        Mesh.MarkDynamic(); Mesh.vertices = vertices; Mesh.normals = normals; Mesh.uv = uv; Mesh.triangles = indices;
    }

    public void SetTube(int tube, Vector3[] centers, float radius, float tipRadius, float fullness = 1f)
    {
        Vector3 previous = Vector3.forward, normal = Vector3.up;
        for (int ring = 0; ring <= segments; ring++)
        {
            Vector3 tangent = centers[Mathf.Min(segments, ring + 1)] - centers[Mathf.Max(0, ring - 1)];
            if (tangent.sqrMagnitude < 0.0000001f) tangent = previous;
            tangent.Normalize();
            if (ring == 0)
                normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            else normal = Quaternion.FromToRotation(previous, tangent) * normal;
            normal = Vector3.ProjectOnPlane(normal, tangent).normalized;
            Vector3 binormal = Vector3.Cross(tangent, normal).normalized;
            float t = ring / (float)segments;
            float thickness = Mathf.Lerp(radius, tipRadius, t * t) * fullness;
            for (int side = 0; side <= sides; side++)
            {
                float angle = side / (float)sides * Mathf.PI * 2f;
                Vector3 radial = normal * Mathf.Cos(angle) + binormal * Mathf.Sin(angle);
                int v = tube * stride + ring * (sides + 1) + side;
                vertices[v] = centers[ring] + radial * thickness; normals[v] = radial;
            }
            previous = tangent;
        }
    }

    public void Commit() { Mesh.vertices = vertices; Mesh.normals = normals; Mesh.RecalculateBounds(); }
    public Mesh Detach() { Mesh mesh = Mesh; Mesh = null; return mesh; }
    public void Dispose()
    {
        if (Mesh == null) return;
        if (Application.isPlaying) Object.Destroy(Mesh); else Object.DestroyImmediate(Mesh);
        Mesh = null;
    }
}
