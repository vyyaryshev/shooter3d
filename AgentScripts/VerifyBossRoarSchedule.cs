using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class VerifyBossRoarSchedule
{
    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Private).Invoke(value,args);
    private static object Field(object value,string field)=>value.GetType().GetField(field,Private).GetValue(value);
    private static void Set(object value,string field,object content)=>value.GetType().GetField(field,Private).SetValue(value,content);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    public static string Run()
    {
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        var randomState=UnityEngine.Random.state;
        var fixture=EditorSceneManager.NewPreviewScene();GameObject boss=null,musicRoot=null;
        try
        {
            boss=new GameObject("Isolated roar fixture");boss.SetActive(false);SceneManager.MoveGameObjectToScene(boss,fixture);
            boss.AddComponent<SphereCollider>();boss.AddComponent<UnityEngine.AI.NavMeshAgent>().enabled=false;
            var patrol=boss.AddComponent<SphereBossPatrol>();boss.SetActive(true);
            if(boss.GetComponent<SphereBossSoundController>()==null)Call(patrol,"Awake");
            var sound=boss.GetComponent<SphereBossSoundController>();
            if(Field(sound,"movementSource")==null)Call(sound,"Awake");
            foreach(var source in boss.GetComponentsInChildren<AudioSource>())source.mute=true;
            var profile=(SphereBossSoundProfile)Field(sound,"profile");Require(profile!=null&&profile.Roar.clip!=null,"Default roar clip is missing.");
            float clipLength=profile.Roar.clip.length;
            Call(sound,"Tick",120f);
            Require(!(bool)Field(sound,"randomRoarsStarted")&&(float)Field(sound,"roarPlaybackRemaining")==0f,"Boss roars before the cutscene ends.");
            float first=(float)Call(sound,"NextRoarInterval");bool varied=false;
            for(int i=0;i<200;i++)
            {
                float delay=(float)Call(sound,"NextRoarInterval");
                Require(delay>=0f&&delay<=30f,"Random interval is outside 0..30 seconds.");
                if(Mathf.Abs(delay-first)>.001f)varied=true;
            }
            Require(varied,"Roar interval is fixed instead of random.");
            Set(sound,"minimumRoarInterval",30f);Set(sound,"maximumRoarInterval",30f);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/BossFightMusic/BossFightMusicController.prefab");
            musicRoot=UnityEngine.Object.Instantiate(prefab);SceneManager.MoveGameObjectToScene(musicRoot,fixture);
            var music=musicRoot.GetComponent<BossFightMusicController>();musicRoot.GetComponent<AudioSource>().mute=true;
            if(Field(music,"source")==null)Call(music,"Awake");
            music.OnCutsceneFinished();
            Require(music.CutsceneFinished&&(bool)Field(sound,"randomRoarsStarted")&&(float)Field(sound,"roarDelayRemaining")==30f,"Music completion did not start boss roar scheduling.");
            Call(sound,"Tick",29.9f);Require((float)Field(sound,"roarPlaybackRemaining")==0f,"Roar starts before the selected interval.");
            float remaining=(float)Field(sound,"roarDelayRemaining");music.OnCutsceneFinished();sound.OnCutsceneFinished();
            Require((float)Field(sound,"roarDelayRemaining")==remaining,"Repeated cutscene events reset the countdown.");
            Call(sound,"Tick",.2f);Require((float)Field(sound,"roarPlaybackRemaining")>0f,"Roar was not played when the interval expired.");
            Set(sound,"minimumRoarInterval",0f);Set(sound,"maximumRoarInterval",0f);Set(sound,"roarDelayRemaining",0f);
            float playing=(float)Field(sound,"roarPlaybackRemaining");Call(sound,"Tick",0f);
            Require((float)Field(sound,"roarPlaybackRemaining")==playing,"Paused game advanced the roar timer.");
            Call(sound,"Tick",clipLength*.5f);
            Require((float)Field(sound,"roarPlaybackRemaining")<playing,"Zero interval retriggered over the current roar.");
            Call(sound,"Tick",clipLength);Call(sound,"Tick",.01f);
            Require(Mathf.Approximately((float)Field(sound,"roarPlaybackRemaining"),clipLength),"Zero interval does not permit the next roar after completion.");
            Set(sound,"randomRoarsStarted",false);Set(sound,"roarDelayRemaining",0f);Set(sound,"roarPlaybackRemaining",0f);
            Call(sound,"Start");Require((bool)Field(sound,"randomRoarsStarted"),"A late-enabled boss lost the completed intro state.");
            sound.PlayDeath();Call(sound,"Tick",120f);sound.OnCutsceneFinished();
            Require(!(bool)Field(sound,"randomRoarsStarted")&&(float)Field(sound,"roarPlaybackRemaining")==0f,"Dead boss keeps scheduling roars.");
            return "PASS: silent before intro; scene-local music completion starts roars; random 0..30s delays; no timer reset on repeated events; exact 30s boundary; zero delay waits for the previous clip; pause freezes timer; late activation catches up; death stops roars. Isolated muted preview objects, user random state/scene/audio volume preserved.";
        }
        finally
        {
            if(musicRoot!=null)UnityEngine.Object.DestroyImmediate(musicRoot);
            if(boss!=null)UnityEngine.Object.DestroyImmediate(boss);
            EditorSceneManager.ClosePreviewScene(fixture);UnityEngine.Random.state=randomState;
            Require(original.isDirty==dirty,"Roar verification changed the user's scene.");
        }
    }
}
