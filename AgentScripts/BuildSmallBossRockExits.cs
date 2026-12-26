using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class BuildSmallBossRockExits
{
    public static string Build()
    {
        var scene=SceneManager.GetActiveScene();
        if(EditorApplication.isPlaying||scene.isDirty||scene.path!="Assets/Scenes/bossfight 1.unity")
            throw new InvalidOperationException("Stop Play and save bossfight 1 before preparing rock exits.");
        var config=Resources.Load<SmallBossNavigation>("SphereBoss/SmallBossNavigation");
        if(config==null)throw new InvalidOperationException("Build hunter navigation first.");
        var values=new SerializedObject(config);var sizes=values.FindProperty("sizes");
        var handles=new List<NavMeshDataInstance>();var exits=new List<Vector3>();
        var hunters=UnityEngine.Object.FindObjectsByType<SphereBossSkirmisher>(FindObjectsSortMode.None)
            .Where(h=>h.gameObject.scene==scene).OrderBy(h=>h.name).ToArray();
        try
        {
            for(int i=0;i<sizes.arraySize;i++)handles.Add(NavMesh.AddNavMeshData((NavMeshData)sizes.GetArrayElementAtIndex(i).FindPropertyRelative("navigation").objectReferenceValue));
            foreach(var hunter in hunters)
            {
                float radius=hunter.GetComponent<SphereCollider>().radius*Mathf.Abs(hunter.transform.lossyScale.x);
                int type=sizes.GetArrayElementAtIndex(sizes.arraySize-1).FindPropertyRelative("agentType").intValue;
                for(int i=0;i<sizes.arraySize;i++)
                {
                    var size=sizes.GetArrayElementAtIndex(i);
                    if(size.FindPropertyRelative("radius").floatValue<radius+.03f)continue;
                    type=size.FindPropertyRelative("agentType").intValue;break;
                }
                var filter=new NavMeshQueryFilter{agentTypeID=type,areaMask=NavMesh.AllAreas};
                if(!NavMesh.SamplePosition(hunter.transform.position,out var exit,24f,filter))
                    throw new InvalidOperationException("No local rock exit within 24m for "+hunter.name+". Set a walkable Rock Exit Point.");
                // If already standing in a walkable crack, place the sensing/exit
                // point just ahead, rather than waking the monster from inside it.
                if(exit.distance<1f&&NavMesh.SamplePosition(hunter.transform.position+hunter.transform.forward*3f,out var ahead,2f,filter))
                {
                    var path=new NavMeshPath();
                    if(NavMesh.CalculatePath(exit.position,ahead.position,filter,path)&&path.status==NavMeshPathStatus.PathComplete)exit=ahead;
                }
                exits.Add(exit.position);
            }
            var entrances=values.FindProperty("entrances");entrances.arraySize=hunters.Length;
            for(int i=0;i<hunters.Length;i++)
            {
                var entry=entrances.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("hidingPosition").vector3Value=hunters[i].transform.position;
                entry.FindPropertyRelative("exitPosition").vector3Value=exits[i];
                entry.FindPropertyRelative("bodyRadius").floatValue=hunters[i].GetComponent<SphereCollider>().radius*Mathf.Abs(hunters[i].transform.lossyScale.x);
            }
            values.ApplyModifiedPropertiesWithoutUndo();AssetDatabase.SaveAssetIfDirty(config);
            return "Prepared "+hunters.Length+" rock entrances, sensing from exits within 30m; original scene positions and prefabs unchanged. "+
                string.Join("; ",hunters.Select((h,i)=>h.name+" -> "+exits[i]+" ("+Vector3.Distance(h.transform.position,exits[i]).ToString("F1")+"m)"));
        }
        finally{foreach(var handle in handles)if(handle.valid)handle.Remove();}
    }
}
