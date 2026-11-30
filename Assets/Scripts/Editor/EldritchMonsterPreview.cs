using System;
using UnityEditor;
using UnityEngine;

public sealed class EldritchMonsterPreview : EditorWindow
{
    private PreviewRenderUtility preview;
    private GameObject model;
    private AnimationClip clip;
    private Mesh posedMesh;
    private EldritchMonsterAnimator.Motion motion;
    private double started;
    private double lastRepaint;
    private const string Folder = "Assets/EldritchMonster/";

    [MenuItem("Tools/Eldritch Monster/Animation Preview %&m")]
    public static void Open()
    {
        var window = GetWindow<EldritchMonsterPreview>(true, "Monster Animations", true);
        window.minSize = new Vector2(620f, 640f);
        Rect editor = EditorGUIUtility.GetMainWindowPosition();
        window.ShowUtility();
        window.position = new Rect(editor.center.x - 360f, editor.center.y - 380f, 720f, 760f);
        window.Focus();
        window.Repaint();
    }

    private void OnEnable()
    {
        started = EditorApplication.timeSinceStartup;
        EditorApplication.update -= AnimatePreview;
        EditorApplication.update += AnimatePreview;
    }
    private void OnDisable()
    {
        EditorApplication.update -= AnimatePreview;
        if (model != null) model.GetComponent<EldritchMonsterAnimator>().ReleaseTendrilMesh();
        if (preview != null) preview.Cleanup();
        if (posedMesh != null) DestroyImmediate(posedMesh);
        preview = null; model = null; posedMesh = null;
    }
    private void AnimatePreview()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now - lastRepaint < 1.0 / 30.0) return;
        lastRepaint = now;
        Repaint();
    }

    private bool Prepare()
    {
        if (model != null) return true;
        var source = FindFirstObjectByType<EldritchMonsterAnimator>(FindObjectsInactive.Include);
        if (source == null) return false;
        preview = new PreviewRenderUtility();
        model = Instantiate(source.gameObject);
        model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        model.transform.localScale = Vector3.one;
        model.GetComponent<EldritchMonsterAnimator>().enabled = false;
        model.GetComponent<Animator>().enabled = false;
        preview.AddSingleGO(model);
        posedMesh = new Mesh();
        preview.camera.fieldOfView = 32f;
        preview.camera.nearClipPlane = 0.01f;
        preview.camera.farClipPlane = 100f;
        preview.camera.transform.position = new Vector3(4.8f, 3.1f, 7.7f);
        preview.camera.transform.LookAt(new Vector3(0f, 1.7f, 0f));
        preview.camera.clearFlags = CameraClearFlags.SolidColor;
        preview.camera.backgroundColor = new Color(0.025f, 0.035f, 0.045f);
        preview.lights[0].intensity = 3.5f;
        preview.lights[0].transform.rotation = Quaternion.Euler(35f, -25f, 0f);
        preview.lights[1].intensity = 1.5f;
        preview.lights[1].color = new Color(0.35f, 0.7f, 1f);
        preview.lights[1].transform.rotation = Quaternion.Euler(10f, 145f, 0f);
        preview.ambientColor = Color.gray;
        return true;
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Eldritch Monster — предпросмотр анимаций", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Выбери анимацию. Предпросмотр работает без Play Mode и не меняет сцену.", MessageType.Info);
        var selected = (EldritchMonsterAnimator.Motion)GUILayout.Toolbar((int)motion,
            new[] { "Idle", "Walk", "Attack", "Death", "Spawn" });
        if (selected != motion) { motion = selected; clip = null; started = EditorApplication.timeSinceStartup; }
        Rect rect = GUILayoutUtility.GetRect(200f, 2000f, 200f, 2000f, GUILayout.ExpandHeight(true));
        if (!Prepare()) { GUI.Label(rect, "Открой сцену с настроенным Eldritch Monster."); return; }
        if (clip == null)
        {
            clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Folder + motion + ".anim");
            if (clip != null) FrameClip();
        }
        if (clip == null) return;
        float duration = clip.length + (clip.isLooping ? 0f : 0.8f);
        float time = Mathf.Min((float)(EditorApplication.timeSinceStartup - started) % duration, clip.length);
        clip.SampleAnimation(model, time);
        model.GetComponent<EldritchMonsterAnimator>().ApplyTendrilPose(preview.camera);
        if (Event.current.type != EventType.Repaint) return;
        preview.BeginPreview(rect, GUIStyle.none);
        preview.Render(true);
        preview.EndAndDrawPreview(rect);
    }

    private void FrameClip()
    {
        // Fit the full clip so all curled and extended poses remain visible.
        var renderer = model.GetComponent<SkinnedMeshRenderer>();
        Bounds bounds = new Bounds();
        for (int i = 0; i <= 4; i++)
        {
            clip.SampleAnimation(model, clip.length * i / 4f);
            model.GetComponent<EldritchMonsterAnimator>().ApplyTendrilPose(preview.camera);
            renderer.BakeMesh(posedMesh);
            if (i == 0) bounds = posedMesh.bounds;
            else bounds.Encapsulate(posedMesh.bounds);
        }
        float distance = bounds.extents.magnitude / Mathf.Sin(preview.camera.fieldOfView * Mathf.Deg2Rad / 2f) * 1.08f;
        preview.camera.transform.position = bounds.center + new Vector3(0.42f, 0.2f, 0.9f).normalized * distance;
        preview.camera.transform.LookAt(bounds.center);
    }
}
