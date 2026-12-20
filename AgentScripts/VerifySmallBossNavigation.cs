using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class VerifySmallBossNavigation
{
    private static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    public static string Run()
    {
        Require(!EditorApplication.isPlaying,"Stop Play before isolated navigation checks.");
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;
        var fixture=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        var handles=new List<NavMeshDataInstance>();var temporary=new List<UnityEngine.Object>();
        try
        {
            var config=AssetDatabase.LoadAssetAtPath<SmallBossNavigation>(BuildPath());
            Require(config!=null,"Missing small hunter navigation configuration.");
            var values=new SerializedObject(config);var sizes=values.FindProperty("sizes");
            Require(sizes.arraySize==3,"All three hunter sizes need navigation.");
            int type=sizes.GetArrayElementAtIndex(2).FindPropertyRelative("agentType").intValue;
            var settings=NavMesh.GetSettingsByID(type);
            Require(type!=0&&settings.agentRadius>=1.25f&&settings.agentHeight>=3.2f,"Hunters share the humanoid type or have insufficient clearance.");
            var filter=new NavMeshQueryFilter{agentTypeID=type,areaMask=NavMesh.AllAreas};
            for(int i=0;i<sizes.arraySize;i++)handles.Add(NavMesh.AddNavMeshData((NavMeshData)sizes.GetArrayElementAtIndex(i).FindPropertyRelative("navigation").objectReferenceValue));
            var player=GameObject.FindGameObjectWithTag("Player");
            Require(player!=null,"Player missing in current scene.");
            int actualRoutes=0,unreachable=0;
            foreach(var hunter in UnityEngine.Object.FindObjectsByType<SphereBossSkirmisher>(FindObjectsSortMode.None).Where(h=>h.gameObject.scene==original))
            {
                var ownFilter=FilterFor(sizes,hunter);
                var path=new NavMeshPath();
                bool complete=NavMesh.SamplePosition(hunter.transform.position,out var from,6f,ownFilter)
                    &&NavMesh.SamplePosition(player.transform.position,out var to,6f,ownFilter)
                    &&NavMesh.CalculatePath(from.position,to.position,ownFilter,path)&&path.status==NavMeshPathStatus.PathComplete;
                if(complete)actualRoutes++;else unreachable++;
            }
            var main=UnityEngine.Object.FindObjectsByType<SphereBossPatrol>(FindObjectsSortMode.None).First(b=>b.gameObject.scene==original&&b.GetComponent<SphereBossSkirmisher>()==null);
            var roster=Resources.Load<SmallBossRoster>("SphereBoss/SmallBossRoster");int spawnRoutes=0;
            for(int i=0;i<5;i++)
            {
                var spawnFilter=FilterFor(sizes,roster.GetPrefab(i));float angle=i*Mathf.PI*2f/5f;
                Vector3 point=main.transform.position+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*3f;
                var route=new NavMeshPath();
                var arguments=new object[]{point,spawnFilter,Vector3.zero};
                bool found=(bool)typeof(SmallBossSpawner).GetMethod("TryFindSpawnPosition",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,arguments);
                Require(found,"No legal spawn for slot "+i);
                var from=(Vector3)arguments[2];
                Require(NavMesh.SamplePosition(player.transform.position,out var to,6f,spawnFilter),"No player destination for slot "+i);
                if(NavMesh.CalculatePath(from,to.position,spawnFilter,route)&&route.status==NavMeshPathStatus.PathComplete)spawnRoutes++;
            }

            Vector3 origin=new Vector3(2000,1000,2000);
            var sources=new List<NavMeshBuildSource>{Box(origin-Vector3.up*.25f,new Vector3(30,.5f,30))};
            var stale=NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0),sources,new Bounds(origin,new Vector3(32,12,32)),Vector3.zero,Quaternion.identity);
            temporary.Add(stale);handles.Add(NavMesh.AddNavMeshData(stale));
            sources.Add(Box(origin+Vector3.up*2f,new Vector3(1,4,12)));
            var accurate=NavMeshBuilder.BuildNavMeshData(settings,sources,new Bounds(origin,new Vector3(32,12,32)),Vector3.zero,Quaternion.identity);
            temporary.Add(accurate);handles.Add(NavMesh.AddNavMeshData(accurate));
            Vector3 start=origin+Vector3.left*5f,goal=origin+Vector3.right*5f;
            var direct=new NavMeshPath();
            var oldFilter=new NavMeshQueryFilter{agentTypeID=0,areaMask=NavMesh.AllAreas};
            Require(NavMesh.CalculatePath(start,goal,oldFilter,direct)&&direct.corners.Length==2,"Test requires overlapping stale humanoid shortcut.");
            var detour=new NavMeshPath();
            Require(NavMesh.CalculatePath(start,goal,filter,detour)&&detour.status==NavMeshPathStatus.PathComplete&&detour.corners.Length>=4,"Dedicated hunter path takes an old shortcut through the wall.");
            Require(detour.corners.Any(c=>Mathf.Abs(c.z-origin.z)>7f),"Route does not leave room for the hunter body around wall ends.");
            for(int i=0;i<roster.Count;i++)
            {
                var prefab=roster.GetPrefab(i);var ownFilter=FilterFor(sizes,prefab);
                if(ownFilter.agentTypeID!=type)
                {
                    var ownMesh=NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(ownFilter.agentTypeID),sources,new Bounds(origin,new Vector3(32,12,32)),Vector3.zero,Quaternion.identity);
                    temporary.Add(ownMesh);handles.Add(NavMesh.AddNavMeshData(ownMesh));
                }
                var hunter=UnityEngine.Object.Instantiate(prefab,start,Quaternion.identity);
                Call(hunter.GetComponent<SphereBossPatrol>(),"Awake");Call(hunter,"Awake");
                var agent=hunter.GetComponent<NavMeshAgent>();agent.agentTypeID=ownFilter.agentTypeID;
                Require((bool)Call(hunter,"TryFindPath",start,goal),"Controller does not find an obstacle detour: "+prefab.name);
                var controllerPath=(NavMeshPath)typeof(SphereBossSkirmisher).GetField("path",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(hunter);
                Require(controllerPath.corners.Length>=4,"Controller takes a shortcut through an obstacle: "+prefab.name);
                Require(NavMesh.GetSettingsByID(ownFilter.agentTypeID).agentRadius>=hunter.GetComponent<SphereCollider>().radius*Mathf.Abs(hunter.transform.lossyScale.x),"Baked clearance is smaller than the body.");
            }

            Vector3 blockedOrigin=origin+Vector3.right*60f;
            var blockedSources=new List<NavMeshBuildSource>{Box(blockedOrigin-Vector3.up*.25f,new Vector3(30,.5f,30)),Box(blockedOrigin+Vector3.up*2f,new Vector3(1,4,40))};
            var blockedMesh=NavMeshBuilder.BuildNavMeshData(settings,blockedSources,new Bounds(blockedOrigin,new Vector3(32,12,44)),Vector3.zero,Quaternion.identity);
            temporary.Add(blockedMesh);handles.Add(NavMesh.AddNavMeshData(blockedMesh));
            var blocked=UnityEngine.Object.Instantiate(roster.GetPrefab(1),blockedOrigin+Vector3.left*5f,Quaternion.identity);
            Call(blocked.GetComponent<SphereBossPatrol>(),"Awake");Call(blocked,"Awake");
            var blockedAgent=blocked.GetComponent<NavMeshAgent>();blockedAgent.agentTypeID=type;
            Require(!(bool)Call(blocked,"TryFindPath",blocked.transform.position,blockedOrigin+Vector3.right*5f),"A sealed wall should not have a complete route.");
            var partial=(NavMeshPath)typeof(SphereBossSkirmisher).GetField("path",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(blocked);
            Require(partial.status==NavMeshPathStatus.PathPartial&&partial.corners.Length>1&&partial.corners.Last().x<blockedOrigin.x,"Partial approach crosses a sealed wall.");
            Require(!(bool)Call(blocked,"TryFindPath",blocked.transform.position,blockedOrigin+Vector3.up*1000f)&&partial.corners.Length==0,"An invalid destination reuses an old partial path.");

            // Heightfield ridge: actual Terrain source, not a cube standing in for Terrain.
            var terrain=new TerrainData{heightmapResolution=65,size=new Vector3(30,8,30)};
            temporary.Add(terrain);var heights=new float[65,65];
            for(int z=14;z<51;z++)for(int x=30;x<35;x++)heights[z,x]=.7f;
            terrain.SetHeights(0,0,heights);
            Vector3 terrainOrigin=origin+Vector3.forward*50f;
            var terrainSources=new List<NavMeshBuildSource>{new NavMeshBuildSource{shape=NavMeshBuildSourceShape.Terrain,
                sourceObject=terrain,transform=Matrix4x4.TRS(terrainOrigin,Quaternion.identity,Vector3.one),area=0}};
            var terrainMesh=NavMeshBuilder.BuildNavMeshData(settings,terrainSources,new Bounds(terrainOrigin+new Vector3(15,4,15),new Vector3(34,12,34)),Vector3.zero,Quaternion.identity);
            temporary.Add(terrainMesh);handles.Add(NavMesh.AddNavMeshData(terrainMesh));
            start=terrainOrigin+new Vector3(8,0,15);goal=terrainOrigin+new Vector3(22,0,15);
            Require(NavMesh.SamplePosition(start,out var terrainStart,2f,filter)&&NavMesh.SamplePosition(goal,out var terrainGoal,2f,filter)
                &&NavMesh.CalculatePath(terrainStart.position,terrainGoal.position,filter,detour)&&detour.status==NavMeshPathStatus.PathComplete
                &&detour.corners.Length>=4,"Hunter does not find a route around a steep Terrain ridge.");
            return "PASS: size-specific agent types and body clearance; overlapping stale humanoid mesh cannot shortcut through a wall; complete wide detour around wall; Terrain heightfield ridge detour. Current level: complete player routes="+actualRoutes+", unreachable placements="+unreachable+", valid spawns=5, complete routes from spawns="+spawnRoutes+". No Play Mode; user scene unchanged.";
        }
        finally
        {
            foreach(var handle in handles)if(handle.valid)handle.Remove();
            foreach(var value in temporary)if(value!=null)UnityEngine.Object.DestroyImmediate(value);
            SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
            Require(original.isDirty==dirty,"Navigation verification changed the user's scene.");
        }
    }
    private static string BuildPath()=>"Assets/Resources/SphereBoss/SmallBossNavigation.asset";
    private static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(value,args);
    private static NavMeshQueryFilter FilterFor(SerializedProperty sizes,SphereBossSkirmisher hunter)
    {
        float radius=hunter.GetComponent<SphereCollider>().radius*Mathf.Abs(hunter.transform.lossyScale.x)+.03f;
        int type=sizes.GetArrayElementAtIndex(sizes.arraySize-1).FindPropertyRelative("agentType").intValue;
        for(int i=0;i<sizes.arraySize;i++)
        {
            var entry=sizes.GetArrayElementAtIndex(i);
            if(entry.FindPropertyRelative("radius").floatValue<radius)continue;
            type=entry.FindPropertyRelative("agentType").intValue;break;
        }
        return new NavMeshQueryFilter{agentTypeID=type,areaMask=NavMesh.AllAreas};
    }
    private static NavMeshBuildSource Box(Vector3 center,Vector3 size)=>new NavMeshBuildSource{shape=NavMeshBuildSourceShape.Box,
        transform=Matrix4x4.TRS(center,Quaternion.identity,Vector3.one),size=size,area=0};
}
