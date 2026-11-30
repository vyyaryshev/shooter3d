using System;
using System.Collections.Generic;
using UnityEngine;

// Rotating each cross-section as a unit avoids the narrowing of blended vertex offsets.
internal sealed class EldritchTendrilDeformation : IDisposable
{
    private struct Branch
    {
        public Vector3 root, axis, direction;
        public float length, variation;
        public int group;
    }
    private struct Influence
    {
        public int branch;
        public float along, weight;
    }

    private readonly SkinnedMeshRenderer renderer;
    private readonly Mesh source, working;
    private readonly Vector3[] metricVertices, vertices, normals, sourceNormals;
    private readonly Vector4[] tangents, sourceTangents;
    private readonly Vector3 metricScale, inverseScale;
    private readonly Branch[] branches;
    private readonly Influence[] influences;
    private readonly int[] starts;
    private readonly Vector3[] centers, axes;
    private readonly float[] bodyWeights;
    private float previousA = float.NaN, previousB = float.NaN;

    public EldritchTendrilDeformation(SkinnedMeshRenderer renderer)
    {
        this.renderer = renderer;
        source = renderer.sharedMesh;
        working = UnityEngine.Object.Instantiate(source);
        working.name = "Eldritch Tendrils (Preserved Thickness)";
        working.ClearBlendShapes();
        working.MarkDynamic();
        renderer.sharedMesh = working;
        Vector3 scale = renderer.transform.lossyScale;
        float largest = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z), 0.00001f);
        metricScale = new Vector3(SafeScale(scale.x / largest), SafeScale(scale.y / largest), SafeScale(scale.z / largest));
        inverseScale = new Vector3(1f / metricScale.x, 1f / metricScale.y, 1f / metricScale.z);
        vertices = source.vertices;
        metricVertices = new Vector3[vertices.Length];
        for (int i = 0; i < vertices.Length; i++) metricVertices[i] = Vector3.Scale(vertices[i], metricScale);
        sourceNormals = source.normals;
        sourceTangents = source.tangents;
        normals = new Vector3[sourceNormals.Length];
        tangents = new Vector4[sourceTangents.Length];

        Transform[] bones = renderer.bones;
        Matrix4x4[] bindposes = source.bindposes;
        var branchList = new List<Branch>();
        var branchNames = new List<string>();
        for (int i = 0; i < bones.Length; i++)
        {
            string name = bones[i].name;
            if (!name.Contains("Tendril") || !name.EndsWith("_0")) continue;
            string prefix = name.Substring(0, name.Length - 1);
            int last = Array.FindIndex(bones, bone => bone.name == prefix + "3");
            if (last < 0) continue;
            int side = name.StartsWith("Left") ? -1 : 1;
            int numberStart = name.IndexOf("Tendril", StringComparison.Ordinal) + 7;
            int chain = int.Parse(name.Substring(numberStart, name.LastIndexOf('_') - numberStart));
            Vector3 root = Vector3.Scale(bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero), metricScale);
            Vector3 end = Vector3.Scale(bindposes[last].inverse.MultiplyPoint3x4(Vector3.zero), metricScale);
            Vector3 axis = (end - root).normalized;
            Vector3 forward = Vector3.Scale(Vector3.forward, metricScale).normalized;
            Vector3 lateral = Vector3.Cross(forward, axis).normalized;
            float bendSide = chain % 2 == 0 ? 1f : -1f;
            branchNames.Add(prefix);
            branchList.Add(new Branch { root = root, axis = axis, length = Vector3.Distance(root, end),
                direction = (lateral * bendSide + forward * (side * 0.7f)).normalized,
                variation = 0.85f + chain * 0.05f, group = (chain + (side < 0 ? 0 : 1)) % 2 });
        }
        branches = branchList.ToArray();
        var boneBranches = new int[bones.Length];
        for (int b = 0; b < bones.Length; b++)
            boneBranches[b] = branchNames.FindIndex(prefix => bones[b].name.StartsWith(prefix, StringComparison.Ordinal));
        BoneWeight[] weights = source.boneWeights;
        var influenceList = new List<Influence>();
        starts = new int[vertices.Length + 1];
        centers = new Vector3[vertices.Length]; axes = new Vector3[vertices.Length]; bodyWeights = new float[vertices.Length];
        for (int v = 0; v < vertices.Length; v++)
        {
            starts[v] = influenceList.Count;
            BoneWeight w = weights[v];
            AddInfluence(influenceList, v, boneBranches[w.boneIndex0], w.weight0);
            AddInfluence(influenceList, v, boneBranches[w.boneIndex1], w.weight1);
            AddInfluence(influenceList, v, boneBranches[w.boneIndex2], w.weight2);
            AddInfluence(influenceList, v, boneBranches[w.boneIndex3], w.weight3);
            float total = 0f;
            for (int j = starts[v]; j < influenceList.Count; j++)
            {
                Influence influence = influenceList[j]; Branch branch = branches[influence.branch];
                centers[v] += (branch.root + branch.axis * (branch.length * influence.along)) * influence.weight;
                axes[v] += branch.axis * influence.weight; total += influence.weight;
            }
            if (total > 0f) centers[v] /= total;
            axes[v].Normalize(); bodyWeights[v] = Mathf.Clamp01(1f - total);
        }
        starts[vertices.Length] = influenceList.Count;
        influences = influenceList.ToArray();
    }

    private static float SafeScale(float value) => Mathf.Abs(value) < 0.00001f ? 0.00001f : value;

    private void AddInfluence(List<Influence> list, int vertex, int branch, float weight)
    {
        if (branch < 0 || weight <= 0f) return;
        // Merge the joints of the same tendril into one section frame.
        for (int i = starts[vertex]; i < list.Count; i++)
            if (list[i].branch == branch)
            {
                Influence existing = list[i]; existing.weight += weight; list[i] = existing; return;
            }
        Branch profile = branches[branch];
        float along = Mathf.Clamp01(Vector3.Dot(metricVertices[vertex] - profile.root, profile.axis) / Mathf.Max(0.00001f, profile.length));
        list.Add(new Influence { branch = branch, along = along, weight = weight });
    }

    public void Apply(float curlA, float curlB)
    {
        curlA = Mathf.Clamp(curlA, -1f, 1f); curlB = Mathf.Clamp(curlB, -1f, 1f);
        if (Mathf.Abs(curlA - previousA) < 0.000001f && Mathf.Abs(curlB - previousB) < 0.000001f) return;
        previousA = curlA; previousB = curlB;
        for (int v = 0; v < vertices.Length; v++)
        {
            Quaternion rotation = Quaternion.identity;
            Vector3 point = metricVertices[v];
            if (starts[v] != starts[v + 1])
            {
                Vector3 center = centers[v] * bodyWeights[v], tangent = axes[v] * bodyWeights[v];
                for (int j = starts[v]; j < starts[v + 1]; j++)
                {
                    Influence influence = influences[j]; Branch branch = branches[influence.branch];
                    float pose = branch.group == 0 ? curlA : curlB;
                    Section(branch, influence.along, pose, out Vector3 target, out Vector3 direction);
                    center += target * influence.weight; tangent += direction * influence.weight;
                }
                // Blend center lines, then apply ONE unit rotation. Never average scaled section offsets.
                rotation = Quaternion.FromToRotation(axes[v], tangent.normalized);
                point = center + rotation * (point - centers[v]);
            }
            vertices[v] = Vector3.Scale(point, inverseScale);
            if (v < normals.Length)
            {
                Vector3 metricNormal = Vector3.Scale(sourceNormals[v], inverseScale);
                normals[v] = Vector3.Scale(rotation * metricNormal, metricScale).normalized;
            }
            if (v < tangents.Length)
            {
                Vector4 original = sourceTangents[v];
                Vector3 metricTangent = Vector3.Scale(new Vector3(original.x, original.y, original.z), metricScale);
                Vector3 local = Vector3.Scale(rotation * metricTangent, inverseScale).normalized;
                tangents[v] = new Vector4(local.x, local.y, local.z, original.w);
            }
        }
        working.vertices = vertices;
        if (normals.Length == vertices.Length) working.normals = normals;
        if (tangents.Length == vertices.Length) working.tangents = tangents;
        working.RecalculateBounds();
    }

    private static void Section(Branch branch, float along, float pose, out Vector3 position, out Vector3 tangent)
    {
        float angle = (pose < 0f ? -42f : -22f) * pose * branch.variation * Mathf.Deg2Rad;
        if (Mathf.Abs(angle) < 0.000001f)
        {
            position = branch.root + branch.axis * (branch.length * along); tangent = branch.axis; return;
        }
        float extension = Mathf.Max(0f, pose) * 0.1f;
        float axial = branch.length * (Mathf.Sin(angle * along) / angle + extension * along * along);
        float bend = branch.length * (1f - Mathf.Cos(angle * along)) / angle;
        position = branch.root + branch.axis * axial + branch.direction * bend;
        tangent = branch.axis * (Mathf.Cos(angle * along) + 2f * extension * along) + branch.direction * Mathf.Sin(angle * along);
    }

    public void Dispose()
    {
        if (renderer != null && renderer.sharedMesh == working) renderer.sharedMesh = source;
        if (working == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(working);
        else UnityEngine.Object.DestroyImmediate(working);
    }
}
