using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class BuildSmallBossNavigation
{
    public const string ConfigPath="Assets/Resources/SphereBoss/SmallBossNavigation.asset";

    public static string Build()
    {
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlaying||scene.path!="Assets/Scenes/bossfight 1.unity"
            ||scene.isDirty||PrefabStageUtility.GetCurrentPrefabStage()!=null)
            throw new InvalidOperationException("Stop Play and save bossfight 1 before baking small-hunter navigation.");
        var markups=new List<NavMeshBuildMarkup>();
        foreach(var agent in UnityEngine.Object.FindObjectsByType<NavMeshAgent>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(agent.gameObject.scene==scene)markups.Add(new NavMeshBuildMarkup{root=agent.transform,ignoreFromBuild=true});
        foreach(var player in GameObject.FindGameObjectsWithTag("Player"))
            markups.Add(new NavMeshBuildMarkup{root=player.transform,ignoreFromBuild=true});
        foreach(var body in UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            if(body.gameObject.scene==scene&&!body.isKinematic)markups.Add(new NavMeshBuildMarkup{root=body.transform,ignoreFromBuild=true});
        var colliders=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Where(c=>c.gameObject.scene==scene&&c.enabled&&!c.isTrigger).ToArray();
        if(colliders.Length==0)throw new InvalidOperationException("No level colliders to bake.");
        Bounds bounds=colliders[0].bounds;
        foreach(var collider in colliders)bounds.Encapsulate(collider.bounds);
        bounds.Expand(8f);
        var sources=new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(bounds,~0,NavMeshCollectGeometry.PhysicsColliders,0,markups,sources);
        sources.RemoveAll(s=>s.component is Collider c&&(c.isTrigger||c.gameObject.scene!=scene));

        var config=AssetDatabase.LoadAssetAtPath<SmallBossNavigation>(ConfigPath);
        if(config==null){config=ScriptableObject.CreateInstance<SmallBossNavigation>();AssetDatabase.CreateAsset(config,ConfigPath);}
        var values=new SerializedObject(config);
        values.FindProperty("scenePath").stringValue=scene.path;
        var sizes=values.FindProperty("sizes");sizes.arraySize=3;
        float[] radii={.7f,.85f,1.25f};float[] heights={1.8f,2.2f,3.3f};
        string[] names={"Small Sphere Hunters Tiny","Small Sphere Hunters Medium","Small Sphere Hunters"};
        string[] suffixes={"Tiny","Medium",""};
        for(int i=0;i<radii.Length;i++)
        {
            var settings=Settings(names[i],radii[i],heights[i]);
            var data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);
            if(data==null)throw new InvalidOperationException("Small hunter navigation bake failed: "+names[i]);
            data.name=names[i]+" Terrain Navigation";
            string path="Assets/Resources/SphereBoss/SmallBossNavMesh"+suffixes[i]+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<NavMeshData>(path);
            if(existing==null){AssetDatabase.CreateAsset(data,path);existing=data;}
            else{EditorUtility.CopySerialized(data,existing);UnityEngine.Object.DestroyImmediate(data);AssetDatabase.SaveAssetIfDirty(existing);}
            var entry=sizes.GetArrayElementAtIndex(i);
            entry.FindPropertyRelative("navigation").objectReferenceValue=existing;
            entry.FindPropertyRelative("agentType").intValue=settings.agentTypeID;
            entry.FindPropertyRelative("radius").floatValue=radii[i];
        }
        values.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssetIfDirty(config);
        // Save only navigation settings, never unrelated dirty scene/prefab assets.
        // Unity's serializer accepts non-persistent objects only. Clone this one
        // settings object so saving it cannot flush unrelated dirty assets.
        var snapshot=UnityEngine.Object.Instantiate(UnityEditor.Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings"));
        try{UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(new[]{snapshot},"ProjectSettings/NavMeshAreas.asset",true);}
        finally{UnityEngine.Object.DestroyImmediate(snapshot);}
        return "Baked three independent hunter meshes: radii .70/.85/1.25m, voxel .10m; physics sources="+sources.Count+", full level bounds="+bounds+". User scene and original prefabs unchanged.";
    }

    private static NavMeshBuildSettings Settings(string name,float radius,float height)
    {
        int type=0;bool found=false;
        for(int i=0;i<NavMesh.GetSettingsCount();i++)
        {
            var entry=NavMesh.GetSettingsByIndex(i);
            if(NavMesh.GetSettingsNameFromID(entry.agentTypeID)==name){type=entry.agentTypeID;found=true;break;}
        }
        if(!found)type=NavMesh.CreateSettings().agentTypeID;
        var projectValues=new SerializedObject(UnityEditor.Unsupported.GetSerializedAssetInterfaceSingleton("NavMeshProjectSettings"));
        var types=projectValues.FindProperty("m_Settings");
        var names=projectValues.FindProperty("m_SettingNames");names.arraySize=types.arraySize;
        for(int i=0;i<types.arraySize;i++)
        {
            var entry=types.GetArrayElementAtIndex(i);
            if(entry.FindPropertyRelative("agentTypeID").intValue!=type)continue;
            names.GetArrayElementAtIndex(i).stringValue=name;
            entry.FindPropertyRelative("agentRadius").floatValue=radius;
            entry.FindPropertyRelative("agentHeight").floatValue=height;
            entry.FindPropertyRelative("agentClimb").floatValue=.4f;
            entry.FindPropertyRelative("manualCellSize").intValue=1;
            entry.FindPropertyRelative("cellSize").floatValue=.1f;
            entry.FindPropertyRelative("manualTileSize").intValue=1;
            entry.FindPropertyRelative("tileSize").intValue=128;
        }
        projectValues.ApplyModifiedPropertiesWithoutUndo();
        return NavMesh.GetSettingsByID(type);
    }
}
