using UnityEngine;
using System.Collections.Generic;
namespace Route
{
    public sealed class VanExterior:MonoBehaviour
    {
        readonly List<Material> materials=new();
        Material Finish(Material source,int mode,string tint)
        {
            Material m=new(source);
            ColorUtility.TryParseHtmlString("#"+tint,out var c);
            m.SetColor("_BaseColor",c);m.SetFloat("_Mode",mode);m.SetFloat("_Glow",0);
            materials.Add(m);return m;
        }
        void Start()
        {
            var stock=GetComponentInChildren<MeshRenderer>().sharedMaterial;
            foreach(var r in GetComponentsInChildren<MeshRenderer>())
                if(r.sharedMaterial.name.StartsWith("coach"))stock=r.sharedMaterial;
            var glass=Glazing.Create();materials.Add(glass);
            var shell=Finish(stock,11,"c0b79a");
            var seal=Finish(stock,0,"161c20");var chrome=Finish(stock,11,"afb4ae");
            var red=Finish(stock,0,"8f3021");var lamp=Finish(stock,0,"ff370f");lamp.SetFloat("_Glow",2);
            foreach(Transform child in transform){
                Vector3 p=child.localPosition;
                if(!child.TryGetComponent<MeshRenderer>(out var r))continue;
                // Remove the old solid rear wall, dark side inserts and fixed central bars.
                bool side=Mathf.Abs(Mathf.Abs(p.x)-1.025f)<.005f && Mathf.Abs(p.y-1.76f)<.005f;
                bool bar=Mathf.Abs(Mathf.Abs(p.x)-1.07f)<.005f && Mathf.Abs(p.y-1.27f)<.005f;
                if(side || bar || Mathf.Abs(p.z-1.91f)<.001f || Mathf.Abs(p.z+2.49f)<.005f || Mathf.Abs(p.z+2.56f)<.005f)
                    r.enabled=false;
                if(p.z>2.7f && child.GetComponent<TextMesh>())r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            void Trim(Vector3 at,Vector3 size,Material mat,float angle=0,Transform parent=null){
                var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name="Trim";go.layer=2;
                go.GetComponent<Collider>().enabled=false;
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(parent?parent:transform,false);go.transform.localPosition=at;
                go.transform.localScale=size;go.transform.localRotation=Quaternion.Euler(0,0,angle);
                go.GetComponent<MeshRenderer>().sharedMaterial=mat;
            }
            Glazing.Pane(transform,glass,new(0,1.72f,1.91f),new(2.04f,1.015f,.008f),-7.45f);
            Glazing.Pane(transform,glass,new(0,1.695f,-2.51f),new(1.65f,.69f,.009f));
            Trim(new(0,.855f,-2.49f),new(2.14f,1,.12f),shell);
            Trim(new(0,2.112f,-2.49f),new(2.14f,.151f,.12f),shell);
            foreach(int side in new[]{-1,1}){
                Trim(new(.945f*side,1.696f,-2.49f),new(.25f,.69f,.12f),shell);
                Trim(new(1.052f*side,1.613f,-1.5f),new(.075f,.04f,1.72f),seal);
                Trim(new(1.08f*side,1.48f,-1.5f),new(.045f,.04f,1.69f),chrome);
                Transform panel=transform.Find(side<0?"doors0":"doors1");
                if(Mathf.Sign(panel.localPosition.x)!=side)panel=transform.Find(side<0?"doors1":"doors0");
                panel.GetComponent<Renderer>().sharedMaterial=shell;
                Glazing.Pane(panel,glass,new(0,.643f,0),new(.009f,.79f,2.25f));
                Glazing.Pane(transform,glass,new(1.03f*side,1.89f,-1.47f),new(.009f,.55f,1.61f));
                // The jambs, sill, top rail and handle all travel with the door.
                void Rail(Vector3 center,Vector3 size,Material material)
                    =>Trim(center,size,material,0,panel);
                Rail(new(0,.66f,-1.161f),new(.082f,.89f,.09f),shell);
                Rail(new(0,.66f,1.154f),new(.08f,.89f,.094f),shell);
                Rail(new(0,1.064f,0),new(.082f,.085f,2.4f),shell);
                Rail(new(0,.246f,0),new(.105f,.048f,2.4f),seal);
                Rail(new(.049f*side,.66f,0),new(.038f,.85f,.044f),seal);
                Rail(new(.062f*side,.104f,.89f),new(.067f,.073f,.25f),seal);
                Rail(new(.103f*side,.112f,.89f),new(.027f,.028f,.182f),chrome);
                Rail(new(-.056f*side,-.02f,.54f),new(.05f,.10f,.4f),seal);
                Rail(new(0,-.243f,0),new(.113f,.044f,2.4f),seal);
                Trim(new(.84f*side,1.7f,-2.57f),new(.036f,.7f,.039f),seal);
                Trim(new(.49f*side,1.105f,-2.561f),new(.95f,.139f,.021f),red);
                Trim(new(.49f*side,1.221f,-2.563f),new(.95f,.02f,.024f),chrome);
                Trim(new(.9f*side,.68f,-2.61f),new(.19f,.063f,.02f),chrome);
            }
            Trim(new(0,1.28f,-2.585f),new(.022f,1.81f,.025f),seal);
            Trim(new(0,1.36f,-2.587f),new(1.73f,.034f,.04f),seal);
            Trim(new(0,2.04f,-2.587f),new(1.73f,.034f,.04f),seal);
            Trim(new(.19f,.95f,-2.586f),new(.27f,.061f,.077f),seal);
            Trim(new(-.42f,1.52f,-2.608f),new(.62f,.024f,.025f),seal,17);
            Trim(new(-.25f,1.438f,-2.615f),new(.28f,.023f,.028f),seal,43);
            Trim(new(0,2.14f,-2.569f),new(.43f,.047f,.046f),lamp);
            Trim(new(0,.39f,-2.649f),new(2.19f,.158f,.165f),seal);
            Trim(new(0,.47f,-2.66f),new(2.13f,.016f,.17f),chrome);
        }
        void OnDestroy(){foreach(var m in materials)Destroy(m);}
    }
}


