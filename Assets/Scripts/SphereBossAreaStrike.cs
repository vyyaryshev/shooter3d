using UnityEngine;
using UnityEngine.Rendering;

public sealed class SphereBossAreaStrike : MonoBehaviour
{
    private SphereBossAreaAttack owner;
    private Vector3 point,normal;
    private float radius,warning,extension,retraction,age;
    private int damage;
    private bool impacted,launched,finished;
    private OrganicTubeMesh tube;
    private Mesh warningMesh;
    private MeshRenderer warningRenderer,tubeRenderer;
    private Material warningMaterial,fallbackTubeMaterial;
    private readonly Vector3[] centers=new Vector3[25];
    public Vector3 ImpactPoint=>point;

    public void Initialize(SphereBossAreaAttack source,Vector3 position,Vector3 surfaceNormal,float size,float warningDuration,float extendDuration,float returnDuration,int hitDamage)
    {
        owner=source;point=position;normal=surfaceNormal.normalized;radius=size;
        warning=warningDuration;extension=extendDuration;retraction=returnDuration;damage=hitDamage;
        BuildWarning();
        var tendril=new GameObject("Striking tentacle");tendril.transform.SetParent(transform,false);
        tube=new OrganicTubeMesh(1,24,8,"Boss area-strike tendril");tendril.AddComponent<MeshFilter>().sharedMesh=tube.Mesh;
        tubeRenderer=tendril.AddComponent<MeshRenderer>();tubeRenderer.sharedMaterial=owner.TendrilMaterial();
        if(tubeRenderer.sharedMaterial==null)
        {
            fallbackTubeMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            fallbackTubeMaterial.SetColor("_BaseColor",new Color(.012f,.008f,.015f));tubeRenderer.sharedMaterial=fallbackTubeMaterial;
        }
        tubeRenderer.enabled=false;
    }
    private void BuildWarning()
    {
        const int sides=48,rings=4;
        var vertices=new Vector3[1+sides*rings];var uv=new Vector2[vertices.Length];var indices=new int[sides*3+(rings-1)*sides*6];
        Vector3 right=Vector3.ProjectOnPlane(Vector3.right,normal).normalized,forward=Vector3.Cross(normal,right).normalized;
        vertices[0]=transform.InverseTransformPoint(point+normal*.035f);uv[0]=Vector2.one*.5f;
        for(int ring=0;ring<rings;ring++)for(int side=0;side<sides;side++)
        {
            float angle=side*Mathf.PI*2f/sides,t=(ring+1f)/rings;
            Vector3 radial=right*Mathf.Cos(angle)+forward*Mathf.Sin(angle);int index=1+ring*sides+side;
            vertices[index]=transform.InverseTransformPoint(owner.WarningVertex(point+radial*(radius*t),normal));
            uv[index]=Vector2.one*.5f+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(t*.5f);
        }
        int cursor=0;
        for(int side=0;side<sides;side++){indices[cursor++]=0;indices[cursor++]=1+side;indices[cursor++]=1+(side+1)%sides;}
        for(int ring=1;ring<rings;ring++)for(int side=0;side<sides;side++)
        {
            int a=1+(ring-1)*sides+side,b=1+(ring-1)*sides+(side+1)%sides,c=1+ring*sides+side,d=1+ring*sides+(side+1)%sides;
            indices[cursor++]=a;indices[cursor++]=c;indices[cursor++]=b;indices[cursor++]=b;indices[cursor++]=c;indices[cursor++]=d;
        }
        warningMesh=new Mesh{name="Red tentacle warning area"};warningMesh.vertices=vertices;warningMesh.uv=uv;warningMesh.triangles=indices;warningMesh.RecalculateBounds();
        var marker=new GameObject("Red impact warning");marker.transform.SetParent(transform,false);marker.AddComponent<MeshFilter>().sharedMesh=warningMesh;
        warningRenderer=marker.AddComponent<MeshRenderer>();warningRenderer.shadowCastingMode=ShadowCastingMode.Off;warningRenderer.receiveShadows=false;
        var shader=Resources.Load<Shader>("SphereBoss/TentacleWarning");
        warningMaterial=new Material(shader!=null?shader:Shader.Find("Universal Render Pipeline/Unlit"));
        warningRenderer.sharedMaterial=warningMaterial;warningMaterial.SetFloat("_Opacity",1f);
    }
    private void Update(){Tick(Time.deltaTime);}
    private void Tick(float deltaTime)
    {
        if(finished)return;
        if(owner==null||!owner.IsAlive){Cancel();return;}
        age+=deltaTime;
        if(age<warning){warningMaterial.SetFloat("_Progress",age/warning);return;}
        if(!launched)
        {
            if(!owner.CanReach(point,normal)){Cancel();return;}
            launched=true;tubeRenderer.enabled=true;
        }
        float time=age-warning;
        if(time<extension){DrawTentacle(Mathf.Clamp01(time/extension));return;}
        if(!impacted){impacted=true;owner.DamageAt(point,normal,radius,damage);}
        warningMaterial.SetFloat("_Progress",1f);
        warningMaterial.SetFloat("_Opacity",Mathf.Clamp01(1f-(time-extension)/.25f));
        if(time<extension+.2f){DrawTentacle(1f);return;}
        float returning=(time-extension-.2f)/retraction;
        if(returning>=1f){Cancel();return;}
        DrawTentacle(1f-Mathf.SmoothStep(0f,1f,returning));
    }
    private void DrawTentacle(float reach)
    {
        Vector3 end=point+normal*.08f,start=owner.SourcePoint(end);
        Vector3 direction=(end-start).normalized,side=Vector3.Cross(direction,Vector3.up).normalized;
        if(side.sqrMagnitude<.01f)side=Vector3.right;
        for(int i=0;i<centers.Length;i++)
        {
            float t=i/24f;
            Vector3 position=Vector3.Lerp(start,end,t*reach)+side*(Mathf.Sin(t*Mathf.PI)*.65f*reach);
            centers[i]=transform.InverseTransformPoint(position);
        }
        tube.SetTube(0,centers,owner.TentacleThickness,owner.TentacleTipThickness);tube.Commit();
    }
    public void Cancel()
    {
        if(finished)return;finished=true;
        if(warningRenderer!=null)warningRenderer.enabled=false;if(tubeRenderer!=null)tubeRenderer.enabled=false;
        if(Application.isPlaying)Destroy(gameObject);else DestroyImmediate(gameObject);
    }
    private void OnDestroy()
    {
        if(tube!=null)tube.Dispose();
        Release(warningMesh);Release(warningMaterial);Release(fallbackTubeMaterial);
    }
    private static void Release(Object value)
    {if(value==null)return;if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);}
}
