using UnityEngine;

[CreateAssetMenu(menuName="Shooter 3D/Boss sound profile")]
public sealed class SphereBossSoundProfile : ScriptableObject
{
    [System.Serializable]
    public struct Cue
    {
        public AudioClip clip;
        [Range(0f,1f)] public float volume;
    }
    [SerializeField] private Cue movement = new Cue { volume=.4f };
    [SerializeField] private Cue grab = new Cue { volume=.8f };
    [SerializeField] private Cue pull = new Cue { volume=.65f };
    [SerializeField] private Cue damage = new Cue { volume=.6f };
    [SerializeField] private Cue death = new Cue { volume=1f };
    [SerializeField] private Cue roar = new Cue { volume=.8f };
    [SerializeField, Min(.1f)] private float nearDistance = 8f;
    [SerializeField, Min(1f)] private float farDistance = 80f;
    [SerializeField, Range(.5f,1.5f)] private float movementPitch = .9f;
    public Cue Movement => movement;
    public Cue Grab => grab;
    public Cue Pull => pull;
    public Cue Damage => damage;
    public Cue Death => death;
    public Cue Roar => roar;
    public float NearDistance => nearDistance;
    public float FarDistance => Mathf.Max(nearDistance+.1f,farDistance);
    public float MovementPitch => movementPitch;
}
