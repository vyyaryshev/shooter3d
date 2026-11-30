using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Run with Unity CLI script run, entry VerifyEldritchTendrilGeometry.Run.
// Uses an isolated copy of the scene monster; never enters Play Mode or saves assets.
public static class VerifyEldritchTendrilGeometry
{
    private static double Dot(Vector3 a, Vector3 b) => (double)a.x * b.x + (double)a.y * b.y + (double)a.z * b.z;

    public static string Run()
    {
        var source = UnityEngine.Object.FindObjectsByType<EldritchMonsterAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(m => m.gameObject.scene.path == "Assets/Scenes/bossfight 1.unity");
        var preview = new PreviewRenderUtility();
        EldritchMonsterAnimator driver = null;
        try
        {
            var model = UnityEngine.Object.Instantiate(source.gameObject);
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Vector3 scale = source.transform.lossyScale;
            model.transform.localScale = scale / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            preview.AddSingleGO(model);
            driver = model.GetComponent<EldritchMonsterAnimator>(); driver.enabled = false;
            model.GetComponent<Animator>().enabled = false;
            var renderer = model.GetComponent<SkinnedMeshRenderer>();
            Mesh original = renderer.sharedMesh;
            int[] indices = original.triangles; BoneWeight[] weights = original.boneWeights;
            var so = new SerializedObject(driver);
            for (int i = 0; i < 10; i++) so.FindProperty("tendrilPose" + i).floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo(); driver.ApplyTendrilPose();
            Vector3[] rest = renderer.sharedMesh.vertices;
            var stretches = new List<float>(); int strongCompression = 0;
            float greatestTravel = 0f;
            foreach (string state in new[] { "Idle", "Walk", "Attack", "Death", "Spawn" })
            {
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/EldritchMonster/" + state + ".anim");
                for (int frame = 0; frame <= 32; frame++)
                {
                    clip.SampleAnimation(model, clip.length * frame / 32f);
                    driver.ApplyTendrilPose(preview.camera);
                    Vector3[] posed = renderer.sharedMesh.vertices;
                    preview.camera.transform.Rotate(0f, 73f, 0f);
                    preview.camera.transform.position += new Vector3(1f, 0.3f, -0.2f);
                    driver.ApplyTendrilPose(preview.camera);
                    Vector3[] anotherView = renderer.sharedMesh.vertices;
                    for (int v = 0; v < posed.Length; v++)
                    {
                        if (posed[v] != anotherView[v]) throw new Exception("Camera changes tentacle geometry: " + state);
                        greatestTravel = Mathf.Max(greatestTravel, Vector3.Distance(posed[v], rest[v]));
                        if (!float.IsFinite(posed[v].x) || !float.IsFinite(posed[v].y) || !float.IsFinite(posed[v].z))
                            throw new Exception("Non-finite geometry: " + state);
                    }
                    for (int t = 0; t < indices.Length; t += 3)
                    {
                        int a = indices[t], b = indices[t + 1], c = indices[t + 2];
                        if (!renderer.bones[weights[a].boneIndex0].name.Contains("Tendril")) continue;
                        Vector3 u = rest[b] - rest[a], v = rest[c] - rest[a];
                        Vector3 x = posed[b] - posed[a], y = posed[c] - posed[a];
                        double aa = Dot(u, u), ab = Dot(u, v), bb = Dot(v, v), determinant = aa * bb - ab * ab;
                        if (determinant < 1e-11) continue;
                        double xx = Dot(x, x), xy = Dot(x, y), yy = Dot(y, y);
                        double trace = (bb * xx + aa * yy - 2 * ab * xy) / determinant;
                        double product = Math.Max(0, (xx * yy - xy * xy) / determinant);
                        double largest = (trace + Math.Sqrt(Math.Max(0, trace * trace - 4 * product))) * 0.5;
                        float stretch = (float)Math.Sqrt(product / Math.Max(largest, 1e-15));
                        stretches.Add(stretch);
                        if (stretch < 0.5f) strongCompression++;
                    }
                }
            }
            stretches.Sort(); float p1 = stretches[stretches.Count / 100];
            if (p1 < 0.9f || strongCompression != 0)
                throw new Exception("Surface regression: min=" + stretches[0] + "; p1=" + p1 + "; compressed=" + strongCompression + "/" + stretches.Count);
            if (greatestTravel < 0.1f) throw new Exception("Tentacles have stopped moving.");
            if (source.GetComponent<SkinnedMeshRenderer>().sharedMesh != original)
                throw new Exception("Source scene mesh changed.");
            return "PASS: " + stretches.Count + " real surface samples across five clips at scene scale; min=" + stretches[0] + "; p1=" + p1
                + "; samples below 50%=" + strongCompression + "; camera invariant; max travel=" + greatestTravel
                + ". Source mesh unchanged. No Play Mode.";
        }
        finally { if (driver != null) driver.ReleaseTendrilMesh(); preview.Cleanup(); }
    }
}
