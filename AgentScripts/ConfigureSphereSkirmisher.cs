using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class ConfigureSphereSkirmisher
{
    private const string PrefabPath = "Assets/Prefabs/Surface Sphere Boss Variant.prefab";

    public static string Inspect()
    {
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var player = GameObject.FindGameObjectWithTag("Player");
        var filter = new NavMeshQueryFilter { agentTypeID = 0, areaMask = NavMesh.AllAreas };
        var path = new NavMeshPath();
        bool sampledStart = prefab != null && NavMesh.SamplePosition(prefab.transform.position, out _, 8f, filter);
        bool reachable = prefab != null && player != null
            && NavMesh.SamplePosition(prefab.transform.position, out NavMeshHit from, 8f, filter)
            && NavMesh.SamplePosition(player.transform.position, out NavMeshHit to, 3f, filter)
            && NavMesh.CalculatePath(from.position, to.position, filter, path) && path.status == NavMeshPathStatus.PathComplete;
        return "stage=" + (stage != null ? stage.assetPath : "none") + " stageDirty=" + (stage != null && stage.scene.isDirty)
            + " sceneDirty=" + SceneManager.GetActiveScene().isDirty + " player=" + (player != null ? player.name : "missing")
            + " prefab=" + (prefab != null) + " startOnNav=" + sampledStart + " pathToPlayer=" + reachable
            + " corners=" + path.corners.Length + " scale=" + (prefab != null ? prefab.transform.localScale.ToString() : "missing")
            + " skirmisher=" + (prefab != null && prefab.GetComponent<SphereBossSkirmisher>() != null)
            + " sceneBosses=" + string.Join(",", UnityEngine.Object.FindObjectsByType<SphereBossPatrol>(FindObjectsSortMode.None).Select(b => b.name));
    }

    public static string Configure()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play before configuring the small boss prefab.");
        var stage = PrefabStageUtility.GetCurrentPrefabStage();
        if (stage != null && stage.assetPath == PrefabPath)
        {
            if (stage.scene.isDirty) throw new InvalidOperationException("Save the open prefab before configuring it.");
            if (!stage.prefabContentsRoot.TryGetComponent<SphereBossSkirmisher>(out _))
                Undo.AddComponent<SphereBossSkirmisher>(stage.prefabContentsRoot);
            PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot, PrefabPath);
        }
        else
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (!root.TryGetComponent<SphereBossSkirmisher>(out _)) root.AddComponent<SphereBossSkirmisher>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        return Inspect();
    }
}
