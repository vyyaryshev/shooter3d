using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class VerifySphereBossAreaAttack
{
    private const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
    private static object Call(object value,string method,params object[] args)=>value.GetType().GetMethod(method,Private).Invoke(value,args);
    private static object Field(object value,string name)=>value.GetType().GetField(name,Private).GetValue(value);
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    public static string Run()
    {
        var original=SceneManager.GetActiveScene();bool dirty=original.isDirty;var randomState=UnityEngine.Random.state;
        var fixture=EditorSceneManager.NewPreviewScene();TerrainData terrainData=null;
        var physicsObjects=new List<GameObject>();
        try
        {
            Vector3 center=new Vector3(3040,1500,3040);
            terrainData=new TerrainData{heightmapResolution=33,size=new Vector3(80,4,80)};
            var heights=new float[33,33];
            for(int z=0;z<33;z++)for(int x=0;x<33;x++)heights[z,x]=.06f+.02f*Mathf.Sin(x*.3f)*Mathf.Cos(z*.25f);
            terrainData.SetHeights(0,0,heights);
            var terrainObject=Terrain.CreateTerrainGameObject(terrainData);physicsObjects.Add(terrainObject);terrainObject.hideFlags=HideFlags.HideAndDontSave;terrainObject.transform.position=center-new Vector3(40,0,40);
            var terrain=terrainObject.GetComponent<Terrain>();
            var root=new GameObject("Area attack fixture boss");root.SetActive(false);SceneManager.MoveGameObjectToScene(root,fixture);root.transform.position=center+Vector3.up*12f;
            root.transform.localScale=Vector3.one*4f;root.AddComponent<SphereCollider>().center=Vector3.up*1.4f;
            root.AddComponent<UnityEngine.AI.NavMeshAgent>().enabled=false;
            var patrol=root.AddComponent<SphereBossPatrol>();root.SetActive(true);if(!Application.isPlaying)Call(patrol,"Awake");
            foreach(var audio in root.GetComponentsInChildren<AudioSource>())audio.mute=true;
            var area=root.GetComponent<SphereBossAreaAttack>();Require(area!=null,"Large boss did not get the area attack.");Call(area,"Awake");
            var points=new Transform[3];
            for(int i=0;i<points.Length;i++){points[i]=new GameObject("Area route "+i).transform;SceneManager.MoveGameObjectToScene(points[i].gameObject,fixture);points[i].position=center+Vector3.up*(i==0?0:i==1?4:45);}
            patrol.SetRoute(points);Require((int)Call(area,"ActivationPoint")==2,"Minor slope incorrectly starts the major-climb attack.");
            var target=GameObject.CreatePrimitive(PrimitiveType.Sphere);physicsObjects.Add(target);target.hideFlags=HideFlags.HideAndDontSave;target.name="Area fixture player";target.transform.position=center+Vector3.up;
            var health=target.AddComponent<Health>();health.SetStartingHealth(500);var body=target.AddComponent<Rigidbody>();body.useGravity=false;
            area.SetTarget(target.transform);Physics.SyncTransforms();
            Call(area,"Tick",.1f);Require(!area.PhaseStarted&&area.ActiveStrikeCount==0,"Area attack starts before the climb.");
            var index=typeof(SphereBossPatrol).GetField("<CurrentPoint>k__BackingField",Private);index.SetValue(patrol,1);
            Call(area,"Tick",.1f);Require(!area.PhaseStarted,"Minor rise starts the attack.");
            index.SetValue(patrol,2);
            for(int i=0;i<8;i++)
            {
                int before=area.ActiveStrikeCount;Call(area,"Tick",2f);
                Require(area.ActiveStrikeCount==before+1,"Controller spawned a synchronized volley or failed to schedule an independent strike: step="+i+" count="+area.ActiveStrikeCount+" before="+before+" phase="+area.PhaseStarted);
            }
            Require(area.PhaseStarted&&area.ActiveStrikeCount==8,"Eight independent tentacles are not active together.");
            Call(area,"Tick",10f);Require(area.ActiveStrikeCount==8,"Concurrent strike limit was exceeded.");
            var strikes=((IEnumerable)Field(area,"strikes")).Cast<SphereBossAreaStrike>().ToArray();
            Require(strikes.Select(s=>(float)Field(s,"warning")).Distinct().Count()>1,"All tentacles share the same strike clock.");
            foreach(var strike in strikes)
            {
                Vector3 delta=strike.ImpactPoint-target.transform.position;delta.y=0;
                Require(delta.magnitude>=7.99f,"Target is clustered next to the player.");
                Vector3 zone=strike.ImpactPoint-root.transform.position;zone.y=0;
                Require(zone.magnitude+2.5f<=35.01f,"Warning footprint extends outside the boss attack area.");
                var marker=strike.transform.Find("Red impact warning").GetComponent<MeshRenderer>();
                Require(marker.sharedMaterial.shader.name=="Shooter3D/TentacleWarning"&&!ShaderUtil.ShaderHasError(marker.sharedMaterial.shader),"Red warning shader is missing or invalid.");
                var mesh=marker.GetComponent<MeshFilter>().sharedMesh;
                Require(mesh.vertexCount>100,"Warning is not a filled area.");
                foreach(var vertex in mesh.vertices)
                {
                    Vector3 world=marker.transform.TransformPoint(vertex);float floor=terrain.SampleHeight(world)+terrain.transform.position.y;
                    Require(Mathf.Abs(world.y-floor)<.13f,"Warning does not follow uneven Terrain.");
                }
            }
            var first=strikes[0];Vector3 locked=first.ImpactPoint;
            target.transform.position=locked+Vector3.up*.8f;Physics.SyncTransforms();
            float warning=(float)Field(first,"warning"),extension=(float)Field(first,"extension");
            Call(first,"Tick",warning-.01f);Require(health.GetHealth()==500,"Warning deals damage before impact.");
            body.linearVelocity=new Vector3(2,0,1);Vector3 velocity=body.linearVelocity;
            Call(first,"Tick",extension+.02f);Require(health.GetHealth()==450,"Tentacle does not damage a player in the marked area.");
            Vector3 source=(Vector3)Call(area,"SourcePoint",locked);
            Require(Vector3.Distance(source,root.GetComponent<SphereCollider>().bounds.center)<.01f,"Tentacle root does not start inside the boss model.");
            var tube=(OrganicTubeMesh)Field(first,"tube");Vector3 edge=first.transform.TransformPoint(tube.Mesh.vertices[0]);
            Require(Mathf.Abs(Vector3.Distance(edge,source)-.45f)<.01f,"Tentacles are not using the thicker radius.");
            Require(!(bool)Field(strikes[2],"impacted"),"Other tentacles strike simultaneously instead of following their own clocks.");
            Call(first,"Tick",.05f);Require(health.GetHealth()==450&&body.linearVelocity==velocity,"Strike repeats damage or launches the player.");
            var second=strikes[1];Vector3 secondPoint=second.ImpactPoint;
            target.transform.position=secondPoint+Vector3.right*7f+Vector3.up;Physics.SyncTransforms();
            Require(second.ImpactPoint==secondPoint,"Warning follows the player instead of staying fixed.");
            Call(second,"Tick",(float)Field(second,"warning")+(float)Field(second,"extension")+.01f);
            Require(health.GetHealth()==450,"Player outside the marked area cannot dodge the strike.");
            target.transform.position=locked+Vector3.right*2f+Vector3.up*.8f;
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);physicsObjects.Add(wall);wall.hideFlags=HideFlags.HideAndDontSave;wall.transform.position=locked+Vector3.right+Vector3.up;wall.transform.localScale=new Vector3(.2f,2f,3f);Physics.SyncTransforms();
            Call(area,"DamageAt",locked,Vector3.up,2.5f,50);Require(health.GetHealth()==450,"Area damage passes through a wall.");
            wall.SetActive(false);target.transform.position=locked-Vector3.up*6f;Physics.SyncTransforms();
            Call(area,"DamageAt",locked,Vector3.up,2.5f,50);Require(health.GetHealth()==450,"Area damage reaches a different floor.");
            patrol.HealthChanged(new HealthChangedMessage(0,1000,1000,1000));Call(area,"Tick",.1f);
            Require(area.ActiveStrikeCount==0&&strikes.All(s=>s==null),"Boss death leaves pending damaging strikes.");
            var minion=new GameObject("Area fixture minion");minion.SetActive(false);SceneManager.MoveGameObjectToScene(minion,fixture);minion.AddComponent<SphereCollider>();minion.AddComponent<SphereBossSkirmisher>();
            minion.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled=false;minion.SetActive(true);if(!Application.isPlaying)Call(minion.GetComponent<SphereBossPatrol>(),"Awake");
            Require(minion.GetComponent<SphereBossAreaAttack>()==null,"Small boss received the large boss area attack.");
            return "PASS: major-climb gate; staggered scheduling with eight independent strikes; warnings entirely inside the 35m boss zone, 8m player spacing; thick tendrils rooted inside the model; fixed targets; red Terrain-conforming warning shader; warning before impact; one hit only; dodge/wall/floor protection; no impulse; death cleanup; no attack on minions. Isolated preview scene, no Play Mode started.";
        }
        finally
        {
            foreach(var temporary in physicsObjects)if(temporary!=null)UnityEngine.Object.DestroyImmediate(temporary);
            EditorSceneManager.ClosePreviewScene(fixture);
            if(terrainData!=null)UnityEngine.Object.DestroyImmediate(terrainData);
            UnityEngine.Random.state=randomState;Require(original.isDirty==dirty,"Area verification changed the user's unsaved scene.");
        }
    }
}
