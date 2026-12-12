using System;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class VerifyPlayerVitals
{
    public static string Preview()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before HUD preview.");
        Scene original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        Scene fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        var target=new RenderTexture(1920,1080,24);var pixels=new Texture2D(1920,1080,TextureFormat.RGB24,false);
        RenderTexture previous=RenderTexture.active;
        try
        {
            var hud=UnityEngine.Object.Instantiate(Resources.Load<PlayerVitalsHUD>("UI/PlayerVitalsHUD"));Call(hud,"Awake");
            foreach(Transform child in hud.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
            var camera=new GameObject("HUD Preview Camera").AddComponent<Camera>();camera.transform.position=Vector3.back*10;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(32,39,50,255);camera.cullingMask=1<<31;
            camera.targetTexture=target;
            var canvas=hud.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1f;
            string[] paths={"Temp/PlayerHUDHealthy.png","Temp/PlayerHUDCritical.png","Temp/PlayerHUDDeath.png"};
            int[] health={1000,180,0};
            for(int state=0;state<3;state++)
            {
                hud.SetHealth(health[state],1000,true);if(state==2)hud.ShowDeath(true);
                Canvas.ForceUpdateCanvases();foreach(var text in hud.GetComponentsInChildren<TextMeshProUGUI>(true))text.ForceMeshUpdate(true);
                camera.Render();RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();
                if(state<2)
                {
                    var crop=new Texture2D(480,200,TextureFormat.RGB24,false);crop.SetPixels(pixels.GetPixels(0,0,480,200));crop.Apply();
                    System.IO.File.WriteAllBytes(paths[state],crop.EncodeToPNG());UnityEngine.Object.DestroyImmediate(crop);
                }
                else System.IO.File.WriteAllBytes(paths[state],pixels.EncodeToPNG());
            }
        }
        finally
        {
            RenderTexture.active=previous;SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
            UnityEngine.Object.DestroyImmediate(target);UnityEngine.Object.DestroyImmediate(pixels);
        }
        Require(original.isDirty==dirty,"HUD preview changed the user's scene.");
        return "Rendered healthy, critical and death HUD states under Temp/PlayerHUD*.png without Play Mode.";
    }

    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Field(object value,string name)=>value.GetType().GetField(name,Private).GetValue(value);
    private static void Set(object value,string name,object data)=>value.GetType().GetField(name,Private).SetValue(value,data);
    private static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,Private).Invoke(value,args);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}

    public static string Run()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before isolated player checks.");
        Scene original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        CursorLockMode cursor=Cursor.lockState;bool cursorVisible=Cursor.visible;
        Scene fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        try
        {
            var prefab=Resources.Load<PlayerVitalsHUD>("UI/PlayerVitalsHUD");Require(prefab!=null,"HUD prefab missing.");
            var hud=UnityEngine.Object.Instantiate(prefab);Call(hud,"Awake");
            hud.SetHealth(1000,1000,true);
            Require(((Image)Field(hud,"fill")).fillAmount==1f,"Full HP is not full.");
            hud.SetHealth(250,1000,true);
            Require(((TextMeshProUGUI)Field(hud,"status")).text=="КРИТИЧЕСКОЕ","Critical state is missing.");
            hud.SetHealth(100,1000);
            Require(((Image)Field(hud,"damageTrail")).fillAmount>.1f,"Damage trail did not retain lost health.");
            for(int i=0;i<15;i++)Call(hud,"Step",.1f);
            Require(Mathf.Abs(((Image)Field(hud,"fill")).fillAmount-.1f)<.001f && Mathf.Abs(((Image)Field(hud,"damageTrail")).fillAmount-.1f)<.001f,"Animated bars did not reach real HP.");
            Canvas.ForceUpdateCanvases();
            foreach(var text in hud.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                text.ForceMeshUpdate(true);
                Require(!text.isTextOverflowing,"HUD text overflows: "+text.name);
            }
            hud.ShowDeath(true);var overlay=(CanvasGroup)Field(hud,"death");
            Require(overlay.alpha==1f&&overlay.interactable&&overlay.blocksRaycasts,"Death overlay is not interactive.");
            CheckDeath();CheckJump();CheckCloudOneShot();
        }
        finally
        {
            Cursor.lockState=cursor;Cursor.visible=cursorVisible;
            SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
        }
        Require(original.isDirty==dirty,"Player verification dirtied the user's scene.");
        return "PASS: HP/critical/damage-trail animation, readable Cyrillic text, death overlay; existing Health drives death, movement/look/weapons disabled and body frozen at zero; grounded/airborne/trigger/rising checks, mass-independent height, falling-speed reset, coyote jump and no double jump; cloud auto-fitted collider offset reset, visible puff edge lethal, one contact sets real Health from 1000 or 50000 to zero. No Play Mode.";
    }

    private static void CheckCloudOneShot()
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SphereBoss/Surface Sphere Boss.prefab");
        var boss=UnityEngine.Object.Instantiate(prefab);boss.transform.position=new Vector3(1200,1200,1200);
        var patrol=boss.GetComponent<SphereBossPatrol>();Call(patrol,"Awake");Call(patrol,"Start");
        var cloud=boss.GetComponentInChildren<SphereBossRearCloud>();Require(cloud!=null,"No lethal cloud for one-shot test.");
        var box=cloud.GetComponent<BoxCollider>();box.center=new Vector3(0,0,12.5f);
        Call(cloud,"SetGeometry");
        Require(box.center==Vector3.zero,"ParticleSystem's auto-fitted collider offset survived initialization.");
        var target=new GameObject("One-shot test player");target.tag="Player";var health=target.AddComponent<Health>();
        var child=new GameObject("Player child collider");child.transform.SetParent(target.transform,false);child.AddComponent<CapsuleCollider>();
        target.transform.position=cloud.transform.position;
        foreach(double hp in new[]{1000d,50000d})
        {
            var values=new SerializedObject(health);values.FindProperty("maxHealth").doubleValue=hp;values.FindProperty("health").doubleValue=hp;values.ApplyModifiedPropertiesWithoutUndo();
            Physics.SyncTransforms();Call(cloud,"FixedUpdate");
            Require(health.GetHealth()==0,"Cloud contact did not one-shot "+hp+" HP.");
        }
        var smoke=cloud.GetComponent<ParticleSystem>();float edge=smoke.shape.scale.x*.5f;
        var puff=new ParticleSystem.Particle { position=new Vector3(edge+.25f,0,0),startSize=1.5f,
            startLifetime=2f,remainingLifetime=1f,startColor=Color.black };
        smoke.SetParticles(new[]{puff},1);
        target.transform.position=cloud.transform.TransformPoint(new Vector3(edge+.95f,0,0));
        var reset=new SerializedObject(health);reset.FindProperty("health").doubleValue=50000;reset.ApplyModifiedPropertiesWithoutUndo();
        Physics.SyncTransforms();Call(cloud,"FixedUpdate");
        Require(health.GetHealth()==0,"Visible smoke outside the emitter box is harmless.");
    }

    private static void CheckDeath()
    {
        var player=new GameObject("Vitals test player");player.tag="Player";
        player.AddComponent<Health>();player.AddComponent<Rigidbody>();player.AddComponent<CapsuleCollider>();
        var move=player.AddComponent<FirstPersonMovement>();Call(move,"Awake");
        var camera=new GameObject("Look");camera.transform.SetParent(player.transform,false);var look=camera.AddComponent<FirstPersonLook>();
        var gun=camera.AddComponent<Shoot>();var vitals=player.AddComponent<PlayerVitals>();Call(vitals,"Awake");
        var health=player.GetComponent<Health>();var serialized=new SerializedObject(health);
        serialized.FindProperty("health").doubleValue=500;serialized.ApplyModifiedPropertiesWithoutUndo();
        vitals.HealthChanged(new HealthChangedMessage(500,1000,1000,1000));Require(!vitals.IsDead,"Positive HP killed the player.");
        serialized.Update();serialized.FindProperty("health").doubleValue=0;serialized.ApplyModifiedPropertiesWithoutUndo();
        vitals.HealthChanged(new HealthChangedMessage(0,1000,500,1000));
        Require(health.GetHealth()==0 && vitals.IsDead,"Zero HP did not kill the player.");
        Require(!move.enabled&&!look.enabled&&!gun.enabled&&player.GetComponent<Rigidbody>().isKinematic&&!player.GetComponent<Collider>().enabled,"Dead player can still control movement or weapons.");
        object hud=Field(vitals,"hud");vitals.HealthChanged(new HealthChangedMessage(0,1000,0,1000));
        Require(Field(vitals,"hud")==hud,"Repeated lethal damage duplicated the HUD.");
    }

    private static void CheckJump()
    {
        Vector3 origin=new Vector3(900,900,900);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=origin+Vector3.down*.25f;floor.transform.localScale=new Vector3(10,.5f,10);
        var player=new GameObject("Jump test player");var capsule=player.AddComponent<CapsuleCollider>();capsule.radius=1.65f;capsule.height=1.8f;
        var body=player.AddComponent<Rigidbody>();body.useGravity=true;body.constraints=RigidbodyConstraints.FreezeRotation;
        var movement=player.AddComponent<FirstPersonMovement>();movement.groundCheckDistance=3.68f;Call(movement,"Awake");
        player.transform.position=origin+Vector3.up*1.65f;Physics.SyncTransforms();Call(movement,"CheckGround");
        Require((bool)Field(movement,"isGrounded"),"Feet do not detect ground for the actual player collider shape.");
        player.transform.position+=Vector3.up*.5f;Physics.SyncTransforms();Call(movement,"CheckGround");
        Require(!(bool)Field(movement,"isGrounded"),"Long legacy ground ray permits an air jump.");
        player.transform.position-=Vector3.up*.5f;floor.GetComponent<Collider>().isTrigger=true;Physics.SyncTransforms();Call(movement,"CheckGround");
        Require(!(bool)Field(movement,"isGrounded"),"Trigger is treated as solid ground.");
        floor.GetComponent<Collider>().isTrigger=false;
        float expected=Mathf.Sqrt(2f*Mathf.Abs(Physics.gravity.y)*1.8f);
        foreach(float mass in new[]{1f,19.59f,80f})
        {
            body.mass=mass;body.linearVelocity=new Vector3(3,-15,2);
            Set(movement,"jumpBufferRemaining",.1f);Set(movement,"coyoteRemaining",.1f);
            Require((bool)Call(movement,"TryGroundJump"),"Buffered/coyote jump was rejected.");
            Require(Mathf.Abs(body.linearVelocity.y-expected)<.001f&&body.linearVelocity.x==3f&&body.linearVelocity.z==2f,"Jump depends on mass, keeps downward velocity, or destroys horizontal movement.");
            Require(!(bool)Call(movement,"TryGroundJump"),"Jump repeats without landing.");
            Call(movement,"CheckGround");Require(!(bool)Field(movement,"isGrounded"),"Rising player is still grounded.");
        }
    }
}
