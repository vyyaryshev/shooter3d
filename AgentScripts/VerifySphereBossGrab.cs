using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class VerifySphereBossGrab
{
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Private).Invoke(value,args);
    private static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    public static string Run()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before isolated grab checks.");
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        var fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        try
        {
            var boss=new GameObject("Grab fixture boss");boss.transform.position=new Vector3(1800,1800,1800);
            var shape=boss.AddComponent<SphereCollider>();shape.radius=1.08f;shape.center=Vector3.up*1.4f;
            boss.AddComponent<Rigidbody>();boss.AddComponent<NavMeshAgent>();boss.AddComponent<Health>();
            var patrol=boss.AddComponent<SphereBossPatrol>();Call(patrol,"Awake");
            var grab=boss.GetComponent<SphereBossGrabAttack>();Require(grab!=null,"Large boss did not receive its grab attack.");Call(grab,"Awake");
            var player=new GameObject("Grab fixture player");var playerShape=player.AddComponent<SphereCollider>();playerShape.radius=.5f;
            var body=player.AddComponent<Rigidbody>();body.useGravity=true;body.constraints=RigidbodyConstraints.FreezeRotationX|RigidbodyConstraints.FreezeRotationZ;
            var health=player.AddComponent<Health>();health.SetStartingHealth(10000);
            var move=player.AddComponent<FirstPersonMovement>();var jump=player.AddComponent<Jump>();jump.enabled=false;
            Call(grab,"SetPlayer",player.transform);
            foreach(float scale in new[]{1f,5f})
            {
                boss.transform.localScale=Vector3.one*scale;Physics.SyncTransforms();
                player.transform.position=shape.bounds.center+Vector3.right*(shape.radius*scale+.5f+3.1f);Physics.SyncTransforms();
                Require(!(bool)Call(grab,"CanGrab"),"Grab range is larger than three metres from the scaled body.");
                player.transform.position=shape.bounds.center+Vector3.right*(shape.radius*scale+.5f+2.9f);Physics.SyncTransforms();
                Require((bool)Call(grab,"CanGrab"),"Grab range was measured from root instead of scaled model surface.");
            }
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Grab occluder";
            wall.transform.position=shape.bounds.center+Vector3.right*(shape.radius*5f+.8f);wall.transform.localScale=new Vector3(.2f,4f,4f);Physics.SyncTransforms();
            Require(!(bool)Call(grab,"CanGrab"),"Boss grabs through a wall.");wall.SetActive(false);Physics.SyncTransforms();
            body.linearVelocity=new Vector3(5,30,2);Call(grab,"BeginGrab");
            Require(grab.IsGrabbing&&!move.enabled&&!jump.enabled&&body.isKinematic&&!body.useGravity,"Grab did not temporarily take control of player movement.");
            Call(grab,"LateUpdate");
            var mesh=grab.GetComponentInChildren<MeshFilter>().sharedMesh;
            Require(mesh!=null&&mesh.vertexCount>100,"Visible grabbing tentacle was not generated.");
            Call(grab,"Tick",.23f);Require(grab.CurrentPhase==SphereBossGrabAttack.Phase.Pulling&&health.GetHealth()==10000,"Player dies before the pull.");
            wall.SetActive(true);Physics.SyncTransforms();Call(grab,"Tick",.02f);
            Require(!grab.IsGrabbing&&health.GetHealth()==10000&&move.enabled&&!jump.enabled&&!body.isKinematic&&body.useGravity,"A blocked grab killed the player or failed to restore controls.");
            wall.SetActive(false);Physics.SyncTransforms();Call(grab,"BeginGrab");Call(grab,"Tick",.23f);
            for(int i=0;i<50&&(float)Call(grab,"SurfaceGap")>.12f;i++)
            {
                Vector3 step=(Vector3)Call(grab,"PlanPullStep",.02f);
                Require(step.magnitude<=.181f&&Vector3.Dot(step,shape.bounds.center-player.transform.position)>0,"Pull uses an excessive or outward movement: gap="+Call(grab,"SurfaceGap")+" step="+step+" player="+player.transform.position+" body="+body.position+" center="+shape.bounds.center);
                player.transform.position+=step;Physics.SyncTransforms();
            }
            Call(grab,"Tick",.02f);
            Require(health.GetHealth()==0&&!grab.IsGrabbing&&!move.enabled&&body.isKinematic,"Pull did not kill regardless of HP, or release re-enabled a dead player.");
            health.SetStartingHealth(500);body.isKinematic=false;body.useGravity=true;move.enabled=true;
            body.constraints=RigidbodyConstraints.FreezeRotationX|RigidbodyConstraints.FreezeRotationZ;
            player.transform.position=shape.bounds.center+Vector3.right*(shape.radius*5f+1.3f);Physics.SyncTransforms();
            Call(grab,"BeginGrab");patrol.HealthChanged(new HealthChangedMessage(0,1000,1000,1000));Call(grab,"Tick",.02f);
            Require(!grab.IsGrabbing&&health.GetHealth()==500&&move.enabled&&!jump.enabled&&!body.isKinematic&&body.useGravity,"Boss death left a living player captured.");
            Require(body.constraints==(RigidbodyConstraints.FreezeRotationX|RigidbodyConstraints.FreezeRotationZ),"Cancel changed the original body constraints.");
            var minion=new GameObject("Grab fixture minion");minion.AddComponent<SphereCollider>();minion.AddComponent<SphereBossSkirmisher>();
            Call(minion.GetComponent<SphereBossPatrol>(),"Awake");
            Require(minion.GetComponent<SphereBossGrabAttack>()==null,"Small bosses inherited the fatal grab.");
        }
        finally{SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);}
        Require(original.isDirty==dirty,"Verification changed the user scene.");
        return "PASS: automatic large-boss-only attachment; three-metre surface range at scales 1/5; no grab through walls; visible round tentacle; pull before death; bounded inward steps; zero HP even from 10000; blocked/dead boss restores living player controls, gravity and constraints; dead player stays disabled. No Play Mode.";
    }
}
