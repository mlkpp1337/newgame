using UnityEngine;
using System.Collections.Generic;

namespace Route
{
    internal sealed class RouteTerrain
    {
        const int Width=56,Rows=21;
        readonly Vector3[] vertices=new Vector3[Width*Rows];
        readonly RouteLayout map;
        readonly int start;
        readonly Vector2 noiseOffset;
        static float Smooth(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
        float Height(float x,float z)
        {
            const float floor=-.05f;
            float bank=Mathf.Abs(z-260);
            if(bank<19)return floor-3.45f*(1-Smooth(6,16,bank));
            var p=new Vector2(x,z);
            float gap=Mathf.Min(map.Distance(p),Vector2.Distance(p,new Vector2(0,Mathf.Clamp(z,-30,40))))-6;
            void Pad(float a,float b,float center,float half){
                var q=new Vector2(Mathf.Clamp(x,Mathf.Min(a,b),Mathf.Max(a,b)),Mathf.Clamp(z,center-half,center+half));
                gap=Mathf.Min(gap,Vector2.Distance(p,q));
            }
            Pad(-16,-4,7.5f,5.5f);Pad(-10.2f,-5,25,3.5f);
            foreach(var lot in map.Lots){
                bool station=lot.Kind=="Station";
                Pad(lot.X+lot.Side*(station?17:7),lot.X-lot.Side*lot.Depth,lot.Z,station?18:13);
            }
            if(gap<=3)return floor;
            var uv=p*.017f+noiseOffset;
            float noise=(Mathf.PerlinNoise(uv.x,uv.y)*2+Mathf.PerlinNoise(uv.x*2,uv.y*2)-1.5f)/1.5f;
            return floor+Smooth(3,20,gap)*5*(Smooth(27,55,Mathf.Abs(x))+noise);
        }
        public RouteTerrain(RouteLayout map,HighwayParts art,Transform root,int start)
        {
            this.start=start;this.map=map;
            var noise=new RouteRandom((uint)map.Seed);
            noiseOffset=new(noise.Range(0,4096),noise.Range(0,4096));
            var heights=new float[Width+2,Rows+2];
            for(int j=-1;j<=Rows;j++)for(int i=-1;i<=Width;i++)
                heights[i+1,j+1]=Height(i*2-55,start+2*j);
            var normals=new Vector3[vertices.Length];var colors=new Color[vertices.Length];
            var indices=new List<int>();
            for(int j=0;j<Rows;j++)for(int i=0;i<Width;i++){
                int k=j*Width+i;
                float y=heights[i+1,j+1];
                vertices[k]=new Vector3(i*2-55,y,start+2*j);
                normals[k]=new Vector3(heights[i,j+1]-heights[i+2,j+1],4,heights[i+1,j]-heights[i+1,j+2]).normalized;
                var soil=Color.Lerp(new Color32(25,47,40,255),new Color32(70,81,58,255),Smooth(-1,4,y));
                colors[k]=Color.Lerp(soil,new Color32(84,86,86,255),Smooth(.05f,.26f,1-normals[k].y));
                if(i<Width-1&&j<Rows-1)indices.AddRange(new[]{k,k+Width,k+1,k+1,k+Width,k+Width+1});
            }
            var mesh=new Mesh{name="Terrain "+start,vertices=vertices,normals=normals,colors=colors,triangles=indices.ToArray()};
            var ground=HighwayParts.Child(root,"Terrain",Vector3.zero).gameObject;
            ground.AddComponent<MeshFilter>().sharedMesh=mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial=art.Soil;
            ground.AddComponent<MeshCollider>().sharedMesh=mesh;
            Foliage(root,art.Trees,true);Foliage(root,art.Grass,false);
        }
        float Ground(float x,float z)
        {
            float u=(x+55)/2,v=(z-start)/2;
            int i=Mathf.Min((int)u,Width-2),j=Mathf.Min((int)v,Rows-2);
            u-=i;v-=j;
            int k=i+j*Width;
            float a=vertices[k].y,b=vertices[k+1].y,c=vertices[k+Width].y,d=vertices[k+Width+1].y;
            return u+v<=1?a+(b-a)*u+(c-a)*v:d+(c-d)*(1-u)+(b-d)*(1-v);
        }
        void Foliage(Transform root,(Mesh mesh,Material paint) source,bool tree)
        {
            uint seed=RouteRandom.Hash(map.Seed,start/40);
            var r=new RouteRandom(tree?seed:seed^27199u);
            int near=Mathf.Max(-22,start),far=Mathf.Min(395,start+40);
            int count=Mathf.CeilToInt((far-near)*(tree?800f/217:15));
            var list=new List<Matrix4x4>();
            for(int i=0;i<count;i++){
                float x=tree?r.Range(-48,48):r.Range(-31,31),z=-r.Range(-far,-near);
                if(Mathf.Abs(z-260)<(tree?17:16)||map.Distance(new(x,z))<(tree?9:5.64f)||
                    (z<40&&Mathf.Abs(x)<(tree?9:5.6f)))continue;
                bool blocked=false;
                foreach(var lot in map.Lots)if(lot.Reserved(x,z)){blocked=true;break;}
                if(blocked)continue;
                if(tree){
                    if(x<0&&((x> -20&&z<16&&z> -2)||(x> -15&&z<33&&z>17)))continue;
                }else if(x<0&&((x> -16&&z<13&&z>3)||(x> -11&&z>21&&z<29)))continue;
                float h=tree?r.Range(6,20):r.Range(.53f,1.32f);
                float w=tree?h*r.Range(.7f,1):h;
                list.Add(Matrix4x4.TRS(new(x,Ground(x,z),z),Quaternion.Euler(0,-r.Range(0,360),0),new(w,h,w)));
            }
            var batch=HighwayParts.Child(root,tree?"Forest":"Grass",Vector3.zero).gameObject.AddComponent<RepeatedMesh>();
            batch.mesh=source.mesh;batch.paint=source.paint;batch.instances=list.ToArray();
        }
    }
}

