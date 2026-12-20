using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class VerifySmallBossGroup
{
    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,Private).Invoke(value,args);
    private static object Field(object value,string name)=>value.GetType().GetField(name,Private).GetValue(value);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static NavMeshData Bake(GameObject floor,GameObject wall,Vector3 origin)
    {
        var sources=new List<NavMeshBuildSource>();
        foreach(var go in new[]{floor,wall})
            if(go.activeSelf)sources.Add(new NavMeshBuildSource{shape=NavMeshBuildSourceShape.Box,
                transform=Matrix4x4.TRS(go.transform.position,go.transform.rotation,Vector3.one),size=go.transform.localScale,area=0});
        var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=.35f;settings.agentHeight=1.5f;
        settings.overrideVoxelSize=true;settings.voxelSize=.1f;
        return NavMeshBuilder.BuildNavMeshData(settings,sources,new Bounds(origin+Vector3.up*2,new Vector3(30,10,30)),Vector3.zero,Quaternion.identity);
    }

    public static string Run()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before isolated spawn/sight checks.");
        Scene original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        Scene fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        NavMeshData data=null;NavMeshDataInstance handle=default;
        try
        {
            var roster=Resources.Load<SmallBossRoster>("SphereBoss/SmallBossRoster");Require(roster!=null&&roster.Count>0,"Build the small boss roster first.");
            Vector3 origin=new Vector3(1600,1600,1600);
            var floor=Box("Sight floor",origin+Vector3.down*.25f,new Vector3(24,.5f,24));
            var wall=Box("Sight obstacle",origin+Vector3.up*2,new Vector3(.5f,4,1.2f));
            data=Bake(floor,wall,origin);handle=NavMesh.AddNavMeshData(data);
            var hunter=UnityEngine.Object.Instantiate(roster.GetPrefab(0),origin+Vector3.left*3,Quaternion.identity);
            Call(hunter.GetComponent<SphereBossPatrol>(),"Awake");Call(hunter,"Awake");
            Require(hunter.GetComponent<Health>().GetHealth()==500&&hunter.GetComponent<Health>().GetMaxHealth()==500,"Hunter spawn HP is not 500.");
            var target=GameObject.CreatePrimitive(PrimitiveType.Capsule);target.name="Sight target";target.transform.position=origin+new Vector3(3,1,0);target.AddComponent<Health>();
            hunter.SetTarget(target.transform);Physics.SyncTransforms();
            Require((bool)Call(hunter,"CanSenseTarget"),"Short detour around a small obstacle does not carry awareness.");
            wall.transform.localScale=new Vector3(.5f,4,14);Physics.SyncTransforms();
            NavMesh.RemoveNavMeshData(handle);UnityEngine.Object.DestroyImmediate(data);data=Bake(floor,wall,origin);handle=NavMesh.AddNavMeshData(data);
            Require((bool)Call(hunter,"TryFindPath",hunter.transform.position,target.transform.position),"Long-wall test needs a valid route around the wall.");
            Require(!(bool)Call(hunter,"CanSenseTarget"),"Hunter sees through a long wall because it can path around it.");
            wall.SetActive(false);Physics.SyncTransforms();
            Require((bool)Call(hunter,"CanSenseTarget"),"Open direct line of sight does not detect the player.");
            CheckSpawner(roster,origin+new Vector3(-6,0,-6));
        }
        finally
        {
            if(handle.valid)NavMesh.RemoveNavMeshData(handle);
            if(data!=null)UnityEngine.Object.DestroyImmediate(data);
            SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
        }
        Require(original.isDirty==dirty,"Verification modified the user's scene.");
        return "PASS: all spawns 500/500 HP; direct sight and short obstacle detour work, long wall hides target despite a complete navigation path; no spawn before 60 seconds, five slots maximum, fixed original spawn point, dead/destroyed member waits 60 seconds, only one replacement, living slots do not duplicate. No Play Mode.";
    }

    private static void CheckSpawner(SmallBossRoster roster,Vector3 origin)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SphereBoss/Surface Sphere Boss.prefab");
        var boss=UnityEngine.Object.Instantiate(prefab,origin,Quaternion.identity);var patrol=boss.GetComponent<SphereBossPatrol>();Call(patrol,"Awake");
        var spawner=boss.GetComponent<SmallBossSpawner>();Call(spawner,"Awake");
        var placed=UnityEngine.Object.Instantiate(roster.GetPrefab(1),origin+Vector3.forward*5f,Quaternion.identity);
        Call(placed.GetComponent<SphereBossPatrol>(),"Awake");Call(placed,"Awake");
        Vector3 placedPosition=placed.transform.position;
        Call(spawner,"Start");
        Require(placed.gameObject.activeSelf&&placed.transform.position==placedPosition,"Spawner disabled or moved a manually placed monster.");
        Require((bool)Call(placed,"AcquireAttack"),"Placed monster cannot attack.");
        boss.transform.position+=Vector3.right*20f;
        Call(spawner,"Tick",59f);Require(spawner.AliveCount==0,"Minions spawned before one minute.");
        Call(spawner,"Tick",1.1f);Require(spawner.AliveCount==5,"First wave is not five creatures.");
        Require(spawner.SpawnOrigin==origin,"Spawn point follows the moving boss instead of staying at its initial position.");
        Array slots=(Array)Field(spawner,"slots");
        foreach(object slot in slots)
        {
            var member=(SphereBossSkirmisher)slot.GetType().GetField("member").GetValue(slot);
            Call(member.GetComponent<SphereBossPatrol>(),"Awake");Call(member,"Awake");
            Require(member.GetComponent<Health>().GetHealth()==500&&Vector3.Distance(member.transform.position,origin)<8f,"Wrong health or spawn location.");
        }
        var groupMember=(SphereBossSkirmisher)slots.GetValue(0).GetType().GetField("member").GetValue(slots.GetValue(0));
        Require((bool)Call(groupMember,"AcquireAttack"),"Spawned group shares attack scheduling with manually placed monsters.");
        Call(groupMember,"ReleaseAttack");Call(placed,"ReleaseAttack");
        placed.GetComponent<SphereBossPatrol>().HealthChanged(new HealthChangedMessage(0,500,500,500));
        Call(spawner,"Tick",.1f);Require(spawner.AliveCount==5,"Death of an unrelated monster changed the managed population.");
        object first=slots.GetValue(0);var dead=(SphereBossSkirmisher)first.GetType().GetField("member").GetValue(first);
        dead.GetComponent<SphereBossPatrol>().HealthChanged(new HealthChangedMessage(0,500,500,500));
        Call(spawner,"Tick",.1f);Require(spawner.AliveCount==4,"Death did not free one slot.");
        Call(spawner,"Tick",59.9f);Require(spawner.AliveCount==4,"Replacement appeared too early.");
        Call(spawner,"Tick",.2f);Require(spawner.AliveCount==5,"Dead member was not replaced after a minute.");
        Call(spawner,"Tick",60f);Require(spawner.AliveCount==5,"Living slots created an extra wave.");
        var removed=(SphereBossSkirmisher)first.GetType().GetField("member").GetValue(first);UnityEngine.Object.DestroyImmediate(removed.gameObject);
        Call(spawner,"Tick",.1f);Require(spawner.AliveCount==4,"Destroyed member did not leave a slot.");
        Call(spawner,"Tick",59.9f);Require(spawner.AliveCount==4,"Destroyed member respawned instantly.");
        Call(spawner,"Tick",.2f);Require(spawner.AliveCount==5,"Destroyed member was not replaced.");
    }

    private static GameObject Box(string name,Vector3 position,Vector3 size)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.position=position;go.transform.localScale=size;return go;
    }
}
