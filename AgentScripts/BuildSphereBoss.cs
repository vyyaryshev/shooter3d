using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

public static class BuildSphereBoss
{
    public const string Folder = "Assets/SphereBoss/";
    public const string PrefabPath = Folder + "Surface Sphere Boss.prefab";
    private const string ScenePath = "Assets/Scenes/bossfight 1.unity";
    private const int TentacleCount = 30;

    public static string Build()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != ScenePath || scene.isDirty || AnimationMode.InAnimationMode())
            throw new InvalidOperationException("Save bossfight 1 and leave Animation Mode before installing the new boss.");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            throw new InvalidOperationException("The sphere boss already exists. Use its prefab or the targeted Refresh methods.");
        if (!Directory.Exists("Temp")) Directory.CreateDirectory("Temp");
        if (!File.Exists("Temp/SphereBossSceneBefore.unity")) File.Copy(ScenePath, "Temp/SphereBossSceneBefore.unity");
        if (!AssetDatabase.IsValidFolder("Assets/SphereBoss")) AssetDatabase.CreateFolder("Assets", "SphereBoss");

        Vector3 requestedSpawn = new Vector3(104.3f, 0f, 145f);
        NavMeshData navigation = BakeNavigation();
        GameObject navObject = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Sphere Boss Navigation");
        if (navObject == null) { navObject = new GameObject("Sphere Boss Navigation"); Undo.RegisterCreatedObjectUndo(navObject, "Add sphere boss navigation"); }
        var surface = navObject.GetComponent<NavMeshSurface>();
        if (surface == null) surface = Undo.AddComponent<NavMeshSurface>(navObject);
        surface.RemoveData(); surface.navMeshData = navigation; surface.agentTypeID = 0;
        surface.collectObjects = CollectObjects.Volume; surface.center = new Vector3(98f, 12f, 135f);
        surface.size = new Vector3(66f, 60f, 66f); surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.AddData();
        var query = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        if (!NavMesh.SamplePosition(requestedSpawn, out NavMeshHit spawn, 4f, query))
            throw new InvalidOperationException("No walkable ground at the sphere boss spawn.");

        var preview = new PreviewRenderUtility(); GameObject instance;
        try
        {
            GameObject model = CreateModel(); preview.AddSingleGO(model);
            model.transform.position = spawn.position;
            Physics.SyncTransforms();
            var tendrils = model.GetComponentInChildren<SurfaceClingingTentacles>();
            Mesh rest = tendrils.BakePreview();
            rest = Put(rest, "Resting Tendrils.asset");
            tendrils.GetComponent<MeshFilter>().sharedMesh = rest;
            model.transform.position = Vector3.zero;
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(model, PrefabPath);
            instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        }
        finally { preview.Cleanup(); }
        Undo.RegisterCreatedObjectUndo(instance, "Add surface sphere boss");
        instance.transform.position = spawn.position;
        GameObject route = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Sphere Boss Route");
        if (route == null) { route = new GameObject("Sphere Boss Route"); Undo.RegisterCreatedObjectUndo(route, "Add boss route"); }
        Vector3[] positions = { new Vector3(104.3f,0,145), new Vector3(100,0,147), new Vector3(91.5f,0,144), new Vector3(91.5f,0,133), new Vector3(104,0,133) };
        var markers = new Transform[positions.Length];
        for (int i = 0; i < markers.Length; i++)
        {
            var marker = new GameObject("Point " + (i + 1).ToString("00"));
            Undo.RegisterCreatedObjectUndo(marker, "Add boss waypoint"); marker.transform.SetParent(route.transform);
            if (!NavMesh.SamplePosition(positions[i], out NavMeshHit point, 4f, query)) throw new InvalidOperationException("Waypoint is outside navigation: " + i);
            marker.transform.position = point.position; markers[i] = marker.transform;
        }
        var patrol = instance.GetComponent<SphereBossPatrol>();
        var serialized = new SerializedObject(patrol); var points = serialized.FindProperty("patrolPoints");
        points.arraySize = markers.Length;
        for (int i = 0; i < markers.Length; i++) points.GetArrayElementAtIndex(i).objectReferenceValue = markers[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = instance;
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.LookAt(instance.transform.position + Vector3.up * 1.4f, Quaternion.Euler(12f, 200f, 0), 8f);
        return "Created Surface Sphere Boss in bossfight 1; prefab=" + PrefabPath + "; 5 ordered waypoints; 30 surface tendrils; NavMesh vertices=" + NavMesh.CalculateTriangulation().vertices.Length;
    }

    private static NavMeshData BakeNavigation()
    {
        var bounds = new Bounds(new Vector3(98f, 12f, 135f), new Vector3(66f, 60f, 66f));
        var markups = new List<NavMeshBuildMarkup>();
        foreach (GameObject player in GameObject.FindGameObjectsWithTag("Player"))
            markups.Add(new NavMeshBuildMarkup { root = player.transform, ignoreFromBuild = true });
        foreach (var boss in UnityEngine.Object.FindObjectsByType<SphereBossPatrol>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            markups.Add(new NavMeshBuildMarkup { root = boss.transform, ignoreFromBuild = true });
        var sources = new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
        sources.RemoveAll(s => s.component is Collider collider && collider.isTrigger);
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 1.05f; settings.agentHeight = 2.9f; settings.agentClimb = 0.4f; settings.agentSlope = 45f;
        settings.overrideVoxelSize = true; settings.voxelSize = 0.2f;
        settings.overrideTileSize = true; settings.tileSize = 128;
        var mesh = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
        if (mesh == null) throw new InvalidOperationException("Sphere boss navigation bake failed.");
        mesh.name = "Sphere Boss Arena Navigation";
        return Put(mesh, "Arena Navigation.asset");
    }

    private static GameObject CreateModel()
    {
        var root = new GameObject("Surface Sphere Boss"); root.tag = "Enemy";
        root.layer = LayerMask.NameToLayer("Enemy");
        var bodyMaterial = Material("Dark organic hide", new Color(0.065f, 0.009f, 0.017f), 0.76f);
        var black = Material("Wet black tendrils", new Color(0.008f, 0.006f, 0.011f), 0.86f);
        var vein = Material("Blood under hide", new Color(0.22f, 0.012f, 0.024f), 0.65f);
        var eye = Material("Burning eyes", new Color(0.85f, 0.12f, 0.045f), 0.5f, new Color(6f, 0.23f, 0.06f));
        Mesh sphere = PrimitiveMesh(PrimitiveType.Sphere);
        var core = MeshObject("Organic Sphere", root.transform, Put(CreateBody(), "Organic Sphere.asset"), bodyMaterial);
        core.transform.localPosition = Vector3.up * 1.4f;
        MeshObject("Occipital Growths", core.transform, Put(CreateGrowths(), "Rear Growths.asset"), black);
        MeshObject("Raised organic veins", core.transform, Put(CreateVeins(), "Organic Veins.asset"), vein);
        var eyes = new List<Renderer>();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 center = new Vector3(side * 0.36f, 0.24f, 0.99f);
            var socket = MeshObject(side < 0 ? "Left eye socket" : "Right eye socket", core.transform,
                Put(CreateEye(side, 1.22f, 0.018f), (side < 0 ? "Left" : "Right") + " Socket.asset"), black);
            socket.transform.localPosition = center;
            var eyeball = MeshObject(side < 0 ? "Left burning eye" : "Right burning eye", core.transform,
                Put(CreateEye(side, 1f, 0.045f), (side < 0 ? "Left" : "Right") + " Eye.asset"), eye);
            eyeball.transform.localPosition = center; eyes.Add(eyeball.GetComponent<Renderer>());
            var light = new GameObject("Eye spill light").AddComponent<Light>(); light.transform.SetParent(eyeball.transform, false);
            light.transform.localPosition = Vector3.forward * 0.2f; light.type = LightType.Point;
            light.color = new Color(1f,0.035f,0.01f); light.range = 3f; light.intensity = 1.4f; light.shadows = LightShadows.None;
        }
        var tendrilObject = MeshObject("Surface Tendrils", root.transform, null, black);
        var tendrils = tendrilObject.AddComponent<SurfaceClingingTentacles>();
        var data = new SerializedObject(tendrils); data.FindProperty("emissionRoot").objectReferenceValue = core.transform;
        data.FindProperty("tentacleCount").intValue = TentacleCount;
        var pads = data.FindProperty("adhesionPads"); pads.arraySize = TentacleCount;
        for (int i = 0; i < TentacleCount; i++)
        {
            var pad = MeshObject("Surface Grip " + (i+1).ToString("00"), root.transform, sphere, black);
            pad.transform.localScale = new Vector3(0.18f,0.025f,0.16f); pad.SetActive(false);
            pads.GetArrayElementAtIndex(i).objectReferenceValue = pad.transform;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        var collider = root.AddComponent<SphereCollider>(); collider.center = Vector3.up * 1.4f; collider.radius = 1.08f;
        var body = root.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
        root.AddComponent<Health>();
        var agent = root.AddComponent<NavMeshAgent>(); agent.enabled = false;
        agent.radius = 1.05f; agent.height = 2.9f; agent.speed = 1.7f; agent.acceleration = 2.5f; agent.angularSpeed = 95f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        root.AddComponent<SphereBossPatrol>();
        var motion = root.AddComponent<SphereBossMotion>(); var motionData = new SerializedObject(motion);
        motionData.FindProperty("body").objectReferenceValue = core.transform;
        var eyeFields = motionData.FindProperty("eyes"); eyeFields.arraySize = eyes.Count;
        for (int i = 0; i < eyes.Count; i++) eyeFields.GetArrayElementAtIndex(i).objectReferenceValue = eyes[i];
        motionData.ApplyModifiedPropertiesWithoutUndo();
        return root;
    }

    private static Material Material(string name, Color color, float smoothness, Color emission = default)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        material.SetColor("_BaseColor",color); material.SetFloat("_Smoothness",smoothness);
        if (emission.maxColorComponent > 0f) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor",emission); }
        return Put(material, name + ".mat");
    }

    private static T Put<T>(T asset, string file) where T : UnityEngine.Object
    {
        string path = Folder + file;
        T existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing == null) { AssetDatabase.CreateAsset(asset,path); return asset; }
        EditorUtility.CopySerialized(asset,existing); UnityEngine.Object.DestroyImmediate(asset);
        EditorUtility.SetDirty(existing); AssetDatabase.SaveAssetIfDirty(existing); return existing;
    }

    private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
    {
        var go = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)); go.transform.SetParent(parent,false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = material; return go;
    }

    private static Mesh PrimitiveMesh(PrimitiveType type)
    {
        var go = GameObject.CreatePrimitive(type); Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
        UnityEngine.Object.DestroyImmediate(go); return mesh;
    }

    private static Mesh CreateBody()
    {
        const int rings = 32, sides = 64; var vertices = new Vector3[(rings+1)*(sides+1)]; var uv = new Vector2[vertices.Length];
        var indices = new List<int>();
        for (int ring=0;ring<=rings;ring++) for(int side=0;side<=sides;side++)
        {
            float phi=ring/(float)rings*Mathf.PI, theta=side/(float)sides*Mathf.PI*2f;
            Vector3 p=new Vector3(Mathf.Sin(phi)*Mathf.Cos(theta),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(theta));
            float radius=1.065f*(1f+0.028f*Mathf.Sin(p.x*15+p.y*9)*Mathf.Sin(p.z*12-p.y*7)+0.018f*Mathf.Sin(p.y*21+p.z*11));
            int v=ring*(sides+1)+side; vertices[v]=Vector3.Scale(p*radius,new Vector3(1f,0.95f,1f));uv[v]=new Vector2(side/(float)sides,ring/(float)rings);
            if(ring==rings||side==sides)continue;int next=v+sides+1;
            indices.AddRange(new[]{v,v+1,next,v+1,next+1,next});
        }
        var mesh=new Mesh{name="Lumpy organic sphere"};mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices.ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
    }

    private static Mesh CreateEye(int side,float size,float bulge)
    {
        Vector2[] outline={new Vector2(-.39f,0),new Vector2(-.17f,-.085f),new Vector2(.15f,-.06f),
            new Vector2(.37f,0),new Vector2(.14f,.085f),new Vector2(-.16f,.105f)};
        int steps=outline.Length;var vertices=new Vector3[steps+2];var triangles=new int[steps*3];
        Vector3 center=new Vector3(side*.36f,.24f,.99f);var turn=Quaternion.Euler(0,0,side*17f);
        vertices[0]=Vector3.forward*bulge;
        for(int i=0;i<=steps;i++)
        {
            Vector2 corner=outline[i%steps];Vector3 p=turn*new Vector3(corner.x*size,corner.y*size,0);
            float x=center.x+p.x,y=center.y+p.y;
            p.z=Mathf.Sqrt(Mathf.Max(.1f,1.09f*1.09f-x*x-y*y))-center.z+bulge*.2f;
            vertices[i+1]=p;if(i==steps)continue;triangles[i*3]=0;triangles[i*3+1]=i+1;triangles[i*3+2]=i+2;
        }
        var mesh=new Mesh{name="Curved angry eye"};mesh.vertices=vertices;mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
    }

    public static string RefreshEyes()
    {
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Stop Play Mode before updating the prefab eyes.");
        var prefab=PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            foreach(Transform t in prefab.GetComponentsInChildren<Transform>(true).ToArray())
                if(t.name=="Hot iris"||t.name=="Vertical black pupil")UnityEngine.Object.DestroyImmediate(t.gameObject);
            for(int side=-1;side<=1;side+=2)
            {
                string label=side<0?"Left":"Right";
                Put(CreateEye(side,1.22f,.018f),label+" Socket.asset");
                Put(CreateEye(side,1f,.045f),label+" Eye.asset");
            }
            PrefabUtility.SaveAsPrefabAsset(prefab,PrefabPath);
        }
        finally{PrefabUtility.UnloadPrefabContents(prefab);}
        AssetDatabase.DeleteAsset(Folder+"Eye inner glow.mat");
        return "Updated both eyes: sharp six-corner silhouettes, no pupils or irises; no mouth.";
    }

    public static string RefreshTendrils()
    {
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Stop Play Mode before updating the prefab.");
        var prefab=PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var tendrils=prefab.GetComponentInChildren<SurfaceClingingTentacles>();
            var material=tendrils.GetComponent<Renderer>().sharedMaterial;
            var padMesh=prefab.GetComponentsInChildren<MeshFilter>(true).First(m=>m.name.StartsWith("Surface Grip")).sharedMesh;
            var data=new SerializedObject(tendrils);data.FindProperty("tentacleCount").intValue=TentacleCount;
            data.FindProperty("reach").floatValue=8f;
            var pads=data.FindProperty("adhesionPads");pads.arraySize=TentacleCount;
            for(int i=0;i<TentacleCount;i++)
            {
                string name="Surface Grip "+(i+1).ToString("00");
                Transform pad=prefab.transform.Find(name);
                if(pad==null)pad=MeshObject(name,prefab.transform,padMesh,material).transform;
                pad.localScale=new Vector3(.18f,.025f,.16f);pad.gameObject.SetActive(false);
                pads.GetArrayElementAtIndex(i).objectReferenceValue=pad;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            prefab.transform.position=Vector3.zero;
            Mesh mesh=tendrils.BakePreview(false);mesh=Put(mesh,"Resting Tendrils.asset");
            tendrils.GetComponent<MeshFilter>().sharedMesh=mesh;
            prefab.transform.position=Vector3.zero;
            PrefabUtility.SaveAsPrefabAsset(prefab,PrefabPath);
        }
        finally{PrefabUtility.UnloadPrefabContents(prefab);}
        // Prefab changes propagate to instances; leave any user's unsaved scene work intact.
        return "30 tendrils, split into floor/wall/ceiling searches; close surfaces only; idle free tips stay visible.";
    }

    public static string RenderPreview()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Stop Play Mode before rendering the isolated preview.");
        var originalScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var staging=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(staging);
        var preview=new PreviewRenderUtility();var floorMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        floorMaterial.SetColor("_BaseColor",new Color(.085f,.095f,.11f));
        var sheet=new Texture2D(1536,768,TextureFormat.RGB24,false);
        try
        {
            var model=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            model.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);preview.AddSingleGO(model);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(0,-.18f,0);floor.transform.localScale=new Vector3(15,.3f,15);floor.GetComponent<Renderer>().sharedMaterial=floorMaterial;preview.AddSingleGO(floor);
            preview.camera.fieldOfView=35f;preview.camera.nearClipPlane=.03f;preview.camera.farClipPlane=100;
            preview.camera.clearFlags=CameraClearFlags.SolidColor;preview.camera.backgroundColor=new Color(.018f,.023f,.032f);
            preview.lights[0].intensity=2.5f;preview.lights[0].transform.rotation=Quaternion.Euler(40,-35,0);
            preview.lights[1].intensity=1.4f;preview.lights[1].color=new Color(.4f,.55f,.75f);preview.lights[1].transform.rotation=Quaternion.Euler(15,140,0);preview.ambientColor=new Color(.3f,.3f,.33f);
            for(int view=0;view<2;view++)
            {
                preview.camera.transform.position=view==0?new Vector3(-5,3.4f,8):new Vector3(5,3.5f,-8);
                preview.camera.transform.LookAt(new Vector3(0,1.3f,0));
                preview.BeginPreview(new Rect(0,0,768,768),GUIStyle.none);preview.Render(true);var texture=preview.EndPreview();
                var rt=RenderTexture.GetTemporary(768,768,0);var previous=RenderTexture.active;
                Graphics.Blit(texture,rt);RenderTexture.active=rt;sheet.ReadPixels(new Rect(0,0,768,768),view*768,0);RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);
            }
            sheet.Apply();File.WriteAllBytes("Temp/SphereBossPreview.png",sheet.EncodeToPNG());
        }
        finally
        {
            preview.Cleanup();UnityEngine.Object.DestroyImmediate(sheet);UnityEngine.Object.DestroyImmediate(floorMaterial);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(originalScene);EditorSceneManager.CloseScene(staging,true);
        }
        return "Temp/SphereBossPreview.png";
    }

    private static Mesh CreateGrowths()
    {
        var tubes=new OrganicTubeMesh(9,20,10,"Occipital fleshy growths");var centers=new Vector3[21];
        for(int i=0;i<9;i++)
        {
            float angle=i/9f*Mathf.PI*2;Vector3 direction=new Vector3(Mathf.Cos(angle)*.7f,Mathf.Sin(angle)*.7f,-.72f).normalized;
            Vector3 start=direction*.93f,end=start+new Vector3(direction.x*.8f,direction.y*.65f+.2f,-1.1f-Mathf.Repeat(i*.618f,1f)*.5f);
            for(int ring=0;ring<centers.Length;ring++){float t=ring/20f;centers[ring]=Vector3.Lerp(start,end,t)+new Vector3(-direction.y,direction.x,.1f)*Mathf.Sin(t*Mathf.PI)*.28f;}
            tubes.SetTube(i,centers,.13f+Mathf.Repeat(i*.37f,1f)*.045f,.012f);
        }
        tubes.Commit();return tubes.Detach();
    }

    private static Mesh CreateVeins()
    {
        var tubes=new OrganicTubeMesh(7,24,6,"Raised veins on the sphere");var centers=new Vector3[25];
        for(int i=0;i<7;i++)
        {
            for(int ring=0;ring<centers.Length;ring++)
            {
                float t=ring/24f,phi=Mathf.Lerp(.25f,2.8f,t),theta=i*2.39996f+Mathf.Sin(t*5+i)*.2f;
                centers[ring]=new Vector3(Mathf.Sin(phi)*Mathf.Cos(theta),Mathf.Cos(phi)*.95f,Mathf.Sin(phi)*Mathf.Sin(theta))*1.08f;
            }
            tubes.SetTube(i,centers,.022f,.009f);
        }
        tubes.Commit();return tubes.Detach();
    }

    public static string Inspect()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var report = new StringBuilder(scene.path + " dirty=" + scene.isDirty + "\n");
        foreach (var root in scene.GetRootGameObjects().Where(o => o.name == "points" || o.name == "boss"))
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Take(32))
                report.AppendLine(t.name + " position=" + t.position + " components="
                    + string.Join(",", t.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().Name)));
        foreach (var surface in UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            report.AppendLine("NavMeshSurface " + surface.name + " active=" + surface.isActiveAndEnabled + " data=" + (surface.navMeshData != null));
        report.AppendLine("NavMesh vertices=" + NavMesh.CalculateTriangulation().vertices.Length);
        foreach (var player in GameObject.FindGameObjectsWithTag("Player")) report.AppendLine("Player " + player.transform.position);
        return report.ToString();
    }
}
