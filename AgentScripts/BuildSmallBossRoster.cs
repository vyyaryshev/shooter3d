using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BuildSmallBossRoster
{
    public static string Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before building the roster asset.");
        const string path="Assets/Resources/SphereBoss/SmallBossRoster.asset";
        const string folder="Assets/Resources/SphereBoss/Minions";
        if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/Resources/SphereBoss","Minions");
        var sources=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Prefabs"})
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p=>p)
            .Where(p=>AssetDatabase.LoadAssetAtPath<GameObject>(p).GetComponent<SphereBossSkirmisher>()!=null).ToArray();
        if(sources.Length==0)throw new Exception("No small hunter prefabs found.");
        var prefabs=new SphereBossSkirmisher[sources.Length];
        for(int i=0;i<sources.Length;i++)
        {
            string copyPath=folder+"/"+System.IO.Path.GetFileName(sources[i]);
            var copy=AssetDatabase.LoadAssetAtPath<GameObject>(copyPath);
            if(copy==null)
            {
                var root=PrefabUtility.LoadPrefabContents(sources[i]);
                try
                {
                    if(PrefabUtility.IsPartOfPrefabInstance(root))PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                    root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                    root.GetComponent<Health>().SetStartingHealth(500);
                    copy=PrefabUtility.SaveAsPrefabAsset(root,copyPath);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
            AssetDatabase.ImportAsset(copyPath,ImportAssetOptions.ForceSynchronousImport);
            prefabs[i]=AssetDatabase.LoadAssetAtPath<GameObject>(copyPath).GetComponent<SphereBossSkirmisher>();
        }
        var roster=AssetDatabase.LoadAssetAtPath<SmallBossRoster>(path);
        if(roster==null){roster=ScriptableObject.CreateInstance<SmallBossRoster>();AssetDatabase.CreateAsset(roster,path);}
        var values=new SerializedObject(roster);var list=values.FindProperty("prefabs");list.arraySize=prefabs.Length;
        for(int i=0;i<prefabs.Length;i++)list.GetArrayElementAtIndex(i).objectReferenceValue=prefabs[i];
        values.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssetIfDirty(roster);
        return "Roster saved: "+string.Join(", ",prefabs.Select(p=>p.name))+". Five slots, first spawn and per-slot respawn after 60 seconds at the main boss start position.";
    }
}
