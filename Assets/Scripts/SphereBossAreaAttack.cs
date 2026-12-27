using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
[RequireComponent(typeof(SphereBossPatrol),typeof(SphereCollider))]
public sealed class SphereBossAreaAttack : MonoBehaviour
{
    [Header("Start at the major climb")]
    [SerializeField, Min(-1)] private int activationRoutePoint = -1;
    [SerializeField, Min(1f)] private float automaticClimbHeight = 10f;
    [Header("Large attack area")]
    [SerializeField] private Transform attackAreaCenter;
    [SerializeField, Min(5f)] private float attackAreaRadius = 35f;
    [SerializeField, Min(0f)] private float minimumPlayerDistance = 8f;
    [Header("Independent tentacles")]
    [SerializeField, Range(1,16)] private int maximumConcurrentStrikes = 8;
    [SerializeField, Min(.1f)] private float minimumInterval = .25f;
    [SerializeField, Min(.1f)] private float maximumInterval = .45f;
    [SerializeField, Min(.2f)] private float warningTime = 2.4f;
    [SerializeField, Min(.05f)] private float extensionTime = .25f;
    [SerializeField, Min(.05f)] private float returnTime = .6f;
    [SerializeField, Min(.2f)] private float impactRadius = 2.5f;
    [SerializeField, Min(1f)] private float impactHeight = 2f;
    [SerializeField, Min(1)] private int damage = 50;
    [Header("Tentacles emerge from inside the model")]
    [SerializeField] private Transform tentacleOrigin;
    [SerializeField, Min(.02f)] private float tentacleThickness = .45f;
    [SerializeField, Min(.01f)] private float tentacleTipThickness = .14f;
    private SphereBossPatrol boss;
    private SphereBossGrabAttack grab;
    private SphereCollider bodyShape;
    private Transform target;
    private Collider targetShape;
    private Health targetHealth;
    private PlayerHealth legacyHealth;
    private float nextStrike, targetRetry;
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly List<SphereBossAreaStrike> strikes = new List<SphereBossAreaStrike>();
    public bool PhaseStarted { get; private set; }
    public bool IsAlive => isActiveAndEnabled && boss != null && !boss.IsDead;
    public int ActiveStrikeCount => strikes.Count;
    internal float TentacleThickness => tentacleThickness;
    internal float TentacleTipThickness => Mathf.Min(tentacleThickness,tentacleTipThickness);
    private bool TargetAlive => target!=null && target.gameObject.activeInHierarchy && targetShape!=null && targetShape.enabled
        && (targetHealth==null || targetHealth.GetHealth()>0d) && (legacyHealth==null || legacyHealth.currentHP>0);

    private void Awake()
    {
        boss=GetComponent<SphereBossPatrol>();bodyShape=GetComponent<SphereCollider>();TryGetComponent(out grab);
        if(TryGetComponent<SphereBossSkirmisher>(out _))enabled=false;
    }
    private int ActivationPoint()
    {
        if(activationRoutePoint>=0)return activationRoutePoint<boss.RoutePointCount?activationRoutePoint:-1;
        for(int i=1;i<boss.RoutePointCount;i++)
            if(boss.TryGetRoutePoint(i-1,out var previous)&&boss.TryGetRoutePoint(i,out var next)
                &&next.y-previous.y>=automaticClimbHeight)return i;
        return -1;
    }
    private void Update(){Tick(Time.deltaTime);}
    private void Tick(float deltaTime)
    {
        strikes.RemoveAll(s=>s==null);
        if(!IsAlive){ClearStrikes();return;}
        if(!PhaseStarted)
        {
            int point=ActivationPoint();
            if(point<0 || boss.CurrentPoint<point)return;
            PhaseStarted=true;nextStrike=0f;
        }
        if(!TargetAlive)
        {
            ClearStrikes();targetRetry-=deltaTime;
            if(targetRetry<=0f){targetRetry=1f;var player=GameObject.FindGameObjectWithTag("Player");SetTarget(player!=null?player.transform:null);}
            if(!TargetAlive)return;
        }
        if(grab!=null&&grab.IsGrabbing){ClearStrikes();nextStrike=Mathf.Max(nextStrike,warningTime);return;}
        Vector3 center=attackAreaCenter!=null?attackAreaCenter.position:transform.position;
        Vector3 offset=target.position-center;offset.y=0f;
        if(offset.sqrMagnitude>attackAreaRadius*attackAreaRadius)return;
        nextStrike-=deltaTime;
        if(nextStrike>0f||strikes.Count>=maximumConcurrentStrikes)return;
        // Each warning has its own clock. There is no synchronized volley.
        bool created=TrySpawnStrike(center);
        nextStrike=created?Random.Range(minimumInterval,Mathf.Max(minimumInterval,maximumInterval)):.25f;
    }
    public void SetTarget(Transform value)
    {
        target=value;targetShape=null;targetHealth=null;legacyHealth=null;
        if(target==null)return;
        targetHealth=target.GetComponentInParent<Health>();
        if(targetHealth==null)legacyHealth=target.GetComponentInParent<PlayerHealth>();
        if(!target.TryGetComponent(out targetShape))targetShape=target.GetComponentInChildren<Collider>();
    }
    private bool TrySpawnStrike(Vector3 areaCenter)
    {
        if(impactRadius>=attackAreaRadius)return false;
        if(!FindGround(target.position+Vector3.up*2f,16f,float.NaN,out var playerFloor))return false;
        for(int attempt=0;attempt<32;attempt++)
        {
            Vector2 random=Random.insideUnitCircle*(attackAreaRadius-impactRadius);
            Vector3 candidate=new Vector3(areaCenter.x+random.x,playerFloor.point.y,areaCenter.z+random.y);
            Vector3 away=candidate-target.position;away.y=0f;
            if(away.sqrMagnitude<minimumPlayerDistance*minimumPlayerDistance)continue;
            bool spaced=true;
            foreach(var strike in strikes)if(strike!=null&&(strike.ImpactPoint-candidate).sqrMagnitude<impactRadius*impactRadius*2.25f){spaced=false;break;}
            if(!spaced||!FindGround(candidate+Vector3.up*3f,7f,playerFloor.point.y,out var ground))continue;
            if(!FootprintFits(ground.point)||!CanReach(ground.point,ground.normal))continue;
            var root=new GameObject("Boss tentacle area strike");SceneManager.MoveGameObjectToScene(root,gameObject.scene);
            root.transform.position=ground.point;
            var hit=root.AddComponent<SphereBossAreaStrike>();
            hit.Initialize(this,ground.point,ground.normal,impactRadius,warningTime*Random.Range(.85f,1.15f),extensionTime,returnTime,damage);
            strikes.Add(hit);return true;
        }
        return false;
    }
    private bool Ignored(Collider collider)
    {
        if(collider.transform.IsChildOf(transform))return true;
        if(target!=null&&(collider.transform.IsChildOf(target)||target.IsChildOf(collider.transform)))return true;
        return collider.GetComponentInParent<SphereBossPatrol>()!=null;
    }
    private bool FindGround(Vector3 origin,float depth,float level,out RaycastHit ground)
    {
        ground=default;float nearest=float.PositiveInfinity;
        int count=Physics.RaycastNonAlloc(origin,Vector3.down,hits,depth,~0,QueryTriggerInteraction.Ignore);
        if(count==hits.Length)return false;
        for(int i=0;i<count;i++)
        {
            var hit=hits[i];
            if(hit.distance>=nearest||hit.normal.y<.65f||Ignored(hit.collider))continue;
            if(hit.rigidbody!=null&&!hit.rigidbody.isKinematic)continue;
            if(!float.IsNaN(level)&&Mathf.Abs(hit.point.y-level)>1.5f)continue;
            nearest=hit.distance;ground=hit;
        }
        return !float.IsPositiveInfinity(nearest);
    }
    private bool FootprintFits(Vector3 point)
    {
        for(int i=0;i<8;i++)
        {
            float angle=i*Mathf.PI*.25f;
            Vector3 probe=point+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*impactRadius;
            if(!FindGround(probe+Vector3.up*3f,7f,point.y,out _))return false;
        }
        return true;
    }
    internal Vector3 SourcePoint(Vector3 destination)=>tentacleOrigin!=null?tentacleOrigin.position
        :bodyShape!=null?bodyShape.bounds.center:transform.position;
    internal bool CanReach(Vector3 point,Vector3 normal)
    {
        Vector3 end=point+normal*.15f;Vector3 start=SourcePoint(end);
        return LineClear(start+(end-start).normalized*.05f,end);
    }
    private bool LineClear(Vector3 from,Vector3 to)
    {
        Vector3 delta=to-from;if(delta.sqrMagnitude<.0001f)return true;
        int count=Physics.RaycastNonAlloc(from,delta.normalized,hits,Mathf.Max(0,delta.magnitude-.04f),~0,QueryTriggerInteraction.Ignore);
        if(count==hits.Length)return false;
        for(int i=0;i<count;i++)if(!Ignored(hits[i].collider))return false;
        return true;
    }
    internal Vector3 WarningVertex(Vector3 point,Vector3 normal)
    {
        if(FindGround(point+Vector3.up*2f,4f,point.y,out var ground))return ground.point+ground.normal*.035f;
        return point+normal*.035f;
    }
    internal Material TendrilMaterial()
    {
        var source=GetComponentInChildren<SurfaceClingingTentacles>();
        return source!=null?source.GetComponent<MeshRenderer>().sharedMaterial:null;
    }
    internal void DamageAt(Vector3 point,Vector3 normal,float radius,int amount)
    {
        if(!IsAlive||!TargetAlive)return;
        Vector3 contact=targetShape.ClosestPoint(point+normal*.15f),offset=contact-point;
        float height=Vector3.Dot(offset,normal);
        if(height<-.2f||height>impactHeight||Vector3.ProjectOnPlane(offset,normal).sqrMagnitude>radius*radius)return;
        if(!LineClear(point+normal*.15f,contact))return;
        if(targetHealth!=null)targetHealth.Change(-amount);else if(legacyHealth!=null)legacyHealth.TakeDamage(amount);
    }
    private void ClearStrikes()
    {
        foreach(var strike in strikes)if(strike!=null)strike.Cancel();
        strikes.Clear();
    }
    private void OnDisable(){ClearStrikes();}
}
