using System.IO;
using UnityEngine;
namespace Route
{
    internal static class ModelData
    {
        public static Mesh Read(BinaryReader file,bool character)
        {
            float F()=>file.ReadSingle();
            T[] Block<T>(int size,System.Func<T> read){
                var items=new T[file.ReadInt32()/size];
                for(int i=0;i<items.Length;i++)items[i]=read();
                return items;
            }
            var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            Vector3 V()=>new(F(),F(),F());
            var v=Block(12,V);var n=Block(12,V);
            mesh.vertices=v;mesh.normals=n;
            mesh.colors=Block(16,()=>new Color(F(),F(),F(),F()));
            mesh.uv=Block(8,()=>new Vector2(F(),F()));
            if(character){
                var ids=Block(4,file.ReadInt32);var w=Block(4,F);
                var skin=new BoneWeight[v.Length];
                for(int i=0;i<skin.Length;i++){
                    int j=i*4;
                    skin[i]=new BoneWeight{boneIndex0=ids[j],boneIndex1=ids[j+1],boneIndex2=ids[j+2],boneIndex3=ids[j+3],
                        weight0=w[j],weight1=w[j+1],weight2=w[j+2],weight3=w[j+3]};
                }
                mesh.boneWeights=skin;
            }
            var tri=Block(4,file.ReadInt32);
            if(tri.Length==0){tri=new int[v.Length];for(int i=0;i<v.Length;i++)tri[i]=i;}
            for(int i=0;i<tri.Length;i+=3){
                int a=tri[i],b=tri[i+1],c=tri[i+2];
                if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[c]-v[a]),n[a]+n[b]+n[c])<0)
                    (tri[i+1],tri[i+2])=(c,b);
            }
            mesh.triangles=tri;
            return mesh;
        }
    }
}
