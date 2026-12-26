using System;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class VerifySphereBossSounds
{
    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Private).Invoke(value,args);
    private static object Field(object value,string name)=>value.GetType().GetField(name,Private).GetValue(value);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static int Subscribers(SphereBossGrabAttack grab,string field,SphereBossSoundController target)
    {
        var callback=(Delegate)typeof(SphereBossGrabAttack).GetField(field,Private).GetValue(grab);
        return callback==null?0:callback.GetInvocationList().Count(d=>ReferenceEquals(d.Target,target));
    }
    public static string Run()
    {
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        var fixture=EditorSceneManager.NewPreviewScene();GameObject root=null,minion=null;
        try
        {
            var profile=Resources.Load<SphereBossSoundProfile>("SphereBossSounds/DefaultProfile");
            Require(profile!=null&&profile.Movement.clip!=null&&profile.Grab.clip!=null&&profile.Pull.clip!=null
                &&profile.Damage.clip!=null&&profile.Death.clip!=null&&profile.Roar.clip!=null,"Boss sound profile has missing clips.");
            root=new GameObject("Isolated boss sound fixture");root.SetActive(false);SceneManager.MoveGameObjectToScene(root,fixture);
            root.transform.position=new Vector3(3000,3000,3000);root.AddComponent<SphereCollider>();
            root.AddComponent<UnityEngine.AI.NavMeshAgent>().enabled=false;
            var existing=root.AddComponent<AudioSource>();existing.playOnAwake=false;existing.spatialBlend=0f;existing.volume=.25f;
            var patrol=root.AddComponent<SphereBossPatrol>();root.SetActive(true);
            if(root.GetComponent<SphereBossSoundController>()==null)Call(patrol,"Awake");
            var sound=root.GetComponent<SphereBossSoundController>();
            Require(sound!=null,"Large boss did not automatically get its sound controller.");
            if(Field(sound,"movementSource")==null)Call(sound,"Awake");
            Call(sound,"OnEnable");
            var move=(AudioSource)Field(sound,"movementSource");var action=(AudioSource)Field(sound,"actionSource");
            // Mute only these temporary test objects. User audio settings are untouched.
            move.mute=true;action.mute=true;
            Require(move!=action&&move!=existing&&action!=existing&&existing.spatialBlend==0f&&existing.volume==.25f,"Boss SFX reused or reconfigured an existing music source.");
            Require(move.loop&&!action.loop&&!move.playOnAwake&&!action.playOnAwake&&move.spatialBlend==1f&&action.spatialBlend==1f
                &&move.dopplerLevel==0f&&action.dopplerLevel==0f&&move.maxDistance>move.minDistance,"3D sound sources are misconfigured.");
            var grab=root.GetComponent<SphereBossGrabAttack>();
            Require(Subscribers(grab,"GrabStarted",sound)==1&&Subscribers(grab,"PullStarted",sound)==1,"Grab and pull events are not wired exactly once.");
            Call(sound,"OnEnable");Require(Subscribers(grab,"GrabStarted",sound)==1,"Re-enabling added duplicate sound callbacks.");
            Call(sound,"Tick",.1f);Require(move.volume==0f,"Stationary boss emits movement audio.");
            root.transform.position+=Vector3.right*.5f;Call(sound,"Tick",.1f);Require(move.volume>0f,"Actual movement did not fade movement audio in.");
            for(int i=0;i<10;i++)Call(sound,"Tick",.1f);
            Require(move.volume==0f&&!move.isPlaying,"Movement audio did not stop after the boss stopped.");
            sound.HealthChanged(new HealthChangedMessage(900,1000,1000,1000));float throttle=(float)Field(sound,"damageRemaining");
            sound.HealthChanged(new HealthChangedMessage(800,1000,900,1000));Require(throttle>0f&&(float)Field(sound,"damageRemaining")==throttle,"Damage sound lacks throttling.");
            Call(sound,"OnDisable");Require(Subscribers(grab,"GrabStarted",sound)==0&&Subscribers(grab,"PullStarted",sound)==0,"Disabled controller kept grab subscriptions.");
            Call(sound,"OnEnable");sound.HealthChanged(new HealthChangedMessage(0,1000,800,1000));
            Require((bool)Field(sound,"dead")&&move.volume==0f&&!move.isPlaying,"Death did not stop movement sound.");
            sound.HealthChanged(new HealthChangedMessage(0,1000,0,1000));sound.PlayGrab();sound.PlayPull();sound.PlayRoar();
            Require((bool)Field(sound,"dead"),"Death state was lost after repeated events.");
            minion=new GameObject("Isolated minion sound fixture");minion.SetActive(false);SceneManager.MoveGameObjectToScene(minion,fixture);
            minion.AddComponent<SphereCollider>();minion.AddComponent<SphereBossSkirmisher>();
            minion.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled=false;minion.SetActive(true);
            if(!Application.isPlaying)Call(minion.GetComponent<SphereBossPatrol>(),"Awake");
            Require(minion.GetComponent<SphereBossSoundController>()==null,"Small bosses inherited the large boss sound controller.");
            return "PASS: assigned default clips; large-boss-only attachment; dedicated 3D sources preserve existing music; exact grab/pull subscriptions and cleanup; moving fades sound in, stopping fades out; damage throttle; death state and stopped movement. Temporary test sources muted; user volume and scene unchanged; no Play Mode started.";
        }
        finally
        {
            if(root!=null)UnityEngine.Object.DestroyImmediate(root);
            if(minion!=null)UnityEngine.Object.DestroyImmediate(minion);
            EditorSceneManager.ClosePreviewScene(fixture);
            Require(original.isDirty==dirty,"Sound verification changed the user's scene state.");
        }
    }
}
