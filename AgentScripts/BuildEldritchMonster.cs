using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class BuildEldritchMonster
{
    public const string Folder = "Assets/EldritchMonster/";
    private const float Height = 3.4f;
    private sealed class Bone
    {
        public Transform transform;
        public Vector3 end;
        public string kind;
        public int side, chain, joint;
    }
    private static readonly List<Bone> bones = new List<Bone>();
    private static readonly string[] TendrilShapes = { "TendrilSideSin", "TendrilSideCos", "TendrilDepthSin", "TendrilDepthCos" };

    public static string RebuildAnimations()
    {
        var source = UnityEngine.Object.FindObjectsByType<EldritchMonsterAnimator>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(m => m.gameObject.scene.path == "Assets/Scenes/bossfight 1.unity");
        if (source == null) throw new InvalidOperationException("Open bossfight 1 with the animated monster first.");
        var states = (EldritchMonsterAnimator.Motion[])Enum.GetValues(typeof(EldritchMonsterAnimator.Motion));
        foreach (var state in states)
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + state + ".anim") == null)
                throw new InvalidOperationException("Missing animation: " + state);
        string backup = "Temp/EldritchSubtleBackup-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        Directory.CreateDirectory(backup);
        foreach (var state in states)
        {
            File.Copy(Folder + state + ".anim", backup + "/" + state + ".anim");
            File.Copy(Folder + state + ".anim.meta", backup + "/" + state + ".anim.meta");
        }
        File.Copy(Folder + "MonsterRig.mesh.asset", backup + "/MonsterRig.mesh.asset");
        File.Copy(Folder + "MonsterRig.mesh.asset.meta", backup + "/MonsterRig.mesh.asset.meta");
        var preview = new PreviewRenderUtility();
        try
        {
            var copy = UnityEngine.Object.Instantiate(source.gameObject);
            copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            copy.transform.localScale = Vector3.one;
            preview.AddSingleGO(copy);
            copy.GetComponent<Animator>().enabled = false;
            copy.GetComponent<EldritchMonsterAnimator>().enabled = false;
            bones.Clear();
            foreach (Transform t in copy.GetComponent<SkinnedMeshRenderer>().bones)
            {
                string name = t.name;
                int side = name.StartsWith("Left") ? -1 : name.StartsWith("Right") ? 1 : 0;
                string kind = side == 0 ? name : name.Substring(side < 0 ? 4 : 5);
                int chain = 0, joint = 0;
                if (kind.StartsWith("Tendril"))
                {
                    string[] indices = kind.Substring(7).Split('_');
                    chain = int.Parse(indices[0]); joint = int.Parse(indices[1]); kind = "Tendril";
                }
                bones.Add(new Bone { transform = t, kind = kind, side = side, chain = chain, joint = joint });
            }
            Mesh mesh = copy.GetComponent<SkinnedMeshRenderer>().sharedMesh;
            MakeTendrilShapes(mesh);
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
            foreach (var state in states)
            {
                AnimationClip asset = AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + state + ".anim");
                AnimationClip generated = MakeClip(copy, state);
                AnimationEvent[] events = AnimationUtility.GetAnimationEvents(asset);
                float oldLength = asset.length;
                asset.ClearCurves();
                var bindings = AnimationUtility.GetCurveBindings(generated);
                AnimationUtility.SetEditorCurves(asset, bindings, bindings.Select(b => AnimationUtility.GetEditorCurve(generated, b)).ToArray());
                asset.frameRate = generated.frameRate;
                AnimationUtility.SetAnimationClipSettings(asset, AnimationUtility.GetAnimationClipSettings(generated));
                foreach (var animationEvent in events)
                    if (oldLength > 0f) animationEvent.time = animationEvent.time / oldLength * generated.length;
                AnimationUtility.SetAnimationEvents(asset, events);
                asset.EnsureQuaternionContinuity();
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                UnityEngine.Object.DestroyImmediate(generated);
            }
        }
        finally { preview.Cleanup(); }
        foreach (var window in Resources.FindObjectsOfTypeAll<EldritchMonsterPreview>()) window.Close();
        EldritchMonsterPreview.Open();
        return "Updated all five existing clips with restrained, visible movement; scene and asset GUIDs preserved. Backup: " + backup;
    }

    public static string Build()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/bossfight 1.unity" || scene.isDirty)
            throw new InvalidOperationException("Open and save bossfight 1 before building the scene monster.");
        GameObject target = scene.GetRootGameObjects().FirstOrDefault(g => g.name.Contains("Meshy_AI_Eldritch_Monster"));
        if (target == null) throw new InvalidOperationException("Eldritch Monster scene object not found.");
        if (target.GetComponentInChildren<EldritchMonsterAnimator>(true) != null || AssetDatabase.IsValidFolder(Folder.TrimEnd('/')))
            throw new InvalidOperationException("Animation setup already exists; inspect it before rebuilding.");
        MeshFilter sourceFilter = target.GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = target.GetComponent<MeshRenderer>();
        if (sourceFilter == null || sourceRenderer == null) throw new InvalidOperationException("Expected static scene model.");
        string sourcePath = AssetDatabase.GetAssetPath(sourceFilter.sharedMesh);
        string sourceDirectory = Path.GetDirectoryName(sourcePath).Replace('\\', '/');
        string stem = Path.GetFileNameWithoutExtension(sourcePath);
        Directory.CreateDirectory("Temp/EldritchMonsterBackup");
        File.Copy(scene.path, "Temp/EldritchMonsterBackup/bossfight 1.unity", true);
        AssetDatabase.CreateFolder("Assets", "EldritchMonster");
        Material material = MakeMaterial(sourceDirectory + "/" + stem);
        Scene previewScene = EditorSceneManager.NewPreviewScene();
        var rig = new GameObject("Animated Monster");
        SceneManager.MoveGameObjectToScene(rig, previewScene);
        try
        {
            Mesh mesh = UnityEngine.Object.Instantiate(sourceFilter.sharedMesh);
            mesh.name = "Eldritch Monster Rigged Mesh";
            Bounds originalBounds = mesh.bounds;
            Quaternion rotation = Quaternion.Euler(-90f, 0f, 0f);
            Vector3 origin = new Vector3(originalBounds.center.x, originalBounds.center.y, originalBounds.min.z);
            float normalization = Height / originalBounds.size.z;
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = rotation * (vertices[i] - origin) * normalization;
            mesh.vertices = vertices;
            Vector3[] normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++) normals[i] = rotation * normals[i];
            mesh.normals = normals;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            bones.Clear();
            Transform motion = AddBone(rig.transform, "Motion", Vector3.zero, "Motion").transform;
            Transform pelvis = AddBone(motion, "Pelvis", new Vector3(0, 1.48f, 0), "Pelvis").transform;
            Transform spine = AddBone(pelvis, "Spine", new Vector3(0, 1.9f, 0), "Spine").transform;
            Transform chest = AddBone(spine, "Chest", new Vector3(0, 2.35f, 0), "Chest").transform;
            Transform head = AddBone(chest, "Head", new Vector3(0, 2.88f, 0), "Head").transform;
            bones[1].end = spine.position; bones[2].end = chest.position; bones[3].end = head.position;
            bones[4].end = new Vector3(0, Height, 0);
            foreach (int side in new[] { -1, 1 })
            {
                string prefix = side < 0 ? "Left" : "Right";
                Bone thigh = AddBone(pelvis, prefix + "Thigh", new Vector3(side * 0.28f, 1.46f, 0), "Thigh", side);
                Bone shin = AddBone(thigh.transform, prefix + "Shin", new Vector3(side * 0.35f, 0.78f, 0), "Shin", side);
                Bone foot = AddBone(shin.transform, prefix + "Foot", new Vector3(side * 0.39f, 0.14f, 0), "Foot", side);
                thigh.end = shin.transform.position; shin.end = foot.transform.position;
                foot.end = new Vector3(side * 0.42f, 0.02f, 0.28f);
                for (int chain = 0; chain < 5; chain++)
                {
                    float rootHeight = 0.9f + chain * 0.44f;
                    Transform parent = rootHeight > 2.15f ? chest : rootHeight > 1.6f ? spine : pelvis;
                    Bone previous = null;
                    for (int joint = 0; joint < 4; joint++)
                    {
                        float x = side * (0.22f + joint * 0.38f);
                        Vector3 point = new Vector3(x, rootHeight, 0);
                        if (joint > 0)
                        {
                            Vector3[] candidates = vertices.Where(v => Mathf.Abs(v.x - x) < 0.18f && Mathf.Abs(v.y - rootHeight) < 0.3f).ToArray();
                            if (candidates.Length > 0)
                                point = new Vector3(x, candidates.Average(v => v.y), candidates.Average(v => v.z));
                        }
                        Bone bone = AddBone(parent, prefix + "Tendril" + chain + "_" + joint, point, "Tendril", side, chain, joint);
                        if (previous != null) previous.end = point;
                        parent = bone.transform;
                        previous = bone;
                    }
                }
            }
            Bind(mesh, vertices, rig.transform);
            MakeTendrilShapes(mesh);
            AssetDatabase.CreateAsset(mesh, Folder + "MonsterRig.mesh.asset");
            var renderer = rig.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterial = material;
            renderer.bones = bones.Select(b => b.transform).ToArray();
            renderer.rootBone = motion;
            renderer.localBounds = new Bounds(new Vector3(0, 1.7f, 0.7f), new Vector3(6f, 6f, 7f));
            renderer.updateWhenOffscreen = true;
            var animator = rig.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Folder + "Monster.controller");
            foreach (EldritchMonsterAnimator.Motion state in Enum.GetValues(typeof(EldritchMonsterAnimator.Motion)))
            {
                AnimationClip clip = MakeClip(rig, state);
                AssetDatabase.CreateAsset(clip, Folder + state + ".anim");
                var animatorState = controller.layers[0].stateMachine.AddState(state.ToString());
                animatorState.motion = clip;
                if (state == EldritchMonsterAnimator.Motion.Idle) controller.layers[0].stateMachine.defaultState = animatorState;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            animator.runtimeAnimatorController = controller;
            rig.AddComponent<EldritchMonsterAnimator>();

            GameObject sceneRig = UnityEngine.Object.Instantiate(rig);
            SceneManager.MoveGameObjectToScene(sceneRig, scene);
            sceneRig.name = "Animated Monster";
            sceneRig.transform.SetParent(target.transform, false);
            sceneRig.transform.localPosition = origin;
            sceneRig.transform.localRotation = Quaternion.Inverse(rotation);
            sceneRig.transform.localScale = Vector3.one / normalization;
            Configure(sceneRig, target.transform, false, EldritchMonsterAnimator.Motion.Idle);
            sourceRenderer.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(sourceRenderer);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save scene.");
            BuildShowcase(rig, scene);
            Selection.activeGameObject = sceneRig;
            SceneView.lastActiveSceneView?.FrameSelected();
            EldritchMonsterPreview.Open();
            return "Animated the existing scene monster, preserving its transform and size. " + bones.Count + " bones, five clips, preview window, and EldritchMonster/MonsterAnimations.unity.";
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(previewScene);
        }
    }

    private static Bone AddBone(Transform parent, string name, Vector3 position, string kind, int side = 0, int chain = 0, int joint = 0)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.position = position;
        var bone = new Bone { transform = t, end = position + Vector3.right * side * 0.25f, kind = kind, side = side, chain = chain, joint = joint };
        bones.Add(bone);
        return bone;
    }

    private static void Bind(Mesh mesh, Vector3[] vertices, Transform root)
    {
        var weights = new BoneWeight[vertices.Length];
        var best = new int[4];
        var distances = new float[4];
        for (int v = 0; v < vertices.Length; v++)
        {
            Vector3 point = vertices[v];
            for (int j = 0; j < 4; j++) { best[j] = 1; distances[j] = float.MaxValue; }
            for (int b = 1; b < bones.Count; b++)
            {
                Bone bone = bones[b];
                bool leg = bone.kind == "Thigh" || bone.kind == "Shin" || bone.kind == "Foot";
                bool onLeg = point.y < 1.5f && Mathf.Abs(point.x) < 0.58f;
                if (leg && (!onLeg || point.x * bone.side < -0.05f)) continue;
                if (onLeg && !leg && bone.kind != "Pelvis") continue;
                if (bone.kind == "Tendril" && (point.x * bone.side < 0.18f || Mathf.Abs(point.x) < 0.28f)) continue;
                if (!leg && bone.kind != "Tendril" && Mathf.Abs(point.x) > 0.65f) continue;
                Vector3 segment = bone.end - bone.transform.position;
                float along = segment.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(point - bone.transform.position, segment) / segment.sqrMagnitude) : 0f;
                float distance = (point - bone.transform.position - segment * along).sqrMagnitude;
                for (int j = 0; j < 4; j++)
                {
                    if (distance >= distances[j]) continue;
                    for (int k = 3; k > j; k--) { distances[k] = distances[k - 1]; best[k] = best[k - 1]; }
                    distances[j] = distance; best[j] = b; break;
                }
            }
            float total = 0f;
            for (int j = 0; j < 4; j++) { distances[j] = 1f / Mathf.Pow(0.015f + distances[j], 2f); total += distances[j]; }
            weights[v] = new BoneWeight { boneIndex0 = best[0], boneIndex1 = best[1], boneIndex2 = best[2], boneIndex3 = best[3],
                weight0 = distances[0] / total, weight1 = distances[1] / total, weight2 = distances[2] / total, weight3 = distances[3] / total };
        }
        mesh.boneWeights = weights;
        mesh.bindposes = bones.Select(b => b.transform.worldToLocalMatrix * root.localToWorldMatrix).ToArray();
    }

    private static AnimationClip MakeClip(GameObject root, EldritchMonsterAnimator.Motion state)
    {
        float length = EldritchMonsterAnimator.Duration(state);
        int frames = Mathf.CeilToInt(length * 12f);
        var clip = new AnimationClip { name = state.ToString(), frameRate = 24f };
        foreach (Bone bone in bones)
        {
            string path = AnimationUtility.CalculateTransformPath(bone.transform, root.transform);
            var curves = Enumerable.Range(0, 10).Select(_ => new AnimationCurve()).ToArray();
            for (int frame = 0; frame <= frames; frame++)
            {
                float time = length * frame / frames;
                Pose(bone, state, time / length, out Vector3 euler, out Vector3 offset, out Vector3 scale);
                Quaternion rotation = Quaternion.Euler(euler);
                float[] values = { rotation.x, rotation.y, rotation.z, rotation.w,
                    bone.transform.localPosition.x + offset.x, bone.transform.localPosition.y + offset.y,
                    bone.transform.localPosition.z + offset.z, scale.x, scale.y, scale.z };
                for (int c = 0; c < values.Length; c++) curves[c].AddKey(time, values[c]);
            }
            string[] properties = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
                "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z", "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
            int channels = bone.kind == "Motion" ? 10 : 4;
            for (int c = 0; c < channels; c++)
            {
                float firstValue = curves[c].keys[0].value;
                if (curves[c].keys.All(key => Mathf.Abs(key.value - firstValue) < 0.0000001f))
                    curves[c] = AnimationCurve.Linear(0f, firstValue, length, firstValue);
                for (int k = 0; k < curves[c].length; k++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curves[c], k, AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyRightTangentMode(curves[c], k, AnimationUtility.TangentMode.ClampedAuto);
                }
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), properties[c]), curves[c]);
            }
        }
        for (int shape = 0; shape < TendrilShapes.Length; shape++)
        {
            var curve = new AnimationCurve();
            for (int frame = 0; frame <= frames; frame++)
            {
                float u = frame / (float)frames;
                float phase = u * Mathf.PI * 2f + (shape >= 2 ? Mathf.PI * 0.5f : 0f);
                float envelope = 1f;
                if (state == EldritchMonsterAnimator.Motion.Death)
                    envelope = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.9f));
                if (state == EldritchMonsterAnimator.Motion.Spawn)
                    envelope = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.75f));
                if (state == EldritchMonsterAnimator.Motion.Attack)
                    envelope += 0.2f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - 0.3f) / 0.6f));
                float wave = shape % 2 == 0 ? Mathf.Sin(phase) : Mathf.Cos(phase);
                curve.AddKey(length * u, 100f * envelope * wave);
            }
            for (int key = 0; key < curve.length; key++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, key, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, key, AnimationUtility.TangentMode.ClampedAuto);
            }
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(SkinnedMeshRenderer), "blendShape." + TendrilShapes[shape]), curve);
        }
        clip.EnsureQuaternionContinuity();
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = state == EldritchMonsterAnimator.Motion.Idle || state == EldritchMonsterAnimator.Motion.Walk;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        return clip;
    }

    private static void Pose(Bone b, EldritchMonsterAnimator.Motion state, float u, out Vector3 euler, out Vector3 offset, out Vector3 scale)
    {
        float phase = u * Mathf.PI * 2f;
        float sway = Mathf.Sin(phase + b.chain * 0.7f - b.joint * 0.55f + (b.side < 0 ? Mathf.PI : 0f));
        euler = Vector3.zero; offset = Vector3.zero; scale = Vector3.one;
        // Keep amplitudes relative to the model, independent of its scene scale.
        float jointWeight = 0.65f + b.joint * 0.12f;
        if (b.kind == "Spine" || b.kind == "Chest") euler.x = Mathf.Sin(phase) * 0.045f;
        if (b.kind == "Head") euler = new Vector3(0.06f * Mathf.Sin(phase), 0.08f * Mathf.Sin(phase), 0);
        if (b.kind == "Tendril")
        {
            // Separate phases on all three axes carry a depth wave along each tendril.
            // X/Y rotations move the mostly sideways branches out of the body's plane.
            float depthBend = Mathf.Sin(phase + b.chain * 0.85f - b.joint * 0.65f + b.side * 0.8f);
            float depthTwist = Mathf.Cos(phase + b.chain * 0.7f - b.joint * 0.5f + b.side * 0.6f);
            euler = new Vector3(depthBend * 0.22f, depthTwist * 0.24f, sway * 0.18f) * jointWeight;
        }
        float step = Mathf.Sin(phase + (b.side < 0 ? Mathf.PI : 0f));
        if (b.kind == "Thigh") euler.x = step * 0.025f;
        if (b.kind == "Shin") euler.x = step * 0.035f;
        if (b.kind == "Foot") euler.x = -step * 0.015f;
        if (state == EldritchMonsterAnimator.Motion.Idle || state == EldritchMonsterAnimator.Motion.Walk)
        {
            // Walking keeps exactly the idle tendril wave; only the legs add a restrained shuffle.
            if (state == EldritchMonsterAnimator.Motion.Walk)
            {
                if (b.kind == "Thigh") euler.x += step * 0.5f;
                if (b.kind == "Shin") euler.x += Mathf.Max(0f, -step) * 0.65f;
                if (b.kind == "Foot") euler.x -= step * 0.22f;
            }
        }
        else if (state == EldritchMonsterAnimator.Motion.Attack)
        {
            float wind = Mathf.SmoothStep(0f, 1f, u / 0.25f) * (1f - Mathf.SmoothStep(0f, 1f, (u - 0.27f) / 0.17f));
            float hit = Mathf.Sin(Mathf.PI * Mathf.Clamp01((u - 0.3f) / 0.6f));
            if (b.kind == "Spine" || b.kind == "Chest") euler.x += -0.08f * wind + 0.18f * hit;
            if (b.kind == "Head") euler.x += 0.08f * wind - 0.12f * hit;
            if (b.kind == "Tendril") euler += new Vector3(-0.04f * wind + 0.08f * hit, b.side * (0.06f * wind - 0.16f * hit), b.side * (0.08f * wind - 0.09f * hit)) * jointWeight;
            if (b.kind == "Shin") euler.x += 0.1f * wind;
        }
        else if (state == EldritchMonsterAnimator.Motion.Death)
        {
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.9f));
            euler *= 1f - settle;
            if (b.kind == "Spine" || b.kind == "Chest") euler.x += 0.3f * settle;
            if (b.kind == "Head") euler.x += 0.45f * settle;
            if (b.kind == "Tendril") euler += new Vector3(0.08f, -b.side * 0.06f, b.side * 0.12f) * jointWeight * settle;
            if (b.kind == "Thigh") euler.x -= 0.2f * settle;
            if (b.kind == "Shin") euler.x += 0.55f * settle;
            if (b.kind == "Foot") euler.x -= 0.15f * settle;
        }
        else
        {
            float emerge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.75f));
            euler *= emerge;
            if (b.kind == "Spine" || b.kind == "Chest") euler.x += 0.12f * (1f - emerge);
            if (b.kind == "Head") euler.x -= 0.18f * (1f - emerge);
            if (b.kind == "Tendril")
            {
                float unfold = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - b.chain * 0.025f) / 0.85f));
                euler += new Vector3(0.09f, b.side * 0.12f, b.side * 0.25f) * jointWeight * (1f - unfold);
            }
            if (b.kind == "Shin") euler.x += 0.25f * (1f - emerge);
        }
        // Secondary motion should remain readable, with smaller steps than tendril bends.
        float motionGain = b.kind == "Tendril" ? 6f
            : b.kind == "Thigh" || b.kind == "Shin" || b.kind == "Foot" ? 3f : 4f;
        euler *= motionGain;
        if (b.kind == "Tendril") euler *= 0.15f;
    }

    private static void MakeTendrilShapes(Mesh mesh)
    {
        for (int shape = 0; shape < mesh.blendShapeCount; shape++)
            if (!TendrilShapes.Contains(mesh.GetBlendShapeName(shape)))
                throw new InvalidOperationException("Preserve unknown user blend shapes before rebuilding this mesh.");
        Vector3[] vertices = mesh.vertices;
        BoneWeight[] weights = mesh.boneWeights;
        Matrix4x4[] bindposes = mesh.bindposes;
        var deltas = TendrilShapes.Select(_ => new Vector3[vertices.Length]).ToArray();
        var roots = new Vector3[bones.Count];
        var axes = new Vector3[bones.Count];
        var lengths = new float[bones.Count];
        for (int b = 0; b < bones.Count; b++)
        {
            if (bones[b].kind != "Tendril") continue;
            int first = bones.FindIndex(bone => bone.kind == "Tendril" && bone.side == bones[b].side && bone.chain == bones[b].chain && bone.joint == 0);
            int last = bones.FindIndex(bone => bone.kind == "Tendril" && bone.side == bones[b].side && bone.chain == bones[b].chain && bone.joint == 3);
            roots[b] = bindposes[first].inverse.MultiplyPoint3x4(Vector3.zero);
            Vector3 end = bindposes[last].inverse.MultiplyPoint3x4(Vector3.zero);
            axes[b] = (end - roots[b]).normalized;
            lengths[b] = Vector3.Distance(end, roots[b]);
        }
        for (int v = 0; v < vertices.Length; v++)
        {
            BoneWeight weight = weights[v];
            AccumulateTendrilWave(deltas, v, vertices[v], weight.boneIndex0, weight.weight0, roots, axes, lengths);
            AccumulateTendrilWave(deltas, v, vertices[v], weight.boneIndex1, weight.weight1, roots, axes, lengths);
            AccumulateTendrilWave(deltas, v, vertices[v], weight.boneIndex2, weight.weight2, roots, axes, lengths);
            AccumulateTendrilWave(deltas, v, vertices[v], weight.boneIndex3, weight.weight3, roots, axes, lengths);
        }
        mesh.ClearBlendShapes();
        Mesh normalMesh = UnityEngine.Object.Instantiate(mesh);
        try
        {
            normalMesh.RecalculateNormals();
            Vector3[] baseNormals = normalMesh.normals;
            for (int shape = 0; shape < TendrilShapes.Length; shape++)
            {
                foreach (float sign in new[] { -1f, 1f })
                {
                    var frameVertices = new Vector3[vertices.Length];
                    var deltaVertices = new Vector3[vertices.Length];
                    var deltaNormals = new Vector3[vertices.Length];
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        deltaVertices[v] = deltas[shape][v] * sign;
                        frameVertices[v] = vertices[v] + deltaVertices[v];
                    }
                    normalMesh.vertices = frameVertices;
                    normalMesh.RecalculateNormals();
                    Vector3[] frameNormals = normalMesh.normals;
                    for (int v = 0; v < vertices.Length; v++)
                        deltaNormals[v] = frameNormals[v] - baseNormals[v];
                    mesh.AddBlendShapeFrame(TendrilShapes[shape], 100f * sign, deltaVertices, deltaNormals, null);
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(normalMesh); }
    }

    private static void AccumulateTendrilWave(Vector3[][] deltas, int vertex, Vector3 point, int bone, float weight,
        Vector3[] roots, Vector3[] axes, float[] lengths)
    {
        if (weight <= 0f || bones[bone].kind != "Tendril") return;
        float along = Mathf.Clamp01(Vector3.Dot(point - roots[bone], axes[bone]) / Mathf.Max(0.01f, lengths[bone]));
        // Zero displacement and slope at the attachment; the moving S-bend grows toward the tip.
        float envelope = Mathf.SmoothStep(0f, 1f, along) * (0.35f + 0.65f * along) * weight;
        float phase = along * Mathf.PI * 2.3f + bones[bone].chain * 0.8f + bones[bone].side * 1.1f;
        Vector3 lateral = Vector3.Cross(Vector3.forward, axes[bone]).normalized;
        deltas[0][vertex] += lateral * (0.10f * envelope * Mathf.Cos(phase));
        deltas[1][vertex] -= lateral * (0.10f * envelope * Mathf.Sin(phase));
        deltas[2][vertex] += Vector3.forward * (0.075f * envelope * Mathf.Cos(phase + 0.7f));
        deltas[3][vertex] -= Vector3.forward * (0.075f * envelope * Mathf.Sin(phase + 0.7f));
    }

    private static Material MakeMaterial(string stem)
    {
        Texture2D albedo = CopyTexture(stem + ".png", "MonsterAlbedo.png", false);
        Texture2D normal = CopyTexture(stem + "_normal.png", "MonsterNormal.png", true);
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Eldritch Monster Flesh" };
        material.SetTexture("_BaseMap", albedo);
        material.SetColor("_BaseColor", Color.white);
        material.SetTexture("_BumpMap", normal);
        material.SetFloat("_BumpScale", 0.7f);
        material.SetFloat("_Smoothness", 0.3f);
        material.SetFloat("_Cull", 0f);
        material.EnableKeyword("_NORMALMAP");
        AssetDatabase.CreateAsset(material, Folder + "MonsterFlesh.mat");
        return material;
    }

    private static Texture2D CopyTexture(string sourcePath, string name, bool normal)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, normal);
        if (!texture.LoadImage(File.ReadAllBytes(sourcePath))) throw new InvalidOperationException("Cannot load texture " + sourcePath);
        int width = Mathf.Min(texture.width, 2048), height = Mathf.Min(texture.height, 2048);
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, normal ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;
        bool previousSrgb = GL.sRGBWrite;
        Texture2D output = new Texture2D(width, height, TextureFormat.RGBA32, false, normal);
        try
        {
            GL.sRGBWrite = !normal;
            Graphics.Blit(texture, rt);
            RenderTexture.active = rt;
            output.ReadPixels(new Rect(0, 0, width, height), 0, 0); output.Apply();
            File.WriteAllBytes(Folder + name, output.EncodeToPNG());
        }
        finally
        {
            GL.sRGBWrite = previousSrgb; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(output);
        }
        AssetDatabase.ImportAsset(Folder + name, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(Folder + name);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal; importer.maxTextureSize = 2048; importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + name);
    }

    private static void Configure(GameObject rig, Transform movement, bool showcase, EldritchMonsterAnimator.Motion motion)
    {
        var so = new SerializedObject(rig.GetComponent<EldritchMonsterAnimator>());
        so.FindProperty("movementRoot").objectReferenceValue = movement;
        so.FindProperty("showcase").boolValue = showcase;
        so.FindProperty("showcaseMotion").enumValueIndex = (int)motion;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildShowcase(GameObject model, Scene originalScene)
    {
        Scene demo = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(demo);
        try
        {
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 7f, 20f);
            camera.transform.LookAt(new Vector3(0, 1.4f, 0)); camera.fieldOfView = 65f;
            camera.backgroundColor = new Color(0.025f, 0.035f, 0.05f); camera.clearFlags = CameraClearFlags.SolidColor;
            var light = new GameObject("Key Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 2f; light.transform.rotation = Quaternion.Euler(40, -30, 0);
            var rim = new GameObject("Blue Rim Light").AddComponent<Light>();
            rim.type = LightType.Directional; rim.intensity = 1.2f; rim.color = new Color(0.3f, 0.65f, 1f); rim.transform.rotation = Quaternion.Euler(15, 145, 0);
            var floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Display Floor" };
            floorMaterial.SetColor("_BaseColor", new Color(0.07f, 0.09f, 0.12f)); floorMaterial.SetFloat("_Smoothness", 0.45f);
            AssetDatabase.CreateAsset(floorMaterial, Folder + "DisplayFloor.mat");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "Display Floor";
            floor.transform.localScale = new Vector3(3f, 1, 1.2f); floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            int i = 0;
            foreach (EldritchMonsterAnimator.Motion state in Enum.GetValues(typeof(EldritchMonsterAnimator.Motion)))
            {
                var instance = UnityEngine.Object.Instantiate(model);
                SceneManager.MoveGameObjectToScene(instance, demo);
                instance.name = state + " Monster"; instance.transform.position = new Vector3((i++ - 2) * 5f, 0.03f, 0);
                Configure(instance, instance.transform, true, state);
                var text = new GameObject(state + " Label").AddComponent<TextMesh>();
                text.text = state.ToString(); text.fontSize = 60; text.characterSize = 0.055f; text.anchor = TextAnchor.MiddleCenter;
                text.color = new Color(0.7f, 0.9f, 1f); text.transform.position = instance.transform.position + new Vector3(0, 0.05f, 2f);
                text.transform.rotation = Quaternion.Euler(65f, 180f, 0f);
            }
            if (!EditorSceneManager.SaveScene(demo, Folder + "MonsterAnimations.unity")) throw new InvalidOperationException("Could not save showcase scene.");
        }
        finally
        {
            EditorSceneManager.CloseScene(demo, true);
            SceneManager.SetActiveScene(originalScene);
        }
    }
}
