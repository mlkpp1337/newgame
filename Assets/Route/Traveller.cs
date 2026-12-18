using UnityEngine;
using System.IO;
namespace Route
{
    public sealed class Traveller:MonoBehaviour
    {
        readonly Transform[] bones=new Transform[15];
        SkinnedMeshRenderer skin;
        Mesh mesh;
        Material cloth;
        float phase,blend;
        void Awake()
        {
            using var f=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Traveller").bytes));
            mesh=ModelData.Read(f,true);
            var poses=new Matrix4x4[15];
            void Joint(int i,int parent,string label,Vector3 at){
                var t=bones[i]=new GameObject(label).transform;
                t.SetParent(parent<0?transform:bones[parent],false);
                t.position=transform.TransformPoint(at);
                poses[i]=t.worldToLocalMatrix*transform.localToWorldMatrix;
            }
            Joint(0,-1,"Pelvis",Vector3.up*.79f);
            Joint(1,0,"Spine",Vector3.up*.96f);
            Joint(2,1,"Head",Vector3.up*1.51f);
            for(int i=0;i<2;i++){
                int k=3+6*i,s=i*2-1;
                Vector3 leg=new(.11628f*s,.79f,0),arm=new(.21216f*s,1.237f,0);
                Joint(k,0,"Thigh",leg);Joint(k+1,k,"Shin",leg+new Vector3(s*.024f,-.345f,0));
                Joint(k+2,k+1,"Foot",leg+new Vector3(s*.035f,-.587f,0));
                Joint(k+3,1,"Arm",arm);Joint(k+4,k+3,"Elbow",arm+new Vector3(s*.083f,-.226f,0));
                Joint(k+5,k+4,"Hand",arm+new Vector3(s*.099f,-.415f,.085f));
            }
            mesh.bindposes=poses;
            skin=gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.bones=bones;skin.rootBone=bones[0];skin.sharedMesh=mesh;
            skin.updateWhenOffscreen=true;
            cloth=new Material(Shader.Find("Route/Night"));cloth.SetFloat("_Mode",8);
            skin.sharedMaterial=cloth;
        }
        public void Pose(bool seated,bool visible,float speed,bool low,float pitch,float steer)
        {
            skin.shadowCastingMode=visible?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            blend=Mathf.MoveTowards(blend,seated?0:Mathf.Clamp01(speed/3),Time.deltaTime*7);
            phase+=Mathf.Clamp(speed*2.6f,6,15)*Time.deltaTime;
            float swing=Mathf.Sin(phase)*blend;
            bones[0].localPosition=new Vector3(swing*.019f,.79f-(low?.27f:0)+.034f*Mathf.Abs(swing),0);
            bones[1].localRotation=Quaternion.Euler((low?28:5)+Mathf.Sin(Time.time*2)*.7f,-swing*9,0);
            bones[2].localRotation=Quaternion.Euler(pitch*.44f-(low?25:5),swing*6,0);
            for(int i=0;i<2;i++){
                int k=3+i*6,s=i*2-1;
                float step=swing*s,bend=low?97:Mathf.Max(0,-s*Mathf.Cos(phase))*48*blend;
                float thigh=seated?-86:-step*36-bend*.48f;
                bones[k].localRotation=Quaternion.Euler(thigh,0,seated?s*7:0);
                bones[k+1].localRotation=Quaternion.Euler(seated?82:bend,0,0);
                bones[k+2].localRotation=Quaternion.Euler(seated?4:-thigh-bend,0,0);
                bones[k+3].localRotation=Quaternion.Euler(seated?-65+steer*s*16:step*26,0,-s*5);
                bones[k+4].localRotation=Quaternion.Euler(seated?-30:-12-blend*20,seated?-s*20:0,0);
            }
        }
        void OnDestroy(){Destroy(mesh);Destroy(cloth);}
    }
}
