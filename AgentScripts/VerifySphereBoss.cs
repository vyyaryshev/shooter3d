using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class VerifySphereBoss
{
    public static string Live()
    {
        return "playing="+EditorApplication.isPlaying+" frame="+Time.frameCount+"\n"+string.Join("\n",
            UnityEngine.Object.FindObjectsByType<SphereBossPatrol>(FindObjectsSortMode.None).Select(b=>
            {
                var agent=b.GetComponent<NavMeshAgent>();var tentacles=b.GetComponentInChildren<SurfaceClingingTentacles>();
                int count=new SerializedObject(tentacles).FindProperty("tentacleCount").intValue;
                return b.name+" mode="+new SerializedObject(b).FindProperty("movementMode").enumValueIndex+" point="+b.CurrentPoint+" blocked="+b.RouteBlocked+" position="+b.transform.position
                    +" onMesh="+agent.isOnNavMesh+" velocity="+(agent.isOnNavMesh?agent.velocity:Vector3.zero)
                    +" tendrils="+count+" grips="+tentacles.AttachedCount+" readable="+tentacles.GetComponent<MeshFilter>().sharedMesh.isReadable;
            }));
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Call(object instance, string method, params object[] values) => instance.GetType().GetMethod(method, Private).Invoke(instance, values);
    private static object Field(object instance, string name) => instance.GetType().GetField(name, Private).GetValue(instance);
    private static object ArmField(object arm, string name) => arm.GetType().GetField(name).GetValue(arm);
    private static void Require(bool valid, string message) { if (!valid) throw new Exception(message); }

    public static string Run()
    {
        Require(!EditorApplication.isPlaying, "Run isolated verification after stopping Play Mode.");
        Scene original = SceneManager.GetActiveScene(); bool wasDirty = original.isDirty;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/SphereBoss/Surface Sphere Boss.prefab");
        Require(prefab != null, "Missing sphere boss prefab.");
        Require(!prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name.IndexOf("pupil",StringComparison.OrdinalIgnoreCase)>=0
            || t.name.IndexOf("iris",StringComparison.OrdinalIgnoreCase)>=0 || t.name.IndexOf("maw",StringComparison.OrdinalIgnoreCase)>=0
            || t.name.IndexOf("fang",StringComparison.OrdinalIgnoreCase)>=0), "Boss still has pupils, irises or a mouth.");
        var eyes = prefab.GetComponentsInChildren<MeshFilter>(true).Where(m=>m.name.EndsWith("burning eye")).ToArray();
        Require(eyes.Length==2 && eyes.All(e=>e.sharedMesh.vertexCount==8), "Expected two angular six-corner eyes.");
        Require(eyes.All(e=>e.GetComponent<Renderer>().sharedMaterial.GetColor("_EmissionColor").maxColorComponent>1), "Eyes do not emit light.");

        var live = UnityEngine.Object.FindObjectsByType<SphereBossPatrol>(FindObjectsSortMode.None)
            .First(b=>b.gameObject.scene==original && b.GetComponent<SphereBossSkirmisher>()==null);
        var route = new SerializedObject(live).FindProperty("patrolPoints");
        var query = new NavMeshQueryFilter { agentTypeID=0,areaMask=NavMesh.AllAreas };
        int routes=route.arraySize;
        bool spatial=new SerializedObject(live).FindProperty("movementMode").enumValueIndex==0;
        for(int i=0;i<routes;i++)
        {
            var a=(Transform)route.GetArrayElementAtIndex(i).objectReferenceValue;
            var b=(Transform)route.GetArrayElementAtIndex((i+1)%routes).objectReferenceValue;
            var path=new NavMeshPath();
            if(spatial){Require(a!=null&&b!=null,"Missing spatial waypoint "+i);continue;}
            Require(a!=null && b!=null && NavMesh.SamplePosition(a.position,out NavMeshHit from,3f,query)
                && NavMesh.SamplePosition(b.position,out NavMeshHit to,3f,query) && NavMesh.CalculatePath(from.position,to.position,query,path)
                && path.status==NavMeshPathStatus.PathComplete,"Unreachable scene route leg "+i);
        }

        Scene fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        NavMeshData data=null; NavMeshDataInstance handle=default;
        int attached=0,walls=0,ceilings=0,floors=0; float detour=0f;
        try
        {
            Vector3 origin=new Vector3(600,600,600);
            CheckSmallCloudExclusion(prefab,fixture,origin);
            Box("Test floor",origin+Vector3.down*.25f,new Vector3(14,.5f,14));
            var wall=Box("Test wall",origin+new Vector3(3,2,0),new Vector3(.4f,4,6));
            Physics.SyncTransforms();
            var bounds=new Bounds(origin+Vector3.up*2,new Vector3(16,8,16));
            var sources=new List<NavMeshBuildSource>();NavMeshBuilder.CollectSources(bounds,~0,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),sources);
            var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=1.05f;settings.agentHeight=2.9f;
            settings.overrideVoxelSize=true;settings.voxelSize=.2f;
            data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);handle=NavMesh.AddNavMeshData(data);
            Require(NavMesh.SamplePosition(origin,out NavMeshHit start,2f,query),"No test start.");
            Require(NavMesh.SamplePosition(origin+Vector3.right*5,out NavMeshHit end,2f,query),"No test end.");
            var aroundWall=new NavMeshPath();Require(NavMesh.CalculatePath(start.position,end.position,query,aroundWall)
                && aroundWall.status==NavMeshPathStatus.PathComplete && aroundWall.corners.Length>=3,"No route around wall.");
            for(int i=1;i<aroundWall.corners.Length;i++)detour+=Vector3.Distance(aroundWall.corners[i-1],aroundWall.corners[i]);
            Require(detour>Vector3.Distance(start.position,end.position)+2f,"Wall avoidance uses a straight line.");

            var boss=(GameObject)PrefabUtility.InstantiatePrefab(prefab,fixture);boss.transform.position=start.position;
            var patrol=boss.GetComponent<SphereBossPatrol>();Call(patrol,"Awake");
            patrol.SetRoute(new Transform[0]);
            Call(patrol,"Start");
            var cloud=boss.GetComponentInChildren<SphereBossRearCloud>();
            Require(cloud!=null,"Cloud did not appear immediately on startup without waypoints.");
            var first=new GameObject("First test point").transform;first.position=end.position;
            var second=new GameObject("Second test point").transform;second.position=start.position;
            patrol.SetRoute(new[]{first,second});
            var agent=boss.GetComponent<NavMeshAgent>();
            var rigidbody=boss.GetComponent<Rigidbody>();rigidbody.position=end.position;boss.transform.position=end.position;
            Call(patrol,"TickSpatial",.6f);
            Require(patrol.CurrentPoint==1,"Patrol did not advance to the next waypoint.");
            Require(boss.GetComponentInChildren<SphereBossRearCloud>()==cloud,"First checkpoint replaced the startup cloud.");
            boss.transform.localScale=Vector3.one*5f;
            rigidbody.position=start.position;boss.transform.position=start.position;
            Call(patrol,"TickSpatial",.6f);
            Require(boss.GetComponentInChildren<SphereBossRearCloud>()==cloud,"Second checkpoint replaced the startup cloud.");
            Require(fixture.GetRootGameObjects().Count(g=>g.GetComponent<SphereBossPatrol>()!=null)==1,"Checkpoint still spawns a small boss.");
            Physics.SyncTransforms();
            CheckRearCloud(boss,cloud);
            Call(patrol,"Start");
            patrol.SetRoute(new[]{first,second});Call(patrol,"Start");
            Require(boss.GetComponentsInChildren<SphereBossRearCloud>().Length==1,"Waypoint loop duplicated the cloud.");
            boss.transform.localScale=Vector3.one;
            patrol.SetRoute(new Transform[0]);agent.enabled=false;
            rigidbody.position=start.position;boss.transform.position=start.position;Physics.SyncTransforms();
            Vector3 upward=(Vector3)patrol.GetType().GetMethod("PlanSpatialStep",Private).Invoke(patrol,new object[]{start.position+new Vector3(0,3,2),.1f});
            Require(upward.y>0f&&upward.z>0f&&upward.magnitude<.18f,"Spatial waypoints do not move in 3D.");
            Vector3 blockedStep=(Vector3)patrol.GetType().GetMethod("PlanSpatialStep",Private).Invoke(patrol,new object[]{end.position,10f});
            Require(blockedStep.x>0f&&blockedStep.x<2f,"Spatial movement passes through a wall.");
            Vector3 sliding=(Vector3)patrol.GetType().GetMethod("PlanSpatialStep",Private).Invoke(patrol,new object[]{start.position+new Vector3(5,0,4),10f});
            Require(sliding.x<2f&&sliding.z>2f,"Spatial movement does not slide along a wall.");
            CheckSkirmisher(boss,prefab,fixture,start.position,end.position);
            Box("Test ceiling",origin+new Vector3(0,4.1f,0),new Vector3(14,.4f,14));
            Physics.SyncTransforms();
            var tentacles=boss.GetComponentInChildren<SurfaceClingingTentacles>();
            for(int frame=0;frame<70;frame++)Call(tentacles,"Step",.04f);
            var arms=(Array)Field(tentacles,"arms");Require(arms.Length==30,"Expected 30 tendrils.");
            object held=null,wallArm=null;
            foreach(object arm in arms)
            {
                if(ArmField(arm,"phase").ToString()!="Holding")continue;
                attached++;Vector3 normal=(Vector3)ArmField(arm,"normal");
                if(normal.y>.5f)floors++;else if(normal.y<-.5f)ceilings++;else {walls++;wallArm=arm;}
                held=arm;
            }
            Require(floors>0 && walls>0 && ceilings>0,"Missing surface grips: floor="+floors+", wall="+walls+", ceiling="+ceilings);
            Vector3 before=(Vector3)ArmField(held,"tip");boss.transform.position+=new Vector3(.12f,0,.1f);Physics.SyncTransforms();Call(tentacles,"Step",0f);
            Require(Vector3.Distance(before,(Vector3)ArmField(held,"tip"))<.002f,"Grip slides with the body.");
            var surface=(Collider)ArmField(wallArm,"surface");Vector3 previous=(Vector3)ArmField(wallArm,"tip");
            surface.transform.position+=Vector3.right*.2f;Physics.SyncTransforms();Call(tentacles,"Step",.01f);
            Require(Vector3.Distance((Vector3)ArmField(wallArm,"tip")-previous,Vector3.right*.2f)<.003f,"Grip does not follow its surface.");
            var mesh=tentacles.GetComponent<MeshFilter>().sharedMesh;
            Require(mesh.vertices.All(v=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z)),"Invalid tendril coordinates.");
            CheckRing(mesh);
            CheckTrailAndReturn(boss,tentacles,held);
            CheckRearMotion(boss);
            CheckTerrain(boss,tentacles,origin+new Vector3(40,0,40));
            // SendMessage is a runtime API and asserts on non-ExecuteAlways behaviours in Edit Mode.
            patrol.HealthChanged(new HealthChangedMessage(0,1000,1000,1000));
            for(int i=0;i<60;i++)Call(tentacles,"Step",.04f);
            Require(patrol.IsDead && !agent.enabled && tentacles.AttachedCount==0,"Death did not stop movement and release grips.");
            Require(!cloud.gameObject.activeSelf && !cloud.GetComponent<BoxCollider>().enabled,"Death left the cloud lethal.");
        }
        finally
        {
            if(handle.valid)NavMesh.RemoveNavMeshData(handle);
            SceneManager.SetActiveScene(original);EditorSceneManager.CloseScene(fixture,true);
            if(data!=null)UnityEngine.Object.DestroyImmediate(data);
        }
        Require(original.isDirty==wasDirty,"Verification changed the original scene dirty state.");
        return "PASS: angular pupil-free eyes/no mouth; "+routes+" assigned waypoints; hunter variants at scales 0.59/1.11/5 never emit clouds; main boss immediate startup rear cloud without waypoints: black prewarmed particles, scale-5 rear coverage, follows turns, lethal player contact/front safe, no enemy damage or duplicate cloud, death shutdown; skirmisher wall detour, strike occlusion/reach and exclusive attack slot; 3D step/collision checks and waypoint advance; ground NavMesh wall detour="+detour
            +"; 30 tendrils, held="+attached+" (floor="+floors+", wall="+walls+", ceiling="+ceilings+"); fixed/moving anchors, trajectory lag, curved return, 9 living rear growths; all 30 grip open uneven Terrain at scales 1 and 5 with majority held on average; distant-terrain rejection, circular sections and death pass. No Play Mode.";
    }

    private static void CheckSmallCloudExclusion(GameObject prefab,Scene fixture,Vector3 origin)
    {
        foreach(float scale in new[]{.59f,1.11f,5f})
        {
            var small=(GameObject)PrefabUtility.InstantiatePrefab(prefab,fixture);
            try
            {
                small.transform.position=origin;small.transform.localScale=Vector3.one*scale;
                var patrol=small.GetComponent<SphereBossPatrol>();Call(patrol,"Awake");
                var hunter=small.AddComponent<SphereBossSkirmisher>();Call(hunter,"Awake");
                if(scale==5f)hunter.enabled=false;
                Call(patrol,"Start");Call(patrol,"Start");
                Require(small.GetComponentInChildren<SphereBossRearCloud>(true)==null,"Hunter variant emits a cloud at scale "+scale);
            }
            finally { UnityEngine.Object.DestroyImmediate(small); }
        }
    }

    private static void CheckRearCloud(GameObject boss,SphereBossRearCloud cloud)
    {
        var smoke=cloud.GetComponent<ParticleSystem>();var box=cloud.GetComponent<BoxCollider>();
        var shader=smoke.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader;
        Require(smoke.particleCount>100 && smoke.main.simulationSpace==ParticleSystemSimulationSpace.Local,"Cloud is empty or leaves a detached particle trail.");
        Require(shader!=null && shader.name=="Shooter3D/Black Rear Cloud" && shader.isSupported && !ShaderUtil.ShaderHasError(shader),"Black cloud shader cannot render.");
        Require(smoke.main.startColor.color.r<.01f && box.isTrigger,"Cloud is not black or its lethal collider is solid.");
        Require(box.bounds.size.x>20f && box.bounds.size.y>20f,"Cloud does not cover the rear of a scale-5 boss.");
        Vector3 originalPosition=boss.transform.position;Quaternion originalRotation=boss.transform.rotation;
        boss.transform.SetPositionAndRotation(originalPosition+new Vector3(3,0,2),Quaternion.Euler(0,90,0));Physics.SyncTransforms();
        Vector3 bodyCenter=boss.transform.TransformPoint(boss.GetComponent<SphereCollider>().center);
        Require(cloud.transform.parent==boss.transform && Vector3.Dot(cloud.transform.position-bodyCenter,boss.transform.forward)<-5f,"Cloud fails to follow a moving/turning boss from behind.");
        var victim=new GameObject("Rear cloud test player");victim.tag="Player";
        var legacy=victim.AddComponent<PlayerHealth>();
        var hitbox=new GameObject("Untagged child hitbox");hitbox.transform.SetParent(victim.transform,false);hitbox.AddComponent<CapsuleCollider>();
        var enemy=GameObject.CreatePrimitive(PrimitiveType.Capsule);var enemyHP=enemy.AddComponent<PlayerHealth>();enemyHP.currentHP=100;
        try
        {
            enemy.transform.position=cloud.transform.position;
            legacy.currentHP=100;victim.transform.position=bodyCenter+boss.transform.forward*12f;
            Physics.SyncTransforms();Call(cloud,"FixedUpdate");
            Require(legacy.currentHP==100,"Cloud kills a player standing in front of the boss.");
            Vector3 ground=cloud.transform.position;ground.y=boss.transform.position.y+1f;
            Vector3[] rearPositions={cloud.transform.position,ground,cloud.transform.TransformPoint(Vector3.right*box.size.x*.4f)};
            foreach(Vector3 point in rearPositions)
            {
                legacy.currentHP=100;victim.transform.position=point;Physics.SyncTransforms();Call(cloud,"FixedUpdate");
                Require(legacy.currentHP==0,"Cloud does not kill at its rear center, ground or wide flank.");
            }
            Require(enemyHP.currentHP==100 && boss.GetComponent<Health>().GetHealth()>0,"Cloud damages non-player creatures.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(victim);UnityEngine.Object.DestroyImmediate(enemy);
            boss.transform.SetPositionAndRotation(originalPosition,originalRotation);Physics.SyncTransforms();
        }
    }

    private static void CheckSkirmisher(GameObject boss,GameObject prefab,Scene fixture,Vector3 start,Vector3 end)
    {
        var ai=boss.AddComponent<SphereBossSkirmisher>();Call(ai,"Awake");
        Require((bool)Field(boss.GetComponent<SphereBossPatrol>(),"externalControl"),"Patrol still competes with skirmisher movement.");
        Require((bool)ai.GetType().GetMethod("TryFindPath",Private).Invoke(ai,new object[]{start,end}),"Skirmisher has no maze path.");
        var path=(NavMeshPath)Field(ai,"path");Require(path.corners.Length>=3,"Skirmisher runs straight through the wall.");
        Require((float)Field(ai,"circleSpeed")>15f && (float)Field(ai,"lungeSpeed")>(float)Field(ai,"circleSpeed"),"Skirmisher speeds do not create a fast rush.");
        var peer=(GameObject)PrefabUtility.InstantiatePrefab(prefab,fixture);peer.transform.position=start+Vector3.back*5;
        var peerAi=peer.AddComponent<SphereBossSkirmisher>();Call(peerAi,"Awake");
        Require((bool)ai.GetType().GetMethod("AcquireAttack",Private).Invoke(ai,null),"First skirmisher cannot claim an attack.");
        Require(!(bool)peerAi.GetType().GetMethod("AcquireAttack",Private).Invoke(peerAi,null),"Two skirmishers attack at once.");
        Call(ai,"ReleaseAttack");
        Require((bool)peerAi.GetType().GetMethod("AcquireAttack",Private).Invoke(peerAi,null),"Next skirmisher cannot take its turn.");
        UnityEngine.Object.DestroyImmediate(peer);
        Require((bool)ai.GetType().GetMethod("AcquireAttack",Private).Invoke(ai,null),"Destroyed skirmisher kept the attack slot.");
        Call(ai,"ReleaseAttack");
        var victim=GameObject.CreatePrimitive(PrimitiveType.Capsule);victim.name="Skirmisher test target";
        victim.AddComponent<Health>();
        Vector3 center=boss.transform.TransformPoint(boss.GetComponent<SphereCollider>().center);
        victim.transform.position=center+Vector3.left*1.8f;ai.SetTarget(victim.transform);Physics.SyncTransforms();
        Require((bool)ai.GetType().GetMethod("CanStrike",Private).Invoke(ai,null),"Clear close target cannot be struck.");
        var wall=Box("Strike occlusion wall",center+Vector3.left*.9f,new Vector3(.15f,4,2));Physics.SyncTransforms();
        Require(!(bool)ai.GetType().GetMethod("CanStrike",Private).Invoke(ai,null),"Skirmisher damages through a wall.");
        UnityEngine.Object.DestroyImmediate(wall);victim.transform.position=center+Vector3.left*20f;Physics.SyncTransforms();
        Require(!(bool)ai.GetType().GetMethod("CanStrike",Private).Invoke(ai,null),"Skirmisher damages a distant target.");
        UnityEngine.Object.DestroyImmediate(victim);
        // Return the shared fixture to the slow boss settings for the remaining animation tests.
        boss.GetComponentInChildren<SurfaceClingingTentacles>().SetMotionSpeed(0f);
    }

    private static void CheckTrailAndReturn(GameObject boss,SurfaceClingingTentacles tentacles,object arm)
    {
        arm.GetType().GetField("hold").SetValue(arm,100f);
        Vector3 anchor=(Vector3)ArmField(arm,"tip");
        for(int frame=0;frame<20;frame++)
        {
            boss.transform.position+=(frame<10?Vector3.right:Vector3.forward)*.04f;
            Physics.SyncTransforms();Call(tentacles,"Step",.04f);
        }
        Require(ArmField(arm,"phase").ToString()=="Holding","Trajectory test lost its anchor.");
        Require(Vector3.Distance(anchor,(Vector3)ArmField(arm,"tip"))<.002f,"Trail pulls the attached tip away from its anchor.");
        Vector3 middle=((Vector3[])ArmField(arm,"worldPath"))[12];
        float memory=(float)Field(tentacles,"trailMemory");
        tentacles.GetType().GetField("trailMemory",Private).SetValue(tentacles,0f);Call(tentacles,"Step",0f);
        Require(Vector3.Distance(middle,((Vector3[])ArmField(arm,"worldPath"))[12])>.025f,"No visible bend from the boss trajectory.");
        tentacles.GetType().GetField("trailMemory",Private).SetValue(tentacles,memory);Call(tentacles,"Step",0f);
        Vector3 root=((Vector3[])ArmField(arm,"worldPath"))[0];
        Call(tentacles,"BeginReturn",arm,root);
        Vector3[] path=(Vector3[])((Vector3[])ArmField(arm,"returnPath")).Clone();
        Call(tentacles,"Step",.04f);
        float progress=(float)ArmField(arm,"returnProgress"),ring=progress*24;
        int first=Mathf.Min(23,Mathf.FloorToInt(ring));
        Vector3 expected=Vector3.Lerp(path[first],path[first+1],ring-first);
        Require(Vector3.Distance(expected,(Vector3)ArmField(arm,"tip"))<.002f,"Return cuts across the saved tentacle curve.");
        Require(Vector3.Distance(anchor,(Vector3)ArmField(arm,"tip"))<.2f,"Return starts with an abrupt jump.");
        for(int frame=0;frame<300 && ArmField(arm,"phase").ToString()=="Retracting";frame++)Call(tentacles,"Step",.04f);
        Require(ArmField(arm,"phase").ToString()=="Seeking" && Vector3.Distance(root,(Vector3)ArmField(arm,"tip"))<.003f,"Return did not reach the body.");
    }

    private static void CheckRearMotion(GameObject boss)
    {
        var motion=boss.GetComponent<SphereBossMotion>();Call(motion,"Awake");
        var filter=(MeshFilter)Field(motion,"growthFilter");
        Require(filter!=null && Field(motion,"growthMesh")!=null,"Rear mesh was not initialized.");
        Vector3[] before=filter.sharedMesh.vertices;
        for(int frame=0;frame<40;frame++)
        {
            motion.GetType().GetField("elapsed",Private).SetValue(motion,frame*.04f);
            Call(motion,"StepGrowths",.04f);
        }
        Vector3[] after=filter.sharedMesh.vertices;
        for(int tube=0;tube<9;tube++)
        {
            int first=tube*21*11,tip=first+20*11;
            Require(Vector3.Distance(before[tip],after[tip])>.025f,"A rear tip remains frozen.");
            Require(Vector3.Distance(before[first],after[first])<.01f,"A rear root detached from the body.");
            Vector3 center=Vector3.zero;
            for(int side=0;side<10;side++)center+=after[first+10*11+side]/10;
            float radius=Vector3.Distance(center,after[first+10*11]);
            for(int side=1;side<10;side++)Require(Mathf.Abs(Vector3.Distance(center,after[first+10*11+side])-radius)<.001f,"Rear growth became flat.");
        }
    }

    private static void CheckTerrain(GameObject boss,SurfaceClingingTentacles tentacles,Vector3 origin)
    {
        var data=new TerrainData { heightmapResolution=33,size=new Vector3(20,3,20) };
        GameObject terrainObject=null;
        try
        {
            var heights=new float[33,33];
            for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=.15f+.12f*Mathf.Sin(x*.12f)+z*.003f;
            data.SetHeights(0,0,heights);
            terrainObject=Terrain.CreateTerrainGameObject(data);terrainObject.transform.position=origin;
            var terrain=terrainObject.GetComponent<Terrain>();
            boss.transform.position=origin+new Vector3(10,2,10);
            boss.transform.position=new Vector3(boss.transform.position.x,terrain.SampleHeight(boss.transform.position)+origin.y+.15f,boss.transform.position.z);
            Vector3 ground=boss.transform.position;
            for(int size=0;size<2;size++)
            {
                boss.transform.localScale=Vector3.one*(size==0?1f:5f);
                boss.transform.position=ground+Vector3.up*(size==0?0f:3.55f);
                Physics.SyncTransforms();Call(tentacles,"ReleaseMesh");
                var gripped=new bool[30];int peak=0,totalHeld=0,samples=0;
                for(int frame=0;frame<450;frame++)
                {
                    Call(tentacles,"Step",.04f);
                    var arms=(Array)Field(tentacles,"arms");int held=0;
                    for(int index=0;index<arms.Length;index++)
                    {
                        object arm=arms.GetValue(index);
                        if(ArmField(arm,"phase").ToString()!="Holding" || !(ArmField(arm,"surface") is TerrainCollider))continue;
                        gripped[index]=true;held++;
                        Vector3 point=(Vector3)ArmField(arm,"lastPoint"),normal=(Vector3)ArmField(arm,"normal");
                        Vector3 contact=point-normal*.018f;
                        Require(Mathf.Abs(contact.y-(terrain.SampleHeight(contact)+origin.y))<.04f,"Terrain grip floats above the heightmap.");
                    }
                    peak=Mathf.Max(peak,held);
                    if(frame>=150){totalHeld+=held;samples++;}
                }
                Require(gripped.All(g=>g),"Some tendrils never grip open Terrain at scale "+boss.transform.localScale.x+": "+gripped.Count(g=>g)+"/30.");
                Require(peak>=20 && totalHeld/(float)samples>15f,"Most tendrils stay free at scale "+boss.transform.localScale.x+": peak="+peak+", mean="+totalHeld/(float)samples);
            }
            boss.transform.position=ground+Vector3.up*80f;Physics.SyncTransforms();
            Call(tentacles,"ReleaseMesh");
            for(int frame=0;frame<100;frame++)
            {
                Call(tentacles,"Step",.04f);
                Require(tentacles.AttachedCount==0,"Tendrils reach distant terrain across the scene.");
            }
        }
        finally
        {
            if(terrainObject!=null)UnityEngine.Object.DestroyImmediate(terrainObject);
            UnityEngine.Object.DestroyImmediate(data);
        }
    }

    private static GameObject Box(string name,Vector3 point,Vector3 scale)
    {
        var box=GameObject.CreatePrimitive(PrimitiveType.Cube);box.name=name;box.transform.position=point;box.transform.localScale=scale;return box;
    }

    private static void CheckRing(Mesh mesh)
    {
        const int sides=8,segments=24,stride=25*9;
        Vector3[] vertices=mesh.vertices;
        for(int tube=0;tube<30;tube++)
        {
            int first=tube*stride+segments/2*(sides+1);Vector3 center=Vector3.zero;
            for(int side=0;side<sides;side++)center+=vertices[first+side]/sides;
            float radius=Vector3.Distance(center,vertices[first]);
            if(radius<.01f)continue;
            for(int side=1;side<sides;side++)Require(Mathf.Abs(Vector3.Distance(center,vertices[first+side])-radius)<.001f,"A ring became thin.");
        }
    }
}
