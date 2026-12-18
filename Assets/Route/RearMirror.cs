using UnityEngine;
using UnityEngine.Rendering.Universal;
namespace Route
{
    public sealed class RearMirror:MonoBehaviour
    {
        RenderTexture view;
        Material glass;
        readonly Material[] sides=new Material[2];
        Camera rear;
        Camera main;
        Renderer mirror;
        void Start()
        {
            main=Camera.main;
            foreach(Transform t in transform)
                if((t.localPosition-new Vector3(0,2.06f,1.63f)).sqrMagnitude<.0001f)mirror=t.GetComponent<MeshRenderer>();
            if(!mirror)return;
            view=new RenderTexture(512,120,24){name="Rear view"};
            rear=HighwayParts.Child(transform,"Rear view",new Vector3(0,1.92f,-2.69f)).gameObject.AddComponent<Camera>();
            rear.transform.localRotation=Quaternion.Euler(7,180,0);
            rear.targetTexture=view;
            rear.fieldOfView=22;rear.aspect=512f/120;
            rear.nearClipPlane=.08f;rear.farClipPlane=95;
            rear.depth=main.depth-1;
            rear.allowHDR=false;rear.allowMSAA=false;
            rear.GetUniversalAdditionalCameraData().renderShadows=false;
            glass=new Material(Resources.Load<Shader>("RearMirror")){mainTexture=view};
            mirror.sharedMaterial=glass;
            foreach(Transform t in transform){
                var p=t.localPosition;
                if(Mathf.Abs(Mathf.Abs(p.x)-1.33f)>.005f || Mathf.Abs(p.z-1.78f)>.005f)continue;
                var side=sides[p.x<0?0:1]=new Material(glass);
                side.SetFloat("_Side",Mathf.Sign(p.x));
                t.GetComponent<MeshRenderer>().sharedMaterial=side;
            }
        }
        void LateUpdate()
        {
            if(rear && main)rear.enabled=(main.transform.position-mirror.transform.position).sqrMagnitude<10
                && Vector3.Dot(main.transform.forward,transform.forward)>.2f;
        }
        void OnDestroy(){
            if(rear)rear.targetTexture=null;
            if(view){view.Release();Destroy(view);}
            if(glass)Destroy(glass);
            foreach(var m in sides)if(m)Destroy(m);
        }
    }
}

