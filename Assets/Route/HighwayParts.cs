using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Route
{
    // A module stores local transforms, lights, signs and collision flags, never world positions.
    internal sealed class HighwayParts
    {
        sealed class Piece
        {
            public int type;
            public string name,paint,text;
            public Vector3 position,size;
            public Quaternion rotation;
            public float power,range;
            public bool visible,solid;
            public Color color;
        }
        readonly Dictionary<string,List<Piece>> modules=new();
        readonly Dictionary<string,Material> paints=new();
        readonly Dictionary<string,Material> sources=new();
        readonly Mesh cube;
        readonly Material lettering;
        public readonly Material Glass=Glazing.Create();
        readonly Font font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        public readonly List<Transform> Pumps=new();
        public readonly (Mesh mesh,Material paint) Trees,Grass;
        public RoomFittings Rooms {get;private set;}
        public Material Soil=>sources["ground"];

        public HighwayParts(Transform approach)
        {
            foreach(var r in approach.GetComponentsInChildren<MeshRenderer>(true)){
                var mat=r.sharedMaterial;
                if(mat && mat.shader.name=="Route/Night")sources[mat.GetFloat("_Mode")==5?"wet":mat.name.Split('_')[0]]=mat;
            }
            foreach(var batch in approach.GetComponentsInChildren<RepeatedMesh>(true)){
                if(batch.paint.name.StartsWith("pine"))Trees=(batch.mesh,batch.paint);
                if(batch.paint.name.StartsWith("grass"))Grass=(batch.mesh,batch.paint);
            }
            lettering=new Material(Resources.Load<Shader>("RouteSign"));
            lettering.mainTexture=font.material.mainTexture;
            Font.textureRebuilt+=UpdateFont;
            foreach(var label in Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
                label.GetComponent<MeshRenderer>().sharedMaterial=lettering;
            Rooms=new RoomFittings(this);
            var primitive=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube=primitive.GetComponent<MeshFilter>().sharedMesh;
            primitive.SetActive(false);
            Object.Destroy(primitive);
            using var file=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("HighwayParts").bytes));
            string Text()=>Encoding.UTF8.GetString(file.ReadBytes(file.ReadInt32()));
            float F()=>file.ReadSingle();
            Vector3 Point()=>new(F(),F(),F());
            Color Tint()=>new(F(),F(),F());
            while(file.BaseStream.Position<file.BaseStream.Length){
                string key=Text();
                var list=modules[key]=new List<Piece>();
                int type;
                while((type=file.ReadByte())!=0){
                    var p=new Piece{type=type};
                    switch(type){
                        case 1:
                            p.size=Point();p.size.z*=-1;p.paint=Text();
                            p.solid=file.ReadBoolean();p.visible=file.ReadBoolean();p.power=F();break;
                        case 2:p.text=Text();p.color=Tint();p.power=F();break;
                        case 3:p.color=Tint();p.power=F();p.range=F();break;
                        default:throw new InvalidDataException(key);
                    }
                    p.name=Text();p.position=Point();p.rotation=new Quaternion(F(),F(),F(),F());
                    list.Add(p);
                }
            }
        }
        void UpdateFont(Font rebuilt){if(rebuilt==font)lettering.mainTexture=font.material.mainTexture;}
        public static Transform Child(Transform parent,string name,Vector3 p)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);t.localPosition=p;return t;
        }
        public Material Paint(string hex,Vector3 size,float emission,bool cabin)
        {
            if(hex=="27343d")return sources["wet"];
            if(hex=="132c34")return sources["current"];
            string finish=emission>0||Mathf.Max(size.x,size.y,size.z)<=.32f?"solid":hex switch{
                "89534a" or "526e74" or "977650" or "673e35"=>cabin?"timber":"kiln",
                "39434a" or "383d3e"=>"slab","754429" or "342823" or "543420" or "433126"=>"timber",_=>"enamel"};
            string key=finish+hex+emission;
            if(paints.TryGetValue(key,out var m))return m;
            m=new Material(sources[finish]){name=key};
            ColorUtility.TryParseHtmlString("#"+hex,out var color);
            m.SetColor("_BaseColor",color);m.SetFloat("_Glow",emission);
            return paints[key]=m;
        }
        public Transform Box(Transform parent,Vector3 at,Vector3 size,string tint,bool solid=false,
            Quaternion? rotation=null,bool visible=true,float glow=0,bool cabin=false)
        {
            var t=Child(parent,"Box",at);
            t.localScale=size;t.localRotation=rotation??Quaternion.identity;
            if(visible){
                t.gameObject.AddComponent<MeshFilter>().sharedMesh=cube;
                t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Paint(tint,size,glow,cabin);
            }
            if(solid)t.gameObject.AddComponent<BoxCollider>().size=Vector3.one;
            return t;
        }
        public Transform Sign(Transform parent,Vector3 pos,string text,float scale,Color color)
        {
            var t=Child(parent,"Sign",pos);
            var label=t.gameObject.AddComponent<TextMesh>();
            label.font=font;label.text=text;label.color=color;label.fontSize=96;
            label.characterSize=10*scale;label.anchor=TextAnchor.MiddleCenter;label.alignment=TextAlignment.Center;
            t.GetComponent<MeshRenderer>().sharedMaterial=lettering;
            return t;
        }
        public void Assemble(Transform parent,string key,Vector3 offset)
        {
            var root=Child(parent,key,offset);
            bool cabin=key.StartsWith("Cabin");
            bool facade=false;
            foreach(var p in modules[key]){
                // Replace solid dummy rooms upstairs, retaining signs, balcony and stairs.
                if(key.StartsWith("Motel") && p.type==1 && Mathf.Abs(p.size.z-6.17f)<.01f)facade=true;
                if(p.type==2)facade=false;
                if(facade || p.paint=="254249" || p.paint=="36555b" || p.paint=="cdb58d")continue;
                if(offset.y>3 && p.paint=="242f37")continue;
                if(cabin||key.StartsWith("Room")){
                    if(p.paint=="22272b"||p.paint=="ffca89")continue;
                    if(p.solid && Mathf.Abs(p.position.x+1.95f)<.01f && Mathf.Abs(p.position.z)<.01f){
                        // Leave the original collision surface and rebuild the masonry around the opening.
                        Box(root,p.position,p.size,p.paint,true,visible:false);
                        void Wall(float x,float y,float w,float h)=>Box(root,new(x,y,0),new(w,h,.18f),p.paint,cabin:cabin);
                        Wall(-1.95f,.44f,2.1f,.88f);
                        Wall(-1.95f,2.61f,2.1f,.78f);
                        foreach(int side in new[]{-1,1}){
                            Wall(-1.95f+side*.97f,1.55f,.16f,1.34f);
                            Box(root,new(-1.95f+.85f*side,1.55f,0),new(.08f,1.34f,.29f),"362d27");
                            Box(root,new(-1.95f,1.55f+.63f*side,0),new(1.67f,.08f,.29f),"362d27");
                        }
                        Glazing.Pane(root,Glass,new(-1.95f,1.55f,-.084f),new(1.65f,1.22f,.009f));
                        continue;
                    }
                }
                Transform t;
                if(p.type==1){
                    t=Box(root,p.position,p.size,p.paint,p.solid,p.rotation,p.visible,p.power,cabin);
                    if(p.name.Length>0){t.name=p.name;Pumps.Add(t);}
                }else if(p.type==2)t=Sign(root,p.position,p.text,p.power,p.color);
                else{
                    t=Child(root,"Lamp",p.position);
                    var light=t.gameObject.AddComponent<Light>();
                    light.type=LightType.Point;light.color=p.color;light.intensity=4.2f*p.power;light.range=p.range;
                    if(key.StartsWith("Room") || cabin){
                        light.shadows=LightShadows.Soft;light.shadowStrength=.86f;
                        light.shadowBias=.025f;light.shadowNormalBias=.2f;
                        light.shadowCustomResolution=256;
                    }
                }
                t.localRotation=p.rotation;
            }
        }
        public void Dispose(){Object.Destroy(Glass);Font.textureRebuilt-=UpdateFont;Object.Destroy(lettering);Rooms.Dispose();foreach(var mat in paints.Values)Object.Destroy(mat);}
    }
}





