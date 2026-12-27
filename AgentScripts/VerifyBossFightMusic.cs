using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class VerifyBossFightMusic
{
    public static string Run()
    {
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
            source.mute=true;
            if(source.clip==null||source.clip.length<=1f||source.playOnAwake||source.spatialBlend!=0f||!source.loop||controller.StartRequested)
                throw new Exception("Music source is not ready, loops incorrectly, or starts before the cutscene event.");
            typeof(BossFightMusicController).GetMethod("Start",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(controller,null);
            if(!controller.StartRequested||controller.CutsceneFinished)throw new Exception("Scene-start music did not autoplay independently of the future cutscene.");
            controller.StopBossMusic();
            controller.OnCutsceneFinished();controller.OnCutsceneFinished();
            if(!controller.StartRequested)throw new Exception("Cutscene completion did not request playback.");
            controller.StopBossMusic();if(controller.StartRequested)throw new Exception("Stop did not reset playback state.");
            return "PASS: imported tense music, 2D loop, controller autostarts at scene Start from the beginning without finishing the intro, cutscene callback remains idempotent, stop resets state. Test source muted, user volume unchanged.";
        }
        finally{UnityEngine.Object.DestroyImmediate(root);UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(fixture);}
    }
}
