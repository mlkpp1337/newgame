using UnityEngine;
using System.Collections.Generic;
using System.IO;

namespace Route
{
    internal sealed class RoomFittings
    {
        readonly HighwayParts art;
        readonly Dictionary<string,Mesh> stock=new();
        readonly Material paint;
        readonly Upholstery bedding=new();
        Transform root;
        public RoomFittings(HighwayParts art)
        {
            this.art=art;
            paint=new Material(art.Soil);paint.SetFloat("_Mode",9);
            using var file=new BinaryReader(new MemoryStream(Resources.Load<TextAsset>("Stock").bytes));
            while(file.BaseStream.Position<file.BaseStream.Length){
                string name=System.Text.Encoding.UTF8.GetString(file.ReadBytes(file.ReadInt32()));
                stock[name]=ModelData.Read(file,false);
            }
        }
        public void Dispose(){bedding.Dispose();foreach(var m in stock.Values)Object.Destroy(m);Object.Destroy(paint);}
        Transform B(float x,float y,float z,float w,float h,float d,string c,bool solid=false,float glow=0)
        {
            var t=art.Box(root,new(x,y,z),new(w,h,d),c,solid,glow:glow);
            if(c=="c4b59b" || c=="ebdcc1" || (h>.02f && (c=="854234" || c=="34565b")) || c=="ad996f")bedding.Cover(t,c);
            return t;
        }
        void Prop(string name,float x,float floor,float z,float yaw=0,bool solid=false)
        {
            Mesh mesh=stock[name];
            var t=HighwayParts.Child(root,name,new(x,floor-mesh.bounds.min.y,z));
            t.localRotation=Quaternion.Euler(0,yaw,0);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=paint;
            if(name=="crate_wooden"){
                var boards=HighwayParts.Child(t,"Planks",Vector3.zero);
                boards.gameObject.AddComponent<MeshFilter>().sharedMesh=stock["planks"];
                boards.gameObject.AddComponent<MeshRenderer>().sharedMaterial=art.Paint("754429",Vector3.one,0,false);
            }
            if(solid){var b=t.gameObject.AddComponent<BoxCollider>();b.size=mesh.bounds.size;b.center=mesh.bounds.center;}
        }
        void Table(float x,float z,float w,float d,float height)
        {
            B(x,height-.04f,z,w,.08f,d,"754429",true);
            foreach(float s in new[]{-1f,1f})foreach(float a in new[]{-1f,1f})
                B(x+s*(w*.5f-.08f),height*.5f,z+a*(d*.5f-.08f),.074f,height,.074f,"342823");
        }
        void Door()
        {
            var panel=HighwayParts.Child(root,"Door",new(0,0,.08f));
            art.Box(panel,new(0,1.19f,0),new(1.69f,2.26f,.078f),"254249",true,visible:false);
            art.Box(panel,new(0,.625f,0),new(1.71f,1.19f,.078f),"254249");
            art.Box(panel,new(0,2.275f,0),new(1.71f,.156f,.078f),"254249");
            foreach(float side in new[]{-1f,1f}){
                art.Box(panel,new(side*.776f,1.71f,0),new(.158f,1,.078f),"254249");
                art.Box(panel,new(side*.685f,1.71f,0),new(.042f,1,.085f),"161f24");
                art.Box(panel,new(0,1.71f+side*.479f,0),new(1.36f,.046f,.085f),"161f24");
                art.Box(root,new(side*.876f,1.2f,.08f),new(.07f,2.4f,.165f),"362e27");
                art.Box(panel,new(0,.55f,.043f*side),new(1.42f,.81f,.022f),"36555b");
                art.Box(panel,new(-.69f,1.11f,.079f*side),new(.068f,.21f,.09f),"bc9855");
                art.Box(panel,new(-.62f,1.14f,.132f*side),new(.22f,.042f,.04f),"e7bd77");
            }
            Glazing.Pane(panel,art.Glass,new(0,1.71f,0),new(1.36f,.96f,.008f));
            art.Box(root,new(0,2.39f,.08f),new(1.8f,.09f,.164f),"362e27");
            panel.gameObject.AddComponent<SwingDoor>().Setup();
        }
        public void Furnish(Transform parent,Vector3 offset,string kind,int variation)
        {
            root=HighwayParts.Child(parent,"Interior",offset);
            Door();
            B(0,.008f,3,5.79f,.026f,5.94f,kind=="Village"?"754429":"39434a",true);
            foreach(float side in new[]{-1f,1f})B(2.8f*side,.1f,3,.045f,.17f,5.85f,"342823");
            B(0,.1f,5.87f,5.69f,.17f,.045f,"342823");
            if(kind=="Fuel"){Shop();return;}
            if(kind=="Grid"||kind=="Station"){
                Table(0,5.36f,3.7f,.86f,.85f);
                Prop("radio",-.9f,.85f,5.2f);Prop("repair_kit",1,.85f,5.4f,15);
                Prop("portable_generator",-2,.025f,2.35f,90,true);
                Prop("crate_steel",-2,.025f,3.6f,90,true);
                Prop("oil_drum",2,.025f,4.84f,0,true);
                for(int i=0;i<3;i++){
                    B(-1+i,1.64f,5.73f,.83f,1.22f,.23f,"30414a");
                    for(int j=0;j<4;j++) B(-1.21f+i+j*.13f,1.88f,5.606f,.07f,.07f,.03f,j==1?"dd5523":"54b993",false,1);
                }
                return;
            }
            string blanket=variation%2==0?"854234":"34565b";
            B(-1.89f,.24f,4.6f,1.55f,.43f,2.36f,"543420",true);
            B(-1.89f,.97f,5.72f,1.62f,1.1f,.09f,"433126");
            B(-1.89f,.55f,4.53f,1.49f,.24f,2.18f,"c4b59b",true);
            B(-1.89f,.69f,4.14f,1.53f,.084f,1.49f,blanket);
            B(-1.89f,.74f,4.78f,1.54f,.06f,.13f,"ad996f");
            foreach(float x in new[]{-2.25f,-1.54f})B(x,.759f,5.28f,.62f,.18f,.39f,"ebdcc1");
            B(-1.87f,1.94f,5.819f,1.5f,.85f,.08f,"342823");
            B(-1.87f,1.94f,5.771f,1.41f,.76f,.028f,"d1be93");
            B(-1.87f,1.94f,5.752f,1.29f,.64f,.018f,"2b4145");
            art.Sign(root,new(-1.87f,1.97f,5.733f),"С О С Н Ы",.0021f,new Color(.9f,.78f,.55f));
            art.Sign(root,new(-1.87f,1.81f,5.733f),"—  1 9 7 8  —",.00098f,new Color(.67f,.6f,.38f));
            Table(-.65f,5.35f,.69f,.69f,.67f);
            B(-.65f,.88f,5.35f,.065f,.46f,.065f,"95703a");
            B(-.65f,1.13f,5.35f,.34f,.28f,.34f,"ffb766",false,1.7f);
            var lamp=HighwayParts.Child(root,"Bedside",new(-.65f,1.13f,5.13f)).gameObject.AddComponent<Light>();
            lamp.type=LightType.Point;lamp.color=new Color(1,.54f,.23f);lamp.range=3.4f;lamp.intensity=3.4f;
            B(.05f,.032f,2.95f,2.24f,.015f,2.69f,blanket);
            for(int i=0;i<4;i++)B(.05f,.042f,1.72f+i*.79f,2.19f,.005f,.04f,"bc9160");
            Table(2.25f,3.4f,.86f,2,.81f);
            Table(1.51f,3.44f,.46f,.48f,.49f);
            B(1.28f,.74f,3.44f,.07f,.54f,.49f,"563528",true);
            Prop("radio",2.41f,.81f,3.94f,-80);
            Prop(variation%2==0?"medkit":"flashlight",2.18f,.81f,2.92f,-65);
            B(1.85f,1.12f,5.45f,1.55f,2.18f,.68f,"543420",true);
            foreach(float s in new[]{-1f,1f}){
                B(1.85f+s*.38f,1.13f,5.094f,.73f,2.1f,.045f,"754429");
                B(1.85f+s*.1f,1.05f,5.04f,.04f,.21f,.07f,"c7ac75");
            }
            for(int i=0;i<5;i++)B(2.36f,.829f+i*.025f,2.63f,.35f,.025f,.21f,i%2==0?"643322":"b29168");
            if(kind=="Village")Prop("crate_wooden",-2.23f,.023f,1.2f,8,true);
        }
        void Shop()
        {
            B(-.65f,.51f,4.13f,3.3f,1,.72f,"34444a",true);
            B(-.65f,1.04f,4.13f,3.42f,.09f,.82f,"c5b59b");
            B(-.65f,.82f,3.751f,3.3f,.112f,.025f,"d64122");
            B(-.98f,1.22f,4.07f,.46f,.27f,.31f,"21272b");
            B(-.98f,1.26f,3.904f,.32f,.105f,.02f,"72d0a9",false,1.2f);
            Prop("repair_kit",.46f,1.09f,4.11f,8);Prop("wrench",-.14f,1.09f,3.95f,70);
            Prop("radio",-1.71f,1.09f,4.14f);
            art.Sign(root,new(-.7f,2.1f,5.78f),"КАССА   /   24 Ч",.004f,new Color(2,1.6f,.84f));
            string[] palette={"ca4126","eda947","447e71","d8c5a2","395988"};
            for(int s=-1;s<=1;s+=2){
                B(s*2.59f,1.12f,2.12f,.44f,2.2f,2.5f,"31404a",true);
                for(int row=0;row<4;row++){
                    float y=.4f+row*.46f;
                    B(s*2.4f,y,2.12f,.55f,.055f,2.5f,"c4bba6");
                    for(int i=0;i<9;i++){
                        float z=1.06f+i*.26f,h=.23f+.04f*(row%3);
                        B(s*2.29f,y+.03f+h/2,z,.22f,h,.187f,palette[(i/3+row)%5]);
                        B(s*2.17f,y+.145f,z,.028f,.065f,.14f,"eee3bb");
                        if(row%2==0)B(s*2.29f,y+h+.06f,z,.09f,.064f,.1f,"272628");
                    }
                }
            }
            Prop("crate_wooden",2.15f,.024f,5.2f,5,true);
            Prop("medkit",2.19f,.615f,5.2f);
            Prop("oil_drum",-4.38f,-.02f,-1.97f,0,true);
            Prop("oil_drum",-4.46f,-.02f,-2.75f,30,true);
            Prop("crate_steel",4.48f,-.02f,-2,25,true);
            Prop("portable_generator",4.49f,.67f,-2,25);
        }
    }
}





