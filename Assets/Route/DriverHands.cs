using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Route
{
    public sealed class DriverHands:MonoBehaviour
    {
        readonly Dictionary<string,Mesh> meshes=new();
        readonly Transform[] gloves=new Transform[2],sleeves=new Transform[2],needles=new Transform[2];
        Transform wheel;
        Material finish,dial,display;
        TextMesh speedometer;
        int shown=-1;
        VanMotor motor;
        float phase;
        public Transform Wheel=>wheel;
        public Transform Grip(int side)=>gloves[side];
        public void Setup(Transform original)
        {
            motor=GetComponent<VanMotor>();
            using var file=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Cockpit").bytes));
            while(file.BaseStream.Position<file.BaseStream.Length){
                string id=System.Text.Encoding.UTF8.GetString(file.ReadBytes(file.ReadInt32()));
                meshes[id]=ModelData.Read(file,false);meshes[id].name=id;
            }
            foreach(Transform child in transform){
                if(!child.TryGetComponent<MeshRenderer>(out var r))continue;
                if(child.name=="Cargo" || Vector3.Distance(child.localPosition,new Vector3(0,1.3f,-1.96f))<.01f)
                    r.enabled=false;
                if(child.localPosition.sqrMagnitude<.001f && r.sharedMaterial.name.StartsWith("coach")){
                    child.GetComponent<MeshFilter>().sharedMesh=meshes["Body"];
                    finish=new Material(r.sharedMaterial);
                    finish.SetFloat("_Mode",13);
                }
            }
            original.gameObject.SetActive(false);
            Piece("Cabin");
            var screen=transform.Find("Dashboard display");
            foreach(Transform part in transform){
                if((part.localPosition-new Vector3(.17f,1.33f,1.545f)).sqrMagnitude<.00001f)screen=part;
            }
            if(screen){
                screen.GetComponent<MeshRenderer>().enabled=false;
                var panel=HighwayParts.Child(transform,"Speed",new Vector3(.17f,1.33f,1.534f));
                speedometer=panel.gameObject.AddComponent<TextMesh>();
                speedometer.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                speedometer.fontSize=64;speedometer.characterSize=.0054f;
                speedometer.anchor=TextAnchor.MiddleCenter;
                speedometer.color=new Color(.36f,.99f,.79f);
                display=new Material(Resources.Load<Shader>("RouteSign")){mainTexture=speedometer.font.material.mainTexture};
                panel.GetComponent<Renderer>().sharedMaterial=display;
            }
            wheel=Piece("Wheel");
            wheel.localPosition=new Vector3(-.53f,1.413f,1.35f);
            dial=new Material(Shader.Find("Route/Night"));
            dial.SetColor("_BaseColor",new Color(1,.28f,.06f));dial.SetFloat("_Glow",2);
            for(int i=0;i<2;i++){
                gloves[i]=Piece(i==0?"Left":"Right");sleeves[i]=Piece("Sleeve");
                needles[i]=HighwayParts.Child(transform,"Needle",new Vector3(-.672f+.28f*i,1.351f,1.463f));
                var bar=GameObject.CreatePrimitive(PrimitiveType.Cube);
                bar.GetComponent<Collider>().enabled=false;Destroy(bar.GetComponent<Collider>());
                bar.transform.SetParent(needles[i],false);
                bar.transform.localPosition=Vector3.up*.036f;
                bar.transform.localScale=new Vector3(.004f,.072f,.004f);
                bar.GetComponent<MeshRenderer>().sharedMaterial=dial;
            }
        }
        Transform Piece(string key)
        {
            var t=HighwayParts.Child(transform,key,Vector3.zero);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[key];
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=finish;
            return t;
        }
        public void Pose(Transform camera,bool seated,int seat,float walking)
        {
            int kmh=Mathf.RoundToInt(Mathf.Abs(motor.Speed)*3.6f);
            if(speedometer && shown!=kmh){shown=kmh;speedometer.text=kmh.ToString("000")+"  km/h";}
            if(display)display.mainTexture=speedometer.font.material.mainTexture;
            float turn=-motor.Steer*59;
            wheel.localRotation=Quaternion.Euler(21,0,0)*Quaternion.AngleAxis(turn,Vector3.forward);
            needles[0].localRotation=Quaternion.Euler(0,0,127-254*Mathf.Clamp01(Mathf.Abs(motor.Speed)*3.6f/80));
            needles[1].localRotation=Quaternion.Euler(0,0,127-254*(motor.Engine?.16f+.06f*Mathf.Abs(motor.Speed):0));
            if(!seated)phase+=Time.deltaTime*Mathf.Clamp(walking*2.6f,0,14);
            for(int i=0;i<2;i++){
                int side=i*2-1;
                bool visible=!seated||seat==0;
                var hand=gloves[i];var sleeve=sleeves[i];
                hand.gameObject.SetActive(visible);sleeve.gameObject.SetActive(visible);
                if(!visible)continue;
                Vector3 elbow;
                if(seated){
                    // Both grip points use the exact rotating rim transform.
                    var grip=wheel.rotation*Quaternion.AngleAxis(side*15,Vector3.forward);
                    hand.SetPositionAndRotation(wheel.position+grip*Vector3.right*(side*.189f),grip);
                    elbow=transform.TransformPoint(new Vector3(-.53f+side*.305f,1.21f, .87f));
                }else{
                    float swing=side*Mathf.Sin(phase)*Mathf.Clamp01(walking/4);
                    hand.SetPositionAndRotation(camera.TransformPoint(new Vector3(side*.236f,-.295f+swing*.044f,.411f+swing*.04f)),
                        camera.rotation*Quaternion.Euler(53,side*21,side*22));
                    elbow=camera.TransformPoint(new Vector3(side*.34f,-.48f,.12f));
                }
                Vector3 wrist=hand.TransformPoint(new Vector3(side*.047f,-.05f,-.07f));
                Vector3 arm=elbow-wrist;
                sleeve.SetPositionAndRotation(wrist,Quaternion.LookRotation(arm,seated?transform.up:camera.up));
                sleeve.localScale=new Vector3(1,1,arm.magnitude/.335f);
            }
        }
        void OnDestroy(){
            foreach(var mesh in meshes.Values)Destroy(mesh);
            Destroy(finish);Destroy(dial);if(display)Destroy(display);
        }
    }
}

