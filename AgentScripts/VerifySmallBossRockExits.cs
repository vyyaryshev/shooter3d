using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class VerifySmallBossRockExits
{
    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Private).Invoke(value,args);
    private static object Field(object value,string name)=>value.GetType().GetField(name,Private).GetValue(value);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    public static string Run()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before isolated rock-exit checks.");
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        var fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        NavMeshData data=null;NavMeshDataInstance handle=default;
        try
        {
            var roster=Resources.Load<SmallBossRoster>("SphereBoss/SmallBossRoster");
            Vector3 origin=new Vector3(2400,2000,2400);
            var floor=Box("Rock exit floor",origin-Vector3.up*.25f,new Vector3(80,.5f,80));
            var wall=Box("Rock exit occluder",origin+Vector3.up*2f,new Vector3(.5f,4,2));
            data=Bake(floor,wall,origin);handle=NavMesh.AddNavMeshData(data);
            var exitPoint=new GameObject("Authored exit");exitPoint.transform.position=origin+Vector3.left*3f;
            var hidingPosition=exitPoint.transform.position+new Vector3(0,-6,-2);
            var hunter=UnityEngine.Object.Instantiate(roster.GetPrefab(1),hidingPosition,Quaternion.identity);
            var values=new SerializedObject(hunter);values.FindProperty("rockExitPoint").objectReferenceValue=exitPoint.transform;values.ApplyModifiedPropertiesWithoutUndo();
            Call(hunter.GetComponent<SphereBossPatrol>(),"Awake");Call(hunter,"Awake");
            Vector3 sampledExit=(Vector3)Field(hunter,"rockExit");
            Require((bool)Field(hunter,"waitingInRock")&&(float)Field(hunter,"sightRange")==30f,"Hidden monster does not wait with a 30m sight range.");
            var target=GameObject.CreatePrimitive(PrimitiveType.Sphere);target.name="Rock exit player";target.AddComponent<Health>();
            target.transform.position=origin+new Vector3(3,1,0);hunter.SetTarget(target.transform);Physics.SyncTransforms();
            Require((bool)Call(hunter,"CanSenseFrom",exitPoint.transform.position,30f),"Small obstacle detour does not work when sensing from the exit.");
            wall.transform.localScale=new Vector3(.5f,4,60);Physics.SyncTransforms();
            handle.Remove();UnityEngine.Object.DestroyImmediate(data);data=Bake(floor,wall,origin);handle=NavMesh.AddNavMeshData(data);
            Require(!(bool)Call(hunter,"CanSenseFrom",exitPoint.transform.position,30f),"Rock monster sees through a long wall.");
            Call(hunter,"Tick",.21f);Require(!(bool)Field(hunter,"leavingRock")&&hunter.transform.position==hidingPosition,"Wall failed to prevent emergence.");
            wall.SetActive(false);target.transform.position=exitPoint.transform.position+new Vector3(0,1,31);Physics.SyncTransforms();
            Call(hunter,"Tick",.21f);Require((bool)Field(hunter,"waitingInRock"),"Monster emerged beyond the 30m range.");
            target.transform.position=exitPoint.transform.position+new Vector3(0,1,29);Physics.SyncTransforms();
            Call(hunter,"Tick",.21f);Require((bool)Field(hunter,"leavingRock")&&!hunter.GetComponent<SphereCollider>().enabled,"Visible nearby target did not start emergence.");
            var body=hunter.GetComponent<Rigidbody>();
            for(int i=0;i<100&&(bool)Field(hunter,"leavingRock");i++)
            {
                Vector3 next=Vector3.MoveTowards(body.position,sampledExit,8f*.02f);
                Require(Vector3.Distance(body.position,next)<=.161f,"Emergence teleports the monster.");
                Call(hunter,"StepRockExit",.02f);
                if((bool)Field(hunter,"leavingRock")){hunter.transform.position=next;Physics.SyncTransforms();}
            }
            Require(!(bool)Field(hunter,"leavingRock")&&Vector3.Distance(body.position,sampledExit)<.01f
                &&hunter.GetComponent<SphereCollider>().enabled&&hunter.CurrentState==SphereBossSkirmisher.State.Chasing,"Emergence did not restore collision and hand off to navigation: leaving="+Field(hunter,"leavingRock")+" body="+body.position+" exit="+exitPoint.transform.position+" collider="+hunter.GetComponent<SphereCollider>().enabled+" state="+hunter.CurrentState);
            Require(target.GetComponent<Health>().GetHealth()==1000,"Emergence attacked before reaching the exit.");
            int mapped=0;
            foreach(var placed in UnityEngine.Object.FindObjectsByType<SphereBossSkirmisher>(FindObjectsSortMode.None).Where(h=>h.gameObject.scene==original))
                if(SmallBossNavigation.TryGetRockExit(original,placed.transform.position,placed.GetComponent<SphereCollider>().radius*Mathf.Abs(placed.transform.lossyScale.x),out _))mapped++;
            Require(mapped==7,"Prepared entrances no longer match all seven saved placements.");
            return "PASS: seven placements have exit mappings; waits behind a long wall or outside 30m; detects short obstacle detour from exit; visible target at 29m starts smooth fixed-step emergence; restores collision and ordinary chase at exit; no attack during emergence. No Play Mode; original scene unchanged.";
        }
        finally
        {
            if(handle.valid)handle.Remove();if(data!=null)UnityEngine.Object.DestroyImmediate(data);
            SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
            Require(original.isDirty==dirty,"Verification changed the user's unsaved scene state.");
        }
    }
    private static GameObject Box(string name,Vector3 position,Vector3 size)
    {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.position=position;go.transform.localScale=size;return go;}
    private static NavMeshData Bake(GameObject floor,GameObject wall,Vector3 origin)
    {
        var sources=new List<NavMeshBuildSource>();
        foreach(var go in new[]{floor,wall})if(go.activeSelf)sources.Add(new NavMeshBuildSource{shape=NavMeshBuildSourceShape.Box,
            transform=Matrix4x4.TRS(go.transform.position,go.transform.rotation,Vector3.one),size=go.transform.localScale,area=0});
        var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=.35f;settings.agentHeight=1.5f;settings.overrideVoxelSize=true;settings.voxelSize=.1f;
        return NavMeshBuilder.BuildNavMeshData(settings,sources,new Bounds(origin,new Vector3(84,12,84)),Vector3.zero,Quaternion.identity);
    }
}
