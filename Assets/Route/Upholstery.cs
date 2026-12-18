using System.Collections.Generic;
using UnityEngine;
namespace Route
{
    internal sealed class Upholstery
    {
        readonly Dictionary<Vector3,Mesh> shapes=new();
        readonly Dictionary<string,Material> fabrics=new();
        public void Cover(Transform piece,string tint)
        {
            var size=piece.localScale;
            if(!shapes.TryGetValue(size,out var mesh))shapes[size]=mesh=Round(size);
            piece.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=piece.GetComponent<MeshRenderer>();
            if(!fabrics.TryGetValue(tint,out var mat)){
                mat=new Material(renderer.sharedMaterial);
                mat.SetFloat("_Mode",10);fabrics[tint]=mat;
            }
            renderer.sharedMaterial=mat;
        }
        static Mesh Round(Vector3 size)
        {
            var points=new List<Vector3>();var normals=new List<Vector3>();var tri=new List<int>();
            Vector3 half=size*.5f;
            float radius=Mathf.Min(.095f,half.y*.97f);
            var inner=half-Vector3.one*radius;
            const int segments=16;
            for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2){
                int u=(axis+1)%3,v=(axis+2)%3;
                int first=points.Count;
                for(int j=0;j<=segments;j++)for(int i=0;i<=segments;i++){
                    Vector3 p=Vector3.zero;
                    p[axis]=sign*half[axis];
                    p[u]=half[u]*Mathf.Cos(i*Mathf.PI/segments);
                    p[v]=half[v]*Mathf.Cos(j*Mathf.PI/segments);
                    var center=Vector3.Min(inner,Vector3.Max(-inner,p));
                    var n=(p-center).normalized;
                    var at=center+n*radius;
                    float softness=Mathf.Clamp01(1-Mathf.Abs(at.x/half.x))*Mathf.Clamp01(1-Mathf.Abs(at.z/half.z));
                    at.y+=softness*n.y*(size.x<1?.053f:.012f)+n.y*radius*.08f*Mathf.Sin(at.x*29+Mathf.Sin(at.z*18));
                    points.Add(new(at.x/size.x,at.y/size.y,at.z/size.z));
                    normals.Add(Vector3.Scale(size,n).normalized);
                    if(j==segments||i==segments)continue;
                    int a=first+j*(segments+1)+i,b=a+segments+1;
                    tri.AddRange(sign==1?new[]{a,a+1,b,b,a+1,b+1}:new[]{a,b,a+1,b,b+1,a+1});
                }
            }
            return new Mesh{vertices=points.ToArray(),normals=normals.ToArray(),triangles=tri.ToArray()};
        }
        public void Dispose(){
            foreach(var m in shapes.Values)Object.Destroy(m);
            foreach(var m in fabrics.Values)Object.Destroy(m);
        }
    }
}
