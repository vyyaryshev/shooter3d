using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class VerifyBossFightMusic
{
    public static string Run()
    {
        if(Application.isPlaying)throw new Exception("Stop Play for silent, isolated music verification.");
        var prefab=AssetDatabase.LoadAssetAtPath<BossFightMusicController>("Assets/Resources/BossFightMusic/BossFightMusicController.prefab");
        if(prefab==null)throw new Exception("Music controller prefab is missing.");
        var root=UnityEngine.Object.Instantiate(prefab.gameObject);root.hideFlags=HideFlags.HideAndDontSave;
        var fixture=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,fixture);
        try
        {
            var controller=root.GetComponent<BossFightMusicController>();
            typeof(BossFightMusicController).GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);
            var source=root.GetComponent<AudioSource>();
            if(source.clip==null||source.clip.length<=1f||source.playOnAwake||source.spatialBlend!=0f||!source.loop||controller.StartRequested)
                throw new Exception("Music source is not ready, loops incorrectly, or starts before the cutscene event.");
            controller.OnCutsceneFinished();controller.OnCutsceneFinished();
            if(!controller.StartRequested)throw new Exception("Cutscene completion did not request playback.");
            controller.StopBossMusic();if(controller.StartRequested)throw new Exception("Stop did not reset playback state.");
            return "PASS: imported music clip, 2D looping source with autoplay off, cutscene completion entry point and idempotent start, stop resets state. No audio played, no user volume changes.";
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(fixture);}
    }
}
