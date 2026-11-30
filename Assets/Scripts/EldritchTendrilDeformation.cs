using System;
using System.Collections.Generic;
using UnityEngine;

// Rotating each cross-section as a unit avoids the narrowing of blended vertex offsets.
internal sealed class EldritchTendrilDeformation : IDisposable
{
    private const float MaxShellExpansion = 0.1f;
    private const float ShellInset = 0.0002f;
    private struct Branch
    {
        public Vector3 root, axis, direction;
        public float length, variation, tipCurvatureBudget;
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
    private readonly Vector3[] shellVertices, shellNormals;
    private readonly Vector4[] shellTangents;
    private readonly Vector3 metricScale, inverseScale;
    private readonly Branch[] branches;
    private readonly Influence[] influences;
    private readonly int[] starts;
    private readonly Vector3[] centers, axes;
    private readonly float[] bodyWeights;
    private readonly float[] visibleRadii, depthRadii, depthPadding, depthSigns, sideSigns;
    private readonly List<Vector3> shellNormalCache = new List<Vector3>();
    private readonly bool hasSurface;
    private readonly float[] previousPoses = new float[10];
    private Vector3 previousCamera = new Vector3(float.NaN, 0f, 0f);
    private Vector3 previousViewDirection;
    private bool previousHasCamera;

    public EldritchTendrilDeformation(SkinnedMeshRenderer renderer)
    {
        this.renderer = renderer;
        for (int i = 0; i < previousPoses.Length; i++) previousPoses[i] = float.NaN;
        source = renderer.sharedMesh;
        hasSurface = source.subMeshCount > 0 && source.GetIndexCount(0) > 0;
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
        visibleRadii = new float[vertices.Length]; depthRadii = new float[vertices.Length];
        depthPadding = new float[vertices.Length]; depthSigns = new float[vertices.Length];
        sideSigns = new float[vertices.Length];
        AddDepthToFlatSections();
        LimitTipCurvature();
        shellVertices = new Vector3[vertices.Length * 2];
        shellNormals = normals.Length == vertices.Length ? new Vector3[vertices.Length * 2] : Array.Empty<Vector3>();
        shellTangents = tangents.Length == vertices.Length ? new Vector4[vertices.Length * 2] : Array.Empty<Vector4>();
        for (int v = 0; v < vertices.Length; v++)
        {
            shellVertices[v] = shellVertices[v + vertices.Length] = vertices[v];
            if (shellNormals.Length > 0) { shellNormals[v] = normals[v]; shellNormals[v + vertices.Length] = -normals[v]; }
            if (shellTangents.Length > 0)
            {
                shellTangents[v] = tangents[v]; Vector4 back = tangents[v]; back.w = -back.w;
                shellTangents[v + vertices.Length] = back;
            }
        }
        BuildThicknessShell();
    }

    private static float SafeScale(float value) => Mathf.Abs(value) < 0.00001f ? 0.00001f : value;

    private void LimitTipCurvature()
    {
        var radii = new float[branches.Length];
        for (int v = 0; v < metricVertices.Length; v++)
            for (int j = starts[v]; j < starts[v + 1]; j++)
            {
                Influence influence = influences[j];
                if (influence.along < 0.5f) continue;
                Branch branch = branches[influence.branch];
                float radius = Mathf.Abs(Vector3.Dot(metricVertices[v] - branch.root, branch.direction));
                // Include the maximum camera-facing shell expansion on either surface.
                radii[influence.branch] = Mathf.Max(radii[influence.branch], radius + MaxShellExpansion + ShellInset);
            }
        for (int b = 0; b < branches.Length; b++)
        {
            Branch branch = branches[b];
            float inverseRadius = branch.length / Mathf.Max(radii[b], 0.00001f);
            float baseCurvature = 42f * branch.variation * Mathf.Deg2Rad;
            // A bent offset surface folds when curvature * radius reaches 1.
            // Keep a margin, and limit additional longitudinal compression to 15%.
            branch.tipCurvatureBudget = Mathf.Max(0f, Mathf.Min(0.15f * inverseRadius, 0.75f * inverseRadius - baseCurvature));
            branches[b] = branch;
        }
    }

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

    public void Apply(float[] poses, Camera viewCamera)
    {
        bool changed = false;
        for (int i = 0; i < previousPoses.Length; i++)
        {
            float value = Mathf.Clamp(poses[i], -1f, 1f);
            if (float.IsNaN(previousPoses[i]) || Mathf.Abs(value - previousPoses[i]) > 0.000001f) changed = true;
            previousPoses[i] = value;
        }
        bool hasCamera = viewCamera != null;
        Vector3 cameraPoint = hasCamera ? Vector3.Scale(renderer.transform.InverseTransformPoint(viewCamera.transform.position), metricScale) : Vector3.zero;
        Vector3 viewDirection = hasCamera && viewCamera.orthographic
            ? Vector3.Scale(renderer.transform.worldToLocalMatrix.MultiplyVector(-viewCamera.transform.forward), metricScale).normalized : Vector3.zero;
        if (hasCamera != previousHasCamera || (hasCamera && (float.IsNaN(previousCamera.x)
            || (cameraPoint - previousCamera).sqrMagnitude > 0.0000001f || (viewDirection - previousViewDirection).sqrMagnitude > 0.0000001f))) changed = true;
        previousHasCamera = hasCamera; previousCamera = cameraPoint; previousViewDirection = viewDirection;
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
            Vector3 centerPoint = point;
            Vector3 shellDirection = rotation * Vector3.forward;
            float shellSign = depthSigns[v], shellPadding = depthPadding[v], shellExtra = 0f;
            if (hasCamera && Mathf.Abs(visibleRadii[v] - depthRadii[v]) > 0.0001f)
            {
                Vector3 tangent = rotation * axes[v];
                bool narrowDepth = visibleRadii[v] > depthRadii[v];
                Vector3 narrowAxis = narrowDepth ? Vector3.ProjectOnPlane(Vector3.forward, axes[v]).normalized
                    : Vector3.Cross(Vector3.forward, axes[v]).normalized;
                Vector3 depth = rotation * narrowAxis;
                float sign = narrowDepth ? depthSigns[v] : sideSigns[v];
                float majorRadius = Mathf.Max(visibleRadii[v], depthRadii[v]);
                float minorRadius = Mathf.Min(visibleRadii[v], depthRadii[v]);
                Vector3 view = viewDirection.sqrMagnitude > 0f ? viewDirection : (cameraPoint - point).normalized;
                Vector3 screenWidth = Vector3.Cross(view, tangent).normalized;
                if (screenWidth.sqrMagnitude < 0.01f) screenWidth = depth;
                float narrowProjection = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(screenWidth, depth)));
                float wideProjection = Mathf.Sqrt(Mathf.Max(0f, 1f - narrowProjection * narrowProjection));
                float currentWidth = Mathf.Sqrt(majorRadius * majorRadius * wideProjection * wideProjection
                    + minorRadius * minorRadius * narrowProjection * narrowProjection) + (narrowDepth ? depthPadding[v] : 0f) * narrowProjection;
                float extraDepth = narrowProjection > 0.0001f ? (majorRadius - currentWidth) / narrowProjection : 0f;
                shellDirection = depth; shellSign = sign;
                shellPadding = narrowDepth ? depthPadding[v] : 0f;
                shellExtra = Mathf.Clamp(extraDepth, 0f, MaxShellExpansion);
                point += depth * (sign * shellExtra);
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
            Vector3 backPoint = centerPoint - shellDirection * (shellSign * (shellExtra + 2f * shellPadding));
            Vector3 metricNormalForBack = v < sourceNormals.Length
                ? rotation * Vector3.Scale(sourceNormals[v], inverseScale).normalized : shellDirection;
            backPoint -= metricNormalForBack * (ShellInset * (1f - bodyWeights[v]));
            shellVertices[v] = vertices[v]; shellVertices[v + vertices.Length] = Vector3.Scale(backPoint, inverseScale);
            if (shellNormals.Length > 0) { shellNormals[v] = normals[v]; shellNormals[v + vertices.Length] = -normals[v]; }
            if (shellTangents.Length > 0)
            {
                shellTangents[v] = tangents[v]; Vector4 back = tangents[v]; back.w = -back.w;
                shellTangents[v + vertices.Length] = back;
            }
        }
        working.vertices = shellVertices;
        if (shellNormals.Length > 0) working.normals = shellNormals;
        if (shellTangents.Length > 0) working.tangents = shellTangents;
        if (hasSurface && shellNormals.Length > 0)
        {
            working.RecalculateNormals();
            working.GetNormals(shellNormalCache);
            for (int v = 0; v < vertices.Length; v++)
                if (starts[v] == starts[v + 1]) shellNormalCache[v] = sourceNormals[v];
            working.SetNormals(shellNormalCache);
        }
        working.RecalculateBounds();
    }

    private struct ShellEdge { public int a, b, count; }

    private void BuildThicknessShell()
    {
        int count = vertices.Length;
        working.indexFormat = count * 2 > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : source.indexFormat;
        working.vertices = shellVertices;
        if (shellNormals.Length > 0) working.normals = shellNormals;
        if (shellTangents.Length > 0) working.tangents = shellTangents;
        BoneWeight[] originalWeights = source.boneWeights;
        var weights = new BoneWeight[count * 2];
        Array.Copy(originalWeights, weights, count); Array.Copy(originalWeights, 0, weights, count, count);
        working.boneWeights = weights;
        for (int channel = 0; channel < 8; channel++)
        {
            var uv = new List<Vector4>(); source.GetUVs(channel, uv);
            if (uv.Count != count) continue;
            uv.AddRange(uv.ToArray()); working.SetUVs(channel, uv);
        }
        Color32[] colors = source.colors32;
        if (colors.Length == count)
        {
            var doubled = new Color32[count * 2]; Array.Copy(colors, doubled, count); Array.Copy(colors, 0, doubled, count, count);
            working.colors32 = doubled;
        }
        var welded = new Dictionary<Vector3Int, int>(); var ids = new int[count];
        for (int v = 0; v < count; v++)
        {
            Vector3Int key = Vector3Int.RoundToInt(vertices[v] * 100000f);
            if (!welded.TryGetValue(key, out int id)) { id = welded.Count; welded.Add(key, id); }
            ids[v] = id;
        }
        working.subMeshCount = source.subMeshCount;
        for (int submesh = 0; submesh < source.subMeshCount; submesh++)
        {
            int[] original = source.GetTriangles(submesh);
            var triangles = new List<int>(original); var edges = new Dictionary<long, ShellEdge>();
            for (int i = 0; i < original.Length; i += 3)
            {
                int a = original[i], b = original[i + 1], c = original[i + 2];
                if ((1f - bodyWeights[a]) + (1f - bodyWeights[b]) + (1f - bodyWeights[c]) < 0.15f) continue;
                triangles.Add(a + count); triangles.Add(c + count); triangles.Add(b + count);
                AddShellEdge(edges, ids, a, b); AddShellEdge(edges, ids, b, c); AddShellEdge(edges, ids, c, a);
            }
            foreach (ShellEdge edge in edges.Values)
            {
                if (edge.count != 1) continue;
                triangles.Add(edge.a); triangles.Add(edge.b); triangles.Add(edge.a + count);
                triangles.Add(edge.b); triangles.Add(edge.b + count); triangles.Add(edge.a + count);
            }
            working.SetTriangles(triangles, submesh, false);
        }
    }

    private static void AddShellEdge(Dictionary<long, ShellEdge> edges, int[] ids, int a, int b)
    {
        int first = ids[a], second = ids[b];
        if (first == second) return;
        if (first > second) { int swap = first; first = second; second = swap; }
        long key = ((long)first << 32) | (uint)second;
        if (!edges.TryGetValue(key, out ShellEdge edge)) edge = new ShellEdge { a = a, b = b };
        edge.count++; edges[key] = edge;
    }

    private void AddDepthToFlatSections()
    {
        if (sourceNormals.Length != metricVertices.Length) return;
        const int bins = 24;
        int count = branches.Length * bins;
        var mass = new float[count]; var sumY = new float[count]; var sumZ = new float[count];
        var sumYY = new float[count]; var sumZZ = new float[count];
        var minY = new float[count]; var maxY = new float[count]; var minZ = new float[count]; var maxZ = new float[count];
        for (int bin = 0; bin < count; bin++) { minY[bin] = minZ[bin] = float.PositiveInfinity; maxY[bin] = maxZ[bin] = float.NegativeInfinity; }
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
                minY[bin] = Mathf.Min(minY[bin], y); maxY[bin] = Mathf.Max(maxY[bin], y);
                minZ[bin] = Mathf.Min(minZ[bin], z); maxZ[bin] = Mathf.Max(maxZ[bin], z);
            }
        var padding = new float[count];
        var widths = new float[count]; var depths = new float[count];
        for (int bin = 0; bin < count; bin++)
        {
            if (mass[bin] < 5f) continue;
            float width = Mathf.Sqrt(Mathf.Max(0f, sumYY[bin] / mass[bin] - Mathf.Pow(sumY[bin] / mass[bin], 2f)));
            float depth = Mathf.Sqrt(Mathf.Max(0f, sumZZ[bin] / mass[bin] - Mathf.Pow(sumZ[bin] / mass[bin], 2f)));
            padding[bin] = Mathf.Clamp(width * 0.8f - depth, 0f, 0.04f);
            widths[bin] = (maxY[bin] - minY[bin]) * 0.5f;
            depths[bin] = (maxZ[bin] - minZ[bin]) * 0.5f;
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
                int closest = left >= 0 && (right >= bins || bin - left < right - bin) ? left : right;
                if (closest >= 0 && closest < bins)
                {
                    widths[index] = widths[branch * bins + closest]; depths[index] = depths[branch * bins + closest];
                }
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
                visibleRadii[v] += Mathf.Lerp(widths[influence.branch * bins + lower], widths[influence.branch * bins + upper], location - lower) * influence.weight;
                depthRadii[v] += Mathf.Lerp(depths[influence.branch * bins + lower], depths[influence.branch * bins + upper], location - lower) * influence.weight;
            }
            Vector3 normal = welded[keys[v]].normalized;
            if (normal.sqrMagnitude < 0.01f) normal = Vector3.Scale(sourceNormals[v], inverseScale).normalized;
            depthSigns[v] = normal.z;
            sideSigns[v] = Vector3.Dot(normal, Vector3.Cross(Vector3.forward, axes[v]).normalized);
            depthPadding[v] = amount;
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
        float heading = angle * along;
        const float tipStart = 0.55f;
        if (along > tipStart)
        {
            // Continue the centre line with stronger distal curvature. Rotate each section
            // with its tangent so the tip bends without scaling its cross-section.
            float extraCurvature = Mathf.Min(45f * branch.variation * Mathf.Deg2Rad / (1f - tipStart), branch.tipCurvatureBudget);
            float tipCurvature = angle - pose * extraCurvature;
            float startHeading = angle * tipStart;
            float distance = along - tipStart;
            heading = startHeading + tipCurvature * distance;
            float tipAxial, tipBend;
            if (Mathf.Abs(tipCurvature) < 0.00001f)
            {
                tipAxial = distance * Mathf.Cos(startHeading);
                tipBend = distance * Mathf.Sin(startHeading);
            }
            else
            {
                tipAxial = (Mathf.Sin(heading) - Mathf.Sin(startHeading)) / tipCurvature;
                tipBend = (Mathf.Cos(startHeading) - Mathf.Cos(heading)) / tipCurvature;
            }
            axial = branch.length * (Mathf.Sin(startHeading) / angle + tipAxial + extension * along * along);
            bend = branch.length * ((1f - Mathf.Cos(startHeading)) / angle + tipBend);
        }
        position = branch.root + branch.axis * axial + branch.direction * bend;
        tangent = branch.axis * (Mathf.Cos(heading) + 2f * extension * along) + branch.direction * Mathf.Sin(heading);
    }

    public void Dispose()
    {
        if (renderer != null && renderer.sharedMesh == working) renderer.sharedMesh = source;
        if (working == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(working);
        else UnityEngine.Object.DestroyImmediate(working);
    }
}
