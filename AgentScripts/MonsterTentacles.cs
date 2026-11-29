using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MonsterTentacles
{
    private const string PrefabPath = "Assets/Prefabs/monster.prefab";
    private const string MeshPath = "Assets/Prefabs/MonsterTentaclesMesh.asset";

    public static string Inspect()
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (asset == null) throw new InvalidOperationException("monster prefab missing");
        string report = "Prefab: " + PrefabPath;
        foreach (Transform child in asset.GetComponentsInChildren<Transform>(true))
            report += "\n" + child.name + " local=" + child.localPosition + " scale=" + child.localScale;
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        report += "\nOpen prefab: " + (stage == null ? "none" : stage.assetPath + " dirty=" + stage.scene.isDirty);
        return report;
    }

    public static string Build()
    {
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.assetPath == PrefabPath)
        {
            if (stage.scene.isDirty)
                throw new InvalidOperationException("Save monster Prefab Mode before applying the builder.");
            StageUtility.GoToMainStage();
        }
        if (AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath) != null)
            throw new InvalidOperationException("Tentacle mesh already exists; inspect before replacing it.");
        Directory.CreateDirectory("Temp/MonsterTentaclesBackup");
        File.Copy(PrefabPath, "Temp/MonsterTentaclesBackup/monster.prefab", true);
        File.Copy(PrefabPath + ".meta", "Temp/MonsterTentaclesBackup/monster.prefab.meta", true);
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Transform body = root.transform.Find("tentakels");
            if (body == null || body.GetComponent<MeshRenderer>() == null)
                throw new InvalidOperationException("Expected sphere tentakels was not found.");
            if (body.Find("Tentacles") != null)
                throw new InvalidOperationException("Tentacles already exist.");
            Mesh mesh = CreateMesh();
            AssetDatabase.CreateAsset(mesh, MeshPath);
            GameObject tentacles = new GameObject("Tentacles");
            tentacles.transform.SetParent(body, false);
            tentacles.AddComponent<MeshFilter>().sharedMesh = mesh;
            tentacles.AddComponent<MeshRenderer>().sharedMaterial = body.GetComponent<MeshRenderer>().sharedMaterial;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool saved);
            if (!saved) throw new InvalidOperationException("Could not save monster prefab.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        string preview = RenderPreview();
        var opened = PrefabStageUtility.OpenPrefab(PrefabPath);
        Selection.activeGameObject = opened.prefabContentsRoot.transform.Find("tentakels").gameObject;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.FrameSelected();
        return "Added 8 curved tapered tentacles to the sphere. " + preview;
    }

    private static Mesh CreateMesh()
    {
        const int count = 8, segments = 20, sides = 10;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var uv = new List<Vector2>();
        for (int arm = 0; arm < count; arm++)
        {
            float angle = arm * Mathf.PI * 2f / count;
            Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 sideways = new Vector3(-outward.z, 0f, outward.x);
            float length = 1.35f + 0.2f * Mathf.Sin(arm * 1.7f);
            int start = vertices.Count;
            for (int ring = 0; ring <= segments; ring++)
            {
                float t = ring / (float)segments;
                Vector3 center = Center(t, outward, sideways, length, arm);
                Vector3 tangent = (Center(Mathf.Min(1f, t + 0.01f), outward, sideways, length, arm)
                    - Center(Mathf.Max(0f, t - 0.01f), outward, sideways, length, arm)).normalized;
                Vector3 right = Vector3.Cross(tangent, sideways).normalized;
                Vector3 up = Vector3.Cross(tangent, right).normalized;
                float radius = Mathf.Lerp(0.105f, 0.005f, Mathf.Pow(t, 0.8f));
                for (int side = 0; side <= sides; side++)
                {
                    float a = side * Mathf.PI * 2f / sides;
                    vertices.Add(center + radius * (right * Mathf.Cos(a) + up * Mathf.Sin(a)));
                    uv.Add(new Vector2(side / (float)sides, t * 3f));
                    if (ring == segments || side == sides) continue;
                    int i = start + ring * (sides + 1) + side;
                    triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + sides + 1);
                    triangles.Add(i + 1); triangles.Add(i + sides + 2); triangles.Add(i + sides + 1);
                }
            }
        }
        Mesh mesh = new Mesh { name = "Monster Curved Tentacles" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector3 Center(float t, Vector3 outward, Vector3 sideways, float length, int arm)
    {
        float reach = 0.43f + 0.55f * Mathf.Sin(t * Mathf.PI * 0.75f);
        float curl = 0.22f * Mathf.Sin(t * Mathf.PI) + 0.18f * t * t;
        return outward * reach + Vector3.down * (0.18f + t * length)
            + sideways * curl * (arm % 2 == 0 ? 1f : -1f);
    }

    public static string RenderPreview()
    {
        var preview = new PreviewRenderUtility();
        try
        {
            var instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            instance.transform.position = Vector3.zero;
            preview.AddSingleGO(instance);
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            preview.camera.fieldOfView = 35f;
            preview.camera.nearClipPlane = 0.01f;
            preview.camera.farClipPlane = 1000f;
            preview.camera.transform.position = bounds.center + new Vector3(2.5f, 1f, -4f).normalized * bounds.size.magnitude * 1.5f;
            preview.camera.transform.LookAt(bounds.center);
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(0.08f, 0.09f, 0.11f);
            preview.lights[0].intensity = 1.5f;
            preview.lights[0].transform.rotation = Quaternion.Euler(40f, 30f, 0f);
            preview.lights[1].intensity = 0.7f;
            preview.ambientColor = new Color(0.4f, 0.4f, 0.4f);
            preview.BeginPreview(new Rect(0, 0, 768, 768), GUIStyle.none);
            preview.Render(true);
            Texture texture = preview.EndPreview();
            RenderTexture temporary = RenderTexture.GetTemporary(768, 768, 0);
            RenderTexture previous = RenderTexture.active;
            Texture2D image = new Texture2D(768, 768, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(texture, temporary);
                RenderTexture.active = temporary;
                image.ReadPixels(new Rect(0, 0, 768, 768), 0, 0);
                image.Apply();
                File.WriteAllBytes("Temp/MonsterTentaclesPreview.png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }
        finally { preview.Cleanup(); }
        return "Preview: Temp/MonsterTentaclesPreview.png";
    }
}
