using UnityEngine;

public sealed class SmallBossRoster : ScriptableObject
{
    [SerializeField] private SphereBossSkirmisher[] prefabs = new SphereBossSkirmisher[0];
    public int Count => prefabs.Length;
    public SphereBossSkirmisher GetPrefab(int slot) => prefabs.Length > 0 ? prefabs[slot % prefabs.Length] : null;
}
