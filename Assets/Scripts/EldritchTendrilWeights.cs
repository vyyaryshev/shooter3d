using System.Collections.Generic;
using UnityEngine;

internal static class EldritchTendrilWeights
{
    // The generated rig uses nearest bones. A curled appendage can consequently
    // cross several unrelated chains. Keep each connected outer surface coherent.
    public static float[,] Build(Mesh mesh, int[] boneBranches, int branchCount, float outerStart)
    {
        if (branchCount == 0) return new float[mesh.vertexCount, 0];
        Vector3[] vertices = mesh.vertices;
        BoneWeight[] original = mesh.boneWeights;
        var ids = new int[vertices.Length]; var welded = new Dictionary<Vector3Int, int>();
        var points = new List<Vector3>(); var links = new List<HashSet<int>>(); var representatives = new List<int>();
        for (int v = 0; v < vertices.Length; v++)
        {
            Vector3Int key = Vector3Int.RoundToInt(vertices[v] * 100000f);
            if (!welded.TryGetValue(key, out int node))
            {
                node = points.Count; welded.Add(key, node); points.Add(vertices[v]);
                links.Add(new HashSet<int>()); representatives.Add(v);
            }
            ids[v] = node;
        }
        int[] triangles = mesh.triangles;
        for (int t = 0; t < triangles.Length; t += 3)
            for (int e = 0; e < 3; e++)
            {
                int a = ids[triangles[t + e]], b = ids[triangles[t + (e + 1) % 3]];
                if (a == b) continue;
                links[a].Add(b); links[b].Add(a);
            }
        var values = new float[points.Count, branchCount];
        for (int n = 0; n < points.Count; n++)
        {
            BoneWeight w = original[representatives[n]];
            Add(values, n, boneBranches[w.boneIndex0], w.weight0);
            Add(values, n, boneBranches[w.boneIndex1], w.weight1);
            Add(values, n, boneBranches[w.boneIndex2], w.weight2);
            Add(values, n, boneBranches[w.boneIndex3], w.weight3);
        }
        var visited = new bool[points.Count]; var fixedNodes = new bool[points.Count];
        float innerStart = outerStart * 0.35f;
        for (int n = 0; n < points.Count; n++)
            fixedNodes[n] = Mathf.Abs(points[n].x) <= innerStart;
        var queue = new Queue<int>(); var island = new List<int>();
        for (int seed = 0; seed < points.Count; seed++)
        {
            if (visited[seed] || Mathf.Abs(points[seed].x) < outerStart) continue;
            queue.Enqueue(seed); visited[seed] = true; island.Clear();
            var votes = new float[branchCount];
            while (queue.Count > 0)
            {
                int n = queue.Dequeue(); island.Add(n);
                // The attachment is more reliable than the height of a curled tip.
                float vote = Mathf.Abs(points[n].x) < outerStart + 0.12f ? 8f : 1f;
                for (int b = 0; b < branchCount; b++) votes[b] += values[n, b] * vote;
                foreach (int neighbor in links[n])
                {
                    if (visited[neighbor] || Mathf.Abs(points[neighbor].x) < outerStart) continue;
                    visited[neighbor] = true; queue.Enqueue(neighbor);
                }
            }
            int owner = 0;
            for (int b = 1; b < branchCount; b++) if (votes[b] > votes[owner]) owner = b;
            if (votes[owner] < 0.00001f)
            {
                foreach (int n in island) fixedNodes[n] = true;
                continue;
            }
            foreach (int n in island)
            {
                fixedNodes[n] = true;
                for (int b = 0; b < branchCount; b++) values[n, b] = b == owner ? 1f : 0f;
            }
        }
        var neighbors = new int[points.Count][]; var conductance = new float[points.Count][];
        var conductanceSum = new float[points.Count];
        for (int n = 0; n < points.Count; n++)
        {
            neighbors[n] = new int[links[n].Count]; links[n].CopyTo(neighbors[n]);
            conductance[n] = new float[neighbors[n].Length];
            for (int i = 0; i < neighbors[n].Length; i++)
            {
                // Tiny triangles need the same spatial smoothness as larger ones.
                float value = 1f / Mathf.Max((points[n] - points[neighbors[n][i]]).sqrMagnitude, 0.00000001f);
                conductance[n][i] = value; conductanceSum[n] += value;
            }
        }
        var scratch = new float[points.Count, branchCount];
        for (int iteration = 0; iteration < 160; iteration++)
        {
            for (int n = 0; n < points.Count; n++)
            {
                if (fixedNodes[n] || links[n].Count == 0) continue;
                for (int b = 0; b < branchCount; b++)
                {
                    float value = 0f;
                    for (int i = 0; i < neighbors[n].Length; i++) value += values[neighbors[n][i], b] * conductance[n][i];
                    scratch[n, b] = value / conductanceSum[n];
                }
            }
            for (int n = 0; n < points.Count; n++)
                if (!fixedNodes[n] && links[n].Count > 0)
                    for (int b = 0; b < branchCount; b++) values[n, b] = scratch[n, b];
        }
        var result = new float[vertices.Length, branchCount];
        for (int v = 0; v < vertices.Length; v++)
            for (int b = 0; b < branchCount; b++) result[v, b] = values[ids[v], b];
        return result;
    }

    private static void Add(float[,] values, int node, int branch, float weight)
    {
        if (branch >= 0 && weight > 0f) values[node, branch] += weight;
    }
}
