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
        public int control;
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
    private readonly float[] previousPoses = new float[10];

    public EldritchTendrilDeformation(SkinnedMeshRenderer renderer)
    {
        this.renderer = renderer;
        for (int i = 0; i < previousPoses.Length; i++) previousPoses[i] = float.NaN;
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
        normals = (Vector3[])sourceNormals.Clone();
        tangents = (Vector4[])sourceTangents.Clone();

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
            int control = (side < 0 ? 0 : 5) + chain;
            Vector3 depth = Vector3.Cross(axis, lateral).normalized;
            if (Vector3.Dot(lateral, Vector3.up) < 0f) lateral = -lateral;
            if (Vector3.Dot(depth, forward) < 0f) depth = -depth;
            float directionAngle = (control * 137.50776f + 17f) * Mathf.Deg2Rad;
            branchNames.Add(prefix);
            branchList.Add(new Branch { root = root, axis = axis, length = Vector3.Distance(root, end),
                direction = lateral * Mathf.Cos(directionAngle) + depth * Mathf.Sin(directionAngle),
                variation = 0.85f + chain * 0.05f, control = control });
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
        AddDepthToFlatSections();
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

    public void Apply(float[] poses)
    {
        bool changed = false;
        for (int i = 0; i < previousPoses.Length; i++)
        {
            float value = Mathf.Clamp(poses[i], -1f, 1f);
            if (float.IsNaN(previousPoses[i]) || Mathf.Abs(value - previousPoses[i]) > 0.000001f) changed = true;
            previousPoses[i] = value;
        }
        if (!changed) return;
        for (int v = 0; v < vertices.Length; v++)
        {
            if (starts[v] == starts[v + 1]) continue;
            Quaternion rotation = Quaternion.identity;
            Vector3 point = metricVertices[v];
            if (starts[v] != starts[v + 1])
            {
                Vector3 center = centers[v] * bodyWeights[v], tangent = axes[v] * bodyWeights[v];
                for (int j = starts[v]; j < starts[v + 1]; j++)
                {
                    Influence influence = influences[j]; Branch branch = branches[influence.branch];
                    float pose = previousPoses[branch.control];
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

    private void AddDepthToFlatSections()
    {
        if (sourceNormals.Length != metricVertices.Length) return;
        const int bins = 24;
        int count = branches.Length * bins;
        var mass = new float[count]; var sumY = new float[count]; var sumZ = new float[count];
        var sumYY = new float[count]; var sumZZ = new float[count];
        for (int v = 0; v < metricVertices.Length; v++)
            for (int j = starts[v]; j < starts[v + 1]; j++)
            {
                Influence influence = influences[j]; Branch branch = branches[influence.branch];
                int bin = influence.branch * bins + Mathf.Min(bins - 1, (int)(influence.along * bins));
                Vector3 lateral = Vector3.Cross(Vector3.forward, branch.axis).normalized;
                float y = Vector3.Dot(metricVertices[v] - branch.root, lateral), z = metricVertices[v].z;
                float w = influence.weight;
                mass[bin] += w; sumY[bin] += y * w; sumZ[bin] += z * w;
                sumYY[bin] += y * y * w; sumZZ[bin] += z * z * w;
            }
        var padding = new float[count];
        for (int bin = 0; bin < count; bin++)
        {
            if (mass[bin] < 5f) continue;
            float width = Mathf.Sqrt(Mathf.Max(0f, sumYY[bin] / mass[bin] - Mathf.Pow(sumY[bin] / mass[bin], 2f)));
            float depth = Mathf.Sqrt(Mathf.Max(0f, sumZZ[bin] / mass[bin] - Mathf.Pow(sumZ[bin] / mass[bin], 2f)));
            padding[bin] = Mathf.Clamp(width * 0.8f - depth, 0f, 0.04f);
        }
        for (int branch = 0; branch < branches.Length; branch++)
            for (int bin = 0; bin < bins; bin++)
            {
                int index = branch * bins + bin;
                if (mass[index] >= 5f) continue;
                int left = bin - 1, right = bin + 1;
                while (left >= 0 && mass[branch * bins + left] < 5f) left--;
                while (right < bins && mass[branch * bins + right] < 5f) right++;
                if (left >= 0 && right < bins)
                    padding[index] = Mathf.Lerp(padding[branch * bins + left], padding[branch * bins + right], (bin - left) / (float)(right - left));
                else if (left >= 0) padding[index] = padding[branch * bins + left];
                else if (right < bins) padding[index] = padding[branch * bins + right];
            }
        // Welded normals keep duplicated UV/seam vertices together when giving ribbons depth.
        var welded = new Dictionary<Vector3Int, Vector3>();
        var keys = new Vector3Int[metricVertices.Length];
        for (int v = 0; v < metricVertices.Length; v++)
        {
            keys[v] = Vector3Int.RoundToInt(metricVertices[v] * 100000f);
            welded.TryGetValue(keys[v], out Vector3 normal);
            welded[keys[v]] = normal + Vector3.Scale(sourceNormals[v], inverseScale).normalized;
        }
        for (int v = 0; v < metricVertices.Length; v++)
        {
            float amount = 0f;
            for (int j = starts[v]; j < starts[v + 1]; j++)
            {
                Influence influence = influences[j];
                float location = influence.along * (bins - 1);
                int lower = Mathf.FloorToInt(location), upper = Mathf.Min(bins - 1, lower + 1);
                amount += Mathf.Lerp(padding[influence.branch * bins + lower], padding[influence.branch * bins + upper], location - lower) * influence.weight;
            }
            Vector3 normal = welded[keys[v]].normalized;
            if (normal.sqrMagnitude < 0.01f) normal = Vector3.Scale(sourceNormals[v], inverseScale).normalized;
            metricVertices[v] += Vector3.forward * (normal.z * amount);
        }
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
