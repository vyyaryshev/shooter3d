using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Shared only by small hunters. The main boss keeps its own spatial patrol.
public sealed class SmallBossNavigation : ScriptableObject
{
    [SerializeField] private string scenePath;
    [System.Serializable]
    private struct SizeClass
    {
        public NavMeshData navigation;
        public int agentType;
        public float radius;
    }
    [SerializeField] private SizeClass[] sizes;
    private static readonly Dictionary<int, List<NavMeshDataInstance>> loaded = new Dictionary<int, List<NavMeshDataInstance>>();

    public static int AgentTypeFor(Scene scene, int fallback, float bodyRadius)
    {
        if (!Application.isPlaying) return fallback;
        var configuration = Resources.Load<SmallBossNavigation>("SphereBoss/SmallBossNavigation");
        if (configuration == null || configuration.sizes == null || configuration.sizes.Length == 0 || configuration.scenePath != scene.path)
            return fallback;
        // All classes use different agent types, so their surfaces cannot offer each
        // other shortcuts. Register each mesh once, shared by every hunter in this scene.
        if (!loaded.ContainsKey(scene.handle))
        {
            var meshes = new List<NavMeshDataInstance>();
            foreach (var size in configuration.sizes)
                if (size.navigation != null) meshes.Add(NavMesh.AddNavMeshData(size.navigation));
            loaded[scene.handle]=meshes;
        }
        SceneManager.sceneUnloaded -= Unload;
        SceneManager.sceneUnloaded += Unload;
        foreach (var size in configuration.sizes)
            if (size.navigation != null && size.radius >= bodyRadius + .03f) return size.agentType;
        return configuration.sizes[configuration.sizes.Length-1].agentType;
    }

    private static void Unload(Scene scene)
    {
        if (!loaded.TryGetValue(scene.handle,out var meshes)) return;
        foreach (var instance in meshes) if (instance.valid) instance.Remove();
        loaded.Remove(scene.handle);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (var meshes in loaded.Values)
            foreach (var instance in meshes) if (instance.valid) instance.Remove();
        loaded.Clear();
        SceneManager.sceneUnloaded -= Unload;
    }
}
